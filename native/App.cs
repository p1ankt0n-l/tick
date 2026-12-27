using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
[assembly:AssemblyVersion("3.0.0.0")]
[assembly:AssemblyProduct("Tick")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:AssemblyTitle("Tick")]
[assembly:AssemblyDescription("Tick · 桌面待办")]
public class Prefs {
    public bool Dark=true,Pin=true,AutoDock=true,AutoUpdate=true;
    public int TaskSize=15;
    public int QuickAdd=0;
    public int ReminderMinutes=15;
    public double X=double.NaN,Y=double.NaN,W=284,H=339;
    public string Side="",LastProject="",SyncFolder="",SyncHead="";
    public bool FocusMode,ProjectDots,ShowProgress=true;
    public int ArchiveDays=30;
    public Dictionary<string,BranchGraph.Camera> Views=new Dictionary<string,BranchGraph.Camera>();
}
public static class App {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string message);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    internal static int ShowMessage=RegisterWindowMessage("Daybranch.Show.Main.359751");
    internal static string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Daybranch");
    public static string FileAt(string name){return Path.Combine(Root,name);}
    [STAThread] public static void Main(){
        AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges",false);
        var tag=@"Local\Daybranch.v1.359751";
#if CHECK
        Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"native-test-"+Process.GetCurrentProcess().Id);
        tag+=".wpfqa";
