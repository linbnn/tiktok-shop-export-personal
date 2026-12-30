using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using C=System.Windows.Automation.ControlType;

namespace MyShop {
internal sealed partial class Flow {
    const int Goods=ProductFile.Kind;
    void ProductStep(EventCode code,string message){
        if(message!=code.ToString())Trace(code);
        status(shop,message);Note(message);
    }
    static bool ProductControl(ProductScreen s,IProductPortal portal,Item target,bool calendar){
        return target!=null&&portal.Act(s,target,calendar);
    }
    ProductScreen PollProduct(IProductPortal portal,Func<ProductScreen,bool> ready,int seconds,string problem){
        var watch=Stopwatch.StartNew();
        do{
            Pause(390);
            TrackFront();
            try{
                var screen=portal.Read();
                if(screen!=null&&ready(screen))return screen;
            }catch(Exception e){if(!Desktop.MayRead(e))throw;}
        }while(watch.Elapsed.TotalSeconds<seconds);
        throw new Issue(problem);
    }
    internal static Item ProductShortcut(Page page,Request q){
        if(!page.Compass||!page.Calendar||q.End!=Common.Today||page.Site!="MY"&&page.Site!="SG")return null;
        switch((q.End-q.Start).Days){
            case 0:return ProductCalendar.Choice(page,"今天","Today");
            case 6:return ProductCalendar.Choice(page,"最近 7 天","近 7 天","Last 7 days");
            case 29:return ProductCalendar.Choice(page,"最近 30 天","近 30 天","Last 30 days");
            default:return null;
        }
    }
    ProductScreen ProductDay(IProductPortal portal,ProductScreen s,DateTime day){
        for(int i=0;i<26&&s.Popup;i++){
            stop.ThrowIfCancellationRequested();
            Item cell=CalendarTools.Day(s.P,day);
            if(cell!=null){
                if(!ProductControl(s,portal,cell,true))break;
                return PollProduct(portal,x=>x.OnProduct,5,"商品日期未更新。");
            }
            var prior=CalendarTools.MonthTitles(ProductCalendar.Area(s.P)).Select(t=>t.Key).ToArray();
            if(prior.Length!=2||!ProductControl(s,portal,ProductCalendar.Arrow(s.P,day),true))break;
            s=PollProduct(portal,x=>{
                var visible=CalendarTools.MonthTitles(ProductCalendar.Area(x.P)).Select(t=>t.Key).ToArray();
                return visible.Length==2&&Math.Abs((visible[0].Year-prior[0].Year)*12+visible[0].Month-prior[0].Month)==1;
            },5,"商品日历没有切换月份，未导出。");
        }
        throw new Issue("商品日历无法选择 "+Common.Show(day)+"。请确认该日期在店铺可选范围内。");
    }
    ProductScreen ProductDates(IProductPortal portal,ProductScreen s){
        if(!s.Popup&&s.P.Matches(req))return s;
        ProductStep(EventCode.设置商品日期,"设置商品日期");
        if(!s.Popup){
            if(!ProductControl(s,portal,s.Start,false)){
                var text=ProductScreen.Only(s.P.Nodes.Where(x=>ProductScreen.Inside(x,s.Picker)&&x.Role==C.Text&&ProductRoute.Accessible(x,false)));
                if(!ProductControl(s,portal,text,false))throw new Issue("请打开商品日历，选好日期后补齐商品表。");
            }
            s=PollProduct(portal,x=>x.Popup&&x.OnProduct,6,"商品日历没有展开。请先选择所需的商品日期。");
        }
        var quick=ProductShortcut(s.P,req);
        if(quick!=null){
            if(!ProductControl(s,portal,quick,true))throw new Issue("商品日历快捷选项不可用，未导出。");
            s=PollProduct(portal,x=>x.OnProduct,5,"未能确认商品日期。");
        }else{
            bool one=req.Start==req.End;
            var mode=one?ProductCalendar.Choice(s.P,"日","Day"):null;
            bool single=mode!=null;
            if(!single)mode=ProductCalendar.Choice(s.P,"自定义","Custom","Custom range");
            if(!ProductControl(s,portal,mode,true))throw new Issue("未识别商品日历的日期模式，未导出。");
            s=PollProduct(portal,x=>x.OnProduct&&(x.Popup||x.P.Matches(req)),5,"商品日历模式没有就绪。");
            if(s.Popup){
                s=ProductDay(portal,s,req.Start);
                if(s.Popup&&!single)s=ProductDay(portal,s,req.End);
            }
        }
        if(s.Popup){
            var confirm=ProductCalendar.Choice(s.P,"确认","确定","Apply","Confirm","OK");
            if(confirm!=null&&confirm.Role==C.Button)ProductControl(s,portal,confirm,true);
        }
        return PollProduct(portal,x=>!x.Popup&&x.P.Matches(req)&&ProductRoute.RangeConsistent(x.Source,req.Start,req.End),
             12,"商品日期与所选范围不一致，未导出。请核对店铺日期后补齐商品表。");
    }
    internal ProductScreen PrepareProduct(IProductPortal portal){
        ProductStep(EventCode.进入商品数据分析,"进入商品数据分析");
        WaitForGap();
        var s=portal.Enter();
        if(!s.OnProduct){
            ProductStep(EventCode.选择按商品,"选择「按商品」");
            if(!ProductControl(s,portal,s.ByProduct,false))throw new Issue("商品数据分析未切到「按商品」，未导出 SKU 表。");
        }
        s=PollProduct(portal,x=>x.OnProduct&&x.All!=null&&x.Export!=null&&x.Query!=null,16,"未找到「按商品 → 全部」和「导出数据」，请查看商品数据分析权限。");
        if(s.Filtered)throw new Issue("商品分析页有搜索词或筛选未确认，已保留原条件。请清除筛选后补齐商品表。");
        if(!s.AllActive){
            ProductStep(EventCode.核对全部渠道,"选择全部渠道");
            if(!ProductControl(s,portal,s.All,false))throw new Issue("未识别商品数据分析的全部渠道。");
            s=PollProduct(portal,x=>x.OnProduct&&x.AllActive&&!x.Filtered,10,"未确认「按商品 → 全部」，未提交导出。");
        }
        ProductDates(portal,s);
        ProductStep(EventCode.核对商品日期,"核对商品日期和全部渠道");
        ProductScreen prior=null;
        var verified=PollProduct(portal,x=>{
            if(!x.Ready(req)||x.P.Shop!=shop||x.P.Window!=window){prior=null;return false;}
            var stable=prior!=null&&prior.Source==x.Source&&prior.P.Site==x.P.Site&&prior.P.Days.SequenceEqual(x.P.Days);
            prior=x;return stable;
        },18,"商品日期、渠道或表格还没有就绪，未导出。请核对「按商品 → 全部」。");
        Trace(EventCode.已核对商品页面);
        Note("商品数据分析 · 按商品 · 全部 · "+verified.P.Range+"，已核对");
        return verified;
    }
    Original ReceiveProduct(IProductPortal portal,ProductScreen screen){
        var files=new FreshFiles(req,shop,Goods);
        if(WaitForGap())screen=PollProduct(portal,x=>x.Ready(req)&&x.P.Shop==shop&&x.P.Window==window,6,"商品数据分析页面已变化，未提交。");
        portal.Capture(screen);
        bool sent=false,uncertain=false;
        DateTime submittedUtc=DateTime.MinValue;
        Action dispatch=delegate{
            stop.ThrowIfCancellationRequested();
            if(sent||!screen.Ready(req)||screen.P.Shop!=shop||screen.P.Window!=window||
               !Desktop.IsZiNiao(window)||!Desktop.IsWindowEnabled(window)||SaveReportDialog.Find(window)!=IntPtr.Zero||files.ReceivedAnything())
                throw new Issue("商品表的提交条件已变化，请检查窗口和新下载的原件。");
            submittedUtc=DateTime.UtcNow;sent=true;
        };
        try{uncertain=!portal.Act(screen,screen.Export,false,dispatch);}
        catch(Exception ex){
            if(!sent||!Desktop.MayRead(ex))throw;
            uncertain=true;
        }
        if(!sent)throw new Issue("商品数据分析的「导出数据」按钮不可用，未提交。");
        Trace(uncertain?EventCode.已调用导出等待回执:EventCode.已提交商品导出);
        ProductStep(EventCode.等待商品文件,"等待商品原表");
        var watch=Stopwatch.StartNew();
        TemporaryDownload temporary=null;
        bool prompted=false;
        double savedAt=0;
        while(watch.Elapsed.TotalSeconds<90){
            stop.ThrowIfCancellationRequested();
            IntPtr modal=IntPtr.Zero;
            if(!prompted)modal=WatchSave(delegate{return SaveReportDialog.Find(window);},Pause,525,stop);
            else Pause(400);
            TrackFront();
            if(modal!=IntPtr.Zero){
                prompted=true;
                var timer=Stopwatch.StartNew();
                bool front=Desktop.InFront(modal);
                try{
                    files.Expected=SaveReportDialog.Save(window,modal,req,shop,Goods,delegate{portal.CheckPrompt(modal);},
                        stop,uncertain?DateTime.MinValue:submittedUtc,out temporary);
                }catch{
                    Trace(EventCode.已保留原窗口);throw;
                }finally{
                    if(front)Trace(EventCode.保存窗口进入前台);
                    Trace(EventCode.已检测到另存为);
                }
                savedAt=watch.Elapsed.TotalSeconds;
                if(SaveTiming!=null)SaveTiming(shop,(int)Math.Min(timer.ElapsedMilliseconds,99999L));
                ProductStep(EventCode.保存商品原表,"保存商品原表");
                Note((temporary==null?"已另存商品原表  ":"本次商品临时表  ")+files.Expected);
            }
            var f=files.Read();
            if(f!=null){
                ProductStep(EventCode.核对商品原件,"核对商品原件");
                var back=Stopwatch.StartNew();
                do{
                    stop.ThrowIfCancellationRequested();
                    try{
                        if(portal.Returned()){
                            if(temporary!=null&&!temporary.Bind(f))batch.Warn(f.Key+" 临时表未能核对，已保留原件。");
                            return f;
                        }
                    }catch(Exception e){if(!Desktop.MayRead(e))throw;}
                    Pause(360);
                }while(back.Elapsed.TotalSeconds<12);
                throw new Issue("商品原表已下载，但未能确认返回同一店铺和日期，已保留原件，请用「整理已有原表」核对。");
            }
            if(files.LastProblem!=""&&watch.Elapsed.TotalSeconds-savedAt>5&&
               !files.LastProblem.Contains("尚未写完")&&!files.LastProblem.Contains("仍被占用"))
                throw new Issue("商品原表未通过校验，已保留下载文件。"+files.LastProblem);
            if(prompted&&watch.Elapsed.TotalSeconds-savedAt>18&&!File.Exists(files.Expected)&&SaveReportDialog.Find(window)!=IntPtr.Zero)
                throw new Issue("商品表的另存为仍在等待。请手动保存后用「整理已有原表」核对。");
            if(uncertain&&watch.Elapsed.TotalSeconds>45&&!files.ReceivedAnything())break;
        }
        throw new Issue("未收到所选日期的商品原表。请核对紫鸟下载位置或店铺导出提示，已避免重复提交。");
    }
    void RunProduct(Page entry,bool preview){
        if(!req.Wants(Goods)||!preview&&batch.Has(shop,Goods))return;
        if(req.ResumeSave)throw new Issue("已有的商品表另存为窗口请手动保存。");
        var start=entry;
        if(surface==null){
            window=entry.Window;
            surface=new Desktop.ReportWindow(entry,Quiet);
        }else start=Current();
        if(window!=entry.Window||entry.Shop!=shop||!Desktop.IsWindowEnabled(window)||SaveReportDialog.Find(window)!=IntPtr.Zero)
            throw new Issue("商品分析页有待处理的窗口，已保留。");
        bool inBackground=false;
        // A page already on the requested products and dates can remain
        // minimized if its native export control is directly invokable.
        if(start.Compass&&surface.LiveMinimized()){
            try{
                var probe=new ProductPortal(start,req,stop).Read();
                inBackground=probe!=null&&probe.Ready(req)&&probe.Export.Can(System.Windows.Automation.InvokePattern.Pattern);
            }catch(Exception ex){if(!Desktop.MayRead(ex))throw;}
        }
        if(!inBackground)start=ReadyWindow(start);
        if(start.DisabledAccount)throw new ShopDisabled();
        if(Blocked(start))throw new Issue("请先完成店铺登录或验证。");
        if(start.Pending==0&&start.ProductView){
            if(start.Calendar)throw new Issue("广告日历尚未关闭，商品数据分析待补。");
            if(start.Menu)start=CloseReportMenu(start);
        }
        IProductPortal portal=new ProductPortal(start,req,stop);
        var selected=PrepareProduct(portal);
        if(preview){Note("商品表已核对，未申请导出。");return;}
        Desktop.OpenedStore owned;
        if(opened.TryGetValue(shop,out owned))owned.ObserveProduct();
        var original=ReceiveProduct(portal,selected);
        batch.Add(original);
        if(owned!=null)owned.Completed(Goods);
    }
}
}
