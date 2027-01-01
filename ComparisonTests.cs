namespace Wwa;

static class ComparisonTests
{
    internal const string Example="Rank\tScore\tValid QSO\tSpecial Call\tBands\tModes\n48\t6  AWARD\t3\t2\t2\t2\n"+
        "AB1CD\t80 m\t40 m\t20 m\t15 m\t10 m\n\nEM0WWA\n\t\n\t\nFT4\nFT8\n\t\n\t\n\t\n\nSX27W\t\t\tFT8\t\t\n";
    internal static void Run()
    {
        var day=new DateOnly(2027,1,1);
        var log=new Snapshot([],[],1,0,[]){Hunter="AB1CD",EventLog=[
            new(day,new("EM0WWA",40,"FT4")),new(day,new("N1W",20,"FT8")),
            new(day,new("N1W",20,"FT8")),new(day,new("SX27W",20,"CW"))]};
        Comparison Read(string text,int band=0,string mode="DIGI")=>Comparison.Read(text,"AB1CD",band,mode,log,Radio.Teams,day);
        var c=Read(Example);
        if(!c.Verified||c.Local.Total!=4||c.Points!=6||c.LocalOnly.Single()!=new Slot("N1W",20,"FT8")||
           !c.OnlineOnly.ToHashSet().SetEquals([new Slot("EM0WWA",40,"FT8"),new Slot("SX27W",20,"FT8")]))
            throw new Exception("Contact differences");
        var filtered=Example.Replace("6  AWARD\t3\t2\t2","4\t2\t1\t1");
        if(!Read(filtered,40).Verified||Read(filtered,40).Local.Total!=2||Read(Example,20).Verified)
            throw new Exception("Band and category filters");
        if(Read(Example.Replace("SX27W\t\t\tFT8","SX27W")).Verified)throw new Exception("Incomplete table accepted");
        foreach(var data in new[]{"",Example.Replace("AB1CD","XY1ZZ"),Example+Example}){
            try{Read(data);throw new Exception("Invalid result accepted");}catch(InvalidDataException){}
        }
        log.EventLog.Add(new(day.AddDays(1),new("EM0WWA",40,"FT4")));
        var repeated=Read(Example.Replace("6  AWARD\t3","8  AWARD\t4"));
        if(repeated.Verified||repeated.OnlineOnly.Length!=0||repeated.Local.Total!=6)throw new Exception("Repeated days");
        Console.WriteLine("Passed comparison, duplicate, band, mode, callsign, incomplete and multi-day checks");
    }
}
