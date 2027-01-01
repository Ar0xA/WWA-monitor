using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Wwa;

partial class MonitorWindow
{
    async void OpenComparison()
    {
        int band=cfg.ScoreBand;
        string category=cfg.ScoreCategory;
        string hunter=local.Hunter;
        string scope=category+"  ·  "+(band==0?"All bands":band+" m");
        var dialog=new Window{Title="WWA-monitor · Compare with HamAward",Width=660,Height=510,
            MinHeight=400,MinWidth=550,Background=B(Bg),Topmost=Topmost,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var root=new DockPanel{Margin=new(18,16)};
        dialog.Content=root;
        TextBlock Wrap(string message,string color){
            var t=Text(message,13,color);t.TextWrapping=TextWrapping.Wrap;return t;
        }
        var link=new HyperlinkButton{Content="Open HamAward ↗",NavigateUri=new Uri("https://hamaward.cloud/wwa/award"),
            Foreground=B(Sky),Padding=new(0)};
        var caption=Text("January 2027   ·   "+scope,14,Muted,true);
        var input=new TextBox{Watermark="Your callsign",Text=hunter,IsReadOnly=hunter.Length>0,Width=142,MaxLength=15};
        var head=new StackPanel{Spacing=8,Children={
            GridOf("*,Auto",Text("Compare with HamAward",20,Ink,true),link),
            GridOf("Auto,12,*",input,new Border(),caption),
            Wrap("Search for your callsign on HamAward. Select the same category and band, then copy from Rank through the last row of the station table.",Muted)}};
        DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
        var result=new StackPanel{Spacing=10,Margin=new(0,12,0,0)};
        var footer=Text("Read-only  ·  No logs uploaded",12,Muted);
        var paste=ActionButton("Paste & compare",async ()=>{
            if(dialog.Clipboard==null)return;
            try{
                var data=await dialog.Clipboard.TryGetTextAsync();
                if(dialog.IsVisible)Show(data??"");
            }catch(Exception){footer.Text="Couldn’t read clipboard. Copy the results again.";}
        });
        paste.Background=B(Sky);paste.Foreground=B(Bg);
        var bottom=GridOf("*,Auto,8,Auto",footer,paste,new Border(),ActionButton("Close",dialog.Close));
        bottom.Margin=new(0,10,0,0);DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer{Content=result,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        void Show(string data){
            result.Children.Clear();
            footer.Text="Read-only  ·  No logs uploaded";
            try{
                string call=input.Text?.Trim()??"";
                if(call.Length==0)throw new InvalidDataException("Enter your hunter callsign above first.");
                if(local.Logs==0||local.PickHunter||local.Errors.Any(e=>!e.Contains("ALL.TXT",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Check your ADIF files and callsign before comparing.");
                var now=DateTime.UtcNow;
                var c=Comparison.Read(data,call,band,category,local,roster.Calls,DateOnly.FromDateTime(now));
                if(!c.Verified){
                    result.Children.Add(Wrap($"Local · {c.Local.Total} points from {c.Local.TotalQsos} QSOs. Copied summary · {c.Points} points from {c.Count} QSOs.",Ink));
                    result.Children.Add(Wrap("The station table doesn’t match the summary. Check the selection and filters. Repeat contacts across days may appear only once in the table.",Muted));
                    result.Children.Add(Wrap("Contact differences are hidden until the table can be verified.",Muted));
                    return;
                }
                int delta=c.Points-c.Local.Total;
                Control Metric(string name,string value)=>new StackPanel{Spacing=3,Children={Text(name,12,Muted),Text(value,16,Ink,true)}};
                result.Children.Add(Box(GridOf("*,*,*",Metric("Local",$"{c.Local.Total} pts · {c.Local.TotalQsos} QSOs"),
                    Metric("HamAward",$"{c.Points} pts · {c.Count} QSOs"),Metric("HamAward − local",$"{delta:+#;-#;0} pts")),
                    Panel,new Thickness(12),7));
                result.Children.Add(Wrap("Event-wide combinations only. The table has no UTC dates, so repeat contacts on different days cannot be matched individually.",Muted));
                void Group(string name,Slot[] items){
                    result.Children.Add(Text($"{name}  ·  {items.Length}",14,Ink,true));
                    foreach(var g in items.GroupBy(s=>(s.Band,s.Mode)))
                        result.Children.Add(GridOf("100,*",Text($"{g.Key.Band} m  {g.Key.Mode}",13,Sky,true),Wrap(string.Join("   ",g.Select(s=>s.Call)),Ink)));
                }
                Group("Logged locally, awaiting credit",c.LocalOnly);
                Group("Credited on HamAward, missing locally",c.OnlineOnly);
                if(c.LocalOnly.Length>0)result.Children.Add(Wrap("Activator uploads can be delayed. Check again before retrying.",Muted));
                footer.Text=$"Compared at {now:HH:mm:ss} UTC";
            }catch(InvalidDataException ex){result.Children.Add(Wrap(ex.Message,Ink));}
        }
        result.Children.Add(Box(Wrap("Choose Paste & compare to check the copied results against your enabled logs. Nothing is saved or changed.",Muted),Panel,new Thickness(12),7));
        input.TextChanged+=(_,_)=>{if(!input.IsReadOnly){result.Children.Clear();footer.Text="Read-only  ·  No logs uploaded";}};
        if(smoke)dialog.Opened+=async (_,_)=>{
            if(hunter.Length>0)Show(ComparisonTests.Example.Replace("AB1CD",hunter));
            await Task.Delay(350);
            using var image=new RenderTargetBitmap(new PixelSize((int)dialog.Bounds.Width,(int)dialog.Bounds.Height));
            image.Render(dialog);image.Save("compare-preview.png");
            dialog.Close();
        };
        await dialog.ShowDialog(this);
        if(smoke)Close();
    }
}
