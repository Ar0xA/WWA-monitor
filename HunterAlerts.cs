using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Wwa;

sealed class HunterAlerts
{
    readonly Dictionary<Slot,DateTime> lastSeen=[];
    DateTime? lastScan;
    DateTime lastSound;
    public bool Scan(Snapshot snapshot,Settings settings,DateTime now)
    {
        bool ready=settings.SoundAlerts && snapshot.Logs>0 && !snapshot.PickHunter && !snapshot.HasLogErrors;
        bool play=false;
        foreach(var (slot,h) in snapshot.Heard){
            if(h.LowConfidence)continue;
            bool fresh=!lastSeen.TryGetValue(slot,out var previous)||h.Utc-previous>=TimeSpan.FromMinutes(5);
            lastSeen[slot]=h.Utc;
            if(ready && fresh && lastScan is DateTime scan && now-scan<TimeSpan.FromSeconds(30)
                && now-h.Utc<TimeSpan.FromSeconds(30) && settings.Matches(slot)
                && !settings.Done(slot,snapshot.Worked) && !snapshot.PossiblyWorked(slot,DateOnly.FromDateTime(now)))
                play=true;
        }
        lastScan=now;
        if(!play||now-lastSound<TimeSpan.FromSeconds(10))return false;
        lastSound=now;
        return true;
    }

    [DllImport("user32.dll")]
    static extern bool MessageBeep(uint type);
    public static async Task<bool> Play()
    {
        if(OperatingSystem.IsWindows())return MessageBeep(0x40);
        foreach(var (file,args) in new[]{
            ("/usr/bin/canberra-gtk-play","-i message-new-instant"),
            ("/usr/bin/paplay","/usr/share/sounds/freedesktop/stereo/message.oga"),
            ("/usr/bin/pw-play","/usr/share/sounds/freedesktop/stereo/message.oga")})
        {
            if(!File.Exists(file))continue;
            try{
                using var sound=Process.Start(new ProcessStartInfo(file,args){UseShellExecute=false,CreateNoWindow=true});
                if(sound==null)continue;
                using var limit=new CancellationTokenSource(3000);
                try{await sound.WaitForExitAsync(limit.Token);}
                catch(OperationCanceledException){sound.Kill();continue;}
                if(sound.ExitCode==0)return true;
            }catch(Exception e) when(e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException){}
        }
        return false;
    }
}

partial class MonitorWindow
{
    readonly HunterAlerts alerts=new();
    const string Edition="2027-01";
    async void ShowRules(Window? owner=null)
    {
        bool startup=owner==null;
        if(startup&&((smoke&&!Environment.GetCommandLineArgs().Contains("--rules-preview"))||cfg.DismissedRules==Edition))return;
        var dialog=new Window{Title="WWA-monitor",Icon=Icon,Width=448,SizeToContent=SizeToContent.Height,
            CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=B(Bg),Topmost=Topmost};
        var detail=Text("This version follows the January 2027 rules of the World Wide Award (WWA).",15,Ink,true);
        var body=Text("Each activator counts once per band and mode each UTC day. You can work them again at 00:00 UTC.",14);
        var credit=Text("Points are local estimates. HamAward determines official credit.",13,Muted);
        foreach(var t in new[]{detail,body,credit}){t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;}
        var hide=ActionButton("Don’t show again",()=>{
            cfg.DismissedRules=Edition;Update();dialog.Close();
        });
        var ok=ActionButton("OK",dialog.Close);
        ok.IsDefault=true;ok.MinWidth=84;ok.Background=B(light?"#25587D":Sky);ok.Foreground=B(Bg);
        var actions=Row();actions.HorizontalAlignment=HorizontalAlignment.Right;
        if(startup)actions.Children.Add(hide);
        actions.Children.Add(ok);
        var points=new StackPanel{Spacing=8};
        foreach(var (label,mode) in new[]{("CW","CW"),("SSB","SSB"),("RTTY, PSK","RTTY"),("FT8, FT4, FT2","FT8")})
            points.Children.Add(GridOf("*,Auto",Text(label,14),Text($"{Score.Points(mode)} points",14,Sky,true)));
        dialog.Content=new StackPanel{Spacing=14,Margin=new(22),Children={detail,body,
            Box(points,Panel,new Thickness(12),6),credit,actions}};
        if(smoke)dialog.Opened+=async (_,_)=>{
            await Task.Delay(350);
            using var image=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)dialog.Bounds.Width,(int)dialog.Bounds.Height));
            image.Render(dialog);image.Save("rules-preview.png");
            ClickNamed(dialog,startup?"Don’t show again":"OK");
            if(startup&&cfg.DismissedRules!=Edition)throw new Exception("Rules dismissal failed");
        };
        await dialog.ShowDialog(owner??this);
    }
}
