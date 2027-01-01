using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Wwa;

partial class MonitorWindow
{
    async void OpenCheck()
    {
        var dialog=new Window{Title="WWA-monitor · Check settings",Width=735,Height=605,MinHeight=360,MinWidth=480,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=B(Bg),Topmost=Topmost};
        var body=new DockPanel{Margin=new(16)};
        dialog.Content=body;
        var list=new StackPanel{Spacing=12};
        var extra=new List<string>();
        var status=Text("",13,Muted);
        TextBlock Wrap(string value,string color=Ink,bool bold=false){
            var t=Text(value,14,color,bold);
            t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;return t;
        }
        int generation=0;
        async void Reload(){
            int id=++generation;
            status.Text="Reading saved profiles…";
            var files=cfg.Files.ToList();var added=extra.ToArray();
            var results=await Task.Run(()=>added.Concat(ConfigCheck.Discover(files)).Distinct(
                OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal)
                .Select(path=>(path,report:ConfigCheck.Read(path))).ToArray());
            if(id!=generation)return;
            list.Children.Clear();
            status.Text=results.Length==0?"No profiles found. Choose an .ini or .conf file.":$"{results.Length} saved profiles  ·  {results.Count(x=>x.report.NeedsReview)} to review  ·  {DateTime.UtcNow:HH:mm:ss} UTC";
            foreach(var (path,r) in results){
                var card=new StackPanel{Spacing=7};
                card.Children.Add(Wrap(Path.GetFileName(path)+"   ·   "+r.Profile,Ink,true));
                var label=Text(path,12,Muted);ToolTip.SetTip(label,path);card.Children.Add(label);
                card.Children.Add(Wrap(r.Verdict,r.NeedsReview||r.Verdict.StartsWith("Resets")?(light?"#994700":Orange):Green,true));
                foreach(var detail in r.Findings)card.Children.Add(Wrap(detail));
                list.Children.Add(Box(card,Panel,new Thickness(14),9));
            }
        }
        var buttons=Row();
        buttons.Children.Add(ActionButton("Choose file…",async ()=>{
            try{
                var picked=await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{
                    Title="Select a saved WS or WSJT-X configuration",AllowMultiple=true,
                    FileTypeFilter=[new FilePickerFileType("Settings"){Patterns=["*.ini","*.conf"]}]});
                foreach(var item in picked)if(item.TryGetLocalPath() is string path)extra.Insert(0,path);
                if(picked.Count>0)Reload();
            }catch(Exception){status.Text="Couldn’t open the file picker.";}
        }));
        buttons.Children.Add(ActionButton("Recheck",Reload));
        buttons.Children.Add(ActionButton("Close",()=>dialog.Close()));
        var header=new StackPanel{Spacing=9,Margin=new(0,0,0,12)};
        header.Children.Add(GridOf("*,Auto",Text("WS / WSJT-X",18,Ink,true),buttons));
        header.Children.Add(Wrap("Read-only check of saved settings. Unsaved changes may differ. WWA gives fresh credit at 00:00 UTC for each callsign, band and mode."));
        header.Children.Add(status);
        DockPanel.SetDock(header,Dock.Top);body.Children.Add(header);
        body.Children.Add(new ScrollViewer{Content=list});
        dialog.Closed+=(_,_)=>generation++;
        dialog.Opened+=(_,_)=>Reload();
        if(smoke)dialog.Opened+=async (_,_)=>{
            await Task.Delay(850);
            using var image=new RenderTargetBitmap(new PixelSize((int)dialog.Bounds.Width,(int)dialog.Bounds.Height));
            image.Render(dialog);image.Save("checks-preview.png");dialog.Close();
        };
        await dialog.ShowDialog(this);
        if(smoke)Close();
    }
}
