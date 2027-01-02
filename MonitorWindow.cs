using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.Controls.Shapes;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Avalonia.Interactivity;

namespace Wwa;

partial class MonitorWindow:Window
{
    const string Bg="#10141C", Panel="#181F2B", Muted="#A0AFC3", Ink="#F2F6FC", Orange="#FFB54D",
        Green="#5DE2B1", Line="#293344", Sky="#87C9FF";
    static bool light;
    static IBrush B(string c)=>Brush.Parse(!light?c:c switch{
        Bg=>"#F0F4F6", Panel=>"#FFFFFF", Muted=>"#536877", Ink=>"#162C3A",
        Orange=>"#006158", Green=>"#087361", Line=>"#E3EBF0", Sky=>"#256189",
        "#141A24"=>"#F6F9FB", _=>c});
    static TextBlock Text(string value,double size=13,string color=Ink,bool bold=false)=>new(){
        Text=value,FontSize=size,Foreground=B(color),FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,
        VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    static StackPanel Row(double gap=8)=>new(){Orientation=Orientation.Horizontal,Spacing=gap,VerticalAlignment=VerticalAlignment.Center};
    static Grid GridOf(string widths,params Control[] c){
        var g=new Grid{ColumnDefinitions=new ColumnDefinitions(widths)};
        for(int i=0;i<c.Length;i++){ Grid.SetColumn(c[i],i);g.Children.Add(c[i]); }
        return g;
    }
    static Border Box(Control c,string color,Thickness padding,double radius=0)=>new(){
        Child=c,Background=B(color),Padding=padding,CornerRadius=new CornerRadius(radius)};
    static Button ActionButton(string caption,Action action){
        var b=new Button{Content=caption,FontSize=13,Background=B(Line),Foreground=B(Ink),CornerRadius=new(6),
            HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
            Padding=new(12,5),Height=32};
        b.Click+=(_,_)=>action();return b;
    }
    const int MinListSize=9,MaxListSize=24;
    readonly Settings cfg;
    readonly LogReader reader=new();
    TextBlock legend=null!,clock=null!,feed=null!,status=null!,count=null!,summary=null!,note=null!;
    StackPanel rows=null!;
    ScrollViewer scroll=null!;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly List<Action> paint=[];
    readonly bool smoke;
    readonly bool exercise;
    Button refresh=null!;
    Snapshot local=new([],[],0,0,[]);
    HashSet<Slot> online=[];
    DateTime fetched=DateTime.MinValue,nextFetch,nextLog;
    bool fetching,scanning,failed,closed,saveFailed;
    int fileVersion;
    ActivatorRoster roster;
    DateTime nextRosterCheck;
    DateTime lastRosterAttempt;
    event Action? RosterChanged;
    string rosterInfo="Checking HamAward teams…";
    DateTime logDay;
    string lastDisplay="";
    int renderNumber;
    Button Chip(string label,Func<bool> active,Action change,double width=58)
    {
        var b=ActionButton(label,()=>{change();Update();});
        b.Width=width;b.Padding=new(1,2);
        paint.Add(()=>{
            b.Background=B(active()?(light?"#25587D":Sky):Line);
            b.Foreground=B(active()?Bg:Muted);
            b.FontWeight=active()?FontWeight.Bold:FontWeight.Normal;
        });
        return b;
    }
    static void Flip<T>(HashSet<T> s,T item){if(!s.Remove(item))s.Add(item);}
    StackPanel Choices<T>(string name,T[] values,HashSet<T> set,string suffix="")
    {
        var p=Row(4);
        var title=Text(name,12,Muted,true);title.Width=47;p.Children.Add(title);
        foreach(var v in values){
            var b=Chip(v+suffix,()=>set.Contains(v),()=>Flip(set,v),63);
            b.Height=27;b.FontSize=12;
            paint.Add(()=>{
                bool selected=set.Contains(v);
                b.Content=(selected?"✓ ":"")+v+suffix;
                b.Background=B(selected?(light?"#E2EDF9":"#233951"):"Transparent");
                b.Foreground=B(selected?Sky:Muted);
            });
            p.Children.Add(b);
        }
        foreach(var b in new[]{ActionButton("All",()=>{set.UnionWith(values);Update();}),ActionButton("Clear",()=>{set.Clear();Update();})}){
            b.Background=B("Transparent");b.Foreground=B(Sky);b.Padding=new(7,1);b.Height=27;
            p.Children.Add(b);
        }
        return p;
    }
    public MonitorWindow(string[] args)
    {
        smoke=args.Contains("--smoke-test");
        roster=smoke?ActivatorRoster.Bundled:ActivatorRoster.Load(ActivatorRoster.CachePath);
        cfg=smoke?new Settings{Files=Radio.Discover().ToList()}:Settings.Load();
        exercise=smoke && args.Contains("--exercise");
        if(smoke){
            if(args.Contains("--no-adif"))cfg.Files.RemoveAll(f=>!f.IsDecode);
            cfg.Light=!args.Contains("--dark");
            cfg.ByCall=args.Contains("--by-call");
            if(args.Contains("--large"))cfg.ListSize=MaxListSize;
            if(args.Contains("--small"))cfg.ListSize=MinListSize;
            if(args.Contains("--all"))cfg.SetVisible(new(Radio.Bands),new(Radio.Modes));
        }
        cfg.ListSize=Math.Clamp(cfg.ListSize,MinListSize,MaxListSize);
        using(var icon=typeof(Program).Assembly.GetManifestResourceStream("icon.png")!)Icon=new WindowIcon(icon);
        Title="WWA-monitor "+Updates.Display(Updates.Version);Width=728;Height=724;MinWidth=680;MinHeight=450;
        Topmost=cfg.Pin&&!smoke;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        RestoreWindow();
        BuildView();
        timer.Tick+=(_,_)=>Tick();
        Opened+=(_,_)=>{timer.Start();Tick();CheckUpdates();StartHighlights();ShowRules();};
        Closed+=(_,_)=>{closed=true;timer.Stop();highlights?.Dispose();};
    }
    WsHighlights? highlights;
    string wsInfo="Disabled";
    event Action<string>? WsChanged;
    DateTime lastRead;
    void WsStatus(string msg){wsInfo=msg;WsChanged?.Invoke(msg);}
    void StartHighlights()
    {
        highlights?.Dispose();highlights=null;
        if(smoke||!cfg.HighlightWs){WsStatus("Disabled");return;}
        if(cfg.WsPort is <1024 or >65535)cfg.WsPort=2237;
        try{
            highlights=new WsHighlights(cfg.WsPort,s=>{
                var now=DateTime.UtcNow;
                if(logDay!=now.Date || now-lastRead>TimeSpan.FromSeconds(12) || local.Logs==0 || local.PickHunter ||
                    local.HasLogErrors){
                    WsStatus("Waiting for current ADIF logs");return false;
                }
                return roster.Calls.Contains(s.Call)&&!local.Worked.Contains(s);
            },WsStatus,()=>{lastRead=nextLog=DateTime.MinValue;fileVersion++;},cfg.IncludeLowConfidence);
            highlights.Listen();
        }catch(System.Net.Sockets.SocketException){WsStatus($"Cannot listen on port {cfg.WsPort}. Check whether another app uses it.");}
    }
    void BuildView()
    {
        light=cfg.Light;
        Application.Current!.RequestedThemeVariant=light?ThemeVariant.Light:ThemeVariant.Dark;
        Background=B(Bg);Foreground=B(Ink);
        paint.Clear();lastDisplay="";
        clock=Text(DateTime.UtcNow.ToString("HH:mm:ss 'UTC'"),14,"#FFFFFF",true);
        clock.Width=103;
        feed=Text("Connecting…",12,Muted);status=Text("",12,Muted);
        count=Text("",17,Ink,true);summary=Text("",12,Muted);note=Text("",12,light?"#994000":Orange);
        rows=new(){Spacing=7};scroll=new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var root=new DockPanel{Margin=new Thickness(14,8,14,9)};
        var shell=new DockPanel();
        Content=shell;
        var top=new StackPanel{Spacing=8,Margin=new(0,0,0,8)};
        DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var brand=Row(10);
        var bars=Row(3);
        foreach(int h in new[]{8,17,28,15,9})bars.Children.Add(new Border{Width=4,Height=h,CornerRadius=new(2),Background=B(light?"#54E0B8":Orange),VerticalAlignment=VerticalAlignment.Center});
        var identity=new StackPanel();
        identity.Children.Add(Text("WWA-monitor",21,"#FFFFFF",true));
        // Keep the text legible on the dark header even when Fluent applies its visited color.
        var byline=Text("Made by PD3AN",12,"#B8D7E5");
        byline.TextDecorations=TextDecorations.Underline;
        var credit=new HyperlinkButton{
            Content=byline,NavigateUri=new Uri("https://www.qrz.com/db/PD3AN"),
            Padding=new(0),MinHeight=0,
            HorizontalAlignment=HorizontalAlignment.Left};
        Avalonia.Automation.AutomationProperties.SetName(credit,"Made by PD3AN");
        if(smoke)credit.IsVisited=true;
        ToolTip.SetTip(credit,"Open PD3AN’s profile on QRZ");
        identity.Children.Add(credit);
        brand.Children.Add(bars);brand.Children.Add(identity);
        var buttons=Row();
        buttons.Children.Add(clock);
        var pin=Chip("Pin",()=>cfg.Pin,()=>{cfg.Pin=!cfg.Pin;Topmost=cfg.Pin;},46);
        ToolTip.SetTip(pin,"Keep this window above other apps");
        buttons.Children.Add(pin);
        buttons.Children.Add(ActionButton("Check settings",OpenCheck));
        buttons.Children.Add(ActionButton("Options…",()=>OpenOptions()));
        refresh=ActionButton("Refresh",()=>{nextLog=DateTime.MinValue;Tick();if(!fetching)Poll();});
        buttons.Children.Add(refresh);
        refresh.IsEnabled=!fetching;
        var banner=Box(GridOf("*,Auto",brand,buttons),light?"#102F40":Panel,new Thickness(14,8));
        DockPanel.SetDock(banner,Dock.Top);shell.Children.Add(banner);
        updateBar=new Border{IsVisible=false};
        DockPanel.SetDock(updateBar,Dock.Top);shell.Children.Add(updateBar);
        ShowUpdate();
        shell.Children.Add(root);
        top.Children.Add(ScoreBar());
        var filters=new StackPanel{Spacing=4};
        filters.Children.Add(Choices("Band",Radio.Bands.Where(cfg.VisibleBands.Contains).ToArray(),cfg.Bands," m"));
        filters.Children.Add(Choices("Mode",Radio.Modes.Where(cfg.VisibleModes.Contains).ToArray(),cfg.Modes));
        top.Children.Add(Box(filters,Panel,new Thickness(10,6),7));
        var switches=Row(6);
        var heard=Chip("Heard only",()=>cfg.HeardOnly,()=>cfg.HeardOnly=!cfg.HeardOnly,94);
        ToolTip.SetTip(heard,"Only show stations decoded locally in the past 3 minutes");
        switches.Children.Add(heard);
        switches.Children.Add(Chip("Show worked",()=>cfg.ShowWorked,()=>cfg.ShowWorked=!cfg.ShowWorked,112));
        legend=Text("",13,Green,true);
        legend.HorizontalAlignment=HorizontalAlignment.Right;
        ToolTip.SetTip(legend,"Heard in the last 3 minutes · CQ = last message was CQ · ? = tentative decode");
        var views=Row(5);
        views.Children.Add(Chip("By band",()=>!cfg.ByCall,()=>cfg.ByCall=false,80));
        views.Children.Add(Chip("By call",()=>cfg.ByCall,()=>cfg.ByCall=true,74));
        var smaller=ActionButton("A−",()=>ResizeList(cfg.ListSize-1));
        var reset=ActionButton("14",()=>ResizeList(14));
        var larger=ActionButton("A+",()=>ResizeList(cfg.ListSize+1));
        smaller.Margin=new(10,0,0,0);
        foreach(var b in new[]{smaller,reset,larger}){
            b.Width=36;b.Padding=new(1,2);views.Children.Add(b);
        }
        ToolTip.SetTip(smaller,"Smaller text");
        ToolTip.SetTip(reset,"Reset list text to 14");
        ToolTip.SetTip(larger,"Larger text");
        paint.Add(()=>{smaller.IsEnabled=cfg.ListSize>MinListSize;larger.IsEnabled=cfg.ListSize<MaxListSize;reset.Content=cfg.ListSize.ToString();});
        switches.HorizontalAlignment=HorizontalAlignment.Right;
        top.Children.Add(GridOf("Auto,*",views,switches));
        top.Children.Add(GridOf("*,Auto",count,legend));
        var foot=new StackPanel{Spacing=5,Margin=new(0,8,0,0)};
        foot.Children.Add(note);
        foot.Children.Add(GridOf("*,Auto",feed,status));
        DockPanel.SetDock(foot,Dock.Bottom);root.Children.Add(foot);
        scroll.Content=rows;root.Children.Add(scroll);
    }
    void ResizeList(int size){cfg.ListSize=Math.Clamp(size,MinListSize,MaxListSize);Update();}
    void Update(){if(!smoke)saveFailed=!cfg.Save();RenderList();}
    readonly List<Action<DateTime>> ages=[];
    void Tick()
    {
        var now=DateTime.UtcNow;
        if(!smoke && now>=nextRosterCheck)RefreshRoster();
        RememberWindow();
        foreach(var age in ages)age(now);
        clock.Text=now.ToString("HH:mm:ss 'UTC'");
        if((now>=nextLog || logDay!=now.Date) && !scanning) Scan();
        if(now>=nextFetch && !fetching) Poll();
        if(fetched!=DateTime.MinValue && now-fetched>TimeSpan.FromMinutes(3) && online.Count>0){online.Clear();RenderList();}
    }
    async void RefreshRoster()
    {
        nextRosterCheck=DateTime.MaxValue;
        try{
            var updated=await ActivatorRoster.Fetch();
            if(closed)return;
            bool saved=updated.Save(ActivatorRoster.CachePath);
            if(!updated.Calls.SetEquals(roster.Calls)){
                fileVersion++;
                nextLog=DateTime.MinValue;
            }else updated=updated with {Calls=roster.Calls};
            roster=updated;
            rosterInfo=$"HamAward teams checked {roster.CheckedUtc:yyyy-MM-dd HH:mm} UTC"+
                (saved?"":" · Could not save offline copy");
        }catch(Exception){
            rosterInfo=(roster==ActivatorRoster.Bundled?"Using bundled list":$"Using list from {roster.CheckedUtc:yyyy-MM-dd HH:mm} UTC")
                +" · HamAward check failed";
        }
        lastRosterAttempt=DateTime.UtcNow;
        nextRosterCheck=ActivatorRoster.NextCheck(lastRosterAttempt,cfg.ActivatorChecks);
        RosterChanged?.Invoke();
        if(!closed)RenderList();
    }
    async void Scan()
    {
        scanning=true;
        try{
            while(!closed){
                var version=fileVersion;
                var paths=cfg.Files.ToArray();
                var started=DateTime.UtcNow;
                var calls=roster.Calls;
                var hunter=cfg.Hunter;
                var result=await Task.Run(()=>reader.Read(paths,started,calls,hunter));
                if(version!=fileVersion || started.Date!=DateTime.UtcNow.Date)continue;
                local=result;logDay=started.Date;lastRead=started;
                if(!closed&&!smoke&&alerts.Scan(local,cfg,DateTime.UtcNow))_ = HunterAlerts.Play();
                break;
            }
        }
        catch(Exception ex){local=new([],[],0,0,[ex.Message]);logDay=DateTime.UtcNow.Date;}
        finally{scanning=false;nextLog=DateTime.UtcNow.AddSeconds(4);}
        RenderList();
    }
    async void Poll()
    {
        if(fetching)return;
        fetching=true;refresh.IsEnabled=false;
        try{
            online=await Feed.Fetch();fetched=DateTime.UtcNow;failed=false;
            ToolTip.SetTip(feed,"HamAward • January 2027 OnAir roster");
        }
        catch(Exception ex){failed=true;ToolTip.SetTip(feed,ex.Message);}
        finally{fetching=false;nextFetch=DateTime.UtcNow.AddSeconds(60);refresh.IsEnabled=true;}
        RenderList();
        if(smoke&&!closed){
            await Task.Delay(900);
            if(Environment.GetCommandLineArgs().Contains("--checks-preview")){OpenCheck();return;}
            if(exercise){
                var categories=this.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="ScoreCategory");
                var scoreBands=this.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="ScoreBand");
                categories.SelectedIndex=3;scoreBands.SelectedIndex=2;
                if(cfg.ScoreBand!=40||cfg.ScoreCategory!="DIGI"||!cfg.Bands.Contains(20))
                    throw new Exception("Score filter isolation failed");
                categories.SelectedIndex=scoreBands.SelectedIndex=0;
                for(int i=0;i<6;i++)foreach(var name in new[]{"20 m","FT4","Show worked","Heard only"})ClickNamed(this,name);
                ClickNamed(this,"By call");
                ClickNamed(this,"A+");
                ClickNamed(this,"A−");
                while(cfg.ListSize>MinListSize)ClickNamed(this,"A−");
                if(cfg.ListSize!=9)throw new Exception("Minimum text size failed");
                ClickNamed(this,"9");
                if(cfg.ListSize!=14)throw new Exception("Text size reset failed");
                ClickNamed(this,"By band");
                ClickNamed(this,"Options…");
                return;
            }
            using var bmp=new RenderTargetBitmap(new PixelSize((int)Bounds.Width,(int)Bounds.Height));
            bmp.Render(this);bmp.Save("monitor-preview.png");
            if(Environment.GetCommandLineArgs().Contains("--no-adif")){
                ClickNamed(this,"Calculate score");return;
            }
            if(Environment.GetCommandLineArgs().Contains("--update-preview")){
                ClickNamed(this,"Skip this version");
                if(updateBar.IsVisible||cfg.SkippedRelease!=Updates.PreviewRelease)throw new Exception("Skip failed");
            }
            if(Environment.GetCommandLineArgs().Contains("--compare-preview")) OpenComparison();
            else if(Environment.GetCommandLineArgs().Contains("--options-preview")) OpenOptions();
            else Close();
        }
    }
    void RenderList()
    {
        if(closed)return;
        foreach(var apply in paint)apply();
        var now=DateTime.UtcNow;
        bool stale=now-fetched>TimeSpan.FromMinutes(3);
        feed.Foreground=B(failed?Orange:Muted);
        feed.Text=failed?(stale?"●  HamAward offline · local only":"●  Last HamAward data "+fetched.ToString("HH:mm:ss")+" UTC"):
            fetched==DateTime.MinValue?"Connecting to HamAward…":"●  HamAward  "+fetched.ToString("HH:mm:ss")+" UTC";
        status.Text=$"{roster.Calls.Count} activators  ·  {local.Logs} ADIF  ·  {local.Decoders} ALL.TXT  ·  00:00 UTC reset";
        ToolTip.SetTip(status,rosterInfo+(nextRosterCheck==DateTime.MaxValue?"":$" · Next check {nextRosterCheck:HH:mm} UTC"));
        note.Text=saveFailed?"Can’t save preferences":
            local.WaitingForRewrite?"Log is shorter · keeping previous contacts while it settles. Hover for details.":
            local.HasLogErrors?"File unavailable · check Options → Log files. Worked status may be incomplete.":
            local.PickHunter?"Select your callsign beside the points to filter your contacts.":
            local.IncompleteCalls.Length>0?"Missing mode or band in ADIF · check "+string.Join(", ",local.IncompleteCalls.Take(4))+(local.IncompleteCalls.Length>4?"…":""):
            local.DecoderErrors>0?"Decode file unavailable · check ALL.TXT in Options → Log files.":
            cfg.HeardOnly && local.Decoders==0?"Heard only needs an ALL.TXT file. Add one under Options → Log files.":
            "";
        note.IsVisible=note.Text.Length>0;
        if(note.IsVisible){
            var details=local.WarningDetails();
            ToolTip.SetTip(note,new TextBlock{MaxWidth=440,TextWrapping=TextWrapping.Wrap,Text=details.Length>0?details:note.Text});
        }
        var slots=online.Union(local.Heard.Keys).Where(cfg.Matches).Where(s=>!cfg.HeardOnly||local.Heard.ContainsKey(s)).ToList();
        bool Done(Slot s)=>cfg.Done(s,local.Worked);
        int hidden=slots.Count(Done);
        int needed=slots.Count-hidden;
        int stations=slots.Where(s=>!Done(s)).Select(s=>s.Call).Distinct().Count();
        count.Text=local.PickHunter?"Select your callsign":local.Logs==0?$"{slots.Count} active  ·  Worked status unknown":local.HasLogErrors
            ? $"{needed} possible  ·  Check log files"
            : $"{needed} unworked today  ·  {stations} {(stations==1?"station":"stations")}";
        summary.Text=$"{hidden} worked today  ·  "+(cfg.AllBandsDay?"Once per callsign":"Per band and mode");
        ToolTip.SetTip(count,local.Logs==0?"Add an ADIF log to identify worked stations.":summary.Text);
        legend.Text=$"●  {slots.Count(s=>local.Heard.ContainsKey(s)&&(cfg.ShowWorked||!Done(s)))} heard locally";
        var visible=slots.Where(s=>cfg.ShowWorked||!Done(s));
        var list=visible.OrderBy(s=>s.Band).ThenBy(s=>Array.IndexOf(Radio.Modes,s.Mode)).ThenBy(s=>s.Call).ToList();
        string key=string.Join("|",list.Select(s=>s+":"+Done(s)+":"+local.Heard.GetValueOrDefault(s)))+
            $"{cfg.ListSize}:{cfg.ByCall}:{cfg.Bands.Count}:{cfg.Modes.Count}:{failed}:{fetching&&fetched==DateTime.MinValue}:{cfg.HeardOnly}:{hidden}";
        if(key==lastDisplay)return;
        lastDisplay=key;
        var generation=++renderNumber;
        var offset=scroll.Offset;
        rows.Children.Clear();ages.Clear();
        if(list.Count==0){
            string msg=cfg.Bands.Count==0||cfg.Modes.Count==0?"Select a band and a mode":
                fetching&&fetched==DateTime.MinValue?"Checking HamAward…":hidden>0?"All current matches worked today":
                cfg.HeardOnly?"No matching signals heard in the last 3 minutes":"No matching activity right now";
            var empty=Text(msg,15,Muted);empty.HorizontalAlignment=HorizontalAlignment.Center;empty.Margin=new(0,40);
            rows.Children.Add(empty);
        }
        var size=cfg.ListSize;
        int currentBand=-1;
        StackPanel sections=new();
        bool LocalTarget(Slot s)=>!Done(s)&&local.Heard.ContainsKey(s);
        var localBands=list.Where(LocalTarget).Select(s=>s.Band).ToHashSet();
        var groups=Grouped(list,cfg.ByCall);
        // Keep a band's modes together while bringing actionable local decodes into view.
        groups=cfg.ByCall?groups.OrderByDescending(g=>g.Any(LocalTarget)):
            groups.OrderByDescending(g=>localBands.Contains(g[0].Band)).ThenBy(g=>g[0].Band)
                .ThenByDescending(g=>g.Any(LocalTarget));
        foreach(var group in groups)
        {
            var first=group[0];
            var band=Text(first.Band+" m",size+4,Ink,true);
            var mode=Text(first.Mode,size+1,group.Any(LocalTarget)?Green:Sky,true);
            band.VerticalAlignment=mode.VerticalAlignment=VerticalAlignment.Top;
            band.Margin=new(0,2,0,0);mode.Margin=new(0,4,0,0);
            var flow=new WrapPanel{Orientation=Orientation.Horizontal};
            var label=Text(first.Call,size+2,Ink,true);
            if(cfg.ByCall) EnableCopy(label,first.Call);
            foreach(var slot in group.OrderBy(Done).ThenByDescending(s=>local.Heard.ContainsKey(s))){
                var h=local.Heard.GetValueOrDefault(slot);
                var done=Done(slot);
                string name=cfg.ByCall?$"{slot.Band} m  {slot.Mode}":slot.Call;
                bool tentative=h?.LowConfidence==true;
                var text=Text((done?"✓ ":tentative?"? ":h!=null?"● ":"")+name+(h?.IsCq==true&&!done?"  CQ":""),
                    size,done?Muted:tentative?(light?"#8A4200":Orange):h!=null?Green:Ink,!done);
                var chip=Box(text,tentative&&!done?(light?"#FFF0D6":"#422D18"):h!=null&&!done?(light?"#D7F3E9":"#153A33"):"Transparent",new Thickness(6,3),4);
                chip.MinWidth=cfg.ByCall?size*8.6:size*6.9;
                chip.Margin=new Thickness(0,1,3,1);
                var tooltip=new TextBlock{MaxWidth=390,TextWrapping=TextWrapping.Wrap};
                void DescribeSignal(DateTime time){
                    string tip=h==null?"Reported on HamAward":
                        $"{(tentative?"Tentative · ":"")}{h.Age(time)} · {h.Utc:HH:mm:ss} UTC\n{h.Message}\n{h.Dial} MHz  ·  {h.Signal:+0;-0;0} dB";
                    tooltip.Text=$"{slot.Call}  ·  {slot.Band} m {slot.Mode}\n{tip}\n"+(done?"Worked today":"Click to copy "+slot.Call);
                }
                DescribeSignal(now);
                if(h!=null)ages.Add(time=>{if(chip.IsPointerOver)DescribeSignal(time);});
                ToolTip.SetTip(chip,tooltip);
                EnableCopy(chip,slot.Call);
                flow.Children.Add(chip);
            }
            if(cfg.ByCall){
                label.VerticalAlignment=VerticalAlignment.Top;label.Margin=new(0,4,0,0);
                rows.Children.Add(Box(GridOf($"{size*8+7},*",label,flow),Panel,new Thickness(12,6,14,6),6));
                continue;
            }
            if(first.Band!=currentBand){
                currentBand=first.Band;
                sections=new StackPanel{Spacing=4};
                var card=GridOf($"{size*4+10},*",band,sections);
                var section=Box(card,Panel,new Thickness(12,8,12,8),7);
                if(localBands.Contains(currentBand)){
                    section.BorderBrush=B(Green);section.BorderThickness=new Thickness(3,0,0,0);
                    section.Padding=new Thickness(9,8,12,8);
                }
                rows.Children.Add(section);
            }else sections.Children.Add(new Border{Background=B(Line),Height=1});
            sections.Children.Add(GridOf($"{size*4+2},*",mode,flow));
        }
        Dispatcher.UIThread.Post(()=>{if(renderNumber==generation)scroll.Offset=offset;},DispatcherPriority.Background);
    }
    internal static IEnumerable<Slot[]> Grouped(IEnumerable<Slot> list,bool byCall)
    {
        if(byCall)return list.GroupBy(s=>s.Call).OrderBy(g=>g.Key).Select(g=>g.ToArray());
        return list.GroupBy(s=>(s.Band,s.Mode)).OrderBy(g=>g.Key.Band)
            .ThenBy(g=>Array.IndexOf(Radio.Modes,g.Key.Mode)).Select(g=>g.ToArray());
    }
    int copyNumber;
    void EnableCopy(Control target,string call)
    {
        target.Cursor=new Cursor(StandardCursorType.Hand);
        target.Focusable=true;
        Avalonia.Automation.AutomationProperties.SetName(target,"Copy "+call);
        target.PointerPressed+=(_,e)=>{
            if(e.GetCurrentPoint(target).Properties.IsLeftButtonPressed)Copy();
        };
        target.KeyDown+=(_,e)=>{
            if(e.Key==Key.Enter || (e.Key==Key.C && e.KeyModifiers.HasFlag(KeyModifiers.Control))){
                e.Handled=true;Copy();
            }
        };
        async void Copy(){
            if(Clipboard==null)return;
            var id=++copyNumber;
            try {await Clipboard.SetTextAsync(call);if(id==copyNumber)status.Text=call+" copied";}
            catch(Exception){if(id==copyNumber)status.Text="Copy failed";}
            await Task.Delay(1300);
            if(id==copyNumber&&!closed)RenderList();
        }
    }
    static void ClickNamed(Window window,string name)
    {
        var button=window.GetVisualDescendants().OfType<Button>().First(b=>(b.Content as string==name || b.Content as string=="✓ "+name) && b.IsEffectivelyVisible);
        if(!button.IsEnabled)throw new Exception("Test control disabled: "+name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    async void OpenOptions(bool logFiles=false)
    {
        var files=cfg.Files.ToList();
        var dialog=new Window{Title="WWA-monitor · Options",Width=676,Height=526,MinHeight=425,MinWidth=590,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=B(Bg),Topmost=Topmost};
        var body=new DockPanel{Margin=new(18,10,18,14)};
        var layout=new DockPanel{Margin=new(0,12,0,0)};
        dialog.Content=body;
        var bands=new HashSet<int>(cfg.VisibleBands);
        var modes=new HashSet<string>(cfg.VisibleModes);
        var theme=new CheckBox{Content="Light theme",IsChecked=light};
        var once=new CheckBox{Content="Hide the entire station after the first contact today",IsChecked=cfg.AllBandsDay,FontSize=13};
        var content=new StackPanel{Spacing=10,Margin=new(0,12,0,0)};
        var hint=Text("Choose the quick toggles shown in the main window. You can turn each one on or off there.",13,Muted);
        hint.TextWrapping=TextWrapping.Wrap;content.Children.Add(hint);
        var checks=new List<Action>();
        Control Group<T>(string title,T[] values,HashSet<T> chosen,string unit)
        {
            var group=new StackPanel{Spacing=7};
            var select=Row();
            var presets=Row(6);
            presets.Children.Add(ActionButton("All",()=>{chosen.UnionWith(values);foreach(var sync in checks)sync();}));
            if(chosen is HashSet<string> modeSet)
            {
                void Preset(IEnumerable<string> names){modeSet.Clear();modeSet.UnionWith(names);foreach(var sync in checks)sync();}
                presets.Children.Add(ActionButton("Digital",()=>Preset(Radio.Digital)));
                presets.Children.Add(ActionButton("FT only",()=>Preset(["FT8","FT4","FT2"])));
            }
            presets.Children.Add(ActionButton("Clear",()=>{chosen.Clear();foreach(var sync in checks)sync();}));
            group.Children.Add(GridOf("*,Auto",Text(title,15,Ink,true),presets));
            foreach(var value in values)
            {
                var b=ActionButton(value+unit,()=>{Flip(chosen,value);foreach(var sync in checks)sync();});
                b.Width=63;b.Padding=new(1,2);
                checks.Add(()=>{b.Background=B(chosen.Contains(value)?Orange:Line);b.Foreground=B(chosen.Contains(value)?Bg:Muted);});
                select.Children.Add(b);
            }
            group.Children.Add(select);
            return Box(group,Panel,new Thickness(12,9),9);
        }
        content.Children.Add(Group("Bands",Radio.Bands,bands," m"));
        content.Children.Add(Group("Modes",Radio.Modes,modes,""));
        var daily=Text("By default, each band and mode counts separately. Resets at 00:00 UTC.",13,Muted);
        daily.TextWrapping=TextWrapping.Wrap;
        content.Children.Add(new StackPanel{Children={once,daily}});var rules=ActionButton("Scoring rules",()=>ShowRules(dialog));
        content.Children.Add(GridOf("*,Auto",theme,rules));
        var interval=new ComboBox{ItemsSource=new[]{"At startup and every hour","At startup and midnight UTC","At startup only"},
            SelectedIndex=Enum.IsDefined(cfg.ActivatorChecks)?(int)cfg.ActivatorChecks:0,MinWidth=285};
        var sound=new CheckBox{Content="Sound for newly heard unworked activators",IsChecked=cfg.SoundAlerts};
        var testSound=ActionButton("Test sound",()=>{});
        testSound.Click+=async (_,_)=>{
            testSound.IsEnabled=false;
            testSound.Content=await HunterAlerts.Play()?"Test sound":"Unavailable";
            testSound.IsEnabled=true;
        };
        content.Children.Add(GridOf("*,Auto",sound,testSound));
        content.Children.Add(Explain("Uses selected bands and modes. No alerts for tentative decodes. Repeat alerts require five minutes of silence on that band and mode."));
        var description=Text("Only the activator list follows this schedule. Live activity still refreshes every minute. If HamAward is unavailable, the last verified list stays in use.",13,Muted);
        description.TextWrapping=TextWrapping.Wrap;
        var names=Text("",14);
        var listTitle=Text("",15,Ink,true);
        var listStatus=Text("",12,Muted);
        void RefreshNames(){
            names.Text=string.Join("    ",roster.Calls.Order(StringComparer.Ordinal));
            listTitle.Text=$"{roster.Calls.Count} activators  ·  January 2027";
            listStatus.Text=rosterInfo;
        }
        RefreshNames();
        RosterChanged+=RefreshNames;
        dialog.Closed+=(_,_)=>RosterChanged-=RefreshNames;
        names.TextWrapping=TextWrapping.Wrap;
        var activators=new StackPanel{Spacing=12,Margin=new(0,12,10,0),Children={
            Text("Check HamAward for activator changes",15,Ink,true),interval,description,
            listTitle,listStatus,Box(names,Panel,new Thickness(12),8)}};
        var highlight=new CheckBox{Content="Highlight unworked activators in WS and WSJT-X",IsChecked=cfg.HighlightWs};
        var uncertain=new CheckBox{Content="Include low-confidence decodes (?)",IsChecked=cfg.IncludeLowConfidence};
        var port=new NumericUpDown{Minimum=1024,Maximum=65535,Value=Math.Clamp(cfg.WsPort,1024,65535),
            Increment=1,FormatString="0",Width=125};
        var link=Text(wsInfo,13,Sky,true);link.TextWrapping=TextWrapping.Wrap;
        void Describe(string value)=>link.Text=value;
        WsChanged+=Describe;
        dialog.Closed+=(_,_)=>WsChanged-=Describe;
        TextBlock Explain(string value){
            var t=Text(value,13,Muted);t.TextWrapping=TextWrapping.Wrap;return t;
        }
        var ports=Row();
        ports.Children.Add(ActionButton("Direct · 2237",()=>port.Value=2237));
        ports.Children.Add(ActionButton("GridTracker · 2238",()=>port.Value=2238));
        ports.Children.Add(port);
        var ws=new StackPanel{Spacing=12,Margin=new(0,14,10,0),Children={
            highlight,
            Explain("Black on yellow marks a new decode from an activator you can still work today on the current band and mode. This uses all enabled ADIF logs, independently of the monitor’s display filters."),
            uncertain,Explain("This option affects UDP highlights. Tentative decodes in the monitor always have an amber ? and never trigger sound."),
            Text("Local UDP listening port",14,Ink,true),ports,
            Explain("For a direct connection use the WS or WSJT-X output port. With GridTracker use its Forward UDP Messages port. You can also enter a custom port. Use 127.0.0.1 and enable UDP requests in WS or WSJT-X."),
            Explain("Only callsign colors are sent. Display filters and other highlights can hide or replace them. Earlier lines keep their colors."),
            Text("Connection",14,Ink,true),link}};
        var tabs=new TabControl{ItemsSource=new TabItem[]{
            new(){Header="Bands & modes",FontSize=16,Content=new ScrollViewer{Content=content,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}},
            new(){Header="Log files",FontSize=16,Content=layout},
            new(){Header="Activators",FontSize=16,Content=new ScrollViewer{Content=activators,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}},
            new(){Header="WS / WSJT-X Highlighting",FontSize=16,Content=new ScrollViewer{Content=ws,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}}}};
        if(logFiles)tabs.SelectedIndex=1;
        var top=new StackPanel{Spacing=6,Margin=new(0,0,0,12)};
        var info=Text("Add multiple ADIF logs from any logger. Matching contacts count once. Optional ALL.TXT files add local decodes. Removing a file here keeps it on disk.",13,Muted);
        info.TextWrapping=TextWrapping.Wrap;top.Children.Add(info);
        var tools=Row();
        var items=new StackPanel{Spacing=5};
        void Draw(){
            items.Children.Clear();
            if(files.Count==0)items.Children.Add(Text("No files found. Choose your ADIF log to get started.",13,Orange));
            foreach(var file in files.ToArray()){
                var check=new CheckBox{IsChecked=file.Enabled};
                check.IsCheckedChanged+=(_,_)=>{int i=files.FindIndex(x=>x.Path==file.Path);if(i>=0)files[i]=files[i] with{Enabled=check.IsChecked==true};};
                var label=Text(file.Path,12,Muted);ToolTip.SetTip(label,file.Path);
                var title=Text((file.IsDecode?"Decodes":"Log")+"   "+System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(file.Path)),13,Ink,true);
                if(local.Stations.TryGetValue(file.Path,out var stations)){
                    var names=stations.Length==0?"No callsign tag":string.Join(", ",stations);
                    title.Text+="   ·   "+names;ToolTip.SetTip(title,names);
                }
                var stack=new StackPanel{Spacing=2,Children={title,label}};
                var problem=local.Errors.FirstOrDefault(e=>e.StartsWith(file.Path+" — "));
                if(!File.Exists(file.Path) || problem!=null)stack.Children.Add(Text(problem??"File not found",12,Orange));
                var remove=ActionButton("Remove",()=>{files.RemoveAll(x=>x.Path==file.Path);Draw();});
                items.Children.Add(Box(GridOf("36,*,Auto",check,stack,remove),Panel,new Thickness(9,7),6));
            }
        }
        void Add(SourceFile f){
            var cmp=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
            int i=files.FindIndex(x=>x.Path.Equals(f.Path,cmp));
            if(i<0)files.Add(f);
        }
        tools.Children.Add(ActionButton("Add files…",async ()=>{
            try{
                var picked=await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{
                    Title="Select ADIF logs or ALL.TXT",AllowMultiple=true,
                    FileTypeFilter=[new FilePickerFileType("WS logs"){Patterns=["*.adi","*.adif","*.ADI","*.ADIF","ALL.TXT","all.txt"]},FilePickerFileTypes.All]});
                foreach(var f in picked)if(f.TryGetLocalPath() is string path){
                    Add(new(path));
                    var i=files.FindIndex(x=>x.Path.Equals(path,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal));
                    if(i>=0)files[i]=files[i] with {Enabled=true};
                }
                Draw();
            }catch(Exception ex){info.Text=ex.Message;}
        }));
        tools.Children.Add(ActionButton("Auto-detect",()=>{foreach(var f in Radio.Discover())Add(f);Draw();}));
        top.Children.Add(tools);DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
        var actions=Row();actions.HorizontalAlignment=HorizontalAlignment.Right;
        actions.Children.Add(ActionButton("Cancel",()=>dialog.Close()));
        var save=ActionButton("Save",()=>{
            cfg.SetVisible(bands,modes);cfg.Light=theme.IsChecked==true;
            cfg.ActivatorChecks=(RosterInterval)interval.SelectedIndex;
            cfg.SoundAlerts=sound.IsChecked==true;
            cfg.HighlightWs=highlight.IsChecked==true;
            cfg.IncludeLowConfidence=uncertain.IsChecked==true;
            cfg.WsPort=(int)(port.Value??2237);
            StartHighlights();
            if(lastRosterAttempt!=default)
                nextRosterCheck=ActivatorRoster.NextCheck(lastRosterAttempt,cfg.ActivatorChecks);
                cfg.AllBandsDay=once.IsChecked==true;
                if(!cfg.Files.SequenceEqual(files)){
                    fileVersion++;local=new([],[],0,0,[]);cfg.Files=files;
                }
            dialog.Close();BuildView();Update();nextLog=DateTime.MinValue;Tick();});
        save.Background=B(Orange);save.Foreground=B(Bg);actions.Children.Add(save);
        var warning=Text("Pick at least one band and mode.",12,light?"#994000":Orange);
        checks.Add(()=>{save.IsEnabled=bands.Count>0&&modes.Count>0;warning.IsVisible=!save.IsEnabled;});
        foreach(var sync in checks)sync();
        var bottom=GridOf("*,Auto",warning,actions);bottom.Margin=new Thickness(0,10,0,0);
        DockPanel.SetDock(bottom,Dock.Bottom);body.Children.Add(bottom);body.Children.Add(tabs);
        layout.Children.Add(new ScrollViewer{Content=items,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        Draw();
        if(smoke) dialog.Opened+=async (_,_)=>{
            if(logFiles && tabs.SelectedIndex!=1)throw new Exception("Calculate score did not open Log files");
            if(exercise){
                await Task.Delay(300);
                ClickNamed(dialog,"Scoring rules");
                await Task.Delay(650);
                ClickNamed(dialog,"FT only");
                ClickNamed(dialog,"80 m");
                theme.IsChecked=!theme.IsChecked;
                tabs.SelectedIndex=2;
                interval.SelectedIndex=(int)RosterInterval.Daily;
                tabs.SelectedIndex=3;
                uncertain.IsChecked=true;
                tabs.SelectedIndex=1;
                await Task.Delay(300);
                ClickNamed(dialog,"Auto-detect");
                ClickNamed(dialog,"Save");
                return;
            }
            if(Environment.GetCommandLineArgs().Contains("--files-preview"))tabs.SelectedIndex=1;
            if(Environment.GetCommandLineArgs().Contains("--activators-preview"))tabs.SelectedIndex=2;
            if(Environment.GetCommandLineArgs().Contains("--ws-preview"))tabs.SelectedIndex=3;
            await Task.Delay(500);
            using var image=new RenderTargetBitmap(new PixelSize((int)dialog.Bounds.Width,(int)dialog.Bounds.Height));
            image.Render(dialog);image.Save("options-preview.png");
            dialog.Close();
        };
        await dialog.ShowDialog(this);
        if(exercise){
            await Task.Delay(350);
            if(!cfg.VisibleModes.SetEquals(["FT8","FT4","FT2"])||cfg.VisibleBands.Contains(80)
                ||cfg.Light!=Environment.GetCommandLineArgs().Contains("--dark")
                ||!cfg.Bands.SetEquals(cfg.VisibleBands)||!cfg.Modes.SetEquals(cfg.VisibleModes)
                ||!cfg.IncludeLowConfidence||cfg.ActivatorChecks!=RosterInterval.Daily||cfg.ShowWorked||cfg.HeardOnly)throw new Exception("UI test failed");
            Console.WriteLine("Passed 24 quick toggles, band/mode preset, theme switch, Auto-detect and Save");
        }
        if(smoke)Close();
    }
}
