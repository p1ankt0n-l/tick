using System;
using System.Windows;
using System.Windows.Controls;

public partial class Home {
    void RepeatInterval(Window owner,int every,Action<int> apply){
        var w=Sheet(owner,"自定义重复",330,205);
        var input=Input(every.ToString(),"间隔天数",4);
        var warning=Txt("输入 1 到 3650 之间的整数",12,second);
        var save=Primary("应用",()=>{
            int n;
            if(!int.TryParse(input.Text,out n)||n<1||n>3650){warning.Foreground=alert;input.SelectAll();return;}
            apply(n);w.Close();
        });
        save.IsDefault=true;
        w.Content=Box(Col(Line(Txt("每  "),Txt("  天重复"),Field(input,"间隔天数")),SpaceV(6),warning,
            SpaceV(12),Line(Cmd("取消",w.Close),save)),null,0,18,16);
        w.Loaded+=(s,e)=>{input.Focus();input.SelectAll();};
        Dialogue(w);
    }
}
