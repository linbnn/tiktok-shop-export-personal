// Local report date picker. The two-month view edits a draft until Apply.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
namespace MyShop {
internal sealed partial class PanelController {
    internal static readonly DateTime FirstAllowed=new DateTime(2020,1,1);
    static DateTime MonthOf(DateTime d){return new DateTime(d.Year,d.Month,1);}
    internal static DateTime MonthPair(DateTime desired,DateTime today){
        var newest=MonthOf(today).AddMonths(-1);
        var start=MonthOf(desired);
        if(start<FirstAllowed)return FirstAllowed;
        return start>newest?newest:start;
    }
    DateTime draftFirst,draftLast,monthLeft;
    DateTime lastCalendarDay=Common.Today;
    bool choosingEnd,appendPeriod;
    int editEndpoint,entryEndpoint;
    readonly Dictionary<DateTime,Button> dateButtons=new Dictionary<DateTime,Button>();
    bool ChoosingDates{get{return Get<Grid>("DateLayer").Visibility==Visibility.Visible;}}
    void BindDateChooser(){
        ActionFor("CustomDates",delegate{OpenCalendar(0,false);});
        BindPeriods();
        BindCalendarField("FromDay",1);
        BindCalendarField("ToDay",2);
        ActionFor("PickStart",delegate{SelectEndpoint(1);});
        ActionFor("PickEnd",delegate{SelectEndpoint(2);});
        ActionFor("BothEnds",delegate{SelectEndpoint(0);});
        ActionFor("PrevYear",delegate{ShiftMonths(-12);});
        ActionFor("PrevMonth",delegate{ShiftMonths(-1);});
        ActionFor("NextYear",delegate{ShiftMonths(12);});
        ActionFor("NextMonth",delegate{ShiftMonths(1);});
        ActionFor("MonthNow",delegate{monthLeft=MonthPair(Common.Today,Common.Today);DrawMonths();});
        ActionFor("CancelDates",delegate{CloseDateChooser(false);});
        ActionFor("ApplyDates",delegate{CloseDateChooser(true);});
        Get<Border>("DateMask").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){e.Handled=true;CloseDateChooser(false);};
        Ui.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(!ChoosingDates)return;
            if(e.Key==Key.Escape){e.Handled=true;CloseDateChooser(false);}
            else if(e.Key==Key.PageUp||e.Key==Key.PageDown){
                e.Handled=true;
                int steps=(Keyboard.Modifiers&ModifierKeys.Control)!=0?12:1;
                ShiftMonths(e.Key==Key.PageUp?-steps:steps);
                B("ApplyDates").Focus();
            }
        };
        Ui.Activated+=delegate{if(!busy&&!AnyEditor)NewDay(Common.Today);};
    }
    // If a window is left open overnight, keep the chosen report date. New
    // presets refer to the current day, never to the date the app was started.
    internal void NewDay(DateTime today){
        if(lastCalendarDay==today)return;
        lastCalendarDay=today;
        D("FromDay").DisplayDateEnd=today;
        D("ToDay").DisplayDateEnd=today;
        Update();
    }
    void BindCalendarField(string id,int endpoint){
        var field=D(id);
        // The stock popup is deliberately absent from the template. The
        // accessible button, keyboard and main preset all use the same editor.
        field.AddHandler(Button.ClickEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs e){
            var button=e.OriginalSource as Button;
            if(button==null||button.Name!="LargeCalendar")return;
            e.Handled=true;OpenCalendar(endpoint,false);
        }),true);
        field.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            if(key==Key.F4||(key==Key.Down&&(Keyboard.Modifiers&ModifierKeys.Alt)!=0)){
                e.Handled=true;OpenCalendar(endpoint,false);
            }
        };
    }
    void SelectEndpoint(int side){
        editEndpoint=side;choosingEnd=false;
        if(side!=0){
            var date=side==1?draftFirst:draftLast;
            monthLeft=MonthPair(MonthOf(date).AddMonths(-1),Common.Today);
        }
        DrawMonths();
    }
    void OpenCalendar(int side,bool add){
        if(busy||ChoosingDates||ChoosingPeriods!=add)return;
        var now=Common.Today;
        NewDay(now);
        entryEndpoint=side;editEndpoint=side;appendPeriod=add;
        draftFirst=D("FromDay").SelectedDate??now.AddDays(-1);
        draftLast=D("ToDay").SelectedDate??draftFirst;
        if(draftFirst<FirstAllowed||draftFirst>now)draftFirst=now.AddDays(-1);
        if(draftLast<draftFirst||draftLast>now)draftLast=draftFirst;
        if(add)draftFirst=draftLast=now.AddDays(-1);
        monthLeft=MonthPair(MonthOf(side==1?draftFirst:draftLast).AddMonths(-1),now);
        choosingEnd=false;
        T("CalendarTitle").Text=add?"添加自选时间段":"选择报表日期";
        B("ApplyDates").Content=add?"添加":"确定";
        DrawMonths();
        Get<Grid>("DateLayer").Visibility=Visibility.Visible;
        var underneath=Get<Grid>(add?"PeriodLayer":"FormArea");
        underneath.IsHitTestVisible=false;underneath.IsEnabled=false;
        B("ApplyDates").Focus();
    }
    void CloseDateChooser(bool apply){
        if(!ChoosingDates)return;
        Get<Grid>("DateLayer").Visibility=Visibility.Collapsed;
        var underneath=Get<Grid>(appendPeriod?"PeriodLayer":"FormArea");
        underneath.IsEnabled=true;underneath.IsHitTestVisible=true;
        NewDay(Common.Today);
        if(apply&&draftFirst<=draftLast&&draftLast<=Common.Today&&draftFirst>=FirstAllowed){
            if(appendPeriod)AddCustomPeriod(new ReportPeriod(draftFirst,draftLast));
            else if(D("FromDay").SelectedDate!=draftFirst||D("ToDay").SelectedDate!=draftLast)SetDays(draftFirst,draftLast);
        }
        if(appendPeriod)B("AddPeriod").Focus();
        else if(entryEndpoint==0)B("CustomDates").Focus();
        else D(entryEndpoint==1?"FromDay":"ToDay").Focus();
    }
    void ShiftMonths(int delta){
        monthLeft=MonthPair(monthLeft.AddMonths(delta),Common.Today);
        DrawMonths();
    }
    void ChooseDate(DateTime day){
        if(day<FirstAllowed||day>Common.Today)return;
        if(editEndpoint==1){
            draftFirst=day;
            if(draftLast<day)draftLast=day;
            editEndpoint=2;
        }else if(editEndpoint==2){
            draftLast=day;
            if(draftFirst>day)draftFirst=day;
        }else if(!choosingEnd){
            draftFirst=draftLast=day;
            choosingEnd=true;
        }else{
            if(day<draftFirst){draftLast=draftFirst;draftFirst=day;}
            else draftLast=day;
            choosingEnd=false;
        }
        PaintDays();
    }
    void DrawMonths(){
        dateButtons.Clear();
        var now=Common.Today;
        DrawMonth(Get<UniformGrid>("LeftGrid"),T("LeftMonth"),monthLeft,now);
        DrawMonth(Get<UniformGrid>("RightGrid"),T("RightMonth"),monthLeft.AddMonths(1),now);
        B("PrevMonth").IsEnabled=B("PrevYear").IsEnabled=monthLeft>FirstAllowed;
        B("NextMonth").IsEnabled=B("NextYear").IsEnabled=B("MonthNow").IsEnabled=monthLeft.AddMonths(1)<MonthOf(now);
        PaintDays();
    }
    void DrawMonth(UniformGrid grid,TextBlock label,DateTime month,DateTime now){
        grid.Children.Clear();
        label.Text=month.ToString("yyyy 年 M 月",CultureInfo.InvariantCulture);
        foreach(string day in new[]{"一","二","三","四","五","六","日"})
            grid.Children.Add(new TextBlock{Text=day,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Foreground=slate,FontSize=14});
        int pad=((int)month.DayOfWeek+6)%7;
        for(int i=0;i<42;i++){
            var date=month.AddDays(i-pad);
            if(date.Month!=month.Month){grid.Children.Add(new Border());continue;}
            string name=date.ToString("yyyy年M月d日",CultureInfo.InvariantCulture);
            if(date==now)name+="，今天";
            var b=new Button{Content=date.Day.ToString(CultureInfo.InvariantCulture),Tag=date,
                FontSize=16,Padding=new Thickness(0),Margin=new Thickness(1),Height=38,HorizontalAlignment=HorizontalAlignment.Stretch,
                VerticalAlignment=VerticalAlignment.Center,Style=(Style)Ui.FindResource(typeof(Button)),
                BorderThickness=new Thickness(1),BorderBrush=Brushes.Transparent,ToolTip=name,IsEnabled=date<=now};
            AutomationProperties.SetName(b,name);
            b.Click+=delegate(object sender,RoutedEventArgs e){ChooseDate((DateTime)((Button)sender).Tag);};
            dateButtons.Add(date,b);
            grid.Children.Add(b);
        }
    }
    void PaintDays(){
        var now=Common.Today;
        Brush range=Colour("#E4F0FF"),accent=teal,weekend=Colour("#666D78");
        foreach(var pair in dateButtons){
            var dt=pair.Key;var b=pair.Value;
            bool endpoint=dt==draftFirst||dt==draftLast;
            bool within=dt>draftFirst&&dt<draftLast;
            bool rest=dt.DayOfWeek==DayOfWeek.Saturday||dt.DayOfWeek==DayOfWeek.Sunday;
            b.Background=endpoint?accent:within?range:Brushes.Transparent;
            b.Foreground=endpoint?Brushes.White:within||dt==now?accent:rest?weekend:ink;
            b.BorderBrush=dt==now&&!endpoint?Colour("#93BFF4"):Brushes.Transparent;
            b.FontWeight=endpoint||dt==now?FontWeights.SemiBold:FontWeights.Normal;
            AutomationProperties.SetHelpText(b,endpoint?"已选日期":within?"已选范围":dt>now?"未来日期不可选":"");
        }
        int count=(draftLast-draftFirst).Days+1;
        T("PickedDates").Text=Common.Show(draftFirst)+(count>1?"   至   "+Common.Show(draftLast):"");
        T("PickedDays").Text=count==1?"已选 1 天":"共 "+count+" 天，含开始和结束日";
        bool endActive=editEndpoint==2||choosingEnd;
        for(int i=0;i<2;i++){
            var box=B(i==0?"PickStart":"PickEnd");
            bool active=(i==1)==endActive;
            box.Content=(i==0?"开始   ":"结束   ")+Common.Show(i==0?draftFirst:draftLast);
            box.Background=active?Colour("#EAF4FF"):Colour("#F5F5F8");
            box.BorderBrush=active?teal:Colour("#EBEBF0");
            box.Foreground=active?teal:ink;box.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
        }
        string verb=appendPeriod?"添加":"确定";
        T("DateInstruction").Text=editEndpoint==1?"点选开始日期，原结束日期会尽量保留。":
            editEndpoint==2?"点选结束日期，或直接点「"+verb+"」保留上面显示的日期。":
            choosingEnd?"只选这一天，点「"+verb+"」。要选一段时间，再点另一天。":"点一下选单日，点两个日期选时间段。也可以点击上方开始或结束单独调整。";
        B("ApplyDates").IsEnabled=count>0&&draftLast<=now&&draftFirst>=FirstAllowed;
    }
}
}
