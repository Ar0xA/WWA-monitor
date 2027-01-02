using Avalonia;
using Avalonia.Controls;

namespace Wwa;

record Placement(int X,int Y,double Width,double Height,bool Maximized)
{
    internal Placement Fit(PixelRect area,double scale)
    {
        double w=Math.Clamp(Width,Math.Min(680,area.Width/scale),area.Width/scale);
        double h=Math.Clamp(Height,Math.Min(450,area.Height/scale),area.Height/scale);
        int x=Math.Clamp(X,area.X,area.X+area.Width-(int)(w*scale));
        int y=Math.Clamp(Y,area.Y,area.Y+area.Height-(int)(h*scale));
        return new(x,y,w,h,Maximized);
    }
}

partial class MonitorWindow
{
    void RestoreWindow()
    {
        if(smoke){
            if(!Environment.GetCommandLineArgs().Contains("--placement-test"))return;
            cfg.Window=new(-12000,15000,790,570,false);
        }
        if(cfg.Window is {Width:>0,Height:>0} saved){
            var screen=Screens.All.FirstOrDefault(s=>s.WorkingArea.Contains(new PixelPoint(saved.X+32,saved.Y+24)))??Screens.Primary;
            if(screen!=null){
                var pos=saved.Fit(screen.WorkingArea,screen.Scaling);
                Width=pos.Width;Height=pos.Height;
                WindowStartupLocation=WindowStartupLocation.Manual;
                Position=new PixelPoint(pos.X,pos.Y);
                if(pos.Maximized)WindowState=WindowState.Maximized;
            }
        }
        if(!smoke)Closing+=(_,_)=>{RememberWindow();cfg.Save();};
        else Opened+=(_,_)=>{
            if(!Screens.All.Any(s=>s.WorkingArea.Contains(new PixelPoint(Position.X+32,Position.Y+24))))
                throw new Exception("Off-screen window");
            Console.WriteLine($"Passed placement check at {Position} with size {Bounds.Size}");
        };
    }
    void RememberWindow()
    {
        if(smoke||!IsVisible||Bounds.Width<=0||Bounds.Height<=0)return;
        if(WindowState==WindowState.Normal && Position.X>-31000 && Position.Y>-31000)
            cfg.Window=new(Position.X,Position.Y,Bounds.Width,Bounds.Height,false);
        else if(WindowState==WindowState.Maximized)
            cfg.Window=(cfg.Window??new(Position.X,Position.Y,728,724,false)) with {Maximized=true};
    }
}