#endif
        bool first;
        bool restart=false;
        using(var mutex=new Mutex(true,tag,out first)){
            if(!first){PostMessage(new IntPtr(0xffff),ShowMessage,IntPtr.Zero,IntPtr.Zero);return;}
            try{
                Directory.CreateDirectory(Root);
                var app=new Application();
                app.ShutdownMode=ShutdownMode.OnMainWindowClose;
                app.DispatcherUnhandledException+=(s,e)=>{
#if CHECK
                    Fail(e.Exception);Environment.Exit(2);
#else
                    e.Handled=true;
                    MessageBox.Show("未能完成本次操作。\n"+e.Exception.Message,"Tick",MessageBoxButton.OK,MessageBoxImage.Warning);
#endif
                };
                using(var store=new Store(Root)){
                    var w=new Home(store);app.MainWindow=w;
                    app.Run(w);
                    restart=w.RestartForUpdate;
                }
            }catch(Exception ex){Fail(ex);}
        }
        // Release the single-instance mutex before launching the replacement.
        if(restart){
            try{Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location){UseShellExecute=false});}
            catch(Exception ex){MessageBox.Show("更新已安装，请重新打开 Tick。\n"+ex.Message,"Tick");}
        }
    }
    static void Fail(Exception ex){
#if CHECK
        File.WriteAllText(FileAt("error.txt"),ex.ToString());
#else
        MessageBox.Show("Tick 无法启动。\n"+ex.Message,"Tick",MessageBoxButton.OK,MessageBoxImage.Warning);
#endif
    }
}
public partial class Home : Window {
    Prefs prefs=new Prefs();
    readonly Store store;
    Db db;
    EdgeDock dock;
    int holds;
    string today=Key(DateTime.Today);
    Dictionary<string,Todo> index;
    readonly DispatcherTimer periodic=new DispatcherTimer();
    readonly DispatcherTimer hintClock=new DispatcherTimer();
    Forms.NotifyIcon tray;
    string hint="";
    const string runKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Exe {get{return Assembly.GetExecutingAssembly().Location;}}
    static string Key(DateTime d){return d.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);}
    internal Home(Store storage){
        store=storage;db=storage.Load();
        var source=App.FileAt("tasks.json");
        var backup=App.FileAt("before-v3.json");
        if(File.Exists(source)&&!File.Exists(backup))File.Copy(source,backup);
        bool migrated=db.EnsureDefaultProject();
        if(DailyTasks.Roll(db,today)||migrated)store.Save(db);
        LoadPrefs();
        prefs.Views=prefs.Views??new Dictionary<string,BranchGraph.Camera>();
        PreviewKeyDown+=UndoKey;
        prefs.TaskSize=Math.Max(12,Math.Min(20,prefs.TaskSize));
        if(prefs.ReminderMinutes<Todo.ReminderOff||prefs.ReminderMinutes>Todo.MaxLead)prefs.ReminderMinutes=15;
        Title="Tick";FontFamily=Face;FontSize=BodySize;
        ShowInTaskbar=false;
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=System.Windows.Media.Brushes.Transparent;
        ResizeMode=ResizeMode.NoResize;UseLayoutRounding=true;SnapsToDevicePixels=true;
        SetTypeRendering(this);
        MinWidth=262;MinHeight=190;Width=Math.Max(MinWidth,Math.Min(800,prefs.W));Height=Math.Max(215,Math.Min(SystemParameters.WorkArea.Height,prefs.H));
        Topmost=prefs.Pin;
        var r=SystemParameters.WorkArea;
        Left=Double.IsNaN(prefs.X)?r.Right-Width-30:prefs.X;
        base.Top=Double.IsNaN(prefs.Y)?r.Top+54:prefs.Y;
        WindowStartupLocation=WindowStartupLocation.Manual;
#if CHECK
        Topmost=false;Opacity=0;
#endif
        Index();RememberInitial();Palette();Build();
        SourceInitialized+=(s,e)=>{
            mainHandle=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(mainHandle).AddHook(Receive);
            dock=new EdgeDock(this);
        };
        Loaded+=(s,e)=>{
            Place();
            dock.Enabled=prefs.AutoDock;
            if(prefs.AutoDock&&(prefs.Side=="left"||prefs.Side=="right"))dock.DockTo(prefs.Side);
            if(dock.Side!=""&&!Topmost){Topmost=prefs.Pin=true;Build();}
#if CHECK
            RunChecks();
#else
            InstallTray();
            InstallQuick();
            CheckReminders(DateTime.Now);
            if(store.Recovered)Flash("已从最近的备份恢复");
#endif
        };
        periodic.Interval=TimeSpan.FromSeconds(5);
        periodic.Tick+=(s,e)=>{
#if !CHECK
            PollSync();
            if(prefs.AutoUpdate&&DateTime.UtcNow>=nextCheck)CheckUpdates(false);
#endif
            if(store.LastError!=null&&hint=="")Flash("保存失败，请检查磁盘空间");
            if(today!=Key(DateTime.Today)){
                today=Key(DateTime.Today);
                if(DailyTasks.Roll(db,today))SaveState(false);
                Index();RepaintList();RefreshWork();
            }
#if !CHECK
            CheckReminders(DateTime.Now);
#endif
        };
        periodic.Start();
        hintClock.Interval=TimeSpan.FromSeconds(2.25);
        hintClock.Tick+=(s,e)=>{hintClock.Stop();hint="";if(hintLayer!=null)hintLayer.Visibility=Visibility.Collapsed;};
        Closing+=(s,e)=>{
            try{store.Flush();}
            catch(Exception error){if(!Ask(this,"保存失败","无法写入最新数据，仍要退出吗？\n"+error.Message)){e.Cancel=true;return;}}
            SavePrefs();UnbindQuick();
        };
        Closed+=(s,e)=>{
            periodic.Stop();hintClock.Stop();
            if(dock!=null)dock.Dispose();
            if(trayPopup!=null)trayPopup.Close();
            if(reminderWindow!=null)reminderWindow.Close();
            if(tray!=null){tray.Visible=false;tray.Dispose();}
            if(trayArt!=null)trayArt.Dispose();
        };
    }
    void Place(){
        var ct=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
        var box=new System.Drawing.Rectangle((int)(Left*ct.M11),(int)(base.Top*ct.M22),(int)(Width*ct.M11),(int)(Height*ct.M22));
        var r=Forms.Screen.FromRectangle(box).WorkingArea;
        Left=Math.Max(r.Left/ct.M11,Math.Min(Left,r.Right/ct.M11-Width));
        base.Top=Math.Max(r.Top/ct.M22,Math.Min(base.Top,r.Bottom/ct.M22-Height));
    }
    IntPtr Receive(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==QuickMessage&&registration!=0&&w.ToInt32()==registration){
            handled=true;Dispatcher.BeginInvoke(new Action(QuickAdd),DispatcherPriority.Input);
        }else if(msg==App.ShowMessage){
            Dispatcher.BeginInvoke(new Action(Wake));handled=true;
        }return IntPtr.Zero;
    }
    void Wake(){
        if(!IsVisible)Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        if(folded)Fold();dock.Reveal();
        if(holds>0){foreach(Window w in OwnedWindows)if(w.IsVisible)w.Activate();}
        else Activate();
    }
    void Flash(string text){
        hint=text;
        if(hintLayer==null)return;
        var t=Txt(text,12,ink);t.TextAlignment=TextAlignment.Center;
        hintLayer.Child=t;hintLayer.Visibility=Visibility.Visible;
        hintClock.Stop();hintClock.Start();
    }
    void Hold(int delta){
        holds=Math.Max(0,holds+delta);if(dock!=null)dock.Suspended=holds>0;
    }
    void LoadPrefs(){
        try{
            if(File.Exists(App.FileAt("native.json"))){
                prefs=new JavaScriptSerializer().Deserialize<Prefs>(File.ReadAllText(App.FileAt("native.json")))??new Prefs();
            }else if(File.Exists(App.FileAt("window.json"))){
                int[] old=new JavaScriptSerializer().Deserialize<int[]>(File.ReadAllText(App.FileAt("window.json")));
                if(old.Length>=9){
                    using(var g=System.Drawing.Graphics.FromHwnd(IntPtr.Zero)){
                        prefs.X=old[4]*96.0/g.DpiX;prefs.Y=old[5]*96.0/g.DpiY;
                    }
                    prefs.Pin=old[8]==1;
                }
            }
        }catch{prefs=new Prefs();}
    }
    void SavePrefs(){
        if(dock==null||!IsLoaded)return;
        var bounds=dock.NormalBounds;
        prefs.X=bounds.X;prefs.Y=bounds.Y;prefs.W=bounds.Width;prefs.H=folded?unfoldHeight:bounds.Height;
        prefs.Side=dock.Side;prefs.AutoDock=dock.Enabled;
        try{File.WriteAllText(App.FileAt("native.json"),new JavaScriptSerializer().Serialize(prefs));}
        catch{Flash("无法保存窗口设置");}
    }
    void Index(){
        dayRowsDirty=true;locatedTask=null;
        index=new Dictionary<string,Todo>(db.tasks.Count);
        childrenById.Clear();
        projectById.Clear();
        foreach(var p in db.projects)projectById[p.id]=p;
        foreach(var t in db.tasks){
            index[t.id]=t;
            if(t.prev=="")continue;
            foreach(var parent in t.Parents()){
                List<Todo> next;
                if(!childrenById.TryGetValue(parent,out next))childrenById[parent]=next=new List<Todo>();
                next.Add(t);
            }
        }
        ArrangeSteps();
    }
    void SaveRefresh(string focusNode=null){
        DailyTasks.Roll(db,Key(DateTime.Today));Index();SaveState();RepaintList();RefreshWork(focusNode);
        if(focusNode!=null)RevealTask(focusNode);
    }
    bool Startup(){
        using(var run=Registry.CurrentUser.OpenSubKey(runKey))return run!=null&&String.Equals(run.GetValue("Daybranch") as string,"\""+Exe+"\" --compact",StringComparison.OrdinalIgnoreCase);
    }
    void SwitchStartup(){
        var start=!Startup();
        using(var k=Registry.CurrentUser.CreateSubKey(runKey)){
            if(start)k.SetValue("Daybranch","\""+Exe+"\" --compact");else k.DeleteValue("Daybranch",false);
        }
        Flash(start?"已开启登录时启动":"已关闭登录时启动");
    }
    void Export(Window owner){
        var d=new Microsoft.Win32.SaveFileDialog{FileName="Tick 备份-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".json",Filter="Tick 备份|*.json"};
        Hold(1);try{if(d.ShowDialog(owner)==true){File.WriteAllText(d.FileName,Store.Encode(db));SettingsMessage("已导出备份");}}finally{Hold(-1);}
    }
    void Import(Window owner){
        Hold(1);
        try{
            var file=new Microsoft.Win32.OpenFileDialog{Filter="Tick 备份|*.json"};
            if(file.ShowDialog(owner)!=true)return;
            var next=Store.Decode(File.ReadAllText(file.FileName));
            if(!Ask(owner,"恢复备份","所选备份有 "+next.tasks.Count+" 条任务。当前数据会另存一份，再由备份替换。是否继续？"))return;
            File.WriteAllText(App.FileAt("before-import-"+DateTime.Now.Ticks+".json"),Store.Encode(db));
            next.EnsureDefaultProject();
            db=next;project=filter="";SaveRefresh();
            if(options!=null)BuildSettings();
            SettingsMessage("已导入备份");
        }finally{Hold(-1);}
    }
}
