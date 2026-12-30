using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace MyShop {
// Closed date ranges. Resolve relative dates only when the editor opens.
// A queued job never changes its meaning at midnight.
internal sealed class ReportPeriod {
    internal readonly DateTime First,Last;
    internal readonly string Name,Id;
    internal ReportPeriod(DateTime first,DateTime last,string name="自选",string id=null){
        First=first.Date;Last=last.Date;Name=name;Id=id;
    }
    internal bool Valid(DateTime today){return First>=PanelController.FirstAllowed && First<=Last && Last<=today.Date;}
    internal bool Same(ReportPeriod x){return x!=null&&x.First==First&&x.Last==Last;}
    internal string Text {get{return Common.Show(First)+(Last==First?"":"  至  "+Common.Show(Last));}}
    internal string Key {get{return Common.Show(First)+"/"+Common.Show(Last);}}
    internal static ReportPeriod[] Unique(IEnumerable<ReportPeriod> values){
        var keys=new HashSet<string>();
        return values.Where(x=>keys.Add(x.Key)).ToArray();
    }
    internal static ReportPeriod[] Presets(DateTime today){
        var d=today.Date;var y=d.AddDays(-1);
        var m=new DateTime(d.Year,d.Month,1);
        var q=new DateTime(d.Year,1+3*((d.Month-1)/3),1);
        return new[]{
            new ReportPeriod(y,y,"昨天","PDay"),new ReportPeriod(d,d,"今天","PToday"),
            new ReportPeriod(d.AddDays(-7),y,"近 7 天至昨天","PWeek"),new ReportPeriod(d.AddDays(-6),d,"7 天含今天","PWeekNow"),
            new ReportPeriod(d.AddDays(-30),y,"近 30 天至昨天","P30"),new ReportPeriod(d.AddDays(-90),y,"近 90 天至昨天","P90"),
            new ReportPeriod(m,y,"本月至昨天","PMonth"),new ReportPeriod(m.AddMonths(-1),m.AddDays(-1),"上个月","PLastMonth"),
            new ReportPeriod(q,y,"本季度至昨天","PQuarter"),new ReportPeriod(q.AddMonths(-3),q.AddDays(-1),"上季度","PLastQuarter")
        };
    }
}
internal sealed partial class PanelController {
    ReportPeriod[] selectedPeriods=new ReportPeriod[0];
    readonly List<CheckBox> periodOptions=new List<CheckBox>();
    bool Many {get{return selectedPeriods.Length>1;}}
    bool ChoosingPeriods {get{return Get<Grid>("PeriodLayer").Visibility==Visibility.Visible;}}
    bool AnyEditor {get{return ChoosingPeriods||ChoosingDates;}}
    ReportPeriod[] DraftPeriods {
        get {return ReportPeriod.Unique(periodOptions.Where(x=>x.IsEnabled&&x.IsChecked==true).Select(x=>(ReportPeriod)x.Tag));}
    }
    void BindPeriods(){
        ActionFor("EditPeriods",ShowPeriods);
        ActionFor("CancelPeriods",delegate{ClosePeriods(false);});
        ActionFor("ApplyPeriods",delegate{ClosePeriods(true);});
        ActionFor("SingleAgain",delegate{if(Many&&!busy)SetDays(selectedPeriods[0].First,selectedPeriods[0].Last);});
        ActionFor("AddPeriod",delegate{OpenCalendar(0,true);});
        ActionFor("ClearPeriods",delegate{foreach(var b in periodOptions)b.IsChecked=false;DraftTotal();});
        ActionFor("UsualPeriods",delegate{
            foreach(var b in periodOptions)if(b.IsEnabled&&new[]{"PDay","PWeek","PMonth","PQuarter"}.Contains(((ReportPeriod)b.Tag).Id))b.IsChecked=true;
            DraftTotal();
        });
        Get<Border>("PeriodMask").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){e.Handled=true;ClosePeriods(false);};
        Ui.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(!e.Handled&&e.Key==Key.Escape&&ChoosingPeriods&&!ChoosingDates){e.Handled=true;ClosePeriods(false);}
        };
    }
    void ShowPeriods(){
        if(busy||AnyEditor)return;
        var today=Common.Today;
        NewDay(today);
        periodOptions.Clear();
        Get<UniformGrid>("RollingChoices").Children.Clear();
        Get<UniformGrid>("FixedChoices").Children.Clear();
        Get<StackPanel>("ExtraChoices").Children.Clear();
        var sel=selectedPeriods.ToList();
        DateTime? a=D("FromDay").SelectedDate,b=D("ToDay").SelectedDate;
        if(!Many&&a.HasValue&&b.HasValue&&a<=b)sel.Add(new ReportPeriod(a.Value,b.Value));
        var presets=ReportPeriod.Presets(today);
        for(int i=0;i<presets.Length;i++){
            var p=presets[i];
            var matching=sel.FirstOrDefault(t=>t.Same(p)&&(t.Id==p.Id||t.Id==null));
            if(matching!=null)sel.Remove(matching);
            AddOption(p,matching!=null,i<6?(System.Windows.Controls.Panel)Get<UniformGrid>("RollingChoices"):Get<UniformGrid>("FixedChoices"),today);
        }
        foreach(var item in sel)AddOption(new ReportPeriod(item.First,item.Last),true,Get<StackPanel>("ExtraChoices"),today);
        Get<Grid>("FormArea").IsEnabled=false;
        Get<Grid>("FormArea").IsHitTestVisible=false;
        Get<Grid>("PeriodLayer").Visibility=Visibility.Visible;
        Get<ScrollViewer>("PeriodScroll").ScrollToHome();
        DraftTotal();
        B("UsualPeriods").Focus();
    }
    void AddOption(ReportPeriod p,bool check,System.Windows.Controls.Panel panel,DateTime today){
        bool valid=p.Valid(today);
        var outer=new Border{Background=Colour("#F6F7FA"),BorderBrush=Colour("#EAEBF0"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(12),Margin=new Thickness(3,3,3,3)};
        var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var name=new TextBlock{Text=p.Name,FontSize=14,FontWeight=FontWeights.SemiBold};
        stack.Children.Add(name);
        stack.Children.Add(new TextBlock{Text=valid?p.Text:"今天是第一天，暂无完整日期",FontSize=12.5,Foreground=slate,Margin=new Thickness(0,2,0,0)});
        var box=new CheckBox{Tag=p,IsChecked=check&&valid,IsEnabled=valid,Style=(Style)Ui.FindResource("Report"),Content=stack,ToolTip=valid?p.Text:"可选上一个完整周期"};
        AutomationProperties.SetName(box,p.Name+" "+p.Text);
        AutomationProperties.SetAutomationId(box,p.Id??("Extra"+periodOptions.Count));
        Action render=delegate{
            bool on=box.IsChecked==true;
            name.Foreground=on?teal:valid?ink:slate;
            outer.BorderBrush=Colour(on?"#B3D7FF":"#E9EBF1");
            outer.Background=Colour(on?"#EFF6FF":"#FAFAFC");
        };
        render();
        RoutedEventHandler changed=delegate{render();DraftTotal();};
        box.Checked+=changed;box.Unchecked+=changed;
        periodOptions.Add(box);outer.Child=box;panel.Children.Add(outer);
    }
    void AddCustomPeriod(ReportPeriod p){
        var hit=periodOptions.FirstOrDefault(x=>((ReportPeriod)x.Tag).Same(p));
        if(hit==null){
            AddOption(p,true,Get<StackPanel>("ExtraChoices"),Common.Today);
            Get<ScrollViewer>("PeriodScroll").ScrollToEnd();
        }else hit.IsChecked=true;
        DraftTotal();
        if(hit!=null)T("PeriodNote").Text="已选中相同日期，自动保留一份。";
    }
    void DraftTotal(){
        var n=DraftPeriods.Length;
        int count=n*Marked().Length*Enumerable.Range(0,3).Count(i=>(Reports&(1<<i))!=0);
        T("PeriodTotal").Text=n==0?"请选择时间段":"已选 "+n+" 段"+(count==0?"":"  ·  共 "+count+" 份 Excel");
        T("PeriodNote").Text=periodOptions.Count(b=>b.IsChecked==true)>n?"相同日期自动合并，每段只下载一次。":
            "按北京时间计算。多段放在同一文件夹，每段单独打包。";
        B("ApplyPeriods").IsEnabled=n>0;
    }
    void ClosePeriods(bool apply){
        if(!ChoosingPeriods||ChoosingDates)return;
        var draft=DraftPeriods;
        if(apply&&(draft.Length==0||draft.Any(p=>!p.Valid(Common.Today))))return;
        Get<Grid>("PeriodLayer").Visibility=Visibility.Collapsed;
        Get<Grid>("FormArea").IsEnabled=true;
        Get<Grid>("FormArea").IsHitTestVisible=true;
        if(apply){
            if(draft.Length==1){
                if(Many||draft[0].First!=D("FromDay").SelectedDate||draft[0].Last!=D("ToDay").SelectedDate)
                    SetDays(draft[0].First,draft[0].Last);
            }else if(!draft.Select(x=>x.Key).SequenceEqual(selectedPeriods.Select(x=>x.Key))){
                SetDays(draft[0].First,draft[0].Last);
                selectedPeriods=draft;
                Get<Border>("SingleDates").Visibility=Visibility.Collapsed;
                Get<Border>("ManyDates").Visibility=Visibility.Visible;
                Update();
            }
        }
        NewDay(Common.Today);
        B("EditPeriods").Focus();
    }
    void SingleLayout(){
        selectedPeriods=new ReportPeriod[0];
        Get<Border>("SingleDates").Visibility=Visibility.Visible;
        Get<Border>("ManyDates").Visibility=Visibility.Collapsed;
        Get<StackPanel>("PeriodRows").Children.Clear();
        B("EditPeriods").Content="多段下载";
        B("Files").IsEnabled=!busy;
        B("Files").ToolTip="查看下载结果，按需将已选文件移至回收站";
        B("Import").ToolTip="把已下载的 Excel 或 ZIP 拖入窗口，也可以点这里选择文件";
    }
}
}
