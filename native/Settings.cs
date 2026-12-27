using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

public partial class Home : Window
{
    Window options;
    TextBlock settingsStatus;
    ScrollViewer settingsScroll;
    static readonly Version runningVersion=Assembly.GetExecutingAssembly().GetName().Version;
    DateTime nextCheck=DateTime.UtcNow.AddSeconds(8);
    bool checking;
    string updateMessage="";
    Version installed;
    internal bool RestartForUpdate;

    void OpenSettings(){OpenSettingsAt(null);}
    void OpenSettingsAt(Point? anchor){
        if(options!=null){options.Activate();return;}
        options=Sheet(this,"设置",454,780);
        if(anchor.HasValue)Near(options,anchor.Value);
        options.Tag="settings";
        try{
            BuildSettings();
            Dialogue(options);
        }finally{
            options=null;settingsStatus=null;settingsScroll=null;
        }
    }
    void SettingsMessage(string text){
        if(settingsStatus!=null)settingsStatus.Text=text;
        else Flash(text);
    }
    void Configure(Action apply){
        try{
            apply();
            Build();
            SavePrefs();
            BuildSettings();
        }catch(Exception error){
            MessageBox.Show(options,error.Message,"Tick · 设置",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }
    Button Switch(string title,bool value,Action action,bool setting=true){
        var dot=new Ellipse{Width=14,Height=14,Fill=Brushes.White,VerticalAlignment=VerticalAlignment.Center,
            HorizontalAlignment=value?HorizontalAlignment.Right:HorizontalAlignment.Left};
        var track=Box(dot,value?blue:Paint(prefs.Dark?"#47515F":"#B7C2D0"),10,3,3);
        track.Width=34;track.Height=20;
        var b=Hit(track,()=>{if(setting)Configure(action);else action();},"",32,null,Brushes.Transparent);
        b.MouseEnter+=(s,e)=>track.Opacity=.84;
        b.MouseLeave+=(s,e)=>track.Opacity=1;
        b.Width=38;
        AutomationProperties.SetName(b,title);AutomationProperties.SetHelpText(b,value?"开启":"关闭");
        return b;
    }
    Button SideChoice(string name,string key){
        bool on=dock.Side==key;
        var b=Cmd(name,()=>{if(!on)Configure(()=>SetDockSide(key));},null,on?sky:second,on?selected:null,12,27,11);
        AutomationProperties.SetHelpText(b,on?"已选中":"");return b;
    }

    // Both previews always show their target palette, independently of the
    // current theme. Their outline and selector follow the live application.
    Button ThemeChoice(bool dark){
        bool on=prefs.Dark==dark;
        string label=dark?"深色":"浅色";
        var previewBg=Paint(dark?DarkPaper:"#FFFFFF");
        var outline=Paint(dark?"#38404C":"#CBD4DF");
        var line=Paint(dark?"#AAB7C8":"#7F8A99");
        var title=Box(null,dark?Brushes.White:Paint("#333B46"),2);
        title.Width=24;title.Height=4;
        var check=Box(Glyph("check",8,Brushes.White),blue,5);
        check.Width=check.Height=9;
        var empty=new Ellipse{Width=9,Height=9,Stroke=line,StrokeThickness=1};
        var first=Box(null,outline,2);first.Width=35;first.Height=3;
        var secondLine=Box(null,line,2);secondLine.Width=47;secondLine.Height=3;
        var preview=Box(Col(Line(title,Glyph(dark?"moon":"sun",10,line)),
            SpaceV(4),Row(check,Space(6),first),SpaceV(4),Row(empty,Space(6),secondLine)),previewBg,7,8,6);
        preview.Width=82;preview.Height=50;preview.BorderBrush=outline;preview.BorderThickness=new Thickness(1);
        var mark=Box(on?Glyph("check",12,Brushes.White):null,on?blue:null,9);
        mark.Width=mark.Height=16;mark.VerticalAlignment=VerticalAlignment.Center;
        if(!on){mark.BorderThickness=new Thickness(1);mark.BorderBrush=ring;}
        var caption=Txt(label,14,on?sky:ink,true);caption.Margin=T(12);
        var body=Box(Line(preview,mark,caption),on?selected:soft,11,11,9);
        body.BorderBrush=on?blue:edge;body.BorderThickness=new Thickness(1);
        var button=Hit(body,()=>{if(!on)Configure(()=>{prefs.Dark=dark;Palette();});},"",70,null,Brushes.Transparent);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        button.MouseEnter+=(s,e)=>body.BorderBrush=sky;
        button.MouseLeave+=(s,e)=>body.BorderBrush=on?blue:edge;
        AutomationProperties.SetName(button,label);
        AutomationProperties.SetHelpText(button,on?"已选中":"");
        return button;
    }
    FrameworkElement SettingIcon(string data){
        var path=new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Stroke=second,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeThickness=1.6};
        var field=new Grid{Width=24,Height=24};
        field.Children.Add(path);
        return new Viewbox{Width=17,Height=17,Child=field};
    }
    FrameworkElement SettingRow(string title,FrameworkElement symbol,UIElement control,string help=""){
        var left=Col(Txt(title,13.5,ink));
        if(help!=""){
            var info=Txt(help,12,quiet);info.Margin=Top(3);left.Children.Add(info);
        }
        left.VerticalAlignment=VerticalAlignment.Center;
        symbol.VerticalAlignment=VerticalAlignment.Center;
        symbol.Margin=new Thickness(1,0,11,0);
        var panel=Line(symbol,control,left);
        panel.Height=help==""?43:56;
        return panel;
    }
    FrameworkElement SettingRule(){
        var separator=Hairline();
        separator.Margin=T(0,10);return separator;
    }
    void SetDockSide(string side){
        if(side==""){
            var previous=dock.Side;
            if(previous=="")return;
            Left+=previous=="left"?34:-34;
            Place();dock.DragEnded();
        }else{
            dock.DockTo(side);
            Topmost=prefs.Pin=true;
        }
    }
    void SetDefaultProject(string id){
        if(id==db.defaultProject||!db.projects.Exists(p=>p.id==id))return;
        db.defaultProject=id;
        SaveRefresh();BuildSettings();
        SettingsMessage("新任务将使用所选项目");
    }
    Button DefaultProjectPicker(){
        Button picker=null;
        string label=ProjectName(db.defaultProject);
        picker=Cmd(EdShort(label,12),()=>{
            var menu=MenuShell();
            ProjectChoices(menu,db.defaultProject,SetDefaultProject,()=>ProjectEditor(null,makeDefault:true));
            Pop(menu,picker);
        },"down",sky,selected,13,31,10);
        picker.ToolTip=label;
        AutomationProperties.SetName(picker,"默认项目");
        return picker;
    }
    void ShowUpdateStatus(string message){
        updateMessage=message;
        if(options!=null)BuildSettings();
    }
    async void CheckUpdates(bool manual){
        if(checking||installed!=null)return;
        checking=true;
        nextCheck=DateTime.UtcNow.AddHours(12);
        ShowUpdateStatus("正在检查更新…");
        try{
            var release=await Task.Run(()=>TickRelease.LatestAfter(runningVersion));
            if(release==null){updateMessage="已是最新版本";return;}
            if(!manual&&!prefs.AutoUpdate){updateMessage="";return;}
            ShowUpdateStatus("正在下载 "+release.Version.ToString(3)+"…");
            var bytes=await Task.Run(()=>release.Download());
            if(!manual&&!prefs.AutoUpdate){updateMessage="";return;}
            release.Install(Exe,bytes);
            installed=release.Version;
            updateMessage=installed.ToString(3)+" 已安装，重启生效";
            if(options==null)Flash("Tick 已更新，下次启动生效");
        }catch(WebException){
            updateMessage="连接 GitHub 失败，请稍后重试";
            nextCheck=DateTime.UtcNow.AddHours(1);
        }catch(InvalidDataException ex){
            updateMessage=ex.Message;
        }catch(UnauthorizedAccessException){
            updateMessage="请将程序移到可写文件夹";
        }catch(IOException){
            updateMessage="读写失败，请检查文件夹和磁盘";
        }catch(Exception){
            updateMessage="更新失败，请稍后重试";
        }finally{
            checking=false;
            if(options!=null)BuildSettings();
        }
    }
    void UpdateAction(){
        if(installed==null){CheckUpdates(true);return;}
        if(draft.Length!=0){SettingsMessage("请先保存或取消正在输入的任务");return;}
        try{store.Flush();}
        catch(IOException){SettingsMessage("任务保存失败，暂不重启");return;}
        RestartForUpdate=true;
        options.Close();
        Dispatcher.BeginInvoke(new Action(Close));
    }
    FrameworkElement UpdateRow(){
        var action=Cmd(installed!=null?"重启生效":checking?"更新中…":"检查更新",UpdateAction,null,sky,selected,13,31,10);
        action.IsEnabled=!checking;
        string hint=updateMessage!=""?updateMessage:prefs.AutoUpdate?"后台下载，重启时生效":"仅手动检查更新";
        return SettingRow("Tick "+runningVersion.ToString(3),Glyph("window",17,second),action,hint);
    }
    void BuildSettings(){
        var w=options;
        w.Tag="settings";
        w.Background=Brushes.Transparent;w.Foreground=ink;
        var root=new DockPanel{Margin=new Thickness(21,12,21,16)};
        var themes=new Grid{Margin=new Thickness(0,0,0,8)};
        themes.ColumnDefinitions.Add(new ColumnDefinition());
        themes.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
        themes.ColumnDefinitions.Add(new ColumnDefinition());
        var dark=ThemeChoice(true);
        Grid.SetColumn(dark,2);themes.Children.Add(ThemeChoice(false));themes.Children.Add(dark);

        var minus=IconBtn("minus","减小字号",()=>Configure(()=>prefs.TaskSize--),second,15,29);
        var plus=IconBtn("plus","增大字号",()=>Configure(()=>prefs.TaskSize++),second,15,29);
        minus.IsEnabled=prefs.TaskSize>12;plus.IsEnabled=prefs.TaskSize<20;
        if(!minus.IsEnabled)minus.Opacity=.3;if(!plus.IsEnabled)plus.Opacity=.3;
        var size=Txt(prefs.TaskSize.ToString(),14,ink,true);size.Width=31;size.TextAlignment=TextAlignment.Center;
        var reset=Cmd("默认",()=>Configure(()=>prefs.TaskSize=15),null,sky,null,12,28,7);
        var sizeControl=Row(reset,Space(8),Box(Row(minus,size,plus),surface,8,2,1));
        var side=Box(Row(SideChoice("左侧","left"),SideChoice("自由",""),SideChoice("右侧","right")),surface,9,3,3);
        side.VerticalAlignment=VerticalAlignment.Center;
        var keys=ShortcutPicker();keys.VerticalAlignment=VerticalAlignment.Center;
        var files=Row(Cmd("导入",()=>Import(w),null,second,null,13,30,9),Space(5),
                      Cmd("导出备份",()=>Export(w),"tray",sky,selected,13,31,10));
        var list=Col(
            themes,
            SettingRow("任务字号",SettingIcon("M3 19L9 4 15 19M5 14H13M15 9H22 M18.5 9V19"),sizeControl),
            SettingRule(),
            SettingRow("专注视图",Glyph("list",17,second),Switch("专注视图",prefs.FocusMode,()=>prefs.FocusMode=!prefs.FocusMode),"重要任务优先，折叠等待和已完成的任务"),
            SettingRow("今日进度",Glyph("chart",17,second),Switch("今日进度",prefs.ShowProgress,()=>prefs.ShowProgress=!prefs.ShowProgress)),
            SettingRow("项目色点",Glyph("flag",17,second),Switch("项目色点",prefs.ProjectDots,()=>prefs.ProjectDots=!prefs.ProjectDots)),
            SettingRow("自动归档",Glyph("tray",17,second),ArchivePicker(),"已完成的普通任务可在清单历史中检索"),
            SettingRule(),
            SettingRow("默认项目",Glyph("list",17,second),DefaultProjectPicker()),
            SettingRow("截止提醒",Glyph("bell",17,second),
                ReminderPicker(w,prefs.ReminderMinutes,value=>{prefs.ReminderMinutes=value;SavePrefs();},false),
                "仅在设有截止时间时提醒"),
            SettingRow("添加任务快捷键",SettingIcon("M4 5H20Q22 5 22 7V17Q22 19 20 19H4Q2 19 2 17V7Q2 5 4 5M6 9h.1m4 0h.1m4 0h.1m4 0h.1M6 12h.1m4 0h.1m4 0h.1m4 0h.1M8 15H16"),keys),
            SettingRow("始终置顶",Glyph("pin",17,second),Switch("始终置顶",prefs.Pin,()=>Topmost=prefs.Pin=!prefs.Pin)),
            SettingRow("贴边自动隐藏",SettingIcon("M4 3V21M9 5H20V19H9M10 9L7 12 10 15M7 12H16"),
                Switch("贴边自动隐藏",dock.Enabled,()=>dock.Enabled=!dock.Enabled),"鼠标移开收起，靠近边缘展开"),
            SettingRow("停靠位置",SettingIcon("M5 4H19Q21 4 21 6V18Q21 20 19 20H5Q3 20 3 18V6Q3 4 5 4M10 4V20"),side),
            SettingRow("开机启动",SettingIcon("M12 2V12M6.6 5.8A8.5 8.5 0 1 0 17.4 5.8"),Switch("开机启动",Startup(),SwitchStartup)),
            SettingRule(),
            SettingRow("本地数据",SettingIcon("M3 7L6 3.5H18L21 7V19Q21 21 19 21H5Q3 21 3 19Z M3 8H21M9 12H15"),
                files,"保留最近 14 个备份日的记录"),
            SettingRule(),
            SettingRow("多设备同步",Glyph("repeat",17,second),SyncPicker(),syncStatus??(String.IsNullOrEmpty(prefs.SyncFolder)?"已关闭 · 仅在本机保存":"已启用 · 每分钟检查")),
            SettingRow("恢复数据",Glyph("back",17,second),Cmd("查看备份",Recovery,null,sky,selected,13,31,10),"恢复前会保留当前数据"),
            SettingRule(),
            SettingRow("自动更新",Glyph("repeat",17,second),Switch("自动更新",prefs.AutoUpdate,()=>{
                prefs.AutoUpdate=!prefs.AutoUpdate;
                if(!checking&&installed==null)updateMessage="";
                if(prefs.AutoUpdate)nextCheck=DateTime.UtcNow;
            })),
            UpdateRow());
        settingsStatus=Txt("更改自动保存",12,quiet);
        var done=Primary("完成",()=>w.Close());done.MinWidth=76;
        var footer=Line(null,done,Row(Glyph("check",15,quiet),Space(6),settingsStatus));
        footer.Margin=Top(13);
        DockAt(root,footer,Dock.Bottom);
        var offset=settingsScroll==null?0:settingsScroll.VerticalOffset;
        settingsScroll=Scroll(list);root.Children.Add(settingsScroll);
        w.Content=ModalFrame(w,root,true);
        if(offset>0)settingsScroll.ScrollToVerticalOffset(offset);
    }
}
