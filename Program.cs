using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Styling;
using System.Text.Json;

namespace Wwa;

class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if(args.Contains("--self-test")) return Tests.Run(args).GetAwaiter().GetResult();
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
    }
}
class App:Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant=ThemeVariant.Dark;
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow=new MonitorWindow(desktop.Args??[]);
        base.OnFrameworkInitializationCompleted();
    }
}

class Settings
{
    static string FileName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"WWA-monitor","settings.json");
    public HashSet<int> Bands {get;set;}=new(Radio.Bands);
    public HashSet<string> Modes {get;set;}=new(Radio.Digital);
    public HashSet<int> VisibleBands {get;set;}=new(Radio.Bands);
    public HashSet<string> VisibleModes {get;set;}=new(Radio.Digital);
    public void SetVisible(HashSet<int> bands,HashSet<string> modes)
    {
        Bands.IntersectWith(bands);
        Modes.IntersectWith(modes);
        Bands.UnionWith(bands.Except(VisibleBands));
        Modes.UnionWith(modes.Except(VisibleModes));
        if(Bands.Count==0 && !VisibleBands.SetEquals(bands))Bands.UnionWith(bands);
        if(Modes.Count==0 && !VisibleModes.SetEquals(modes))Modes.UnionWith(modes);
        VisibleBands=bands;
        VisibleModes=modes;
    }
    public List<SourceFile> Files {get;set;}=[];
    public bool ShowWorked {get;set;}
    public int ScoreBand {get;set;}
    public string Hunter {get;set;}="";
    public string ScoreCategory {get;set;}="Mixed";
    public bool ByCall {get;set;}
    public int ListSize {get;set;}=14;
    public bool HeardOnly {get;set;}
    public bool Pin {get;set;}
    public string? SkippedRelease {get;set;}
    public bool Light {get;set;}=true;
    public bool HighlightWs {get;set;}
    public Placement? Window {get;set;}
    public bool SoundAlerts {get;set;}
    public string? DismissedRules {get;set;}
    public bool IncludeLowConfidence {get;set;}
    public int WsPort {get;set;}=2237;
    public RosterInterval ActivatorChecks {get;set;}=RosterInterval.Hourly;
    public bool AllBandsDay {get;set;}
    public static Settings Load()
    {
        Settings? settings=null;
        try {settings=JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName));} catch(Exception) {}
        if(settings!=null && (settings.Files==null || settings.Files.Any(f=>f==null||string.IsNullOrWhiteSpace(f.Path))
            || settings.Bands==null || settings.Modes==null || settings.VisibleBands==null || settings.VisibleModes==null))
            settings=null;
        return settings ?? new Settings{Files=Radio.Discover().ToList()};
    }
    public bool Save(string? target=null)
    {
        var path=target??FileName;
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temp,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));
            // Serialize atomic replacements, including simultaneous monitor instances.
            using var gate=new Mutex(false,"WWAmonitor_UserSettings_2027");
            try{
                if(!gate.WaitOne(TimeSpan.FromSeconds(2)))throw new IOException("Busy settings file");
            }catch(AbandonedMutexException){ /* ownership transferred */ }
            try{File.Move(temp,path,true);}
            finally{gate.ReleaseMutex();}
            return true;
        } catch(Exception) {
            try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            return false;
        }
    }
    public bool Done(Slot s,HashSet<Slot> worked)=>AllBandsDay?worked.Any(w=>w.Call==s.Call):worked.Contains(s);
    public bool Matches(Slot s)=>VisibleBands.Contains(s.Band)&&VisibleModes.Contains(s.Mode)&&Bands.Contains(s.Band)&&Modes.Contains(s.Mode);
}
