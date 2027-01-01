using System.Text.RegularExpressions;

namespace Wwa;

record Comparison(int Points,int Count,Score Local,Slot[] LocalOnly,Slot[] OnlineOnly,bool Verified)
{
    // Browser plain text preserves tabs between cells, but may put each mode on a separate line.
    static readonly Regex Header=new(@"(?m)^ *([A-Z0-9/]+)\s+80 *M\s+40 *M\s+20 *M\s+15 *M\s+10 *M[ \t]*$");
    static readonly Regex Summary=new(@"RANK\s+SCORE\s+VALID QSO\s+SPECIAL CALL\s+BANDS\s+MODES\s+[\d.,]+\s+(\d{1,7})\s+(?:AWARD\s+)?(\d{1,6})\s+(\d{1,5})\s+(\d+)\s+(\d+)\b");
    static readonly Regex Row=new(@"(?m)^ *([A-Z0-9/]{3,15}) *\n* *\t");
    static readonly Regex Mode=new(@"^(FT8|FT4|FT2|SSB|CW|RTTY|(?:[BQ]?PSK)\d*)$");

    internal static Comparison Read(string text,string hunter,int band,string category,Snapshot log,
        IReadOnlySet<string> teams,DateOnly today)
    {
        if(text.Length>500_000)throw new InvalidDataException("Copy just the score and station table.");
        text=text.Replace("\r","").Replace('\u00a0',' ').ToUpperInvariant();
        var header=Header.Match(text);
        if(!header.Success||header.NextMatch().Success)
            throw new InvalidDataException("Copy one result including the callsign and all five band headings.");
        if(!header.Groups[1].Value.Equals(hunter,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"This result is for {header.Groups[1].Value}. Select the correct callsign first.");
        var summary=Summary.Match(text[..header.Index]);
        if(!summary.Success)throw new InvalidDataException("Include the Rank, Score and Valid QSO headings and values in your selection.");
        int Number(int index)=>int.TryParse(summary.Groups[index].Value,out var n)?n:-1;
        int points=Number(1),count=Number(2);
        if(count<=0||points<2*count||points>10*count||Number(3)<1||Number(4)<1||Number(5)<1)
            throw new InvalidDataException("No valid score found. Check the selected ranking and try again.");
        var cells=new HashSet<Slot>();
        var grid=text[(header.Index+header.Length)..];
        var rows=Row.Matches(grid).Where(m=>!Mode.IsMatch(m.Groups[1].Value)).ToList();
        var seen=new HashSet<string>();
        for(int i=0;i<rows.Count;i++){
            var row=rows[i];
            string call=row.Groups[1].Value;
            if(!call.Any(char.IsDigit)||!call.Any(char.IsLetter)||Mode.IsMatch(call))continue;
            if(!seen.Add(call))throw new InvalidDataException("Copy a single station table.");
            int end=i+1<rows.Count?rows[i+1].Index:grid.Length;
            var columns=grid[(row.Index+row.Length)..end].Split('\t');
            for(int j=0;j<Math.Min(5,columns.Length);j++){
                foreach(var token in columns[j].Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)){
                    if(Mode.IsMatch(token))cells.Add(new(call,Radio.Bands[j],Radio.Mode(token)));
                    else if(i+1<rows.Count)throw new InvalidDataException("Unrecognized table cell. Copy the original results with column separators.");
                    else break;
                }
            }
        }
        var online=cells.Where(s=>Score.Matches(s,band,category)).ToHashSet();
        bool verified=online.Count==count && online.Sum(s=>Score.Points(s.Mode))==points
            && online.Select(s=>s.Call).Distinct().Count()==Number(3)
            && online.Select(s=>s.Band).Distinct().Count()==Number(4)
            && online.Select(s=>s.Mode).Distinct().Count()==Number(5);
        var local=Score.Count(log.EventLog,teams,today,band,category);
        if(!verified)return new(points,count,local,[],[],false);
        var known=log.EventLog.Select(c=>c.Slot).Where(s=>teams.Contains(s.Call)&&Score.Matches(s,band,category)).ToHashSet();
        Slot[] Missing(HashSet<Slot> a,HashSet<Slot> b)=>a.Except(b).OrderByDescending(s=>s.Band).ThenBy(s=>s.Mode).ThenBy(s=>s.Call).ToArray();
        return new(points,count,local,Missing(known,online),Missing(online,known),true);
    }
}
