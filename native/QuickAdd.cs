using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

public partial class Home : Window {
    const int QuickMessage=0x0312;
    const uint NoRepeat=0x4000;
    [DllImport("user32.dll", SetLastError=true)]
    static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll", SetLastError=true)]
    static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    sealed class Shortcut {
        internal readonly string Label;
        internal readonly uint Flags,Code;
        internal Shortcut(string label,uint flags,uint key){Label=label;Flags=flags;Code=key;}
    }
    static readonly Shortcut[] shortcuts={
        new Shortcut("Ctrl + Alt + N",3,0x4e),
        new Shortcut("Ctrl + Alt + T",3,0x54),
        new Shortcut("Ctrl + Shift + 空格",6,0x20),
        new Shortcut("Alt + Shift + N",5,0x4e),
        new Shortcut("关闭",0,0)
    };
    int registration,activeShortcut=-1;
    IntPtr mainHandle;
    bool BindQuick(int choice){
        if(choice<0||choice>=shortcuts.Length)return false;
        if(choice==activeShortcut)return true;
        var item=shortcuts[choice];
        int next=0;
        // Register before releasing the old binding so a conflict cannot break it.
        if(item.Code!=0){
            next=registration==811?812:811;
            if(!RegisterHotKey(mainHandle,next,item.Flags|NoRepeat,item.Code))return false;
        }
        if(registration!=0)UnregisterHotKey(mainHandle,registration);
        registration=next;activeShortcut=choice;prefs.QuickAdd=choice;
        UpdateHint();
        return true;
    }
    void UnbindQuick(){
        if(registration!=0)UnregisterHotKey(mainHandle,registration);
        registration=0;activeShortcut=-1;
    }
    void UpdateHint(){
        if(tray!=null)tray.Text="Tick · "+(registration!=0?shortcuts[activeShortcut].Label+" 添加任务":"单击唤回，右键菜单");
        if(addButton!=null)addButton.ToolTip=(registration!=0?shortcuts[activeShortcut].Label+" 全局添加\n":"")+"Ctrl + N  窗口内添加";
    }
    void InstallQuick(){
        if(prefs.QuickAdd<0||prefs.QuickAdd>=shortcuts.Length)prefs.QuickAdd=0;
        if(!BindQuick(prefs.QuickAdd)){
            UpdateHint();
            Flash("快捷键已被占用，请在设置中更换");
        }
    }
    void QuickAdd(){
        if(sorting!=null)return;
        if(work!=null&&work.IsVisible&&work.IsEnabled){
            work.Activate();NewTask(work,DateTime.Today);return;
        }
        if(!IsEnabled||holds!=0){Wake();return;}
        Wake();
        Write();
        Dispatcher.BeginInvoke(new Action(()=>{
            if(quick==null||!IsVisible||!IsEnabled)return;
            Activate();quick.Focus();Keyboard.Focus(quick);quick.CaretIndex=quick.Text.Length;
        }),DispatcherPriority.Input);
    }
    Button ShortcutPicker(){
        Button button=null;
        bool conflict=activeShortcut<0 && prefs.QuickAdd!=shortcuts.Length-1;
        button=Cmd(shortcuts[prefs.QuickAdd].Label+(conflict?" · 占用":""),()=>{
            var choices=MenuShell();
            for(int i=0;i<shortcuts.Length;i++){
                int n=i;
                AddMenu(choices,shortcuts[i].Label,()=>{
                    if(!BindQuick(n)){SettingsMessage("快捷键已被占用，请换一个组合");return;}
                    SavePrefs();BuildSettings();
                },i==activeShortcut);
            }
            Pop(choices,button);
        },"down",conflict?alert:sky,selected,13,31,11);
        return button;
    }
}
