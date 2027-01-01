namespace Wwa;

static class ComparisonTests
{
    internal static void Run()
    {
        var day=new DateOnly(2027,1,1);
        var log=new Snapshot([],[],1,0,[]){Hunter="AB1CD",EventLog=[
            new(day,new("EM0WWA",40,"FT4")),new(day,new("N1W",20,"FT8")),
            new(day,new("SX27W",20,"CW"))]};
        const string qso="<station_callsign:5>AB1CD <call:6>EM0WWA <qso_date:8>20270101 <band:3>40m <mode:4>MFSK <submode:3>FT4 <eor>";
        var data=qso+qso+qso.Replace("20270101","20270102");
        Comparison Read(string text,int band=0)=>Comparison.FromAdif(text,"AB1CD",band,"DIGI",log,Radio.Teams,new DateTime(2027,1,2));
        var c=Read(data);
        if(c.IdentityMissing||c.Local.Total!=4||c.Export.Total!=4||c.LocalOnly.Single().Slot.Call!="N1W"||
            c.ExportOnly.Single()!=new Contact(day.AddDays(1),new("EM0WWA",40,"FT4"))||Read(data,40).LocalOnly.Length!=0)
            throw new Exception("ADIF differences");
        foreach(var bad in new[]{"",data.Replace("AB1CD","XY1ZZ"),data+"<call:3>N1W",data.Replace("202701","202601"),data.Replace("EM0WWA","PA0ABC")}){
            try{Read(bad);throw new Exception("Invalid export accepted");}catch(InvalidDataException){}
        }
        if(!Read(data.Replace("<station_callsign:5>AB1CD ","")).IdentityMissing||log.EventLog.Count!=3)
            throw new Exception("Export identity or read-only check");
        Console.WriteLine("Passed ADIF comparison, duplicate, band, mode, callsign, incomplete and multi-day checks");
    }
}
