// Compiled instead of NativeCheck.cs in an isolated CHECK build by benchmark.ps1.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
public partial class Home {
    async void RunChecks(){
        var output=App.FileAt("result.txt");
        try{
            await Task.Delay(200);
            dock.Enabled=false;
            db=new Db();
            db.EnsureDefaultProject();
            string past=Key(DateTime.Today.AddDays(-2));
            for(int i=0;i<5000;i++)db.tasks.Add(new Todo{
                p=db.defaultProject, name="测试记录 "+i, done=i<80?"":past, plan=i<80?today:past
            });
            SaveRefresh(); UpdateLayout(); store.Flush();
            var task=db.tasks[0];
            Action<string,Action> measure=(name,action)=>{
                var samples=new double[41];
                for(int i=-5;i<samples.Length;i++){
                    var clock=Stopwatch.StartNew();
                    action(); UpdateLayout(); clock.Stop();
                    if(i>=0)samples[i]=clock.Elapsed.TotalMilliseconds;
                }
                Array.Sort(samples);
                File.AppendAllText(output,String.Format("{0} median={1:F4} p95={2:F4} ms\r\n",name,samples[20],samples[38]));
                store.Flush();
            };
            measure("toggle",()=>{if(!ToggleTask(task,this))throw new Exception("toggle failed");});
            measure("repaint",RepaintList);
            measure("one-row-repaint",()=>{task.star=!task.star;RepaintList();});
            if(store.Load().tasks[0].done!=task.done)throw new Exception("save failed");
            File.AppendAllText(output,"PASS\r\n");
        }catch(Exception e){File.AppendAllText(output,e.ToString());}
        finally{Close();}
    }
}
