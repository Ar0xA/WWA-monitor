namespace Wwa;
static class Tests
{
    static void RewriteAndAlertChecks(Action<bool,string> check)
    {
        var path=Path.GetTempFileName();
        try{
            var now=new DateTime(2027,1,2,12,0,0,DateTimeKind.Utc);
            var today=DateOnly.FromDateTime(now);
            SourceFile[] files=[new(path)];
            var reader=new LogReader();
            string Q(string station,string call,string mode="FT8",string date="20270102",string band="20m")=>
                $"<STATION_CALLSIGN:{station.Length}>{station}<CALL:{call.Length}>{call}<QSO_DATE:8>{date}<BAND:{band.Length}>{band}<MODE:{mode.Length}>{mode}<EOR>";
            string first=Q("PD3AN","EM0WWA");
            File.WriteAllText(path,first+Q("W1ABC","SX27W",""));
            var mine=reader.Read(files,now,null,"PD3AN");
            var theirs=reader.Read(files,now,null,"W1ABC");
            check(mine.Incomplete.Length==0&&theirs.IncompleteCalls.SequenceEqual(["SX27W"])&&theirs.Worked.Count==0,"warnings follow the selected hunter");
            check(theirs.WarningDetails().Contains("20 m · missing mode")&&theirs.WarningDetails().Contains(today.ToString("dd MMM")),"warning describes missing field");
            bool Sounds(Snapshot log,Slot slot){
                var prefs=new Settings{SoundAlerts=true};
                var alert=new HunterAlerts();
                alert.Scan(log,prefs,now);
                log.Heard[slot]=new(now.AddSeconds(5),"7.047",0);
                return alert.Scan(log,prefs,now.AddSeconds(5));
            }
            Slot forty=new("SX27W",40,"FT4");
            check(Sounds(theirs,forty)&&theirs.PossiblyWorked(forty with {Band=20},today),"known band limits incomplete contact");
            File.WriteAllText(path,first+Q("PD3AN","SX27W","","20270101")+Q("PD3AN","SX27W","FT8",band:""));
            var log=reader.Read(files,now);
            check(Sounds(log,forty)&&log.PossiblyWorked(forty with {Mode="FT8"},today),"yesterday and other modes do not mute a fresh alert");
            check(log.WarningDetails().Contains("missing band or frequency"),"missing band tooltip");
            var folder=Directory.CreateTempSubdirectory("wwa-alerts-");
            try{
                var good=new SourceFile(Path.Combine(folder.FullName,"ALL.TXT"));
                var bad=new SourceFile(Path.Combine(folder.FullName,"missing","ALL.TXT"));
                File.WriteAllText(good.Path,"270102_120005 7.047 Rx FT4 -13 0.1 230 CQ SX27W JO90");
                var prefs=new Settings{SoundAlerts=true};
                var sound=new HunterAlerts();
                sound.Scan(reader.Read(files,now),prefs,now);
                var available=reader.Read([files[0],good,bad],now.AddSeconds(5));
                check(available.Heard.ContainsKey(forty)&&available.Errors.Count==1,"one working receiver and one unavailable");
                check(sound.Scan(available,prefs,now.AddSeconds(5)),"working receiver should alert when another ALL.TXT is missing");
                var blocked=new HunterAlerts();
                blocked.Scan(reader.Read(files,now),prefs,now);
                var uncertainLog=reader.Read([files[0],good,new SourceFile(Path.Combine(folder.FullName,"missing.adi"))],now.AddSeconds(5));
                check(!blocked.Scan(uncertainLog,prefs,now.AddSeconds(5)),"missing ADIF still blocks sound");
            }finally{File.Delete(Path.Combine(folder.FullName,"ALL.TXT"));folder.Delete();}
            var full=first+Q("PD3AN","SX27W");
            File.WriteAllText(path,full);
            reader=new();
            reader.Read(files,now);
            File.WriteAllText(path,first);
            var paused=reader.Read(files,now.AddSeconds(4));
            check(paused.WaitingForRewrite&&paused.Worked.Count==2&&paused.EventLog.Count==2,"no transient unworked slot");
            File.WriteAllText(path,full);
            var recovered=reader.Read(files,now.AddSeconds(8));
            check(!recovered.WaitingForRewrite&&recovered.Errors.Count==0&&recovered.Worked.Count==2,"full rewrite restores immediately");
            File.WriteAllText(path,first);
            reader.Read(files,now.AddSeconds(10));
            File.WriteAllText(path,first+" ");
            check(reader.Read(files,now.AddSeconds(21)).WaitingForRewrite&&reader.Read(files,now.AddSeconds(23)).WaitingForRewrite,"changes restart stability timer");
            check(reader.Read(files,now.AddDays(1)).Worked.Count==0,"rewrite cannot retain yesterday’s worked slots");
            Console.WriteLine("Passed RC4 hunter isolation, warning details, alert scope and log rewrite checks");
        }finally{File.Delete(path);}
    }
    public static async Task<int> Run(string[] args)
    {
        void Check(bool ok,string name){if(!ok)throw new Exception(name);}
        ComparisonTests.Run();
        RewriteAndAlertChecks(Check);
        var time=new DateTime(2027,1,1,12,0,0,DateTimeKind.Utc);
        var target=new Slot("EM0WWA",20,"FT8");
        var tentative=Radio.ParseDecodes("270101_115945 14.074 Rx FT8 -14 0.1 230 CQ DX EM0WWA JO90 ?",time)[target];
        Check(tentative.IsCq&&tentative.LowConfidence&&tentative.Age(time)=="15s ago","CQ and tentative status");
        var signal=tentative with {LowConfidence=false,Message="PA0ABC EM0WWA 73"};
        Check(!signal.IsCq,"direct reply is not CQ");
        var snapshot=new Snapshot([],[],1,1,[]);
        var prefs=new Settings{SoundAlerts=true};
        var alerts=new HunterAlerts();
        Check(!alerts.Scan(snapshot,prefs,time),"silent start");
        snapshot.Heard[target]=tentative;
        Check(!alerts.Scan(snapshot,prefs,time),"no tentative sound");
        snapshot.Heard[target]=signal;
        Check(alerts.Scan(snapshot,prefs,time),"new confident signal");
        Check(!alerts.Scan(snapshot,prefs,time.AddSeconds(4)),"no repeated sound");
        for(int i=1;i<=29;i++)Check(!alerts.Scan(snapshot,prefs,time.AddSeconds(10*i)),"no stale alert");
        snapshot.Heard[target]=signal with {Utc=time.AddMinutes(5)};
        Check(alerts.Scan(snapshot,prefs,time.AddMinutes(5)),"return after silence");
        var secondSlot=new Slot("SX27W",20,"FT8");
        snapshot.Heard[secondSlot]=signal with {Utc=time.AddSeconds(315)};
        snapshot.Worked.Add(secondSlot);
        Check(!alerts.Scan(snapshot,prefs,time.AddSeconds(315)),"no worked alert");
        var missing=new HashSet<LoggedContact>();
        var stations=new HashSet<string>();
        Radio.ParseLog("<CALL:6>EM0WWA<BAND:3>20m<QSO_DATE:8>20270101<STATION_CALLSIGN:0><OPERATOR:5>PD3AN<EOR>",time,null,stations,true,missing);
        Check(stations.SetEquals(["PD3AN"])&&missing.Single().Qso.Slot.Call=="EM0WWA","missing mode and blank station");
        var placed=new Placement(-5000,3500,2000,1100,true).Fit(new Avalonia.PixelRect(0,0,1920,1080),1.5);
        Check(placed==new Placement(0,0,1280,720,true),"restore visible on smaller display");
        Console.WriteLine("Passed RC3 decode, sound, ADIF and placement checks");
        const string releases="""[{"draft":true,"tag_name":"v9.0.0"},{"draft":false,"tag_name":"v0.1.0-beta.2"},{"draft":false,"tag_name":"v0.1.0-beta.10"},{"draft":false,"tag_name":"v0.1.0-beta.11/other"}]""";
        Check(Updates.Select(releases,"0.1.0-beta",null)=="v0.1.0-beta.10","ordered beta updates");
        Check(Updates.Select(releases,"0.1.0-beta","v0.1.0-beta.10")==null,"skip only latest");
        Check(Updates.Select(releases,"0.1.0-beta","v0.1.0-beta.2")=="v0.1.0-beta.10","newer after skip");
        Check(Updates.Select(releases,"0.1.0",null)==null,"no downgrade");
        const string rc="""[{"draft":false,"tag_name":"v1.0.0-rc.1"}]""";
        Check(Updates.Display("v1.0.0-rc.1")=="1.0.0 RC1","release candidate label");
        Check(Updates.Select(rc,"0.4.0-beta",null)=="v1.0.0-rc.1","beta to RC1");
        Check(Updates.Select(rc.Replace("-rc.1",""),"1.0.0-rc.1",null)=="v1.0.0","RC1 to stable");
        Check(Updates.Select(releases.Replace("beta.10","beta"),"0.1.0-beta.2",null)==null,"same release");
        Check(Updates.Select(releases.Replace("-beta.10",""),"0.1.0-beta",null)=="v0.1.0","stable after beta");
        var now=new DateTime(2027,1,1,12,0,0,DateTimeKind.Utc);
        Check(ActivatorRoster.NextCheck(now,new Settings().ActivatorChecks)==now.AddHours(1),"hourly by default");
        Check(ActivatorRoster.NextCheck(now,RosterInterval.Daily)==now.Date.AddDays(1),"daily at midnight UTC");
        Check(ActivatorRoster.NextCheck(now,RosterInterval.StartupOnly)==DateTime.MaxValue,"startup only");
        string qso="<CALL:6>EM0WWA <qso_date:8>20270101 <band:3>20m <mode:4>MFSK <submode:3>FT4 <eor>";
        var log=Radio.ParseLog("header<EOH>"+qso+qso+qso.Replace("FT4","FT2"),now);
        Check(log.Count==2 && log.Contains(new("EM0WWA",20,"FT4")),"ADIF and dedup");
        Check(!Radio.ParseLog(qso,now.AddDays(1)).Any(),"midnight UTC");
        var cfg=new Settings();
        Check(!cfg.Done(new("EM0WWA",40,"FT4"),log)&&!cfg.Done(new("EM0WWA",20,"FT8"),log),"separate slots");
        cfg.AllBandsDay=true;
        Check(cfg.Done(new("EM0WWA",40,"FT8"),log),"whole day");
        cfg.SetVisible([20,40],["FT8","CW","SSB"]);
        Check(cfg.Matches(new("EM0WWA",20,"CW"))&&!cfg.Matches(new("EM0WWA",20,"FT4"))&&!cfg.Matches(new("EM0WWA",80,"CW")),"quick filter subset");
        Check(Radio.ParseLog(qso.Replace("MFSK","SSB ").Replace("FT4","USB"),now).Contains(new("EM0WWA",20,"SSB")),"sideband mapping");
        Check(Radio.ParseLog(qso.Replace("<mode:4>MFSK <submode:3>FT4","<mode:2>CW"),now).Contains(new("EM0WWA",20,"CW")),"CW");
        var h=Radio.ParseDecodes("270101_115945 14.074 Rx FT8 -14 0.1 230 CQ WWA SP9HAN JO90\n270101_115945 14.074 Rx FT8 -14 0.1 230 CQ IR0AWW JN77\n270101_115945 14.074 Rx FT8 -13 0.1 500 EM0WWA PA0ABC 73\n270101_115500 14.074 Rx FT8 -13 0.1 500 CQ EM0WWA KO50",now);
        Check(h.Count==1 && h.ContainsKey(new("IR0AWW",20,"FT8")),"local sender, age and directed CQ");
        var sample="award_log_online_user_list_container award_log_online_user_callsign_container qrz.com/db/SX27W'> SX27W </a> award_log_online_user_band'> 40 RTTY ";
        Check(Feed.Parse(sample).Contains(new("SX27W",40,"RTTY")),"feed");
        Check(Feed.Parse(sample+sample).Count==1,"one row for multiple operators");
        Check(Feed.Parse(sample.Replace("40 RTTY","17 FT8")).Count==0,"exclude WARC");
        Check(Feed.Parse(sample.Replace("40 RTTY","80 PSK31")).Contains(new("SX27W",80,"PSK")),"PSK");
        try {Feed.Parse("no on-air data");throw new Exception("incomplete page accepted");}
        catch(InvalidDataException){}
        Check(Radio.ParseDecodes("270101_115945 14.074 Tx FT8 0 0.1 230 CQ IR0AWW JN77",now).Count==0,"ignore own transmission");
        Check(Radio.ParseDecodes("270101_115945 14.074 Rx FT8 -14 0.1 230 CQ WWA SP9HAN JO90",now).Count==0,"directed CQ hunter");
        Check(Radio.ParseDecodes("270101_115945 14.074 Rx FT8 -14 0.1 230 CQ DX EM0WWA JO90",now).Count==1,"directed CQ activator");
        Check(Radio.Teams.Count==111 && Radio.Mode("PSK31")=="PSK","roster");
        var combinations=(from call in Radio.Teams from band in Radio.Bands from mode in Radio.Modes select new Slot(call,band,mode)).ToArray();
        foreach(var byCall in new[]{true,false}){
            var groups=MonitorWindow.Grouped(combinations,byCall).ToList();
            Check(groups.Count==(byCall?Radio.Teams.Count:35) && groups.SelectMany(g=>g).ToHashSet().SetEquals(combinations),"group view coverage");
        }
        var temp=Directory.CreateTempSubdirectory("wwa-test-");
        string[] paths=["digital.adi","cw.adi","voice.adif","duplicate.adi"];
        var inputs=paths.Select(p=>new SourceFile(Path.Combine(temp.FullName,p))).ToList();
        var cache=Path.Combine(temp.FullName,"teams.json");
        var decode=new SourceFile(Path.Combine(temp.FullName,"ALL.TXT"));
        try{
            string html=$"WWA Jan-2027 $('#total_callsigns').html('{Radio.Teams.Count+1}')"+
                string.Concat(Radio.Teams.Append("T9ABC").Select(c=>$"<div class=\"wwa_teams_head_id\"><a href=\"https://www.qrz.com/db/{c}\">{c}</a></div><a href=\"https://www.qrz.com/db/X1OP\">X1OP</a>"));
            var fresh=ActivatorRoster.Parse(html,now);
            Check(fresh.Calls.Contains("T9ABC")&&!fresh.Calls.Contains("X1OP"),"team versus operator");
            Check(fresh.Save(cache)&&ActivatorRoster.Load(cache).Calls.SetEquals(fresh.Calls),"offline roster");
            foreach(var bad in new[]{html.Replace("Jan-2027","Jan-2026"),html.Replace($".html('{Radio.Teams.Count+1}')",".html('1')"),html.Replace("T9ABC","SX27W"),"offline"}){
                try{ActivatorRoster.Parse(bad,now).Save(cache);throw new Exception("bad list accepted");}
                catch(InvalidDataException){}
                Check(ActivatorRoster.Load(cache).Calls.SetEquals(fresh.Calls),"preserve roster");
            }
            var decoder=new LogReader();
            File.WriteAllText(decode.Path,"270101_115945 14.074 Rx FT8 -14 0.1 230 CQ T9ABC JO90");
            Check(decoder.Read([decode],now,Radio.Teams).Heard.Count==0 &&
                  decoder.Read([decode],now,fresh.Calls).Heard.Count==1,"refresh unchanged local decode file");
            Check((ActivatorRoster.Bundled with {CheckedUtc=now.AddDays(1)}).Save(cache),"replace roster");
            File.WriteAllText(cache,"broken");
            Check(ActivatorRoster.Load(cache).Calls.Contains("T9ABC"),"recover previous roster");
            File.WriteAllText(inputs[0].Path,qso);
            File.WriteAllText(inputs[1].Path,"<BAND:3>20M <MODE:2>CW <QSO_DATE:8:D>20270101\n<CALL:6>em0wwa <EOR>");
            File.WriteAllText(inputs[2].Path,"<mode:3>SSB <call:6>EM0WWA <freq:6>14.250 <qso_date:8>20270101 <eor>");
            File.WriteAllText(inputs[3].Path,qso);
            var read=new LogReader();
            var sampleFiles=new[]{inputs[3]};
            var probe=new LogReader();
            Check(probe.Read([],now).Logs==0,"no ADIF selected");
            foreach(var bad in new[]{"","<EOH>","text <eor>",qso.Replace("20270101","20270132")}){
                File.WriteAllText(inputs[3].Path,bad);
                var invalid=probe.Read(sampleFiles,now);
                Check(invalid.Logs==0&&invalid.Errors.Count==1,"unusable ADIF should not enable scoring");
            }
            File.WriteAllText(inputs[3].Path,qso.Replace("20270101","20261231"));
            Check(probe.Read(sampleFiles,now).Logs==1&&probe.Read(sampleFiles,now).EventLog.Count==0,"valid log with zero event points");
            File.WriteAllText(inputs[3].Path,qso+qso.Replace("20m","40m"));
            Check(probe.Read(sampleFiles,now).Worked.Count==2,"log populated");
            File.WriteAllText(inputs[3].Path,qso+"<call:6>EM0WWA");
            var incomplete=probe.Read(sampleFiles,now);
            Check(incomplete.WaitingForRewrite&&incomplete.Errors.Count==1&&incomplete.Worked.Count==2,"incomplete rewrite preserves previous calls");
            var stillIncomplete=probe.Read(sampleFiles,now.AddSeconds(12));
            Check(stillIncomplete.Logs==0&&stillIncomplete.Errors.Count==1&&stillIncomplete.Worked.Count==2,"never accept an unfinished shorter log");
            File.WriteAllText(inputs[3].Path,qso);
            var pending=probe.Read(sampleFiles,now);
            Check(pending.WaitingForRewrite&&pending.Worked.Count==2&&pending.Errors.Count==1,"shorter complete EOR retains previous contacts");
            Check(probe.Read(sampleFiles,now.AddSeconds(11)).Worked.Count==2,"no early removal");
            var settled=probe.Read(sampleFiles,now.AddSeconds(12));
            Check(settled.Logs==1&&settled.Worked.Count==1&&!settled.WaitingForRewrite&&settled.Errors.Count==0,"accept stable shorter log");
            var combined=read.Read(inputs,now);
            Check(combined.Logs==4 && combined.Worked.SetEquals([new("EM0WWA",20,"FT4"),new("EM0WWA",20,"CW"),new("EM0WWA",20,"SSB")]),"multi-logger merge");
            Score Points(Snapshot snapshot,DateTime utc,string category="Mixed",int band=0)=>
                Score.Count(snapshot.EventLog,Radio.Teams,DateOnly.FromDateTime(utc),band,category);
            Check(Points(combined,now)==new Score(17,17,3,3),"mixed points with duplicate");
            Check(Points(combined,now,"DIGI",20).Total==2 && Points(combined,now,"SSB").Total==5 &&
                Points(combined,now,"CW").Total==10 && Points(combined,now,"Mixed",40).Total==0,"category and band scores");
            Check(read.Read(inputs,now.AddDays(1)).Worked.Count==0,"cached log rollover");
            File.AppendAllText(inputs[0].Path,qso.Replace("20270101","20270102"));
            Check(read.Read(inputs,now.AddDays(1)).Worked.Count==1,"log changes");
            Check(Points(read.Read(inputs,now),now).Total==17,"ignore future records");
            Check(Points(read.Read(inputs,now.AddDays(1)),now.AddDays(1))==new Score(2,19,1,4),"midnight score rollover");
            var mine="<STATION_CALLSIGN:5>ab1cd "+qso;
            File.WriteAllText(inputs[0].Path,mine+mine.Replace("EM0WWA","PA0ABC")+mine.Replace("20270101","20260101"));
            var single=read.Read([inputs[0]],now);
            Check(single.Hunter=="AB1CD"&&Points(single,now).Total==2,"identify hunter and exclude non-activators and last year");
            File.AppendAllText(inputs[0].Path,"<operator:5>xy1zz "+qso.Replace("20m","40m"));
            var multi=read.Read([inputs[0]],now);
            var other=read.Read([inputs[0]],now,null,"XY1ZZ");
            Check(multi.PickHunter&&multi.Worked.Count==0&&other.Worked.SetEquals([new Slot("EM0WWA",40,"FT4")])&&
                Points(other,now).Total==2,"separate hunter identities from the same cached file");
            Console.WriteLine("Passed score filters, UTC dates, activator checks, duplicate logs and hunter switching");
        }finally{
            foreach(var input in inputs)File.Delete(input.Path);
            File.Delete(cache);File.Delete(cache+".previous");File.Delete(decode.Path);
            temp.Delete();
        }
        const string common="[MultiSettings]\nOther\\Common\\HideB4=true\n[Configuration]\nTwoDays=false\n[Common]\nHideToday=true\nHideB4=false";
        Check(!ConfigCheck.Inspect(common).NeedsReview,"today only and inactive profile");
        Check(ConfigCheck.Inspect(common.Replace("TwoDays=false","TwoDays=true")).NeedsReview,"two-day block");
        Check(ConfigCheck.Inspect(common.Replace("HideB4=false","HideB4=true")).NeedsReview,"prior band block");
        Check(ConfigCheck.Inspect("[General]\n").NeedsReview,"incomplete settings");
        var unknown=ConfigCheck.Inspect(common+"\nUnifiedDecodeRules=invalid");
        Check(unknown.NeedsReview&&!unknown.Findings.Any(s=>s.Contains("resets at")),"unknown unified filters override stale legacy flags");
        foreach(var file in ConfigCheck.Discover([]).Where(f=>!Path.GetFileName(f).Contains(" - "))){
            var report=ConfigCheck.Read(file);
            Console.WriteLine(Path.GetFileName(file)+" | "+report.Verdict+" | "+string.Join(" ",report.Findings));
        }
        if(args.Contains("--stress")){WsHighlightTests.Run();await Stress.Run();}
        var files=Radio.Discover().ToList();
        var local=new LogReader().Read(files,DateTime.UtcNow);
        Console.WriteLine($"Passed. Logs {local.Logs}, decode files {local.Decoders}, slots today {local.Worked.Count}, errors {local.Errors.Count}");
        if(args.Contains("--online")){
            var roster=await ActivatorRoster.Fetch();
            Console.WriteLine($"HamAward teams: {roster.Calls.Count}, added: {string.Join(",",roster.Calls.Except(Radio.Teams))}, missing: {string.Join(",",Radio.Teams.Except(roster.Calls))}");
            var live=await Feed.Fetch();
            Console.WriteLine($"OnAir: {live.Count} slots, {live.Select(s=>s.Call).Distinct().Count()} stations, {live.Except(local.Worked).Count()} available");
            if(live.Count==0)return 2;
        }
        return 0;
    }
}
