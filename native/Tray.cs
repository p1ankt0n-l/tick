using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;
using TrayIcon=System.Drawing.Icon;

public partial class Home : Window {
    Window trayPopup;
    TrayIcon trayArt;

    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern uint ExtractIconEx(string file,int index,IntPtr large,out IntPtr small,uint count);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    static TrayIcon SmallTrayIcon(){
        // Ask the shell for the small frame at the desktop DPI.
        IntPtr icon;
        if(ExtractIconEx(Exe,0,IntPtr.Zero,out icon,1)!=1||icon==IntPtr.Zero)
            return TrayIcon.ExtractAssociatedIcon(Exe);
        try{using(var borrowed=TrayIcon.FromHandle(icon))return (TrayIcon)borrowed.Clone();}
        finally{DestroyIcon(icon);}
    }
    void InstallTray(){
        trayArt=SmallTrayIcon();
        tray=new Forms.NotifyIcon{Icon=trayArt,Visible=true,Text="Tick · 单击唤回，右键菜单"};
        tray.MouseClick+=(s,e)=>{
            // NotifyIcon mouse args are not screen coordinates. Sample before
            // dispatch so moving the pointer can't move the menu.
            var pixel=AtPointer();
            var button=e.Button;
            Dispatcher.BeginInvoke(new Action(()=>TrayClick(button,pixel)));
        };
    }
    void TrayClick(Forms.MouseButtons button,Point pixel){
        if(trayPopup!=null)trayPopup.Close();
        if(button==Forms.MouseButtons.Left){Wake();return;}
        if(button!=Forms.MouseButtons.Right)return;
        // A menu owned by the docked window would activate it and reveal
        // the edge widget. Keep this surface independent of the widget.
        var w=Sheet(null,"托盘菜单",194,302);
        trayPopup=w;
        w.SizeToContent=SizeToContent.Height;
        w.Topmost=true;
        Near(w,pixel,6-SheetInset); // Measure the gap to the card, excluding transparent shadow.
        var list=Col();
        list.Margin=new Thickness(6);
        KeyboardNavigation.SetDirectionalNavigation(list,KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetTabNavigation(list,KeyboardNavigationMode.Cycle);
        Action<string,string,Action> entry=(name,glyph,action)=>{
            bool add=glyph=="plus";
            var hint=add&&registration!=0?Txt(shortcuts[activeShortcut].Label,11,quiet):null;
            var row=Line(Row(Glyph(glyph,16,add?sky:second),Space(10),Txt(name,13,add?sky:ink)),hint);
            var b=Hit(row,()=>{
                if(trayPopup!=w)return;
                w.Close();
                Dispatcher.BeginInvoke(action);
            },"",33);
            b.Padding=T(10);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.GotKeyboardFocus+=(s,e)=>b.Background=hover;
            b.LostKeyboardFocus+=(s,e)=>b.Background=Brushes.Transparent;
            AutomationProperties.SetName(b,name);
            list.Children.Add(b);
        };
        Action divider=()=>{var line=Hairline();line.Margin=T(9,4);list.Children.Add(line);};
        if(!IsEnabled||holds>0){
            entry("返回当前窗口","window",Wake);
        }else{
            bool hidden=!IsVisible||dock.IsHidden||WindowState==WindowState.Minimized;
            if(hidden)entry("显示小窗","window",Wake);
            else entry("收至系统托盘","tray",Hide);
            entry("添加任务","plus",QuickAdd);
            entry("添加每日任务","repeat",()=>{Wake();StartDailyDraft();});
            divider();
            entry("全部待办","list",()=>OpenWork("清单"));
            entry("今日随记","note",()=>Daily(this,DateTime.Today));
            entry("设置","sliders",()=>OpenSettingsAt(pixel));
            if(!hidden)entry(folded?"展开小窗":"折叠小窗",folded?"down":"minus",Fold);
            divider();
            entry("退出 Tick","power",Close);
        }
        w.Content=ModalFrame(w,list,false);
        w.Closing+=(s,e)=>{if(trayPopup==w)trayPopup=null;};
        w.Deactivated+=(s,e)=>{if(trayPopup==w)w.Close();};
        w.Show();
#if !CHECK
        if(trayPopup==w)w.Activate();
#endif
    }
}
