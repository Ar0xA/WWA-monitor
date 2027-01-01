namespace Wwa;

// The manual table has no dates. Only an ADIF export can establish daily differences.
record Comparison(Score Local,Score Export,Contact[] LocalOnly,Contact[] ExportOnly,bool IdentityMissing)
{
    internal static HashSet<Contact> Select(IEnumerable<Contact> source,IReadOnlySet<string> teams,int band,string category)=>
        source.Where(c=>teams.Contains(c.Slot.Call)&&Score.Matches(c.Slot,band,category)).ToHashSet();

    internal static Comparison FromAdif(string text,string hunter,int band,string category,Snapshot log,
        IReadOnlySet<string> teams,DateTime now)
    {
        if(!text.AsSpan().TrimEnd().EndsWith("<eor>",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Incomplete ADIF. Choose a complete HamAward export.");
        var records=new HashSet<LoggedContact>();
        Radio.ParseLog(text,now,records,validate:true);
        var calls=records.Select(x=>x.Station).Where(s=>s.Length>0).Distinct().ToArray();
        if(calls.Length>1||calls.Length==1&&hunter.Length>0&&calls[0]!=hunter)
            throw new InvalidDataException("Choose a single hunter export matching the selected callsign.");
        if(records.Count==0||records.Any(r=>r.Qso.Day is not {Year:2027,Month:1}||!teams.Contains(r.Qso.Slot.Call)))
            throw new InvalidDataException("Choose the January 2027 HamAward hunter export containing only recognized activators.");
        var today=DateOnly.FromDateTime(now);
        var local=Select(log.EventLog,teams,band,category);
        var exported=Select(records.Select(r=>r.Qso),teams,band,category);
        if(exported.Count==0)throw new InvalidDataException("No matching contacts in the export. Check the band and category.");
        Contact[] Missing(HashSet<Contact> a,HashSet<Contact> b)=>a.Except(b).OrderByDescending(c=>c.Day)
            .ThenByDescending(c=>c.Slot.Band).ThenBy(c=>c.Slot.Mode).ThenBy(c=>c.Slot.Call).ToArray();
        return new(Score.Count(local,teams,today,band,category),Score.Count(exported,teams,today,band,category),
            Missing(local,exported),Missing(exported,local),hunter.Length==0||records.Any(r=>r.Station.Length==0));
    }
}
