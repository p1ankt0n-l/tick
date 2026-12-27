using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Forms=System.Windows.Forms;

// Users opt into a directory managed by their own sync provider. Only task
// data travels. Machine settings, paths and executable files remain local.
internal sealed class Replica {
    internal string Head;
    internal Db Incoming;
    internal bool Conflict;
    internal static string Fingerprint(string text){
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");
    }
    internal static string ReadFile(string path){
        if(new FileInfo(path).Length>128L*1024*1024)throw new InvalidDataException("文件过大");
        return File.ReadAllText(path,new UTF8Encoding(false,true));
    }
    internal static Replica Exchange(string folder,Db snapshot,string previous,bool push=false){
        if(!Directory.Exists(folder))throw new IOException("同步目录不可用");
        var path=Path.Combine(folder,"Tick-v3.json");
        var local=Store.Encode(snapshot);
        var localId=Fingerprint(local);
        var result=new Replica();
        var exists=File.Exists(path);
        if(!exists&&previous!="")throw new IOException("共享文件暂时不可用");
        if(exists){
            string raw=ReadFile(path);
            result.Head=Fingerprint(raw);
            if(result.Head==localId)return result;
            if(result.Head!=previous){
                result.Incoming=Store.Decode(raw);
                result.Conflict=localId!=previous||push;
                return result;
            }
        }
        // Validate the version under the lock again before publishing. File
        // providers that cannot lock or atomically replace leave the old file intact.
        var tmp=Path.Combine(folder,".tick-"+Guid.NewGuid().ToString("N")+".tmp");
        var gate=Path.Combine(folder,".tick-write.lock");
        using(var file=new FileStream(gate,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            if(File.Exists(path)!=exists||exists&&Fingerprint(ReadFile(path))!=result.Head)
                throw new IOException("共享版本已变化");
            try{
                File.WriteAllText(tmp,local,new UTF8Encoding(false));
                if(exists){
                    string backup=push?Path.Combine(folder,"Tick-conflict-"+DateTime.UtcNow.Ticks+".json"):null;
                    File.Replace(tmp,path,backup,true);
                }else File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        result.Head=localId;
        return result;
    }
}

public partial class Home {
    bool syncing,needsDecision;
    bool CanReceive(bool manual){
        return IsLoaded&&sorting==null&&(manual?options!=null&&holds==1:holds==0&&quick==null);
    }
    string syncStatus;
    DateTime nextSync;
    void SyncChanged(){
        if(!String.IsNullOrEmpty(prefs.SyncFolder))nextSync=DateTime.UtcNow.AddSeconds(3);
    }
    void PollSync(){
        if(!String.IsNullOrEmpty(prefs.SyncFolder)&&!syncing&&!needsDecision&&holds==0&&quick==null&&sorting==null&&DateTime.UtcNow>=nextSync)
            ExchangeData(false);
    }
    Button SyncPicker(){
        Button pick=null;
        pick=Cmd(syncing?"同步中…":String.IsNullOrEmpty(prefs.SyncFolder)?"选择文件夹":"管理同步",()=>{
            if(String.IsNullOrEmpty(prefs.SyncFolder)){ChooseFolder();return;}
            var menu=MenuShell();
            AddMenu(menu,"立即同步",()=>ExchangeData(true));
            AddMenu(menu,"更换文件夹",ChooseFolder);
            AddMenu(menu,"关闭同步",()=>{
                prefs.SyncFolder=prefs.SyncHead="";syncStatus=null;SavePrefs();BuildSettings();
            });
            Pop(menu,pick);
        },"down",sky,selected,13,31,10);
        pick.IsEnabled=!syncing;
        if(!String.IsNullOrEmpty(prefs.SyncFolder))pick.ToolTip=prefs.SyncFolder;
        return pick;
    }
    void ChooseFolder(){
        using(var d=new Forms.FolderBrowserDialog{Description="选择两台设备共用的私人同步文件夹"}){
            if(d.ShowDialog()!=Forms.DialogResult.OK)return;
            if(!Ask(options,"启用文件夹同步","将任务、进展和随记以明文 Tick-v3.json 保存到下方文件夹。拥有访问权限的人都能阅读。请仅使用私人目录。\n"+d.SelectedPath))return;
            prefs.SyncFolder=d.SelectedPath;prefs.SyncHead="";SavePrefs();ExchangeData(true);
        }
    }
    async void ExchangeData(bool manual){
        if(syncing||revision==null)return;
        syncing=true;needsDecision=false;
        var folder=prefs.SyncFolder;
        var head=prefs.SyncHead??"";
        var source=revision;
        int before=changes;
        if(manual&&options!=null)BuildSettings();
        try{
            var result=await Task.Run(()=>Replica.Exchange(folder,source,head));
            if(!IsLoaded||prefs.SyncFolder!=folder)return;
            if(result.Incoming!=null){
                if(before!=changes||!CanReceive(manual)){syncStatus="有新数据，稍后同步";return;}
                if(result.Conflict){
                    syncStatus="两端都有修改 · 请点立即同步";needsDecision=true;
                    if(!manual||options==null){Flash("同步冲突，请到设置处理");return;}
                    int use=ResolveSync(result.Incoming);
                    if(use==0)return;
                    needsDecision=false;
                    if(use==1){
                        result=await Task.Run(()=>Replica.Exchange(folder,source,result.Head,true));
                        if(result.Conflict){syncStatus="文件又有变化，请重新同步";return;}
                    }
                }
                if(result.Incoming!=null){
                    await Task.Run(()=>BackupCurrent(source,!manual));
                    if(before!=changes||!CanReceive(manual)){syncStatus="更新已暂停，稍后同步";return;}
                    RestoreData(result.Incoming);
                }
            }
            prefs.SyncHead=result.Head;SavePrefs();
            syncStatus="上次同步 "+DateTime.Now.ToString("HH:mm:ss");
        }catch(Exception e){syncStatus=EdShort("同步暂停 · "+e.Message,22);}
        finally{
            syncing=false;nextSync=DateTime.UtcNow.AddSeconds(changes!=before?5:60);
            if(options!=null)BuildSettings();
        }
    }
    int ResolveSync(Db remote){
        var w=Sheet(options,"选择要保留的数据",440,245);
        int choice=0;
        var label=Para("两端都有更改。本机 "+db.tasks.Count+" 项，共享文件 "+remote.tasks.Count+" 项。整份替换前会备份被替换的版本。取消后暂停本次同步。",14,second);
        var buttons=Row(Cmd("取消",w.Close),Space(6),Cmd("保留本机",()=>{choice=1;w.Close();},null,sky),Space(8),
            Primary("使用共享文件",()=>{choice=2;w.Close();}));
        w.Content=Box(Col(label,SpaceV(18),buttons),null,0,20,16);
        Dialogue(w);return choice;
    }
    static void BackupCurrent(Db source,bool automatic=false){
        string file=App.FileAt(automatic?"before-sync.json":"before-restore-"+DateTime.UtcNow.Ticks+".json");
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,Store.Encode(source));
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    void RestoreData(Db next){
        next.EnsureDefaultProject();
        if(reminderWindow!=null)reminderWindow.Close();
        db=next;filter=query="";project=db.defaultProject;historyMode=false;
        SaveRefresh();
    }
    void Recovery(){
        var menu=MenuShell();
        var files=Directory.EnumerateFiles(App.Root,"before-*.json")
            .Concat(new[]{App.FileAt("tasks.previous.json")}.Where(File.Exists));
        var backups=App.FileAt("backups");
        if(Directory.Exists(backups))files=files.Concat(Directory.EnumerateFiles(backups,"????????.json"));
        foreach(string path in files.OrderByDescending(File.GetLastWriteTime).Take(40)){
            var file=path;
            AddMenu(menu,File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm:ss")+" · "+Path.GetFileName(file).Split('.')[0],
                ()=>RestoreBackup(file));
        }
        if(menu.Items.Count==0){SettingsMessage("暂无可用备份");return;}
        Pop(menu,settingsStatus);
    }
    async void RestoreBackup(string file){
        var previous=revision;
        try{
            var data=await Task.Run(()=>Store.Decode(Replica.ReadFile(file)));
            if(options==null||previous!=revision||!Ask(options,"恢复备份","将用备份中的 "+data.tasks.Count+" 项任务替换当前数据。恢复前会自动备份当前内容。"))return;
            await Task.Run(()=>BackupCurrent(previous));
            if(previous!=revision||options==null)return;
            RestoreData(data);BuildSettings();SettingsMessage("已恢复备份");
        }catch(Exception e){SettingsMessage(EdShort(e.Message,24));}
    }
}
