using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using System.Windows.Automation;
using A=System.Windows.Automation.AutomationElement;

namespace MyShop {
// Guard only operations that can cause the browser to open a window. Work
// already in flight (especially a Save As prompt) must keep being serviced.
// Never collect key contents, coordinates, application names or window titles.
internal sealed class QuietMode {
    internal const uint Gap=1400;
    internal const int Pulse=75;
    readonly Func<bool> enabled;
    readonly Func<uint?> lastTyping;
    internal QuietMode(Func<bool> active,Func<uint?> keyboard=null){enabled=active;lastTyping=keyboard;}
    internal bool TypingAt(uint now){return lastTyping!=null&&Recent(now,lastTyping());}
    internal bool Enabled {get{return enabled!=null&&enabled();}}
    internal static readonly QuietMode Off=new QuietMode(null);
    internal static bool Recent(uint now,uint? last){
        if(!last.HasValue)return false;
        uint elapsed=unchecked(now-last.Value);
        // A stamp sampled just after the clock tick is recent as well.
        return elapsed<Gap||elapsed>UInt32.MaxValue-250;
    }
    internal static bool YieldWhileBusy(Func<bool> active,Func<bool> busy,Action pulse,
                                        CancellationToken stop,Action<string> phase,Func<bool> interrupted){
        bool waited=false;
        while(true){
            stop.ThrowIfCancellationRequested();
            if(!active()||(interrupted!=null&&interrupted())||!busy())break;
            if(!waited)phase("等键盘空闲后继续");
            waited=true;
            pulse();
        }
        stop.ThrowIfCancellationRequested();
        if(waited)phase("继续核对店铺和报表");
        return waited;
    }
    internal bool Wait(CancellationToken stop,Action<string> phase,Func<bool> interrupted=null){
        stop.ThrowIfCancellationRequested();
        if(!Enabled)return false;
        return YieldWhileBusy(enabled,delegate{
            // Never use the desktop's mixed pointer/keyboard clock to gate downloads.
            return TypingAt(unchecked((uint)Environment.TickCount));
        },delegate{if(stop.WaitHandle.WaitOne(Pulse))stop.ThrowIfCancellationRequested();},stop,phase,interrupted);
    }
    internal static string DeferredReason(string reason){
        string text=reason??"";
        if(text.Contains("已有一个另存为")||text.Contains("存在此前的另存为"))
            return "这家店有之前的「另存为」窗口，已保留。请先检查原件，手动保存后可拖入助手整理。";
        return text.Replace("「已处理，继续」","「补齐缺失表格」")
            .Replace("点继续","点「补齐缺失表格」").Replace("再继续。","再点「补齐缺失表格」。");
    }
}
// This path performs reversible navigation only. It never presses a grouping
// option. A minimized browser must demonstrate real, fresh state changes before
// the normal, single submission path can use the menu.
internal sealed class QuietReport {
    readonly Request query;
    readonly Func<Page> read;
    readonly Func<Page,Item,bool,bool> navigate;
    readonly Func<Page,Item,bool> callable;
    readonly Action<int> delay;
    readonly CancellationToken stop;
    internal QuietReport(Request q,Func<Page> snapshot,Func<Page,Item,bool,bool> nav,
                         Func<Page,Item,bool> canInvoke,Action<int> pause,CancellationToken token){
        query=q;read=snapshot;navigate=nav;callable=canInvoke;delay=pause;stop=token;
    }
    internal static bool Same(Page seed,Page p,Request q){
        return seed!=null&&p!=null&&seed.Window!=IntPtr.Zero&&p.Window==seed.Window&&p.Shop==seed.Shop&&
            q.Shops.Contains(p.Shop)&&!seed.NeedRegion&&!p.NeedRegion&&seed.Site==p.Site&&
            !String.IsNullOrEmpty(p.Site)&&p.Site!="!"&&seed.Pending==0&&p.Pending==0&&p.ProductView&&
            (p.Report==0||p.Report==1)&&p.Days.Count==2&&!Flow.Blocked(p)&&!p.DisabledAccount&&
            !p.Nodes.Any(x=>x.Index>p.ListStart&&!Page.InData(x)&&(x.Role==ControlType.Window||
                x.Text.Contains("livecampaigndata")||x.Is("登录")||x.Is("验证")))&&
            p.ExportButton()!=null&&p.ExportButton().Enabled;
    }
    internal static string Shortcut(Page p,Request q){
        if((p.Site!="MY"&&p.Site!="SG")||q.Start!=q.End)return null;
        var today=Common.Today;
        return q.Start==today?"今天":q.Start==today.AddDays(-1)?"昨天":null;
    }
    internal static bool Eligible(Page p,Request q){
        return Same(p,p,q)&&!p.Calendar&&(p.Matches(q)||Shortcut(p,q)!=null);
    }
    Page After(Page seed,Func<Page,bool> ready){
        for(int i=0;i<5;i++){
            stop.ThrowIfCancellationRequested();
            delay(i==0?180:300);
            var p=read();
            if(p==null)continue;
            if(!Same(seed,p,query))return null;
            if(ready(p))return p;
        }
        return null;
    }
    bool Go(Page p,Item target,bool calendar=false){
        stop.ThrowIfCancellationRequested();
        if(target==null||!target.Enabled||target.Under(ControlType.Window))return false;
        if(calendar){
            if(!p.Calendar||!CalendarTools.Contains(p,target))return false;
        }else if(target!=p.DateButton&&target!=p.ExportButton()&&target!=p.FilterTab(0)&&target!=p.FilterTab(1))return false;
        return navigate(p,target,calendar);
    }
    internal bool OpenedCalendar;
    Page ChooseDay(Page p){
        var label=Shortcut(p,query);
        if(label==null||p.Menu||p.Calendar||!Go(p,p.DateButton))return null;
        OpenedCalendar=true;
        var pop=After(p,x=>x.Calendar&&x.Report==p.Report&&!x.Menu&&p.Days.SequenceEqual(x.Days));
        if(pop==null||label!=Shortcut(pop,query)||!Go(pop,pop.Find(label),true))return null;
        delay(360);
        var now=read();
        if(!Same(p,now,query)||now.Menu||now.Report!=p.Report)return null;
        if(now.Calendar){
            if(!Go(now,CalendarTools.Confirm(now),true))return null;
        }else if(now.Matches(query))return now;
        return After(p,x=>!x.Calendar&&!x.Menu&&x.Report==p.Report&&x.Matches(query));
    }
    internal Page TryMenu(Page seed,int kind){
        stop.ThrowIfCancellationRequested();
        if(!query.Wants(kind)||!Eligible(seed,query))return null;
        delay(200);
        var p=read();
        if(!Same(seed,p,query)||!Desktop.ReportWindow.Stable(seed,p))return null;
        // Never trust a menu already present in a minimized, possibly frozen
        // tree. Ask for a close/open transition and check the resulting headers.
        if(p.Menu){
            if(!Flow.ValidGroup(p,p.Report)||!Go(p,p.ExportButton()))return null;
            p=After(seed,x=>!x.Menu&&!x.Calendar&&x.Report==seed.Report&&x.Days.SequenceEqual(seed.Days));
            if(p==null)return null;
        }
        if(p.Report!=kind){
            var old=p;
            if(!Flow.CanSwitch(old,p,kind)||!Go(p,p.FilterTab(kind)))return null;
            p=After(seed,x=>x.Report==kind&&!x.Calendar&&!x.Menu&&x.Days.SequenceEqual(old.Days));
            if(p==null)return null;
        }
        if(!p.Matches(query)){
            p=ChooseDay(p);
            if(p==null)return null;
        }
        delay(300);
        var before=read();
        if(!Same(seed,before,query)||!Flow.MayOpenMenu(p,before,query,kind)||!Go(before,before.ExportButton()))return null;
        var menu=After(seed,x=>x.Report==kind&&x.Matches(query)&&!x.Calendar&&Flow.ValidGroup(x,kind));
        if(menu==null)return null;
        delay(540);
        var fresh=read();
        if(!Same(seed,fresh,query)||!Desktop.ReportWindow.Stable(menu,fresh)||!Flow.ValidGroup(fresh,kind)||
            !ExportTrail.StableHistory(menu,fresh,kind,query)||fresh.HistoryBusy())return null;
        var option=fresh.Option(kind==0?"按天":"汇总");
        if(option==null||!option.Enabled||option.Under(ControlType.Window)||!callable(fresh,option))return null;
        stop.ThrowIfCancellationRequested();
        return fresh;
    }
}
// Bind every retry to the report, store, date range, region and window of
// one confirmed submission. A pre-existing error alone is never a trigger.
internal enum Receipt { Unchanged, Processing, Download, Failed }
internal sealed class ExportTrail {
    internal const int MaxRetries=2;
    readonly string baseline,shop,site;
    readonly int kind;
    readonly IntPtr window;
    readonly Request request;
    readonly bool enabled;
    string failure;
    double failedAt;
    internal ExportTrail(Page menu,Request q,int type){
        request=q;kind=type;
        if(menu==null)return;
        shop=menu.Shop;site=menu.Site;window=menu.Window;
        baseline=States(menu);
        enabled=(type==0||type==1)&&window!=IntPtr.Zero&&request.Shops.Contains(shop)&&Matches(menu)&&
            Flow.ValidGroup(menu,type)&&menu.Find("导出历史记录")!=null&&!menu.HistoryBusy()&&
            !baseline.Contains("P")&&!baseline.Contains("?");
    }
    bool Matches(Page p){
        return p!=null&&p.Window==window&&p.Shop==shop&&p.Site==site&&!p.NeedRegion&&p.ProductView&&p.Menu&&!p.Calendar&&p.Report==kind&&p.Matches(request);
    }
    string States(Page p){return new string(p.History(kind,request).Select(p.RowState).ToArray());}
    internal static bool StableHistory(Page a,Page b,int kind,Request request){
        if(a==null||b==null||!a.Menu||!b.Menu||a.Shop!=b.Shop||a.Window!=b.Window||a.Site!=b.Site||
            (a.Find("导出历史记录")==null)!=(b.Find("导出历史记录")==null))return false;
        return a.History(kind,request).Select(a.RowState).SequenceEqual(b.History(kind,request).Select(b.RowState));
    }
    internal static bool NewHead(string old,string now){
        if(old==null||String.IsNullOrEmpty(now)||old==now||now.Length<old.Length||now.Length>old.Length+1)return false;
        // Supports a capped list where insertion also removes its oldest entry.
        return now.Substring(1)==old.Substring(0,now.Length-1);
    }
    internal Receipt Inspect(Page p,out Item row) {
        row=null;
        if(!enabled||!Matches(p))return Receipt.Unchanged;
        var rows=p.History(kind,request);
        if(rows.Count==0||!p.FirstHistory(rows[0]))return Receipt.Unchanged;
        string now=new string(rows.Select(p.RowState).ToArray());
        if(now.Contains("?")||!Flow.ValidGroup(p,kind))return Receipt.Unchanged;
        if(now.Contains("P")||p.HistoryBusy())return Receipt.Processing;
        // If a pending entry vanishes, the old top row is still a historical record.
        // Even after seeing progress we require a distinct insertion against the original snapshot.
        if(!NewHead(baseline,now))return Receipt.Unchanged;
        row=rows[0];
        return now[0]=='F'?Receipt.Failed:Receipt.Download;
    }
    internal bool Confirmed(Page p,Receipt current,double seconds,int retries){
        if(current!=Receipt.Failed){failure=null;return false;}
        string signature=States(p);
        if(failure!=signature){failure=signature;failedAt=seconds;return false;}
        return seconds-failedAt>=(retries==0?2.0:retries==1?5.0:1.2);
    }
    internal static bool CanRepeat(int retries,bool automatic,bool savePending,bool clicked,bool received,bool stopped){
        return retries>=0&&retries<MaxRetries&&automatic&&!savePending&&!clicked&&!received&&!stopped;
    }
}
internal sealed class ReportUnavailable : Exception {
    internal readonly int Line;
    internal ReportUnavailable(string message,[System.Runtime.CompilerServices.CallerLineNumber] int line=0):base(message){Line=line;}
}
internal sealed partial class Flow {
    readonly Request req;
    readonly Batch batch;
    readonly CancellationToken stop;
    readonly Func<string,bool> assist;
    readonly Action<string,string> status;
    readonly Action<string> log;
    string shop;
    IntPtr window;
    Desktop.ReportWindow surface;
    internal QuietMode Quiet=QuietMode.Off;
    void QuietStep(string phase){status(shop,phase);Note(phase);}
    bool WaitForGap(Stopwatch timer=null,FreshFiles inFlight=null){
        if(!Quiet.Enabled)return false;
        if(timer!=null)timer.Stop();
        try{
            // After a request the result may arrive without a Save As dialog.
            // Resume the file loop even while the operator is still typing.
            bool received=false;
            var elapsed=Stopwatch.StartNew();
            bool waited=Quiet.Wait(stop,QuietStep,delegate{
                if(!Desktop.IsWindowEnabled(window))return true;
                if(inFlight==null||elapsed.ElapsedMilliseconds<600)return false;
                elapsed.Restart();
                received=inFlight.ReceivedAnything();
                return received;
            });
            return waited||received;
        }finally{if(timer!=null)timer.Start();}
    }
    internal Flow(Batch b, CancellationToken token, Action<string,string> phase, Func<string,bool> helper) {
        batch=b;req=b.Query;stop=token;status=phase??delegate(string s,string state){};assist=helper;log=b.Log;
    }
    internal static string Describe(Page page) {
        if(page.Compass)return "商品数据页已打开";
        if(page.Pending==3)return "可打开商品数据页";
        if(page.Pending==1)return "可选中广告页";
        if(page.Pending==2)return "可打开广告页";
        return (page.Report<0?"等待表格":Common.Types[page.Report])+"  ·  "+page.Range;
    }
    internal static string State(List<Page> pages,string shop) {
        var match=pages.Where(p=>p.Shop==shop).ToList();
        if(match.Count==0)return "未找到广告页";
        if(match.Count>1)return "有多个窗口";
        return Describe(match[0]);
    }
    internal Action<string,EventCode> Record;
    internal Action<string,int> SaveTiming;
    internal Action<string,Exception> OnFault;
    void Trace(EventCode code,string store=null){
        if(Record!=null)Record(store??shop,code);
    }
    void Note(string message){log(shop+"  ·  "+message);}
    void Pause(int ms){if(stop.WaitHandle.WaitOne(ms))stop.ThrowIfCancellationRequested();}
    bool Help(string message) {
        stop.ThrowIfCancellationRequested();
        if(!req.Assisted || assist==null)return false;
        Trace(SupportLog.Reason(message));
        if(Quiet.Enabled){
            Trace(EventCode.待人工处理先继续其他店);
            Note("本店待补，继续处理其余店铺。"+QuietMode.DeferredReason(message));
            return false;
        }
        status(shop,"等你确认");
        bool ok=assist(shop+"　"+message);
        Trace(ok?EventCode.已处理继续:EventCode.跳过这家);
        stop.ThrowIfCancellationRequested();
        return ok;
    }
    Page Current() {
        stop.ThrowIfCancellationRequested();
        Page page=null;
        try {page=Page.Read(window);}
        catch(Exception e){if(!Desktop.MayRead(e))throw;}
        if(page==null || page.Shop!=shop)throw new Issue("当前窗口不再是目标广告页，已停止该店操作。");
        CheckSite(page,shop);
        TrackFront();
        return page;
    }
    internal static void CheckSite(Page page,string shop) {
        if(page.NeedRegion)throw new Issue("该商家中心使用多站点入口，请先在后台切到所需国家并打开「店铺广告」再继续。");
        Markets.Check(shop,page.Site,true);
    }
    Page Await(Func<Page,bool> cond, int seconds) {
        var watch=Stopwatch.StartNew();
        do{
            Pause(450);
            Page p=Current();
            if(cond(p))return p;
        } while(watch.Elapsed.TotalSeconds<seconds);
        return null;
    }
    void TrackFront(){
        if(surface!=null&&surface.EnteredFront())Trace(EventCode.店铺窗口进入前台);
    }
    bool Press(Page p,Item target,bool calendar=false,bool directOnly=false,Action dispatch=null){
        stop.ThrowIfCancellationRequested();
        if(target==null || p.Window!=window || p.Shop!=shop || !Desktop.IsZiNiao(window))return false;
        try{return p.Perform(target,calendar,directOnly,dispatch);}
        catch(Exception e){if(!Desktop.MayRead(e))throw;return false;}
    }
    // Distinguish an inaccessible control from an action that reached the
    // provider but lost its response. The latter must not trigger another click.
    bool Submit(Page menu,int kind,bool minimized,out bool uncertain){
        uncertain=false;
        if(!ValidGroup(menu,kind)||!req.Wants(kind)||menu.Report!=kind)return false;
        string label=kind==0?"按天":"汇总";
        var target=menu.Option(label);
        bool dispatched=false;
        bool ok=Press(menu,target,false,minimized,delegate{
            stop.ThrowIfCancellationRequested();
            if(dispatched||!Desktop.IsWindowEnabled(window)||Desktop.IsIconic(window)!=minimized||
               SaveReportDialog.Find(window)!=IntPtr.Zero||!Desktop.IsZiNiao(window))
                throw new Issue("提交前窗口发生变化，未申请导出。请核对后补齐原表。");
            dispatched=true;
        });
        uncertain=!ok&&dispatched;
        if(uncertain){
            Trace(EventCode.已调用导出等待回执);
            Note("网页未返回提交结果，先等本次下载，不再点击导出。");
        }
        return ok||uncertain;
    }
    bool SelectDay(DateTime day) {
        for(int i=0;i<25;i++){
            var pg=Current();
            if(!pg.Calendar){Note("选择 "+Common.Show(day)+" 前，日期选择器已关闭。");return false;}
            var hit=CalendarTools.Day(pg,day);
            if(hit!=null){
                if(!Press(pg,hit,true)){Note("日期控件未响应  "+Common.Show(day)+"  "+pg.Capabilities(hit));return false;}
                Pause(480);return true;
            }
            var arrow=CalendarTools.Move(pg,day);
            if(!Press(pg,arrow,true)){
                Note("未能在日历中选中 "+Common.Show(day)+"。"+String.Join("，",CalendarTools.Debug(pg)));
                return false;
            }
            Pause(580);
        }
        return false;
    }
    bool Calendar(Page p) {
        if(!p.Calendar && !Press(p,p.DateButton)){Note("广告列表日期按钮未响应。");return false;}
        var pop=Await(x=>x.Calendar,4);
        if(pop==null){Note("没有检测到已展开的日期选择器。");return false;}
        bool chosen=false;
        if((p.Site=="MY"||p.Site=="SG") && req.Start==req.End && (req.Start==Common.Today || req.Start==Common.Today.AddDays(-1))){
            chosen=Press(pop,pop.Find(req.Start==Common.Today?"今天":"昨天"),true);
            if(chosen)Pause(520);
        }
        if(!chosen){
            Note("正在定位所选日期。"+String.Join("，",CalendarTools.Debug(pop)));
            if(!SelectDay(req.Start))return false;
            if(!SelectDay(req.End))return false;
        }
        pop=Current();
        if(pop.Calendar && !Press(pop,CalendarTools.Confirm(pop),true)){Note("无法确认所选日期。");return false;}
        var done=Await(x=>x.Matches(req)&&!x.Calendar,12);
        if(done==null){Note("网页暂未显示选择的日期，当前为 "+Current().Range+"。");return false;}
        Pause(1250);
        return true;
    }
    void EnsureDate(){
        var p=ReadyWindow(Current());
        if(p.Matches(req)&&!p.Calendar)return;
        if(p.Menu&&!p.Calendar)p=CloseReportMenu(p);
        SelectRange(p);
    }
    void SelectRange(Page p){
        status(shop,"设置列表日期");
        Note("准备选择 "+req.Period);
        var initial=p;
        for(int attempt=0;attempt<2;attempt++){
            if(Calendar(p))return;
            p=Current();
            if(p.Matches(req)&&!p.Calendar)return;
            // A dashboard can finish initialization just as its date picker opens.
            // Only retry the date control if the exact preexisting state returned.
            if(attempt==0&&Reverted(initial,p,req,initial.Report)){
                Note("页面刚加载完成，日期选择器已关闭，正在重新设置原定区间。");
                Pause(1100);p=Current();
                if(p.Matches(req)&&!p.Calendar)return;
                if(Reverted(initial,p,req,initial.Report))continue;
            }
            break;
        }
        if(!Help("请在「广告计划列表」右上角设为 "+req.Period+"，确认后点继续。"))throw new Issue("列表日期未确认，请在网页设置所选日期后重试。");
        p=Current();
        if(!p.Matches(req)||p.Calendar)throw new Issue("广告计划列表日期仍未匹配。");
    }
    internal static int[] ReportOrder(Request q,int active){
        // Never navigate away from a selected, ready table just to enforce an arbitrary order.
        return q.Kinds.Where(k=>k!=Goods).OrderBy(k=>k==active?0:1).ToArray();
    }
    internal static bool CanSwitch(Page original,Page p,int target){
        if(target!=0&&target!=1||!Desktop.ReportWindow.Suitable(original,p)||p.Pending!=0||original.Pending!=0||
            original.Site!=p.Site||original.Report!=p.Report||p.Report!=1-target||!original.Days.SequenceEqual(p.Days)||
            !original.ProductView||original.Calendar||p.Calendar||p.Menu||p.ExportButton()==null)return false;
        var tab=p.FilterTab(target);
        return tab!=null&&tab.Enabled&&!Page.InData(tab)&&!Blocked(p);
    }
    internal static bool Blocked(Page p){
        return p.Nodes.Any(x=>!Page.InData(x)&&(x.Is("请完成验证")||x.Is("登录已过期")||x.Is("登录超时")||x.Is("验证你的身份")));
    }
    Page ReadyWindow(Page entry){
        stop.ThrowIfCancellationRequested();
        if(surface==null)return entry;
        return surface.Ready(entry,stop,delegate(string step){status(shop,step);Note(step);});
    }
    void ReturnWindow(){
        var previous=surface;surface=null;
        if(previous!=null)previous.Dispose();
    }
    Page CloseReportMenu(Page p){
        if(!p.Menu)return p;
        if(!Desktop.IsWindowEnabled(window)||SaveReportDialog.Find(window)!=IntPtr.Zero||p.Calendar||Blocked(p))
            throw new Issue("有待处理的弹窗，未操作报表菜单。");
        Press(p,p.ExportButton());
        var closed=Await(x=>!x.Menu&&x.ProductView&&x.Report==p.Report,5);
        if(closed==null)throw new Issue("未能收起报表菜单，未提交导出。请稍后补齐原表。");
        return closed;
    }
    void EnsureTab(int kind){
        var p=ReadyWindow(Current());
        if(p.Calendar)throw new Issue("日期选择器未关闭，请先确认日期。");
        if(p.Report==kind)return;
        if(p.Report<0||!p.ProductView||p.Days.Count!=2||p.ExportButton()==null){
            p=Await(x=>x.Report>=0&&x.ProductView&&x.Days.Count==2&&x.ExportButton()!=null,8);
            if(p==null)throw new Issue("未识别到稳定的商品报表，未提交。可稍后补齐原表。");
            if(p.Report==kind)return;
        }
        var original=CloseReportMenu(p);
        string type=Common.Types[kind];
        for(int attempt=0;attempt<3;attempt++){
            if(attempt>0)Pause(700);
            p=ReadyWindow(Current());
            if(p.Report==kind&&p.ProductView&&!p.Calendar)return;
            if(!CanSwitch(original,p,kind)||Desktop.IsIconic(window)||!Desktop.IsWindowEnabled(window)||
                SaveReportDialog.Find(window)!=IntPtr.Zero)
                throw new Issue("切换报表前页面或日期发生变化，未提交。请核对后补齐原表。");
            status(shop,attempt==0?"切换至"+type:"重试切换 "+attempt+"/2");
            if(attempt>0)Note("仍在原表，重新切换至"+type+"（"+attempt+"/2）。未申请导出。");
            stop.ThrowIfCancellationRequested();
            bool invoked=attempt==1&&p.AlternateTab(kind);
            if(!invoked)invoked=Press(p,p.FilterTab(kind));
            // A timed-out accessibility action may already have reached Chromium.
            // Always observe the destination before considering another invocation.
            var chosen=Await(x=>x.Report==kind&&x.ProductView&&!x.Calendar&&x.Days.Count==2&&x.ExportButton()!=null,invoked?7:3);
            if(chosen!=null){Pause(900);return;}
        }
        var final=ReadyWindow(Current());
        if(final.Report==kind&&final.ProductView&&!final.Calendar)return;
        if(CanSwitch(original,final,kind)&&Desktop.IsWindowEnabled(window)&&SaveReportDialog.Find(window)==IntPtr.Zero)
            throw new ReportUnavailable(type+" 未能切换，尚未申请导出。稍后点「补齐缺失表格」。");
        throw new Issue("报表状态已变化，未确认切换。请核对后补齐原表。");
    }
    void Verify(Page p,int kind) {
        if(p.Window!=window||p.Shop!=shop)throw new Issue("店铺窗口发生变化，已停止该店操作。");
        CheckSite(p,shop);
        if(!p.Matches(req))throw new Issue("网页当前显示 "+p.Range+"，与选择的 "+req.Period+" 不同。已停止该店操作。");
        if(p.Report!=kind||p.Calendar)throw new Issue("表头或日期选择器发生变化，已停止该店操作。");
        if(!p.ProductView)throw new Issue("未找到商品报表页，请在「商品 GMV Max」下打开广告计划列表。");
        if(Blocked(p))
            throw new Issue("请在紫鸟内完成登录或验证。");
        if(p.Nodes.Any(x=>x.Index>p.ListStart && !Page.InData(x) && x.Text.Contains("livecampaigndata")))
            throw new Issue("检测到直播报表。请切换到商品 GMV Max。");
    }
    Page Menu(Page p,int kind) {
        Verify(p,kind);
        if(p.Menu)return p;
        if(!Press(p,p.ExportButton()))return null;
        return Await(x=>x.Menu,4);
    }
    internal static bool MayOpenMenu(Page before,Page after,Request target,int kind){
        return (kind==0||kind==1)&&before!=null&&after!=null&&before.Window!=IntPtr.Zero&&before.Window==after.Window&&
            before.Shop==after.Shop&&target.Shops.Contains(after.Shop)&&before.Site==after.Site&&!before.NeedRegion&&!after.NeedRegion&&
            before.ProductView&&after.ProductView&&before.Report==kind&&after.Report==kind&&before.Matches(target)&&after.Matches(target)&&
            !before.Calendar&&!after.Calendar&&!after.Menu&&!Blocked(after)&&after.ExportButton()!=null&&after.ExportButton().Enabled;
    }
    Page SubmissionMenu(Page p,int kind){
        for(int attempt=0;attempt<2;attempt++){
            p=ReadyWindow(p);
            Verify(p,kind);
            if(p.Menu)return p;
            if(!Desktop.IsWindowEnabled(window)||SaveReportDialog.Find(window)!=IntPtr.Zero)
                throw new Issue("请先处理本店弹窗，未提交导出。");
            var menu=Menu(p,kind);
            if(menu!=null)return menu;
            Pause(850);
            var again=ReadyWindow(Current());
            Verify(again,kind);
            if(again.Menu)return again;
            if(!MayOpenMenu(p,again,req,kind))break;
            if(attempt==0){
                status(shop,"重新打开导出菜单");
                Note("导出菜单还未显示，再打开一次菜单。未申请导出。");
                p=again;
            }
        }
        throw new ReportUnavailable(Common.Types[kind]+" 的导出菜单未能打开，尚未申请导出。稍后点「补齐缺失表格」。");
    }
    internal static bool Reverted(Page initial,Page current,Request target,int kind){
        return (kind==0||kind==1)&&initial!=null&&current!=null&&initial.Shop==current.Shop&&target.Shops.Contains(current.Shop)&&initial.Window==current.Window&&
            initial.Site==current.Site&&!current.NeedRegion&&initial.Report==kind&&current.Report==kind&&current.ProductView&&!current.Calendar&&
            initial.Days.Count==2&&!initial.Matches(target)&&current.Days.SequenceEqual(initial.Days);
    }
    Page Settled(int kind){
        var watch=Stopwatch.StartNew();
        Page last=null;
        do{
            var p=Current();
            if(p.Report>=0&&p.Report!=kind)throw new Issue("网页切到了其他报表，未提交。请保持选中的店铺窗口不变。");
            if(p.Report==kind&&p.ProductView&&!p.Calendar&&p.Days.Count==2&&p.ExportButton()!=null){
                if(last!=null&&last.Days.SequenceEqual(p.Days)&&p.Menu==last.Menu&&
                    (!p.Menu||ExportTrail.StableHistory(last,p,kind,req)))return p;
                last=p;
            }else last=null;
            Pause(540);
        }while(watch.Elapsed.TotalSeconds<13);
        throw new Issue("表格还在加载。请等日期和表头显示完整后重试。");
    }
    Page BackgroundSnapshot(){
        stop.ThrowIfCancellationRequested();
        if(surface==null||!surface.LiveMinimized())return null;
        var next=Page.Read(window);
        if(next==null||!surface.LiveMinimized())return null;
        if(next.Shop!=shop)throw new Issue("后台读取时店铺身份已变化，未提交。请核对广告账户。");
        CheckSite(next,shop);
        if(Blocked(next))throw new Issue("请先在紫鸟处理登录或验证，然后补齐缺表。");
        return next;
    }
    Page BackgroundMenu(int kind){
        if(!Quiet.Enabled||surface==null||!surface.LiveMinimized()||req.ResumeSave)return null;
        var probe=new QuietReport(req,BackgroundSnapshot,
            delegate(Page page,Item target,bool calendar){
                return surface.LiveMinimized()&&Press(page,target,calendar,true);
            },delegate(Page page,Item target){return page.DirectOption(target);},Pause,stop);
        Page seed=null;
        try{
            seed=BackgroundSnapshot();
            if(!QuietReport.Eligible(seed,req))return null;
            QuietStep("正在后台核对报表");
            var result=probe.TryMenu(seed,kind);
            if(result!=null&&surface.LiveMinimized()){
                Verify(result,kind);
                Trace(EventCode.已在最小化状态核对菜单);
                return result;
            }
        }catch(Exception e){if(!Desktop.MayRead(e))throw;}
        Trace(EventCode.后台读取未就绪);
        Note("最小化时未能确认页面响应，改为展开并重新核对。尚未请求导出。");
        // The only popup that can be continued here is a date picker that
        // we just opened, on the same authenticated shop and active tab.
        if(probe.OpenedCalendar){
            var p=ReadyWindow(Current());
            if(p.Calendar&&QuietReport.Same(seed,p,req)&&p.Report==kind&&!p.Menu){
                SelectRange(p);
            }
        }
        return null;
    }
    // Only navigation and date selection here. A failed submission has a separate, bounded retry policy.
    Page PrepareMenu(int kind,out Page p){
        EnsureTab(kind);
        var before=Current();
        for(int attempt=0;attempt<2;attempt++){
            if(attempt>0){
                status(shop,"重新核对日期");
                Note("后台恢复了初始区间 "+before.Range+"，本次尚未提交导出，自动重选一次。");
                Pause(900);
            }
            EnsureDate();
            p=Settled(kind);
            if(attempt==0&&Reverted(before,p,req,kind))continue;
            Verify(p,kind);
            var menu=SubmissionMenu(p,kind);
            if(attempt==0&&Reverted(before,menu,req,kind))continue;
            Verify(menu,kind);
            var check=Settled(kind);
            if(attempt==0&&Reverted(before,check,req,kind))continue;
            Verify(check,kind);
            if(!check.Menu)throw new Issue("导出菜单已关闭。请等页面稳定后重试。");
            p=check;
            return check;
        }
        throw new Issue("后台日期没有稳定在选择的区间，未提交。");
    }
    internal static bool ValidGroup(Page menu,int kind){
        return menu!=null&&menu.Menu&&menu.Option("汇总")!=null&&
            (kind==0?menu.Option("按天")!=null:kind==1&&menu.Option("按天")==null);
    }
    // Check for a modal frequently without repeatedly enumerating files or
    // rebuilding a large browser accessibility tree. No detached polling task.
    internal const int ModalSlice=75;
    internal static IntPtr WatchSave(Func<IntPtr> find,Action<int> pause,int interval,CancellationToken token){
        for(int remaining=interval;;){
            token.ThrowIfCancellationRequested();
            IntPtr dialog=find();
            if(dialog!=IntPtr.Zero||remaining<=0)return dialog;
            int step=Math.Min(ModalSlice,remaining);
            pause(step);remaining-=step;
        }
    }
    internal Original Fetch(int kind) {
        string type=Common.Types[kind],group=kind==0?"按天":"汇总";
        status(shop,"准备"+type);
        bool pending=SaveReportDialog.Find(window)!=IntPtr.Zero;
        bool inherited=pending;
        if(pending&&!req.ResumeSave){
            if(!Help("已有一个另存为窗口。如果这是本店「"+type+"」本次日期的文件，点继续让助手核对并保存。否则请先手工处理，再重试。"))
                throw new Issue("存在此前的另存为窗口。请先处理该窗口，或从助手界面确认接续保存。");
            pending=SaveReportDialog.Find(window)!=IntPtr.Zero;
        }
        Page p,menu;
        bool minimizedProof=false;
        if(pending){p=Current();Verify(p,kind);menu=null;}
        else {
            WaitForGap();
            menu=BackgroundMenu(kind);
            minimizedProof=menu!=null;
            if(menu==null)menu=PrepareMenu(kind,out p);
            else p=menu;
        }
        if(menu!=null&&menu.History(kind,req).Any(row=>menu.RowState(row)=='P'))
            throw new Issue("这家店相同日期和类型的报表仍在生成，未重复提交。请等它完成后检查下载目录。");
        if(menu!=null && !ValidGroup(menu,kind)){
            throw new Issue("导出分组选项与所选报表不符，请核对商品 GMV Max 页。");
        }
        // Never press a control retained across a pause. Re-read the verified
        // account, date, report, grouping and history before arming the watcher.
        while(menu!=null&&WaitForGap()){
            // Switching the preference off releases the wait. Reuse the menu
            // only if it is still the very same report after a verified wake.
            bool stay=minimizedProof&&Quiet.Enabled;
            var fresh=stay?BackgroundSnapshot():ReadyWindow(Current());
            if(fresh==null||!Desktop.ReportWindow.Stable(menu,fresh))throw new Issue("等待期间店铺窗口有变化，未提交。请重新核对。");
            minimizedProof=stay;
            Verify(fresh,kind);
            if(!ValidGroup(fresh,kind)||fresh.HistoryBusy()||!ExportTrail.StableHistory(menu,fresh,kind,req))
                throw new Issue("等待期间导出菜单或历史已变化，未提交。请核对后点「补齐缺失表格」。");
            menu=fresh;
        }
        var trail=new ExportTrail(menu,req,kind);
        int retries=0;
        bool reportedFailure=false;
        var files=new FreshFiles(req,shop,kind);
        bool submitted=pending,uncertain=false;
        var submittedUtc=DateTime.UtcNow;
        if(menu!=null){
            stop.ThrowIfCancellationRequested();
            if(!Desktop.IsWindowEnabled(window)||SaveReportDialog.Find(window)!=IntPtr.Zero)
                throw new Issue("提交前出现其他提示，未申请导出。请先检查本店。");
            // A directory scan can take time. Recheck the actual page and
            // grouped option immediately before the one allowed submission.
            var confirmed=minimizedProof?BackgroundSnapshot():Current();
            if(confirmed==null||!Desktop.ReportWindow.Stable(menu,confirmed)||!ValidGroup(confirmed,kind)||
                !ExportTrail.StableHistory(menu,confirmed,kind,req)||confirmed.History(kind,req).Any(row=>confirmed.RowState(row)=='P')||
                (minimizedProof&&(confirmed.HistoryBusy()||!confirmed.DirectOption(confirmed.Option(group)))))
                throw new Issue("导出前页面或弹窗已变化，未提交。请核对后补齐原表。");
            Verify(confirmed,kind);
            if(Desktop.IsIconic(window)!=minimizedProof||!Desktop.IsWindowEnabled(window)||SaveReportDialog.Find(window)!=IntPtr.Zero)
                throw new Issue("提交前窗口状态发生了变化，未申请导出。请核对后补齐原表。");
            submitted=Submit(confirmed,kind,minimizedProof,out uncertain);
            if(submitted&&!uncertain)Trace(EventCode.已提交导出);
        }
        if(!submitted){
            if(!Help("网页未提供可调用的导出控件。请在「"+type+"」点「导出 → "+group+"」，等原件下载完成再点继续。"))
                throw new Issue("未触发导出。请手动选择「"+type+" → 导出 → "+group+"」。");
        }
        status(shop,"等待"+type+"文件");
        Note(type+" · "+group+"，等待下载");
        var watch=Stopwatch.StartNew();
        bool busy=false,clicked=false,reopen=false;
        string chosenPath=null;
        TemporaryDownload temporary=null;
        int nextCheck=3;
        double savedAt=0;
        while(watch.Elapsed.TotalSeconds<105){
            bool looking=chosenPath==null&&submitted;
            IntPtr modal=IntPtr.Zero;
            if(looking)modal=WatchSave(delegate{return SaveReportDialog.Find(window);},Pause,600,stop);
            else Pause(450);
            TrackFront();
            if(modal!=IntPtr.Zero){
                var timer=Stopwatch.StartNew();
                bool front=Desktop.InFront(modal);
                try{
                    chosenPath=SaveReportDialog.Save(window,modal,req,shop,kind,delegate{Verify(Current(),kind);},stop,
                        !inherited&&!pending&&!uncertain&&!req.ResumeSave?submittedUtc:DateTime.MinValue,out temporary);
                }catch{
                    if(front)Trace(EventCode.保存窗口进入前台);
                    Trace(EventCode.已检测到另存为);
                    Trace(EventCode.已保留原窗口);
                    throw;
                }
                timer.Stop();
                files.Expected=chosenPath;
                clicked=true;
                savedAt=watch.Elapsed.TotalSeconds;
                if(front)Trace(EventCode.保存窗口进入前台);
                if(SaveTiming!=null)SaveTiming(shop,(int)Math.Min(timer.ElapsedMilliseconds,99999L));
                status(shop,"保存"+type);
                Note((temporary!=null?"本次临时表  ":"已在本店另存为  ")+chosenPath);
            }
            var x=files.Read();
            if(x!=null){
                Verify(Current(),kind);
                if(temporary!=null){
                    if(!temporary.Bind(x))batch.Warn(x.Key+" 临时表状态无法确认，保留在 "+temporary.Target);
                }else Note("原件未标记为本次临时表，原位置保留。");
                return x;
            }
            double elapsed=watch.Elapsed.TotalSeconds;
            if(!submitted && elapsed>4)break;
            if(chosenPath!=null&&elapsed-savedAt>18 && !File.Exists(chosenPath) && SaveReportDialog.Find(window)!=IntPtr.Zero)
                throw new Issue("另存为仍在等待确认。请在紫鸟检查提示，完成后点「整理已有原表」。");
            if(uncertain&&elapsed>45&&!files.ReceivedAnything())break;
            if(elapsed<nextCheck || clicked || !submitted || uncertain)continue;
            nextCheck=(int)elapsed+4;
            if(!Desktop.IsWindowEnabled(window))continue;
            p=Current();
            Verify(p,kind);
            if(p.HistoryBusy())busy=true;
            if(!p.Menu&&!reopen&&elapsed>6){
                if(!Desktop.IsWindowEnabled(window)||files.ReceivedAnything())continue;
                // A delayed native dialog can arrive just as history opens.
                // Resume the short dialog poll immediately, not a web-only wait.
                if(WaitForGap(watch,files)){nextCheck=0;continue;}
                if(!Desktop.IsWindowEnabled(window)||SaveReportDialog.Find(window)!=IntPtr.Zero)continue;
                reopen=true;
                Press(p,p.ExportButton(),false,Desktop.IsIconic(window));
                nextCheck=(int)elapsed+1;
                continue;
            }
            if(p.Menu){
                Item row;
                var receipt=trail.Inspect(p,out row);
                bool confirmed=trail.Confirmed(p,receipt,elapsed,retries);
                if(receipt==Receipt.Failed && !clicked && chosenPath==null && !pending && !files.ReceivedAnything()){
                    if(!confirmed){
                        nextCheck=(int)elapsed+2;
                        if(!reportedFailure){
                            Note(type+" · 新记录显示「无法导出」，正在复核本次状态。");
                            status(shop,"核对导出失败记录");reportedFailure=true;
                        }
                        continue;
                    }
                    stop.ThrowIfCancellationRequested();
                    if(SaveReportDialog.Find(window)!=IntPtr.Zero||!Desktop.IsWindowEnabled(window))continue;
                    if(retries>=ExportTrail.MaxRetries)
                        throw new ReportUnavailable(type+" · "+req.Period+" 后台仍显示「无法导出」，已重试 2 次。稍后可点「补齐缺失表格」。");
                    if(WaitForGap(watch,files)){nextCheck=0;continue;}
                    // Read controls again after the backoff. Never revive an older history row.
                    var retryPage=ReadyWindow(Current());Verify(retryPage,kind);
                    Item latest;
                    if(trail.Inspect(retryPage,out latest)!=Receipt.Failed||
                        !trail.Confirmed(retryPage,Receipt.Failed,watch.Elapsed.TotalSeconds,retries))continue;
                    if(!ExportTrail.CanRepeat(retries,submitted&&!pending,SaveReportDialog.Find(window)!=IntPtr.Zero,clicked,
                        files.ReceivedAnything(),stop.IsCancellationRequested))continue;
                    if(!ValidGroup(retryPage,kind)||!Desktop.IsWindowEnabled(window))
                        throw new Issue("重试前报表分组或窗口状态已变化，未重新提交。");
                    var freshTrail=new ExportTrail(retryPage,req,kind);
                    stop.ThrowIfCancellationRequested();
                    submittedUtc=DateTime.UtcNow;
                    if(!Submit(retryPage,kind,false,out uncertain))
                        throw new Issue("未能确认重试按钮。请先查看本店的导出历史，避免重复提交。");
                    retries++;trail=freshTrail;
                    Note(type+" · "+group+" · "+req.Period+" 已重新申请导出（"+retries+"/2）。");
                    status(shop,"重试"+type+" "+retries+"/2");
                    busy=false;reopen=false;reportedFailure=false;
                    nextCheck=2;watch.Restart();
                    continue;
                }
                if(receipt==Receipt.Download && elapsed>12 && !files.ReceivedAnything() && Desktop.IsWindowEnabled(window)){
                    stop.ThrowIfCancellationRequested();
                    if(WaitForGap(watch,files)){nextCheck=0;continue;}
                    if(p.DownloadRow(row)){
                        clicked=true;
                        Trace(EventCode.请求下载已生成的报表);
                        Note("已请求下载新生成的同日期文件");
                    }
                }
            }
            if(elapsed>24 && (files.LastProblem!=""|| !busy && !clicked) && req.Assisted && !Quiet.Enabled)break;
        }
        if(uncertain)throw new Issue(type+" 提交结果未确认，请先检查本店下载目录和导出历史。已有原件可直接拖入助手。");
        if(submitted && Help(type+" 暂未收到新文件。请核对下载目录，必要时在导出历史下载刚生成的 "+req.Period+" 报表，完成后点继续。")){
            for(int i=0;i<8;i++){
                Pause(600);
                var f=files.Read(); if(f!=null){Verify(Current(),kind);return f;}
            }
        }
        string why=files.LastProblem==""?"未收到符合店铺、日期、表头的新原件。请检查下载目录或另存为提示。":files.LastProblem;
        throw new Issue(type+"  "+why);
    }
    Page OpenReport(Page entry,Action<string> progress){
        window=entry.Window;
        surface=new Desktop.ReportWindow(entry,Quiet);
        if(Quiet.Enabled&&!req.ResumeSave){
            if(SaveReportDialog.Find(window)!=IntPtr.Zero)
                throw new Issue("存在此前的另存为窗口。请先核对之前的文件。");
            if(entry.DisabledAccount)throw new ShopDisabled();
            if(Blocked(entry))throw new Issue("请在紫鸟完成本店登录或验证，再补齐缺表。");
        }
        Page ready=null;
        if(!req.ResumeSave&&surface.LiveMinimized()&&QuietReport.Eligible(entry,req)){
            try{
                var snapshot=BackgroundSnapshot();
                if(QuietReport.Same(entry,snapshot,req)&&Desktop.ReportWindow.Stable(entry,snapshot))ready=snapshot;
            }catch(Exception e){if(!Desktop.MayRead(e))throw;}
        }
        bool kept=ready!=null;
        if(!kept)ready=ReadyWindow(entry);
        if(ready.Pending!=0)WaitForGap();
        Desktop.OpenAds(ready,stop,progress);
        if(ready.Pending!=0){
            progress("等待初次加载完成");
            Pause(3100);
        }
        var p=kept?ready:ReadyWindow(Current());
        if(!p.ProductView||Blocked(p))
            throw new Issue("请先完成登录或验证，切换到「商品 GMV Max」后再补齐原表。");
        var live=p.Find("直播 GMV Max");
        if(live!=null&&live.Parents(2).Any(t=>Selected(t)))
            throw new Issue("当前为直播，请先切换到商品 GMV Max。");
        return p;
    }
    internal void DateOnly(){Preview(false);}
    internal void PrepareOnly(){Preview(true);}
    void Preview(bool menus){
        if(req.Shops.Length!=1)throw new Issue("检查页面时请明确指定一家店。");
        shop=req.Shops[0];
        var hits=Desktop.Pages().Where(v=>v.Shop==shop).ToList();
        if(hits.Count==0)hits.Add(Launcher.Ensure(shop,stop,Note));
        if(hits.Count!=1)throw new Issue("请只在一个紫鸟窗口显示这家店。");
        try{
            if(req.Reports==4){RunProduct(hits[0],true);return;}
            var start=OpenReport(hits[0],Note);
            if(start.Report<0||!Desktop.IsWindowEnabled(window)||SaveReportDialog.Find(window)!=IntPtr.Zero)
                throw new Issue("请先确认商品报表已经加载，并处理待保存的文件。");
            if(!menus){
                EnsureDate();
                var result=Settled(start.Report);Verify(result,start.Report);
                Note("已核对列表日期  "+result.Range+"，未申请导出。");
                if(req.Wants(Goods))RunProduct(hits[0],true);
                return;
            }
            foreach(int kind in ReportOrder(req,start.Report)){
                Page p;
                var menu=PrepareMenu(kind,out p);
                if(!ValidGroup(menu,kind))throw new Issue("未能确认报表分组，未申请导出。");
                Verify(menu,kind);
                Note(Common.Types[kind]+" · "+menu.Range+" · "+(kind==0?"按天":"汇总")+" 已核对，未申请导出。");
                CloseReportMenu(menu);
            }
            if(req.Wants(Goods))RunProduct(hits[0],true);
        }finally{ReturnWindow();}
    }
    // A fresh instance is created for each click. Previously open windows are never adopted.
    Dictionary<string,Desktop.OpenedStore> opened=new Dictionary<string,Desktop.OpenedStore>();
    internal bool CloseNewStores;
    internal static bool CanFinish(Batch b,bool requested,CancellationToken stop){
        return requested && !stop.IsCancellationRequested && !b.Query.ResumeSave && b.Query.PlainFolder &&
            b.OutputsConfirmed && b.Missing.Length==0 && b.Items.Count==b.Query.Keys.Length && b.ResultPath!=null &&
            File.Exists(b.ResultPath) && b.FolderPath!=null && Directory.Exists(b.FolderPath);
    }
    internal string ExportAndSave(){
        string saved=null;
        RunLock.Execute(delegate{
            Export();
            stop.ThrowIfCancellationRequested();
            Trace(EventCode.正在打包,"");
            saved=batch.Save(stop);
            if(CloseNewStores){
                if(CanFinish(batch,true,stop))CloseVerified();
                else batch.CloseSummary="未关店，请检查保存结果。";
            }
        });
        return saved;
    }
    // Hold the same export lock and window ownership for this click only. A retry
    // keeps completed packages and only adopts windows it actually starts itself.
    internal static void ExportPeriods(IList<Batch> periods,CancellationToken stop,bool closeNew,
                                       Func<Batch,Flow> create,Action<Batch,Exception> done){
        if(periods==null||periods.Count==0)throw new Issue("请至少选择一个时间段。");
        var first=periods[0].Query;
        if(periods.Any(b=>!first.Shops.SequenceEqual(b.Query.Shops)||first.Reports!=b.Query.Reports||
            b.Query.ResumeSave||!b.Query.PlainFolder)||periods.Select(b=>b.Query.Period).Distinct().Count()!=periods.Count)
            throw new Issue("请检查各时间段的店铺、报表类型和日期。");
        RunLock.Execute(delegate{
            var owned=new Dictionary<string,Desktop.OpenedStore>();
            Flow last=null;
            foreach(var b in periods){
                stop.ThrowIfCancellationRequested();
                if(!String.IsNullOrEmpty(b.ResultPath))continue;
                var flow=create(b);
                if(flow==null||flow.batch!=b)throw new Issue("时间段不匹配，已停止下载。");
                flow.CloseNewStores=closeNew;
                flow.opened=owned;
                last=flow;
                Exception error=null;
                try{
                    if(b.Missing.Length>0)flow.Export();
                    stop.ThrowIfCancellationRequested();
                    flow.Trace(EventCode.正在打包,"");
                    b.Save(stop);
                }catch(OperationCanceledException){throw;}
                catch(Exception ex){error=ex;}
                done(b,error);
            }
            if(last!=null&&closeNew){
                if(periods.All(b=>CanFinish(b,true,stop)))last.CloseVerified();
                else last.batch.CloseSummary="有时段未核验完成，所有店铺窗口都已保留。";
            }
        });
    }
    void CloseVerified(){
        int closed=0;
        foreach(var s in req.Shops){
            if(stop.IsCancellationRequested)break;
            Desktop.OpenedStore entry;
            if(!opened.TryGetValue(s,out entry)){
                log(s+"  ·  未由本次任务启动，保留窗口。");
                continue;
            }
            status(s,"核对关店条件");
            string problem;
            try{problem=entry.Finish(req,stop,delegate(string text){log(s+"  ·  "+text);});}
            catch(Exception){problem="无法确认窗口状态";}
            if(problem==null){
                closed++;status(s,"已完成 · 已关闭");log(s+"  ·  原表打包并校验通过，已关闭本次启动的店铺。");
            }else{
                status(s,"已完成 · 保留窗口");
                batch.Warn(s+"  ·  "+problem+"。报表已保存，请自行检查窗口。");
            }
        }
        batch.CloseSummary=opened.Count==0?"没有本次新开的店铺，窗口已保留。":
            "本次新开 "+opened.Count+" 家，已关闭 "+closed+" 家。"+(closed<opened.Count?"其余窗口请自行检查。":"");
        log(batch.CloseSummary);
    }
    internal void Export(){
        log("只处理勾选的店铺和报表。优先复用已打开的窗口，缺少时从紫鸟账号列表启动。");
        if(CloseNewStores)log("下载完成后关闭店铺已开启。所有原件打包并校验后，只关闭助手本次自动启动且没有其他操作的窗口。");
        if(Quiet.Enabled){
            Trace(EventCode.后台优先已开启,"");
            log("后台优先已开启。鼠标操作不会让下载等待。遇到需要本人处理的提示，先下载其余店铺。");
        }
        else Trace(EventCode.后台优先已关闭,"");
        using(var accounts=new Launcher.AccountSession(Quiet))ExportShops(accounts);
    }
    string Remaining(string s,string other){
        var missing=req.Kinds.Where(k=>!batch.Has(s,k)).ToList();
        return missing.Count==1&&req.Multiple?(missing[0]==0?"广告":missing[0]==1?"素材":"商品")+"待补":other;
    }
    void ExportShops(Launcher.AccountSession accounts){
        var pages=Desktop.Pages();
        var problems=new List<string>();
        var queue=new Queue<string>(req.Shops);
        var deferred=new HashSet<string>();
        while(queue.Count>0){
            var s=queue.Dequeue();
            shop=s;stop.ThrowIfCancellationRequested();
            if(req.Kinds.All(k=>batch.Has(s,k)))continue;
            Trace(EventCode.处理所选店铺);
            // A queued shop may have been closed after the initial scan.
            // Do not use a departed window as proof its report is still open.
            var matches=pages.Where(p=>p.Shop==s&&Desktop.IsZiNiao(p.Window)).ToList();
            try{
                Markets.Check(s,"");
                if(!req.SourceFolders(s).Any())throw new Issue("下载位置不存在，请更改紫鸟下载位置。");
                Action<string> progress=delegate(string phase){status(s,phase);Note(phase);};
                Action<IntPtr> capture=null;
                if(CloseNewStores&&!req.ResumeSave)capture=delegate(IntPtr h){
                    if(!opened.ContainsKey(s))opened[s]=new Desktop.OpenedStore(s,h);
                };
                if(matches.Count==0 && !req.ResumeSave){
                    try{matches.Add(Launcher.Ensure(s,stop,progress,capture,accounts,deferred.Contains(s)));}
                    catch(Issue ex){
                        if(OnFault!=null)OnFault(s,ex);
                        if(!Help(ex.Message))throw;
                        matches=Desktop.Pages().Where(v=>v.Shop==s).ToList();
                        if(matches.Count==0)matches.Add(Launcher.Ensure(s,stop,progress,capture,accounts,deferred.Contains(s)));
                    }
                }
                if(matches.Count>1&&Help("同名的店铺窗口不止一个。请只保留需要用的窗口，再点继续。"))
                    matches=Desktop.Pages().Where(v=>v.Shop==s).ToList();
                if(matches.Count!=1)throw new Issue("没有找到唯一匹配的店铺窗口，已跳过这家店。");
                Markets.Check(s,matches[0].Site,true);
                if(req.Kinds.Any(k=>k!=Goods&&!batch.Has(s,k))){
                    var p=OpenReport(matches[0],progress);
                    Trace(EventCode.已核对广告页);
                    Note("已匹配广告账户，当前为"+(p.Report>=0?Common.Types[p.Report]:"加载中")+"，列表日期 "+p.Range);
                    bool waitingSave=SaveReportDialog.Find(window)!=IntPtr.Zero;
                    if(req.ResumeSave&&!waitingSave)throw new Issue("没有可接续的另存为窗口，请使用正常导出。");
                    if(waitingSave && !req.Wants(p.Report))throw new Issue("当前有未勾选报表的另存为窗口，请先自行处理。");
                    Desktop.OpenedStore owned;
                    if(opened.TryGetValue(s,out owned))owned.Observe(p);
                    int[] order=ReportOrder(req,p.Report);
                    foreach(int k in order){
                        if(!req.Wants(k)||batch.Has(s,k))continue;
                        try{
                            var original=Fetch(k);
                            batch.Add(original);
                            if(owned!=null)owned.Completed(k);
                        }catch(ReportUnavailable failed){
                            if(OnFault!=null)OnFault(s,failed);
                            Note(failed.Message);problems.Add(s+" "+failed.Message);
                            // A failed tab switch submitted nothing. A confirmed export failure
                            // has also reached a terminal state. Never close an incomplete store.
                            if(req.Kinds.Any(m=>m!=Goods&&m!=k&&!batch.Has(s,m))){
                                var here=Current();
                                if(!here.ProductView||here.Calendar||Blocked(here)||!Desktop.IsWindowEnabled(window)||
                                   SaveReportDialog.Find(window)!=IntPtr.Zero)throw new Issue("请检查店铺弹窗后再补齐。");
                                if(here.Menu)CloseReportMenu(here);
                            }
                        }
                    }
                }
                if(req.Wants(Goods)&&!batch.Has(s,Goods))RunProduct(matches[0],false);
                if(req.Kinds.All(k=>batch.Has(s,k)))status(s,req.Reports==7?"三份均已校验":req.Multiple?"两份均已校验":"已校验");
                else status(s,Remaining(s,"需补下报表"));
            }catch(OperationCanceledException){throw;}
            catch(Exception ex){
                if(OnFault!=null)OnFault(s,ex);
                // Only defer stale list entries for which no launch or download
                // was requested. A submitted start is never sent a second time.
                var launch=ex as ShopLaunchTimeout;
                if(launch!=null&&launch.Stale&&deferred.Add(s)){
                    status(s,"稍后自动复查");Note("紫鸟仍未更新，稍后自动复查一次");
                    queue.Enqueue(s);continue;
                }
                string message=Desktop.MayRead(ex)?"页面正在变化，请保持本店报表页面打开后重试。":Common.Nice(ex);
                if(Quiet.Enabled)message=QuietMode.DeferredReason(message);
                Note(message);problems.Add(s+" "+message);status(s,ex is ShopDisabled?"账号已停用":ex is ShopLaunchTimeout?"启动未完成，待补":Remaining(s,"需处理"));
            }finally{ReturnWindow();}
        }
        if(problems.Count>0 && batch.Missing.Length>0)throw new Issue(String.Join("  /  ",problems));
    }
    static bool Selected(Item n){
        try{
            object x;
            if(n.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out x))return ((SelectionItemPattern)x).Current.IsSelected;
            if(n.Element.TryGetCurrentPattern(TogglePattern.Pattern,out x))return ((TogglePattern)x).Current.ToggleState==ToggleState.On;
        }catch{}
        return false;
    }
}
}
