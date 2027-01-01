using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;

namespace Wwa;

static class Updates
{
    internal static readonly string Version=typeof(Program).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    internal static string Display(string v)=>v.Contains("-rc.")
        ?v.TrimStart('v').Replace("-rc."," RC")
        :Regex.Replace(v.TrimStart('v'),@"^(\d+\.\d+)\.0(?=-|$)","$1").Replace('-',' ').Replace("beta.","beta ");
    internal const string PreviewRelease="v1.0.0-rc.2";
    // Accept only our numeric tags and alpha, beta or rc prereleases.
    static (System.Version Number,int Stage,int Revision)? Parse(string tag)
    {
        var m=Regex.Match(tag,@"^v?(\d+\.\d+\.\d+)(?:-(alpha|beta|rc)(?:\.(\d+))?)?\z");
        if(!m.Success || !System.Version.TryParse(m.Groups[1].Value,out var number))return null;
        int stage=m.Groups[2].Value switch{"alpha"=>0,"beta"=>1,"rc"=>2,_=>3};
        int revision=0;
        if(m.Groups[3].Success&&!int.TryParse(m.Groups[3].Value,out revision))return null;
        return (number,stage,revision);
    }
    internal static string? Select(string json,string current,string? skipped)
    {
        if(Parse(current) is not {} best)return null;
        using var releases=JsonDocument.Parse(json);
        string? found=null;
        foreach(var r in releases.RootElement.EnumerateArray()){
            if(r.GetProperty("draft").GetBoolean())continue;
            var tag=r.GetProperty("tag_name").GetString();
            if(tag==null || Parse(tag) is not {} candidate || candidate.CompareTo(best)<=0)continue;
            found=tag;best=candidate;
        }
        return found==skipped?null:found;
    }
    internal static async Task<string?> Fetch(string? skipped)
    {
        using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=4_000_000};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WWA-monitor/"+Version);
        var json=await http.GetStringAsync("https://api.github.com/repos/Ar0xA/WWA-monitor/releases?per_page=30");
        return Select(json,Version,skipped);
    }
}

partial class MonitorWindow
{
    Border updateBar=null!;
    string? available;
    async void CheckUpdates()
    {
        try{
            available=smoke?(Environment.GetCommandLineArgs().Contains("--update-preview")?Updates.PreviewRelease:null)
                :await Updates.Fetch(cfg.SkippedRelease);
        }catch(Exception){return;} // Offline operation must remain silent.
        if(!closed)ShowUpdate();
    }
    void ShowUpdate()
    {
        updateBar.IsVisible=available!=null;
        if(available is not string tag)return;
        var url="https://github.com/Ar0xA/WWA-monitor/releases/tag/"+tag;
        var message=Text("WWA-monitor "+Updates.Display(tag)+" is available",13,Ink,true);
        var open=ActionButton("Update now",()=>{
            try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
            catch(Exception){message.Text="Browser unavailable. See GitHub Releases.";ToolTip.SetTip(message,url);}
        });
        ToolTip.SetTip(open,"Open this release on GitHub in your browser");
        var skip=ActionButton("Skip this version",()=>{
            cfg.SkippedRelease=tag;available=null;ShowUpdate();Update();
        });
        updateBar.Child=Box(GridOf("*,Auto,8,Auto",message,open,new Border(),skip),
            light?"#E2EDF9":"#233951",new Thickness(14,4));
    }
}
