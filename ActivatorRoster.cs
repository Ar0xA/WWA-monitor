using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Wwa;

enum RosterInterval { Hourly, Daily, StartupOnly }

record ActivatorRoster(DateTime CheckedUtc, HashSet<string> Calls)
{
    internal static DateTime NextCheck(DateTime last,RosterInterval interval)=>interval switch{
        RosterInterval.StartupOnly=>DateTime.MaxValue,
        RosterInterval.Daily=>last.Date.AddDays(1),
        _=>last.AddHours(1)
    };
    internal static readonly ActivatorRoster Bundled=new(DateTime.MinValue,Radio.Teams);
    internal static readonly string CachePath=Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"WWA-monitor","activators-2027-01.json");
    static readonly Regex Call=new(@"^(?=.*[A-Z])(?=.*[0-9])[A-Z0-9/]{3,15}\z");
    static bool Valid(HashSet<string> calls)=>calls.Count is >=80 and <=1000 &&
        calls.All(c=>c!=null && Call.IsMatch(c)) && calls.Intersect(Radio.Teams).Count()>=75;

    internal static ActivatorRoster Parse(string html,DateTime now)
    {
        // Only team headings represent award calls. Operator links below them also point to QRZ.
        var total=Regex.Match(html,@"#total_callsigns['""]\)\.html\(['""](\d+)['""]\)");
        var rows=html.Split("class=\"wwa_teams_head_id\"");
        if(!html.Contains("WWA Jan-2027") || !int.TryParse(total.Groups[1].Value,out int count)
            || rows.Length!=count+1 || count is <80 or >1000)
            throw new InvalidDataException("Unexpected WWA event or incomplete list");
        var calls=new HashSet<string>();
        foreach(var row in rows.Skip(1)){
            int end=row.IndexOf("</div>",StringComparison.Ordinal);
            if(end<0)throw new InvalidDataException("Missing team heading");
            var match=Regex.Match(row[..end],@"qrz\.com/db/([^""]+)""[^>]*>(.*?)</a>",RegexOptions.Singleline);
            var call=Uri.UnescapeDataString(match.Groups[1].Value);
            var caption=Regex.Replace(match.Groups[2].Value,@"<!--.*?-->","").Trim();
            if(!match.Success || call!=caption || !calls.Add(call))
                throw new InvalidDataException("Unrecognized or duplicate team heading");
        }
        if(!Valid(calls))throw new InvalidDataException("Unexpected callsigns");
        return new(now,calls);
    }

    internal static ActivatorRoster Load(string path)=>Read(path)??Read(path+".previous")??Bundled;
    static ActivatorRoster? Read(string path)
    {
        try{
            if(new FileInfo(path).Length<100_000 &&
                JsonSerializer.Deserialize<ActivatorRoster>(File.ReadAllText(path)) is { Calls:not null } saved &&
                saved.CheckedUtc>DateTime.MinValue && Valid(saved.Calls))return saved;
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){}
        return null;
    }
    internal bool Save(string path)
    {
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp,JsonSerializer.Serialize(this));
            if(Read(path) is {} prior){
                if(prior.CheckedUtc>=CheckedUtc)return false;
                File.Replace(temp,path,prior.Calls.SetEquals(Calls)?null:path+".previous");
            }else File.Move(temp,path,true);
            return true;
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){
            return false;
        }
        finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    internal static async Task<ActivatorRoster> Fetch()
    {
        using var http=new HttpClient(new HttpClientHandler{
            UseCookies=false,AutomaticDecompression=DecompressionMethods.All
        }){Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=3_000_000};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WWA-monitor/"+Updates.Version);
        var page=await http.GetStringAsync("https://hamaward.cloud/wwa/teams").ConfigureAwait(false);
        return Parse(page,DateTime.UtcNow);
    }
}
