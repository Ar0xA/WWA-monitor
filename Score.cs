using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Wwa;

readonly record struct Contact(DateOnly Day,Slot Slot);
readonly record struct Score(int Today,int Total,int TodayQsos,int TotalQsos)
{
    internal static readonly string[] Categories=["Mixed","SSB","CW","DIGI"];
    internal static int Points(string mode)=>mode switch{
        "CW"=>10, "SSB" or "RTTY" or "PSK"=>5, "FT2" or "FT4" or "FT8"=>2, _=>0
    };
    internal static bool Matches(Slot slot,int band,string category)=>
        (band==0||slot.Band==band) && (category=="Mixed"||category==(Radio.Digital.Contains(slot.Mode)?"DIGI":slot.Mode));
    internal static Score Count(HashSet<Contact> contacts,IReadOnlySet<string> teams,DateOnly today,int band,string category)
    {
        int daily=0,total=0,dailyQsos=0,allQsos=0;
        foreach(var (date,slot) in contacts){
            if(!teams.Contains(slot.Call)||!Matches(slot,band,category))continue;
            int points=Points(slot.Mode);
            if(points==0)continue;
            total+=points;allQsos++;
            if(date==today){daily+=points;dailyQsos++;}
        }
        return new(daily,total,dailyQsos,allQsos);
    }
}

partial class MonitorWindow
{
    Control ScoreBar()
    {
        int[] bands=[0,..Radio.Bands];
        if(!bands.Contains(cfg.ScoreBand))cfg.ScoreBand=0;
        if(!Score.Categories.Contains(cfg.ScoreCategory))cfg.ScoreCategory="Mixed";
        ComboBox Pick(string label,string[] values,int index,int width){
            var box=new ComboBox{ItemsSource=values,SelectedIndex=index,Width=width,FontSize=13,
                VerticalContentAlignment=VerticalAlignment.Center,Background=B(Panel),Foreground=B(Ink),
                BorderBrush=B(Line),CornerRadius=new(5)};
            Avalonia.Automation.AutomationProperties.SetName(box,label);
            ToolTip.SetTip(box,label+" · affects points only");
            return box;
        }
        var mode=Pick("Score category",Score.Categories,Array.IndexOf(Score.Categories,cfg.ScoreCategory),103);
        var band=Pick("Score band",bands.Select(b=>b==0?"All bands":b+" m").ToArray(),Array.IndexOf(bands,cfg.ScoreBand),112);
        mode.Name="ScoreCategory";band.Name="ScoreBand";
        var filters=Row(6);
        filters.Children.Add(mode);filters.Children.Add(band);
        var compare=ActionButton("Compare",OpenComparison);
        compare.Padding=new(8,3);
        ToolTip.SetTip(compare,"Compare local points with your HamAward results");
        filters.Children.Add(compare);
        var today=Text("—",20,Sky,true);
        var total=Text("—",20,Ink,true);
        var station=Pick("Hunter callsign",["Log call"],0,115);
        ToolTip.SetTip(station,"Your station callsign from ADIF · applies to points, worked contacts and highlights");
        bool updating=false;
        station.SelectionChanged+=(_,_)=>{
            if(updating||station.SelectedItem is not string call||!local.Hunters.Contains(call)||call==local.Hunter)return;
            cfg.Hunter=call;
            fileVersion++;lastRead=nextLog=DateTime.MinValue;
            local=new([],[],0,0,[]);
            Update();Tick();
        };
        var single=Text("No call",15,Ink,true);
        single.MaxWidth=124;
        var title=Text("Local pts",12,Muted,true);
        var values=Row(5);
        values.Children.Add(single);
        values.Children.Add(station);
        values.Children.Add(title);
        values.Children.Add(new Border{Width=1,Height=23,Background=B(Line),Margin=new(2,0)});
        values.Children.Add(Text("Today",13,Ink));values.Children.Add(today);
        var totalLabel=Text("Total",13,Ink);totalLabel.Margin=new(5,0,0,0);
        values.Children.Add(totalLabel);values.Children.Add(total);
        // Keep long totals clear of the filters, including when Partial and the hunter picker are both visible.
        var fit=new Viewbox{Child=values,StretchDirection=Avalonia.Media.StretchDirection.DownOnly,
            HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,0,8,0)};
        var bar=Box(GridOf("*,Auto",fit,filters),Panel,new Thickness(12,6,9,6),7);
        var calculate=ActionButton("Calculate score",()=>OpenOptions(true));
        calculate.Background=B(light?"#25587D":Sky);
        calculate.Foreground=B(Bg);
        var hint=Text("",13,Muted);
        hint.Margin=new(12,0,0,0);
        var setup=Box(GridOf("Auto,*",calculate,hint),Panel,new Thickness(9,5),7);
        var container=new Grid{Children={bar,setup}};
        bar.IsVisible=setup.IsVisible=false;
        void Change(object? sender,SelectionChangedEventArgs e){
            if(mode.SelectedIndex<0||band.SelectedIndex<0)return;
            cfg.ScoreBand=bands[band.SelectedIndex];cfg.ScoreCategory=Score.Categories[mode.SelectedIndex];
            Update();
        }
        mode.SelectionChanged+=Change;band.SelectionChanged+=Change;
        paint.Add(()=>{
            bool configured=cfg.Files.Any(f=>f.Enabled&&!f.IsDecode);
            bar.IsVisible=local.Logs>0;
            setup.IsVisible=!bar.IsVisible && (!configured||local.Errors.Count>0);
            if(!bar.IsVisible){
                hint.Text=configured?"Check your ADIF log to restore scoring.":"Add an ADIF log to see your points.";
                return;
            }
            string[] choices=local.Hunters.Length==0?["No call"]:local.Hunters;
            var selected=local.Hunters.Length==0?0:Array.IndexOf(choices,local.Hunter);
            if(station.ItemsSource is not string[] items||!items.SequenceEqual(choices)||station.SelectedIndex!=selected){
                updating=true;
                station.PlaceholderText="Pick call";
                station.ItemsSource=choices;
                station.SelectedIndex=selected;
                updating=false;
            }
            station.IsVisible=choices.Length>1||local.PickHunter;
            single.IsVisible=!station.IsVisible;
            single.Text=choices[0];
            ToolTip.SetTip(single,local.Hunters.Length==0?"No station callsign detected in selected logs":choices[0]+" · detected from ADIF");
            var score=Score.Count(local.EventLog,roster.Calls,DateOnly.FromDateTime(DateTime.UtcNow),cfg.ScoreBand,cfg.ScoreCategory);
            bool partial=local.IncompleteCalls.Length>0||local.HasLogErrors;
            compare.IsEnabled=!local.PickHunter;
            title.IsVisible=partial||(!station.IsVisible&&choices[0].Length<=7&&Bounds.Width>=720);
            title.Text=partial?"Partial":"Local pts";
            today.Text=local.PickHunter?"—":score.Today.ToString("N0");
            total.Text=local.PickHunter?"—":score.Total.ToString("N0");
            ToolTip.SetTip(values,local.PickHunter?"Choose a callsign to calculate points":
                $"{score.TodayQsos} QSOs today (UTC) · {score.TotalQsos} QSOs in January 2027\nEstimated from selected logs. HamAward determines official credit.");
        });
        return container;
    }
}
