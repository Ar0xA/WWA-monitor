using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Wwa;

record struct Slot(string Call, int Band, string Mode);
record Heard(DateTime Utc, string Dial, int Signal, string Message="", bool LowConfidence=false)
{
    public bool IsCq=>Message.StartsWith("CQ ",StringComparison.OrdinalIgnoreCase);
    public string Age(DateTime now){
        int seconds=Math.Max(0,(int)(now-Utc).TotalSeconds);
        return seconds<60?$"{seconds}s ago":$"{seconds/60}m {seconds%60:00}s ago";
    }
}
record SourceFile(string Path, bool Enabled = true)
{
    public bool IsDecode => System.IO.Path.GetFileName(Path).Equals("ALL.TXT", StringComparison.OrdinalIgnoreCase);
}
static class Radio
{
    internal static readonly int[] Bands = [80,40,20,15,10];
    internal static readonly string[] Digital = ["FT8","FT4","FT2","RTTY","PSK"];
    internal static readonly string[] Modes = [..Digital,"CW","SSB"];
    internal static readonly HashSet<string> Teams = new StreamReader(typeof(Radio).Assembly.GetManifestResourceStream("teams.txt")!)
        .ReadToEnd().Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).ToHashSet();
    public static string Mode(string value)
    {
        var m=value.ToUpperInvariant().Trim();
        if(m is "USB" or "LSB")return "SSB";
        if(m is "PCW")return "CW";
        if(m.StartsWith("PSK") || m.StartsWith("BPSK") || m.StartsWith("QPSK")) return "PSK";
        return m;
    }
    internal static int Band(double f) => f switch
    {
        >=3.5 and <=4 => 80, >=7 and <=7.3 => 40, >=14 and <=14.35 => 20,
        >=21 and <=21.45 => 15, >=28 and <=29.7 => 10, _ => 0
    };
    static int FromFrequency(string value) => double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var f)?Band(f):0;
    static readonly Regex Tag=new(@"<(\w+)(?::(\d+)(?::[^>]*)?)?>",RegexOptions.Compiled);
    public static HashSet<Slot> ParseLog(string data, DateTime utc, HashSet<LoggedContact>? eventLog=null,HashSet<string>? stations=null,bool validate=false,HashSet<LoggedContact>? incomplete=null)
    {
        string day=utc.ToString("yyyyMMdd",CultureInfo.InvariantCulture);
        var result=new HashSet<Slot>();
        bool hasContact=false;
        var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        int pos=0;
        while(pos<data.Length)
        {
            var tag=Tag.Match(data,pos);
            if(!tag.Success) break;
            pos=tag.Index+tag.Length;
            var key=tag.Groups[1].Value.ToUpperInvariant();
            if(key=="EOR" || key=="EOH")
            {
                var date=fields.GetValueOrDefault("QSO_DATE","");
                if(key=="EOR"&&!hasContact&&!string.IsNullOrWhiteSpace(fields.GetValueOrDefault("CALL")) &&
                   DateOnly.TryParseExact(date,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
                    hasContact=true;
                var station=fields.GetValueOrDefault("STATION_CALLSIGN","");
                if(station.Length==0)station=fields.GetValueOrDefault("OPERATOR","");
                station=station.ToUpperInvariant();
                if(key=="EOR" && station.Length>0)stations?.Add(station);
                if(key=="EOR" && (date==day || eventLog!=null && date.StartsWith("202701",StringComparison.Ordinal))
                    && fields.TryGetValue("CALL",out var call))
                {
                    var mode=Mode(fields.GetValueOrDefault("SUBMODE",""));
                    if(!Modes.Contains(mode))mode=Mode(fields.GetValueOrDefault("MODE",""));
                    int.TryParse(fields.GetValueOrDefault("BAND","").TrimEnd('m','M'),out var band);
                    if(band==0) band=FromFrequency(fields.GetValueOrDefault("FREQ",""));
                    if((mode.Length==0 || band==0) && (band==0 || Bands.Contains(band)) &&
                       (mode.Length==0 || Modes.Contains(mode)) && date.StartsWith("202701",StringComparison.Ordinal) &&
                       DateOnly.TryParseExact(date,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var recorded)
                       && recorded<=DateOnly.FromDateTime(utc))incomplete?.Add(new(station,new(recorded,new(call.ToUpperInvariant(),band,mode))));
                    if(Modes.Contains(mode) && Bands.Contains(band)){
                        var slot=new Slot(call.ToUpperInvariant(),band,mode);
                        if(date==day)result.Add(slot);
                        if(eventLog!=null && (date==day || date.StartsWith("202701",StringComparison.Ordinal)) &&
                           DateOnly.TryParseExact(date,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var when)
                           && when<=DateOnly.FromDateTime(utc))eventLog.Add(new(station,new(when,slot)));
                    }
                }
                fields.Clear();
            }
            else if(int.TryParse(tag.Groups[2].Value,out int size) && size<=data.Length-pos)
            {
                if(key=="CALL" && fields.ContainsKey("CALL")) fields.Clear();
                if(key is "CALL" or "MODE" or "SUBMODE" or "BAND" or "FREQ" or "QSO_DATE" or "STATION_CALLSIGN" or "OPERATOR")
                    fields[key]=data.Substring(pos,size).Trim();
                pos+=size;
            }
        }
        if(validate&&!hasContact)throw new InvalidDataException("No complete contact with a callsign and date. Waiting for ADIF.");
        return result;
    }

    public static IEnumerable<SourceFile> Discover()
    {
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots=new List<string>{local};
        if(!OperatingSystem.IsWindows())
        {
            roots.Add(Path.Combine(home,".local","share"));
            if(Environment.GetEnvironmentVariable("XDG_DATA_HOME") is string xdg && xdg.Length>0) roots.Add(xdg);
        }
        var files=new List<SourceFile>();
        foreach(var root in roots.Distinct())
        {
            try
            {
                foreach(string dir in Directory.GetDirectories(root))
                {
                    var name=Path.GetFileName(dir);
                    if(!Regex.IsMatch(name,@"^(WS|WSJT-X)( - .+)?$",RegexOptions.IgnoreCase)) continue;
                    foreach(string filename in new[]{"wsjtx_log.adi","ALL.TXT"})
                    {
                        var path=Path.Combine(dir,filename);
                        if(File.Exists(path)) files.Add(new(path,!name.Contains(" - ")));
                    }
                }
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
        }
        return files.Distinct().OrderByDescending(f=>f.Enabled).ThenBy(f=>f.Path);
    }

    static readonly Regex Decode=new(@"^(\d{6}_\d{6})\s+([\d.]+)\s+Rx\s+(\S+)\s+([+-]?\d+)\s+\S+\s+\d+\s+(.+)$",RegexOptions.Compiled);
    public static Dictionary<Slot,Heard> ParseDecodes(string data,DateTime utc,IReadOnlySet<string>? teams=null)
    {
        var heard=new Dictionary<Slot,Heard>();
        foreach(string line in data.Split('\n').Reverse())
        {
            var m=Decode.Match(line);
            if(!m.Success || !DateTime.TryParseExact("20"+m.Groups[1].Value,"yyyyMMdd_HHmmss",CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out var stamp)) continue;
            if(utc-stamp>TimeSpan.FromMinutes(3) || stamp>utc.AddSeconds(5)) continue;
            var freq=m.Groups[2].Value;
            var band=FromFrequency(freq);
            var mode=Mode(m.Groups[3].Value);
            if(band==0 || !Modes.Contains(mode) || !int.TryParse(m.Groups[4].Value,out int db)) continue;
            var message=m.Groups[5].Value.Trim();
            var call=Sender(message);
            if(!(teams??Teams).Contains(call)) continue;
            var slot=new Slot(call,band,mode);
            if(!heard.TryGetValue(slot,out var old) || old.Utc<stamp) heard[slot]=new(stamp,freq,db,message,message.Contains('?'));
        }
        return heard;
    }
    internal static string Sender(string message)
    {
        var words=message.Split(';')[^1].Trim().ToUpperInvariant().Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(words.Length<2)return "";
        int sender=1;
        if(words[0]=="CQ" && words.Length>=3 && Regex.IsMatch(words[1],@"^(?:[A-Z]{1,4}|\d{3})$"))sender=2;
        return words[sender].Trim('<','>');
    }
}

record struct LoggedContact(string Station,Contact Qso);
record Snapshot(HashSet<Slot> Worked, Dictionary<Slot,Heard> Heard, int Logs, int Decoders, List<string> Errors)
{
    public Contact[] Incomplete {get;init;}=[];
    public string[] IncompleteCalls {get;init;}=[];
    public int DecoderErrors {get;init;}
    public bool HasLogErrors=>Errors.Count>DecoderErrors;
    public bool WaitingForRewrite {get;init;}
    public bool PossiblyWorked(Slot slot,DateOnly today)=>Incomplete.Any(x=>
        x.Day==today && x.Slot.Call==slot.Call && (x.Slot.Band==0||x.Slot.Band==slot.Band)
        && (x.Slot.Mode.Length==0||x.Slot.Mode==slot.Mode));

    public string WarningDetails(){
        var lines=Errors.Take(3).ToList();
        if(Incomplete.Length>0){
            lines.Add("Excluded from scoring until corrected in your logger (UTC).");
            foreach(var (day,slot) in Incomplete.Take(6)){
                string band=slot.Band==0?"missing band or frequency":slot.Band+" m";
                string mode=slot.Mode.Length==0?"missing mode":slot.Mode;
                lines.Add($"{day:dd MMM} · {slot.Call} · {band} · {mode}");
            }
            if(Incomplete.Length>6)lines.Add($"And {Incomplete.Length-6} more…");
            lines.Add("Check BAND or FREQ and MODE or SUBMODE. Save or re-export the log to refresh.");
        }
        return string.Join("\n",lines);
    }
    public HashSet<Contact> EventLog {get;init;}=[];
    public Dictionary<string,string[]> Stations {get;init;}=new();
    public string[] Hunters {get;init;}=[];
    public string Hunter {get;init;}="";
    public bool PickHunter=>Hunters.Length>0&&!Hunters.Contains(Hunter);
}
class LogReader
{
    record Cached(long Size, DateTime Modified, DateTime Day, Dictionary<Slot,Heard> Heard,HashSet<LoggedContact> EventLog,string[] Stations,HashSet<LoggedContact> Incomplete);
    readonly Dictionary<string,Cached> cache=new();
    // A logger can pause after a complete EOR while replacing a log.
    readonly Dictionary<string,(long Size,DateTime Modified,DateTime Since)> shrinking=new();
    readonly Dictionary<string,DateTime> unavailableSince=new();
    IReadOnlySet<string>? lastRoster;
    public Snapshot Read(IEnumerable<SourceFile> files, DateTime now,IReadOnlySet<string>? teams=null,string hunter="")
    {
        if(!ReferenceEquals(lastRoster,teams)){
            foreach(var path in cache.Keys.Where(p=>new SourceFile(p).IsDecode).ToArray())cache.Remove(path);
            lastRoster=teams;
        }
        var worked=new HashSet<Slot>();
        var records=new HashSet<LoggedContact>();
        var stations=new Dictionary<string,string[]>();
        var heard=new Dictionary<Slot,Heard>();
        var incomplete=new HashSet<LoggedContact>();
        bool waiting=false;
        int logs=0,decoders=0,decoderErrors=0;
        var errors=new List<string>();
        var enabled=files.Where(f=>f.Enabled).ToArray();
        foreach(var removed in cache.Keys.Except(enabled.Select(f=>f.Path)).ToArray())
        {
            cache.Remove(removed);unavailableSince.Remove(removed);shrinking.Remove(removed);
        }
        foreach(var file in enabled)
        {
            try
            {
                var info=new FileInfo(file.Path);
                if(!info.Exists)throw new FileNotFoundException("File not found");
                cache.TryGetValue(file.Path,out var c);
                bool shorter=!file.IsDecode && c!=null && c.Day==now.Date && info.Length<c.Size;
                if(!shorter)shrinking.Remove(file.Path);
                if(c==null || c.Day!=now.Date || c.Modified!=info.LastWriteTimeUtc || c.Size!=info.Length)
                {
                    if(shorter){
                        if(!shrinking.TryGetValue(file.Path,out var candidate) || candidate.Size!=info.Length ||
                            candidate.Modified!=info.LastWriteTimeUtc || now<candidate.Since)
                            shrinking[file.Path]=candidate=(info.Length,info.LastWriteTimeUtc,now);
                        if(now-candidate.Since<TimeSpan.FromSeconds(12)){
                            waiting=true;
                            errors.Add(file.Path+" — Log became shorter. Keeping the last reading until the file is stable for 12 seconds.");
                            unavailableSince.TryAdd(file.Path,now);
                            logs++;
                            stations[file.Path]=c!.Stations;
                            records.UnionWith(c.EventLog);
                            incomplete.UnionWith(c.Incomplete);
                            continue;
                        }
                    }
                    using var stream=new FileStream(file.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                    if(file.IsDecode && stream.Length>524288) stream.Seek(-524288,SeekOrigin.End);
                    using var reader=new StreamReader(stream);
                    var text=reader.ReadToEnd();
                    if(shorter && !text.AsSpan().TrimEnd().EndsWith("<eor>",StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Log is shorter and incomplete. Waiting for the logger.");
                    var eventLog=new HashSet<LoggedContact>();
                    var identities=new HashSet<string>();
                    var missing=new HashSet<LoggedContact>();
                    if(!file.IsDecode)Radio.ParseLog(text,now,eventLog,identities,validate:true,incomplete:missing);
                    c=new(info.Length,info.LastWriteTimeUtc,now.Date,file.IsDecode?Radio.ParseDecodes(text,now,teams):[],
                        eventLog,identities.Order().ToArray(),missing);
                    if(stream.Length<info.Length || (shorter && (stream.Length!=info.Length ||
                        File.GetLastWriteTimeUtc(file.Path)!=info.LastWriteTimeUtc)))
                        throw new IOException("Log is changing. Retrying…");
                    cache[file.Path]=c;
                    shrinking.Remove(file.Path);
                }
                unavailableSince.Remove(file.Path);
                if(file.IsDecode) decoders++; else logs++;
                if(!file.IsDecode)stations[file.Path]=c.Stations;
                records.UnionWith(c.EventLog);incomplete.UnionWith(c.Incomplete);
                foreach(var (slot,h) in c.Heard)
                    if(now-h.Utc<TimeSpan.FromMinutes(3) && (!heard.TryGetValue(slot,out var other) || other.Utc<h.Utc)) heard[slot]=h;
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                if(ex is not InvalidDataException)shrinking.Remove(file.Path);
                unavailableSince.TryAdd(file.Path,now);
                bool cached=false;
                if(!file.IsDecode && cache.TryGetValue(file.Path,out var previous) && previous.Day==now.Date
                    && now-unavailableSince[file.Path]<TimeSpan.FromSeconds(30)){
                    records.UnionWith(previous.EventLog);incomplete.UnionWith(previous.Incomplete);stations[file.Path]=previous.Stations;cached=true;
                }
                if(file.IsDecode)decoderErrors++;
                errors.Add(file.Path+" — "+ex.Message+(cached?" (last reading retained)":""));
            }
        }
        var hunters=records.Concat(incomplete.Where(x=>(teams??Radio.Teams).Contains(x.Qso.Slot.Call))).Select(x=>x.Station).Where(x=>x.Length>0).Distinct().Order().ToArray();
        if(hunters.Length==0)hunters=stations.Values.SelectMany(x=>x).Distinct().Order().ToArray();
        if(string.IsNullOrEmpty(hunter)&&hunters.Length==1)hunter=hunters[0];
        bool Selected(string station)=>station.Length==0 ? hunters.Length<=1 : station==hunter;
        var issues=incomplete.Where(x=>Selected(x.Station)&&(teams??Radio.Teams).Contains(x.Qso.Slot.Call))
            .Select(x=>x.Qso).Distinct().OrderByDescending(x=>x.Day).ThenBy(x=>x.Slot.Call).ToArray();
        var contacts=new HashSet<Contact>();
        foreach(var (station,qso) in records){
            if(!Selected(station))continue;
            if(qso.Day==DateOnly.FromDateTime(now))worked.Add(qso.Slot);
            if(qso.Day is {Year:2027,Month:1})contacts.Add(qso);
        }
        return new(worked,heard,logs,decoders,errors){WaitingForRewrite=waiting,DecoderErrors=decoderErrors,Incomplete=issues,
            IncompleteCalls=issues.Select(x=>x.Slot.Call).Distinct().ToArray(),EventLog=contacts,Stations=stations,Hunters=hunters,Hunter=hunter};
    }
}
