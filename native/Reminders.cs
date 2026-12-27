using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

public partial class Home : Window
{
    Window reminderWindow;
    readonly List<Todo> notices = new List<Todo>();
    long noticeMinute;

    string ReminderLabel(int minutes)
    {
        if (minutes == Todo.UseDefault) return "跟随设置 · " + ReminderLabel(prefs.ReminderMinutes);
        if (minutes == Todo.ReminderOff) return "不提醒";
        if (minutes == 0) return "截止时";
        if (minutes % 1440 == 0) return "提前 " + minutes/1440 + " 天";
        if (minutes % 60 == 0) return "提前 " + minutes/60 + " 小时";
        return "提前 " + minutes + " 分钟";
    }

    Button ReminderPicker(Window owner, int minutes, Action<int> apply, bool allowDefault)
    {
        Button button = null;
        Action<int> select = value => {
            minutes = value;
            button.Content = Row(Glyph("down",15,sky), Space(6), Txt(ReminderLabel(value),13,sky));
            AutomationProperties.SetHelpText(button, ReminderLabel(value));
            apply(value);
        };
        button = Cmd(ReminderLabel(minutes), () => {
            var menu = MenuShell();
            var choices = new List<int>{Todo.ReminderOff,0,5,10,15,30,60,120,1440};
            if (allowDefault) choices.Insert(0, Todo.UseDefault);
            if (!choices.Contains(minutes)) choices.Add(minutes);
            foreach (int choice in choices)
                AddMenu(menu, ReminderLabel(choice), () => select(choice), minutes == choice);
            AddMenu(menu,"自定义…",()=>CustomReminder(owner, minutes, select),false,sky);
            Pop(menu,button);
        },"down",sky,selected,13,31,10);
        AutomationProperties.SetName(button,"截止提醒");
        AutomationProperties.SetHelpText(button,ReminderLabel(minutes));
        return button;
    }

    void CustomReminder(Window owner, int current, Action<int> select)
    {
        var w = Sheet(owner,"自定义截止提醒",344,212);
        if (current == Todo.UseDefault) current = prefs.ReminderMinutes;
        var input = Input((current > 0 ? current : 15).ToString(),"提前时长",6);
        int scale = 1;
        Button units = null;
        units = Cmd("分钟",()=>{
            var menu = MenuShell();
            foreach (int factor in new[]{1,60,1440}) {
                string label = factor == 1 ? "分钟" : factor == 60 ? "小时" : "天";
                AddMenu(menu,label,()=>{
                    scale=factor;
                    units.Content=Row(Glyph("down",15,sky),Space(6),Txt(label,13,sky));
                    AutomationProperties.SetName(units,label);
                },scale==factor);
            }
            Pop(menu,units);
        },"down",sky,selected,13,37);
        units.Margin=T(6);
        var status=Txt("最多可提前 365 天",12,quiet);
        var accept=Primary("确定",()=>{
            int amount;
            if(!int.TryParse(input.Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out amount) ||
               amount<1 || amount>Todo.MaxLead/scale) {
                status.Text="请输入 1 到 "+Todo.MaxLead/scale+" 之间的整数";
                status.Foreground=alert;input.Focus();input.SelectAll();return;
            }
            select(amount*scale);
            w.Close();
        });
        accept.IsDefault=true;
        var buttons=Row(Cmd("取消",()=>w.Close()),Space(6),accept);
        buttons.HorizontalAlignment=HorizontalAlignment.Right;
        w.Content=Box(Col(Txt("在截止时间前提醒我",13,second),SpaceV(8),
            Line(null,units,Field(input,"提前时长")),SpaceV(6),status,SpaceV(12),buttons),null,0,18,14);
        w.Loaded+=(s,e)=>{input.Focus();input.SelectAll();};
        Dialogue(w);
    }

