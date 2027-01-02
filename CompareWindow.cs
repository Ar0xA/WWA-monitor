using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Wwa;

partial class MonitorWindow
{
    async void OpenComparison()
    {
        var log=local;
        var teams=roster.Calls;
        var now=DateTime.UtcNow;
        int band=cfg.ScoreBand;
        string category=cfg.ScoreCategory;
        string scope=(log.Hunter.Length==0?"Local logs":log.Hunter)+"   ·   "+category+"   ·   "+(band==0?"All bands":band+" m");
        var dialog=new Window{Title="WWA-monitor · Compare with HamAward",Width=720,Height=620,
            MinHeight=440,MinWidth=650,Background=B(Bg),Topmost=Topmost,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var root=new DockPanel{Margin=new(16)};
        dialog.Content=root;
        TextBlock Wrap(string message,string color){
            var t=Text(message,13,color);t.TextWrapping=TextWrapping.Wrap;return t;
        }
        var link=new HyperlinkButton{Content="Open HamAward ↗",NavigateUri=new Uri("https://hamaward.cloud/wwa/award"),
            Foreground=B(Sky),Padding=new(0)};
        var head=new StackPanel{Spacing=8,Children={
            GridOf("*,Auto",Text("Compare with HamAward",20,Ink,true),link),
            Text($"{scope}   ·   January 2027   ·   Snapshot {now:HH:mm} UTC",13,Muted)}};
        DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
        var notice=Wrap("",light?"#994000":Orange);
        var result=new StackPanel{Spacing=6};
        var scroll=new ScrollViewer{Content=result,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var known=Comparison.Select(log.EventLog,teams,band,category).Select(c=>c.Slot).ToHashSet();
        var reviewed=new HashSet<Slot>(known);
        var bands=Radio.Bands.Where(b=>band==0||b==band).ToArray();
        var modes=Radio.Modes.Where(m=>Score.Matches(new("",band,m),band,category)).ToArray();
        var columns="112,"+string.Join(",",bands.Select(_=>"*"));
        var summary=Text("",14,Ink,true);
        var instructions=Wrap("",Muted);
        var headings=GridOf(columns,[Text("Activator",13,Muted,true),..bands.Select(b=>Text($"{b} m",13,Muted,true))]);
        var filter=new TextBox{Watermark="Find call",Width=118,MaxLength=16};
        var only=new CheckBox{Content="My calls",FontSize=13};
        var controls=Row(10);
        Button manual=null!,import=null!;
        var show=ActionButton("Differences",Differences);
        controls.Children.Add(filter);controls.Children.Add(only);controls.Children.Add(show);
        manual=ActionButton("Review table",Review);
        import=ActionButton("Open ADIF…",Import);
        ToolTip.SetTip(import,"Choose the WWA hunter ADIF downloaded from HamAward Premium");
        var actions=Row(6);
        actions.Children.Add(manual);actions.Children.Add(import);
        head.Children.Add(GridOf("*,Auto",controls,actions));
        head.Children.Add(instructions);
        head.Children.Add(Box(summary,Panel,new Thickness(10,8),7));
        head.Children.Add(notice);
        head.Children.Add(headings);
        head.Margin=new(0,0,0,6);
        var bottom=GridOf("*,Auto",Text("Read-only   ·   Edits are discarded when you close this window.",12,Muted),ActionButton("Close",dialog.Close));
        bottom.Margin=new(0,10,0,0);DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        root.Children.Add(scroll);
        void Totals(){
            int before=known.Sum(s=>Score.Points(s.Mode)),after=reviewed.Sum(s=>Score.Points(s.Mode));
            summary.Text=$"Local {before} pts ({known.Count})   ·   Review {after} pts ({reviewed.Count})   ·   Removed {known.Except(reviewed).Count()}   ·   Added {reviewed.Except(known).Count()}   ·   {after-before:+#;-#;0} pts";
        }
        void Review(){
            controls.IsVisible=headings.IsVisible=true;manual.IsVisible=notice.IsVisible=false;
            instructions.Text="Starts with your local contacts. Match the HamAward table by clicking a band cell to add or remove a mode. Each combination counts once here, even across multiple days.";
            Totals();Draw();
        }
        void Draw(){
            result.Children.Clear();scroll.Offset=default;
            foreach(string call in teams.Order(StringComparer.Ordinal).Where(c=>c.Contains(filter.Text?.Trim()??"",StringComparison.OrdinalIgnoreCase)
                &&(only.IsChecked!=true||known.Any(s=>s.Call==c)||reviewed.Any(s=>s.Call==c)))){
                var cells=new List<Control>{Text(call,13,Ink,true)};
                foreach(int b in bands){
                    var button=new Button{HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center,
                        Padding=new(3),Margin=new(2,0),CornerRadius=new(5)};
                    void Paint(){
                        var selected=modes.Where(m=>reviewed.Contains(new(call,b,m))).ToArray();
                        bool changed=modes.Any(m=>reviewed.Contains(new(call,b,m))!=known.Contains(new(call,b,m)));
                        var label=Wrap(selected.Length==0?"—":string.Join(" ",selected),changed?Bg:selected.Length>0?Sky:Muted);
                        button.Content=label;button.Background=B(changed?Green:selected.Length>0?Line:Panel);
                        Avalonia.Automation.AutomationProperties.SetName(button,$"{call} {b} m {label.Text}");
                    }
                    button.Click+=(_,_)=>{
                        var choices=new StackPanel{Spacing=2};
                        foreach(string mode in modes){
                            var slot=new Slot(call,b,mode);
                            var check=new CheckBox{Content=mode,IsChecked=reviewed.Contains(slot)};
                            check.IsCheckedChanged+=(_,_)=>{
                                if(check.IsChecked==true)reviewed.Add(slot);else reviewed.Remove(slot);
                                Paint();Totals();
                            };
                            choices.Children.Add(check);
                        }
                        new Flyout{Content=choices}.ShowAt(button);
                    };
                    Paint();cells.Add(button);
                }
                result.Children.Add(GridOf(columns,cells.ToArray()));
            }
        }
        void Group(string name,IEnumerable<(string Date,Slot Slot)> source){
            var entries=source.ToArray();
            result.Children.Add(Text($"{name}  ·  {entries.Length}",14,Ink,true));
            foreach(var g in entries.GroupBy(s=>(s.Date,s.Slot.Band,s.Slot.Mode)))
                result.Children.Add(GridOf("148,*",Text($"{g.Key.Date}{g.Key.Band} m  {g.Key.Mode}",13,Sky,true),
                    Wrap(string.Join("   ",g.Select(s=>s.Slot.Call).Order()),Ink)));
        }
        void Details(){
            controls.IsVisible=headings.IsVisible=notice.IsVisible=false;manual.IsVisible=true;
            result.Children.Clear();scroll.Offset=default;
        }
        void Differences(){
            Details();Totals();
            instructions.Text="Based on your edits only. Unchanged cells are assumed to match. The review does not verify individual UTC days.";
            Group("Local only",known.Except(reviewed).Select(s=>("",s)));
            Group("HamAward only",reviewed.Except(known).Select(s=>("",s)));
        }
        async void Import(){
            import.IsEnabled=false;
            try{
                var picked=await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{
                    Title="Open January 2027 HamAward hunter export",
                    FileTypeFilter=[new FilePickerFileType("HamAward ADIF"){Patterns=["*.adi","*.adif","*.ADI","*.ADIF"]}]});
                if(picked.Count==0)return;
                await using var stream=await picked[0].OpenReadAsync();
                using var reader=new StreamReader(stream);
                var buffer=new char[8_000_001];
                int size=await reader.ReadBlockAsync(buffer);
                if(size==buffer.Length)throw new InvalidDataException("Choose a January export under 8 million characters.");
                var c=await Task.Run(()=>Comparison.FromAdif(new string(buffer,0,size),log.Hunter,band,category,log,teams,now));
                if(!dialog.IsVisible)return;
                Details();
                instructions.Text="Estimated from the export by UTC day. Uploads can be delayed. Reopen Compare for a new local snapshot.";
                summary.Text=$"Local {c.Local.Total} pts ({c.Local.TotalQsos} QSOs)   ·   Export {c.Export.Total} pts ({c.Export.TotalQsos} QSOs)   ·   {c.Export.Total-c.Local.Total:+#;-#;0} pts";
                if(c.IdentityMissing){notice.IsVisible=true;notice.Text="Hunter identity incomplete. Confirm this export belongs to you.";}
                Group("Logged locally, absent from export",c.LocalOnly.Select(c=>(c.Day.ToString("dd MMM")+"   ",c.Slot)));
                Group("In export, missing locally",c.ExportOnly.Select(c=>(c.Day.ToString("dd MMM")+"   ",c.Slot)));
            }catch(Exception e){
                Review();notice.IsVisible=true;notice.Text=e is InvalidDataException?e.Message:"Couldn’t open this file. Select a readable HamAward ADIF export.";
            }finally{import.IsEnabled=true;}
        }
        filter.TextChanged+=(_,_)=>{if(controls.IsVisible)Draw();};
        only.IsCheckedChanged+=(_,_)=>Draw();
        Review();
        if(log.Errors.Count>0||log.IncompleteCalls.Length>0){notice.IsVisible=true;notice.Text="Check unavailable logs or missing ADIF bands and modes. Local contacts may be incomplete.";}
        if(smoke)dialog.Opened+=async (_,_)=>{
            await Task.Delay(350);
            using var image=new RenderTargetBitmap(new PixelSize((int)dialog.Bounds.Width,(int)dialog.Bounds.Height));
            image.Render(dialog);image.Save("compare-preview.png");
            if(known.Count>0&&teams.FirstOrDefault(c=>!known.Any(k=>k.Call==c)) is string extra){
                reviewed.Remove(known.First());
                reviewed.Add(new(extra,bands[0],modes[0]));
                ClickNamed(dialog,"Differences");
                if(result.Children.Count!=4)throw new Exception("Missing review differences");
                ClickNamed(dialog,"Review table");
            }
            dialog.Close();
        };
        await dialog.ShowDialog(this);
        if(smoke)Close();
    }
}
