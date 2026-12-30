using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace MyShop {
internal static partial class Checks {
    static void PeriodTests(PanelController ui,string folder){
        for(int flags=0;flags<32;flags++){
            Test(PanelController.ShouldReturn((flags&1)!=0,(flags&2)!=0,(flags&4)!=0,(flags&8)!=0,(flags&16)!=0)==(flags==11),
                "return only for a finished run, never for stop, import, scan or disabled preference "+flags);
        }
        var today=Common.Today;
        var from=(DatePicker)ui.Ui.FindName("FromDay");var to=(DatePicker)ui.Ui.FindName("ToDay");
        var dateLayer=(Grid)ui.Ui.FindName("DateLayer");var layer=(Grid)ui.Ui.FindName("PeriodLayer");
        Action<Button> tap=b=>{if(b==null||!b.IsEnabled)throw new Exception("Unexpected disabled control "+(b==null?"?":b.Name));b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
        Action<string> click=x=>tap((Button)ui.Ui.FindName(x));
        Func<string,CheckBox> box=id=>new[]{"RollingChoices","FixedChoices","ExtraChoices"}.SelectMany(n=>((System.Windows.Controls.Panel)ui.Ui.FindName(n)).Children.Cast<Border>()).Select(v=>(CheckBox)v.Child).Single(v=>AutomationProperties.GetAutomationId(v)==id);
        click("Week");
        Screen(ui,Path.Combine(folder,"preview-ready.png"),1044,765);
        tap((Button)to.Template.FindName("LargeCalendar",to));
        Test(dateLayer.Visibility==Visibility.Visible&&!to.IsDropDownOpen,"end icon opens shared large calendar");
        tap(DayCell(ui,today.AddDays(-2)));
        Screen(ui,Path.Combine(folder,"large-end.png"),1044,765);
        Screen(ui,Path.Combine(folder,"large-end-small.png"),810,486);
        click("ApplyDates");
        Test(from.SelectedDate==today.AddDays(-7)&&to.SelectedDate==today.AddDays(-2),"editing end preserves start");
        tap((Button)from.Template.FindName("LargeCalendar",from));
        tap(DayCell(ui,today.AddDays(-5)));click("ApplyDates");
        Test(from.SelectedDate==today.AddDays(-5)&&to.SelectedDate==today.AddDays(-2),"editing start preserves end");
        click("Yesterday");click("EditPeriods");
        Test(layer.Visibility==Visibility.Visible&&box("PDay").IsChecked==true,"multi editor keeps original day");
        click("ClearPeriods");
        Test(!((Button)ui.Ui.FindName("ApplyPeriods")).IsEnabled,"empty draft cannot submit");
        click("UsualPeriods");
        var typical=ReportPeriod.Unique(ReportPeriod.Presets(today).Where(x=>new[]{"PDay","PWeek","PMonth","PQuarter"}.Contains(x.Id)&&x.Valid(today)));
        Screen(ui,Path.Combine(folder,"pick-four.png"),1044,765);
        Screen(ui,Path.Combine(folder,"pick-small.png"),813,486);
        click("ApplyPeriods");
        var footer=(TextBlock)ui.Ui.FindName("Summary");
        Test(footer.Text.Contains(typical.Length+" 段")&&footer.Text.Contains(typical.Length*8+" 份"),"4 stores x selected periods x two kinds");
        var product=(CheckBox)ui.Ui.FindName("ProductReport");product.IsChecked=true;
        Test(footer.Text.Contains(typical.Length*12+" 份"),"adding product recomputes all periods");
        Test(!((Button)ui.Ui.FindName("Import")).IsEnabled,"single import unavailable for multiple periods");
        Screen(ui,Path.Combine(folder,"many.png"),1044,765);
        Screen(ui,Path.Combine(folder,"many-small.png"),825,535);
        click("EditPeriods");click("ClearPeriods");box("P30").IsChecked=true;box("P90").IsChecked=true;
        click("AddPeriod");tap(DayCell(ui,today.AddDays(-12)));tap(DayCell(ui,today.AddDays(-3)));click("ApplyDates");
        Test(layer.IsEnabled&&dateLayer.Visibility==Visibility.Collapsed,"nested picker returns to period editor");
        click("AddPeriod");tap(DayCell(ui,today.AddDays(-12)));tap(DayCell(ui,today.AddDays(-3)));click("ApplyDates");
        Test(((TextBlock)ui.Ui.FindName("PeriodTotal")).Text.Contains("3 段"),"duplicate custom period charged once");
        click("AddPeriod");tap(DayCell(ui,today.AddDays(-16)));click("ApplyDates");
        click("AddPeriod");tap(DayCell(ui,today.AddDays(-8)));click("CancelDates");
        Screen(ui,Path.Combine(folder,"custom-many.png"),1044,765);
        click("ApplyPeriods");
        Test(footer.Text.Contains("4 段")&&footer.Text.Contains("48 份"),"multiple rolling and custom periods combined, one cancelled");
        click("EditPeriods");click("ClearPeriods");click("CancelPeriods");
        Test(footer.Text.Contains("48 份"),"cancel multi draft preserves confirmed choices");
        click("SingleAgain");product.IsChecked=false;
        Test(((Button)ui.Ui.FindName("Import")).IsEnabled&&from.SelectedDate==today.AddDays(-30)&&to.SelectedDate==today.AddDays(-1),"single restored to first selection");
        click("Yesterday");
        var jan=new DateTime(2026,1,1);
        var options=ReportPeriod.Presets(jan);
        Test(!options[6].Valid(jan)&&!options[8].Valid(jan)&&options[7].First==new DateTime(2025,12,1)&&options[9].First==new DateTime(2025,10,1)&&options[9].Last==jan.AddDays(-1),"calendar month and quarter through yesterday on Jan 1");
        var leap=ReportPeriod.Presets(new DateTime(2024,3,1));
        Test(leap[7].First==new DateTime(2024,2,1)&&leap[7].Last==new DateTime(2024,2,29),"leap month and quarter boundary");
        Test((leap[5].Last-leap[5].First).Days==89&&(leap[4].Last-leap[4].First).Days==29,"rolling month/quarter use 30 and 90 inclusive days");
        var late=ReportPeriod.Presets(new DateTime(2026,12,30));
        var four=new[]{late[2],late[8],late[0],late[6]};
        Test(PeriodFolder.Title(four,7)=="2026.10.01-12.29 广告视频商品（4段）","multi folder uses selected dates in any order");
        Test(PeriodFolder.Title(new[]{late[2],late[8]},2)=="2026.10.01-12.29 视频（2段）","video-only title");
        Test(PeriodFolder.Title(new[]{options[7],options[1]},1)=="2025.12.01-2026.1.01 广告（2段）","year boundary in parent folder");
        var home=Path.Combine(folder,"folders");
        var one=new PeriodFolder(home,four,7);
        Test(one.Location==null&&!Directory.Exists(home),"no folder created for an unsaved batch");
        string dir=one.Reserve();
        File.WriteAllText(Path.Combine(dir,"other.txt"),"keep");
        Test(dir==one.Reserve()&&Directory.GetDirectories(home).Length==1,"same output folder reused on retry");
        var two=new PeriodFolder(home,four,7);
        Test(two.Reserve()==dir+" (2)"&&Directory.GetFileSystemEntries(two.Location).Length==0&&File.ReadAllText(Path.Combine(dir,"other.txt"))=="keep","new run never merges with old");
        File.WriteAllText(dir+" (3)","keep");
        var third=new PeriodFolder(home,four,7);
        Test(third.Reserve()==dir+" (4)"&&File.ReadAllText(dir+" (3)")=="keep","skip colliding files as well as folders");
        Directory.Move(third.Location,third.Location+" moved");
        Reject(delegate{third.Reserve();},"moved folder cannot silently scatter a resumed batch");
        var april=ReportPeriod.Presets(new DateTime(2026,4,2));
        Test(ReportPeriod.Unique(new[]{april[0],april[6],april[8]}).Length==1,"duplicate natural days merged");
    }
}
}