    // A single non-activating window collects simultaneous deadlines even if
    // the main window is hidden in the tray. Do not interrupt an open editor.
    void CheckReminders(DateTime now)
    {
        bool changed = notices.RemoveAll(t => !t.reminded || t.done!="" || !db.tasks.Contains(t)) > 0;
        var ready = db.tasks.Where(t => t.ReminderDue(now,prefs.ReminderMinutes)).ToList();
        notices.AddRange(ready);
        if (notices.Count == 0) {
            if (reminderWindow != null) reminderWindow.Close();
            return;
        }
        long minute = now.Ticks / TimeSpan.TicksPerMinute;
        if (!changed && ready.Count==0 && minute==noticeMinute) return;
        noticeMinute = minute;
        DrawReminders(now);
        if (ready.Count > 0) {
            foreach(var task in ready){task.reminded=true;task.snooze="";}
            SaveState(false);
        }
    }

    void Snooze(Todo item,DateTime now,int minutes){
        if(!db.tasks.Contains(item)||item.done!="")return;
        item.snooze=now.AddMinutes(minutes).ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
        item.reminded=false;notices.Remove(item);SaveState(false);
        if(reminderWindow!=null){
            if(notices.Count==0)reminderWindow.Close();else DrawReminders(now);
        }
    }
    void DrawReminders(DateTime now)
    {
        if(reminderWindow==null) {
            var w=Sheet(null,"截止提醒",345,190);
            reminderWindow=w;
            w.ShowActivated=false;
            w.Topmost=true;
            w.SizeToContent=SizeToContent.Height;
            w.WindowStartupLocation=WindowStartupLocation.Manual;
            w.SizeChanged+=(s,e)=>{
                var area=SystemParameters.WorkArea;
                w.Left=Math.Max(area.Left,area.Right-w.ActualWidth-4);
                w.Top=Math.Max(area.Top,area.Bottom-w.ActualHeight-4);
            };
            w.Closed+=(s,e)=>{reminderWindow=null;notices.Clear();};
        }
        var window=reminderWindow;
        var list=Col();
        foreach(var task in notices.OrderBy(t=>t.due,StringComparer.Ordinal).ThenBy(t=>t.dueTime,StringComparer.Ordinal)) {
            DateTime deadline=DateTime.ParseExact(task.due+" "+task.dueTime,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);
            int minutes=(int)Math.Ceiling((deadline-now).TotalMinutes);
            string remaining=minutes<=0?"已到截止时间":minutes<60?"还剩 "+minutes+" 分钟":
                "还剩 "+minutes/60+" 小时"+(minutes%60==0?"":" "+minutes%60+" 分钟");
            string when=(deadline.Date==now.Date?"今天":deadline.ToString("M月d日"))+" "+task.dueTime;
            var label=Txt(task.name,15,ink,true);
            label.ToolTip=task.name;
            var entry=Hit(Col(label,SpaceV(5),Txt(when+" 截止  ·  "+remaining,12,sky)),()=>{
                if(holds>0||!IsEnabled){Wake();return;}
                notices.Remove(task);
                if(notices.Count==0)window.Close();else DrawReminders(DateTime.Now);
                Wake();if(db.tasks.Contains(task))Edit(this,task);
            },"查看任务",60,soft);
            entry.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            entry.Padding=T(10);entry.Margin=Top(6);
            Button later=null;
            later=IconBtn("bell","稍后提醒",()=>{
                var menu=MenuShell();
                foreach(int n in new[]{10,30}){
                    int delay=n;
                    AddMenu(menu,n+" 分钟后提醒",()=>Snooze(task,DateTime.Now,delay));
                }
                Pop(menu,later);
            },sky,16,32);
            list.Children.Add(Line(null,later,entry));
        }
        var rows=Scroll(list);
        rows.MaxHeight=Math.Min(275,SystemParameters.WorkArea.Height/2);
        var title=Line(Row(Glyph("bell",18,sky),Space(8),Txt("截止提醒",15,ink,true)),
            Cmd("知道了",()=>window.Close(),null,sky));
        window.Content=ModalFrame(window,Box(Col(title,rows),null,0,14,12),false);
        if(!window.IsVisible)window.Show();
    }
}
