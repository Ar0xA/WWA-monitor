using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Wwa;

static class Feed
{
    const string Url="https://hamaward.cloud/aw470?iframe=1&nojs=1&activator_call=WWA";
    static readonly HttpClient Http=new(new HttpClientHandler {AutomaticDecompression=DecompressionMethods.All});
    const string Start="id=\"id_onair_container_";
    const string End="#id_onair_container_";
    public static async Task<HashSet<Slot>> Fetch()
    {
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var token=limit.Token;
        using var request=new HttpRequestMessage(HttpMethod.Get,Url);
        request.Headers.UserAgent.ParseAdd("WWA-monitor/"+Updates.Version);
        using var response=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
        response.EnsureSuccessStatusCode();
        using var reader=new StreamReader(await response.Content.ReadAsStreamAsync(token));
        var block=new StringBuilder();
        bool inside=false;
        for(int size=0;size<2_000_000;)
        {
            var line=await reader.ReadLineAsync(token);
            if(line==null) break;
            size+=line.Length+1;
            if(line.Contains(Start)) inside=true;
            if(!inside) continue;
            if(line.Contains(End)) return Parse(block.ToString());
            block.AppendLine(line);
        }
        throw new InvalidDataException("OnAir table unavailable");
    }
    public static HashSet<Slot> Parse(string block)
    {
        if(!block.Contains("award_log_online_user_list_container")) throw new InvalidDataException("Missing OnAir list");
        var result=new HashSet<Slot>();
        var rows=block.Split("award_log_online_user_callsign_container");
        int parsed=0;
        foreach(var row in rows.Skip(1))
        {
            var call=Regex.Match(row,@"qrz\.com/db/[^>]+>\s*([A-Za-z0-9/]{3,15})\s*</a>");
            var activity=Regex.Match(row,@"award_log_online_user_band[^>]*>\s*(\d+)\s+([A-Za-z0-9]+)");
            if(!call.Success || !activity.Success || !int.TryParse(activity.Groups[1].Value,out int band)) continue;
            parsed++;
            var mode=Radio.Mode(activity.Groups[2].Value);
            if(Radio.Bands.Contains(band) && Radio.Modes.Contains(mode))
                result.Add(new(call.Groups[1].Value.ToUpperInvariant(),band,mode));
        }
        if(rows.Length>1 && parsed==0) throw new InvalidDataException("OnAir format changed");
        return result;
    }
}
