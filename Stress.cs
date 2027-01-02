using System.Text.Json;

namespace Wwa;

static class Stress
{
    internal static async Task Run()
    {
        var folder=Directory.CreateTempSubdirectory("wwa-stress-");
        string path=Path.Combine(folder.FullName,"test.adi"), prefs=Path.Combine(folder.FullName,"prefs.json");
        var files=new[]{new SourceFile(path)};
        var reader=new LogReader();
        var now=new DateTime(2027,1,1,23,59,59,DateTimeKind.Utc);
        string Record(int n)=>$"<call:5>T{n:D4} <mode:3>FT8 <band:3>20m <qso_date:8>20270101 <eor>\n";
        int failures=0;
        void Expect(bool ok,string name){
            Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)failures++;
        }
        try{
            int failedSaves=0;
            Parallel.For(0,160,new ParallelOptions{MaxDegreeOfParallelism=6},i=>{
                if(!new Settings{Light=i%2==0}.Save(prefs))Interlocked.Increment(ref failedSaves);
            });
            Expect(failedSaves==0 && JsonSerializer.Deserialize<Settings>(File.ReadAllText(prefs))!=null,
                $"160 overlapping preference saves ({failedSaves} failed)");
            File.WriteAllText(path,Record(0));
            reader.Read(files,now);
            File.Move(path,path+".old");
            var unavailable=reader.Read(files,now);
            Expect(unavailable.Worked.Count==1 && unavailable.Errors.Count==1,"preserve today's known contact during file rotation with warning");
            Expect(reader.Read(files,now.AddSeconds(1)).Worked.Count==0,"no carryover during missing file");
            File.Move(path+".old",path);
            var recovered=reader.Read(files,now);
            Expect(recovered.Errors.Count==0 && recovered.Worked.Count==1,"recovery after file rotation");
            File.AppendAllText(path,Record(1).Split("<eor>")[0]);
            Expect(reader.Read(files,now).Worked.Count==1,"half-written QSO excluded");
            File.AppendAllText(path,"<eor>\n");
            Expect(reader.Read(files,now).Worked.Count==2,"finished QSO picked up");
            var writer=Task.Run(async ()=>{
                using var output=new FileStream(path,FileMode.Append,FileAccess.Write,FileShare.ReadWrite);
                using var text=new StreamWriter(output);
                for(int i=2;i<202;i++){
                    var row=Record(i);
                    text.Write(row[..^6]);text.Flush();
                    if(i%3==0)await Task.Delay(1);
                    text.Write(row[^6..]);text.Flush();
                }
            });
            int scans=0,last=2,regressions=0;
            do {
                var current=reader.Read(files,now);
                if(current.Worked.Count<last || current.Errors.Count>0)regressions++;
                last=current.Worked.Count;scans++;
                await Task.Delay(1);
            }while(!writer.IsCompleted);
            await writer;
            Expect(regressions==0 && reader.Read(files,now).Worked.Count==202,$"200 split appends during {scans} scans");
            Expect(reader.Read([new SourceFile(path,false)],now).Worked.Count==0,"disabled file excluded");
            Expect(reader.Read(files,now.AddSeconds(1)).Worked.Count==0,"midnight with 202 prior contacts");
            var cfg=new Settings();
            bool consistent=true;
            for(int i=0;i<1000;i++){
                cfg.SetVisible([20,40],["FT4","CW"]);
                cfg.SetVisible([10],["SSB"]);
                if(cfg.Matches(new("N1W",20,"FT4")) || !cfg.Matches(new("N1W",10,"SSB")))consistent=false;
            }
            Expect(consistent,"2,000 filter subset changes");
            using(var log=new StreamWriter(path,false)){
                for(int i=0;i<100_000;i++)log.Write(Record(i%1000));
            }
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var large=reader.Read(files,now);
            long loadMs=watch.ElapsedMilliseconds;
            watch.Restart();
            for(int i=0;i<25;i++)large=reader.Read(files,now);
            var cachedMs=watch.ElapsedMilliseconds;
            File.AppendAllText(path,Record(1001));
            watch.Restart();
            var appended=reader.Read(files,now);
            Expect(large.Worked.Count==1000 && appended.Worked.Count==1001 && appended.Errors.Count==0,
                $"100,000 records in {loadMs} ms, 25 cached reads in {cachedMs} ms, append in {watch.ElapsedMilliseconds} ms");
            if(failures!=0)throw new Exception($"{failures} checks failed");
        }finally{
            foreach(var file in folder.GetFiles())file.Delete();
            folder.Delete();
        }
    }
}
