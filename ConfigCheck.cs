using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Wwa;

record CheckResult(string Profile,string Verdict,List<string> Findings,bool NeedsReview);
static class ConfigCheck
{
    internal static IEnumerable<string> Discover(IEnumerable<SourceFile> selected)
    {
        var roots=new[]{Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")??"",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".config")};
        var paths=new HashSet<string>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
        foreach(var root in roots.Concat(selected.Select(x=>Path.GetDirectoryName(x.Path)??"")).Distinct())
        {
            if(!Directory.Exists(root))continue;
            try{
                foreach(var file in Directory.EnumerateFiles(root))
                    if(Regex.IsMatch(Path.GetFileName(file),@"^(WS|WSJT-X)( - .+)?\.(ini|conf)$",RegexOptions.IgnoreCase))paths.Add(file);
                if(!roots.Contains(root))continue;
                foreach(var folder in Directory.EnumerateDirectories(root)){
                    var name=Path.GetFileName(folder);
                    if(!Regex.IsMatch(name,@"^(WS|WSJT-X)( - .+)?$",RegexOptions.IgnoreCase))continue;
                    foreach(var ext in new[]{".ini",".conf"}){
                        var file=Path.Combine(folder,name+ext);
                        if(File.Exists(file))paths.Add(file);
                    }
                }
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
        }
        return paths.OrderBy(f=>Path.GetFileName(f).Contains(" - ")).ThenBy(Path.GetFileName);
    }
    // Qt writes the current configuration at the top level, and the inactive profiles
    // under MultiSettings with backslash-prefixed keys. Never merge those profiles.
    static readonly string[] Keys=["HideToday","HideB4","TwoDays","IgnoreB4","IgnoreToday","FiltersForWaitAndPounceOnly",
        "BypassFilters","CQonly","Blacklisted","Whitelisted","HideIgnored","HideEU","HideNA","HideSA","HideAF","HideAS","HideOC","HideAN",
        "HideTerritory1","HideTerritory2","HideTerritory3","HideTerritory4","HighlightToday"];
    static string Unescape(string raw)=>Regex.Replace(raw,@"\\(?:x[0-9a-fA-F]{1,4}|.)",m=>m.Value[1] switch{
        'x' when m.Length>2=>((char)Convert.ToInt32(m.Value[2..],16)).ToString(),
        '0'=>"\0",'a'=>"\a",'b'=>"\b",'f'=>"\f",'n'=>"\n",'r'=>"\r",'t'=>"\t",'v'=>"\v",_=>m.Value[1].ToString()});
    // Read only explicitly named boolean fields in a QDataStream QVariantMap.
    internal static int Overlay(string decoded,Dictionary<string,bool> flags)
    {
        int count=0;
        foreach(var key in Keys){
            var name=Encoding.Latin1.GetString(Encoding.BigEndianUnicode.GetBytes(key));
            var marker="\0\0\0"+(char)name.Length+name+"\0\0\0\u0001";
            int i=decoded.IndexOf(marker,StringComparison.Ordinal);
            if(i<0 || i+marker.Length>=decoded.Length)continue;
            char value=decoded[i+marker.Length];
            if(value!='\0'&&value!='\u0001')continue;
            flags[key]=value=='\u0001';count++;
        }
        return count;
    }
    static IEnumerable<JsonElement> Predicates(JsonElement element)
    {
        if(element.ValueKind==JsonValueKind.Object)
        foreach(var property in element.EnumerateObject()){
            if(property.Name=="predicate")yield return property.Value;
            else foreach(var child in Predicates(property.Value))yield return child;
        }
        if(element.ValueKind==JsonValueKind.Array)
            foreach(var item in element.EnumerateArray())foreach(var child in Predicates(item))yield return child;
    }
    static void Rules(string json,List<string> risks,List<string> notes)
    {
        using var doc=JsonDocument.Parse(json);
        foreach(var r in doc.RootElement.GetProperty("rules").EnumerateArray()){
            if(!r.GetProperty("enabled").GetBoolean())continue;
            var actions=r.GetProperty("actions").EnumerateArray().Select(a=>a.GetProperty("kind").GetString()).ToList();
            var name=r.GetProperty("name").GetString()??"Custom rule";
            bool hides=actions.Contains("hide");
            if(hides)risks.Add($"Custom hide rule “{name}” is active. Review its conditions in Filters → Edit Filters, Colors & Alerts.");
            if(!name.Contains("WWA",StringComparison.OrdinalIgnoreCase)&&!r.ToString().Contains("WWA",StringComparison.OrdinalIgnoreCase))continue;
            foreach(var p in Predicates(r.GetProperty("when"))){
                if(!p.TryGetProperty("history",out var h))continue;
                var time=h.GetProperty("time").GetString();
                if(time=="all-time")
                    risks.Add($"“{name}” uses all-time history. {(hides?"It may hide stations tomorrow.":"A station may return tomorrow without its highlight.")} Set history to Today (UTC), Receive band and Receive mode.");
                else if(time!="today-utc")risks.Add($"Check the history period for “{name}”. It is not set to Today (UTC).");
                else if(h.GetProperty("band").GetString()!="receive"||h.GetProperty("mode").GetString()!="receive")
                    risks.Add($"“{name}” resets daily but may miss another scoring opportunity. Select Receive band and Receive mode.");
                else notes.Add($"“{name}” checks today’s UTC history per receive band and mode.");
            }
        }
    }
    internal static CheckResult Read(string path)
    {
        try{
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(stream.Length>8*1024*1024)throw new InvalidDataException();
            using var reader=new StreamReader(stream);
            return Inspect(reader.ReadToEnd());
        }catch(Exception){return new("Unknown","Unable to read",["Choose a readable WS or WSJT-X .ini or .conf file."],true);}
    }
    internal static CheckResult Inspect(string text)
    {
        var flags=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        var notes=new List<string>();var risks=new List<string>();
        string profile="Current profile",section="",unified="",custom="";
        foreach(var raw in text.Split('\n')){
            var line=raw.Trim();
            if(line.StartsWith('[')){section=line;continue;}
            int eq=line.IndexOf('=');
            if(eq<1)continue;
            var k=line[..eq].Trim();var value=line[(eq+1)..].Trim().Trim('"');
            if(k.Contains('\\'))continue;
            if(k=="CurrentName"){profile=Uri.UnescapeDataString(value);continue;}
            if(section is not ("[Common]" or "[Configuration]" or "[General]"))continue;
            if(k=="UnifiedDecodeRules")unified=value;
            if(k=="DecodeRules")custom=value;
            if(Keys.Contains(k,StringComparer.OrdinalIgnoreCase)&&bool.TryParse(value,out bool b))flags[k]=b;
        }
        if(unified.Length>0){
            var decoded=Unescape(unified);
            int options=decoded.IndexOf("\0o\0p\0t\0i\0o\0n\0s",StringComparison.Ordinal);
            var live=new Dictionary<string,bool>();
            if(options>=0)Overlay(decoded[options..],live);
            foreach(var key in new[]{"HideToday","HideB4"})if(!live.ContainsKey(key))flags.Remove(key);
            foreach(var pair in live)flags[pair.Key]=pair.Value;
            if(live.Count==0)risks.Add("The unified filters could not be decoded. Check the Filters menu manually.");
            int start=decoded.IndexOf("{\"rules\"",StringComparison.Ordinal);
            if(start<4)risks.Add("Custom rule history could not be read.");
            else{
                int length=(decoded[start-3]<<16)+(decoded[start-2]<<8)+decoded[start-1];
                if(length<=0||length>decoded.Length-start)risks.Add("Custom rule format not recognized.");
                else try{Rules(Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(decoded.Substring(start,length))),risks,notes);}
                    catch(Exception){risks.Add("Review custom rules manually. This format was not fully recognized.");}
            }
        }else if(custom.Length>0)risks.Add("Legacy custom rules present. Check their time scope manually.");
        bool On(string k)=>flags.GetValueOrDefault(k);
        if(!flags.ContainsKey("HideToday")||!flags.ContainsKey("HideB4")||!flags.ContainsKey("TwoDays"))
            risks.Add("Missing filter settings. Verify the app version and selected configuration file.");
        bool bypass=On("BypassFilters"),selection=On("FiltersForWaitAndPounceOnly");
        if(bypass)notes.Add("Bypass is on. Some filters are temporarily suspended.");
        if(selection)notes.Add("Selection-only filters affect automatic calling. Check the settings below before enabling display filtering.");
        if(On("HideB4"))risks.Add("Hide stations worked before on band is on. Turn it off to see previous days’ contacts again on that band.");
        if(On("HideToday")&&On("TwoDays"))risks.Add("Worked today includes yesterday. Turn off the two-day option in Settings → Filters for a midnight UTC reset.");
        if(On("HideToday")&&!On("TwoDays")&&flags.ContainsKey("TwoDays"))
            notes.Insert(0,"Hide worked today resets at 00:00 UTC. It covers the whole callsign, so other bands and modes can be hidden today. Turn it off for full WWA coverage.");
        if(!On("HideToday")&&flags.ContainsKey("HideToday"))notes.Insert(0,"Hide worked today is off. Same-day repeats can stay visible.");
        if(On("TwoDays")&&!On("HideToday"))notes.Add("Yesterday is included in worked-today checks. Leave Hide worked today off or disable the two-day option.");
        if(On("IgnoreB4")||On("IgnoreToday"))notes.Add("Automatic selection skips some worked callers. Ignore settings are separate from visibility.");
        var blocks=Keys.Where(k=>k is not ("HideToday" or "HideB4")&&(k.StartsWith("Hide")||k is "Blacklisted" or "Whitelisted")&&On(k));
        if(blocks.Any())risks.Add("Other restrictions may block stations regardless of date. Review "+string.Join(", ",blocks)+".");
        if(On("CQonly"))notes.Add("CQ only is on. Calls during other exchanges may be missing.");
        var verdict=risks.Count>0?"Review settings":On("HideToday")?"Resets daily · may hide other bands and modes":"No day-to-day block detected";
        return new(profile,verdict,risks.Concat(notes).ToList(),risks.Count>0);
    }
}
