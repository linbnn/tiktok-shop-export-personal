using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using C=System.Windows.Automation.ControlType;

namespace MyShop {
// Test fixture corresponding to the accessible hierarchy on the Seller Center
// product detail page. The test runner never requests a real browser handle.
internal static class ProductFixture {
    internal const string PageUrl="https://seller-my.tiktok.com/compass/product-analysis?shop_region=MY";
    static Item Add(Page p,Item parent,C role,string label,string id=""){
        var n=new Item{Index=p.Nodes.Count,End=p.Nodes.Count+1,Parent=parent,Role=role,Name=label,Text=Common.Flat(label),
            Help="",TagId=id,Enabled=true,Bounds=new Rect(100,120,14,15)};
        p.Nodes.Add(n);
        for(var a=parent;a!=null;a=a.Parent)a.End=n.End;
        return n;
    }
    internal static string Url(DateTime from,DateTime to){
        return PageUrl+"&timeRange="+Common.Show(from)+"%7C"+Common.Show(to.AddDays(1));
    }
    internal static ProductScreen Make(string shop,IntPtr window,DateTime from,DateTime to,bool calendar=false,
        string variant="",DateTime? month=null){
        var p=new Page{Shop=shop,Window=window,Site="MY",Compass=true};
        var doc=Add(p,null,C.Document,"","RootWebArea");
        var main=Add(p,doc,C.Group,"","main");
        var picker=Add(p,main,C.Group,"","page-title-datepicker");
        Add(p,picker,C.Text,"最近 7 天:");
        var start=Add(p,picker,C.Edit,"开始日期");
        var end=Add(p,picker,C.Edit,"结束日期");
        var top=Add(p,main,C.Menu,"");
        Add(p,Add(p,top,C.Group,""),C.Text,"商品数据分析");
        var menu=Add(p,main,C.Menu,"","leftNavMenu");
        Add(p,menu,C.MenuItem,"详细信息",variant=="traffic"?"traffic":"compass_v2_product_performance");
        var product=Add(p,main,C.TabItem,"按商品","core-tabs-0-tab-0");
        var sku=Add(p,main,C.TabItem,"按 SKU","core-tabs-0-tab-1");
        var pane=Add(p,main,C.Pane,"按商品","core-tabs-0-panel-0");
        var group=Add(p,pane,C.Group,"");
        var all=Add(p,group,C.RadioButton,"全部");
        var video=Add(p,group,C.RadioButton,"商家视频");
        Add(p,group,C.RadioButton,"商家直播");Add(p,group,C.RadioButton,"商家商品卡");Add(p,group,C.RadioButton,"联盟");
        Add(p,pane,C.Edit,"搜索商品名称或 ID");
        Add(p,pane,C.Button,variant=="filtered"?"筛选(1)":"筛选");
        Add(p,pane,C.Button,"导出数据");
        if(variant=="duplicate")Add(p,pane,C.Button,"导出数据");
        var table=Add(p,pane,C.Table,"");var row=Add(p,table,C.DataItem,"");
        foreach(var h in new[]{"商品","GMV","订单数","SKU 订单数","操作"})Add(p,row,C.HeaderItem,h);
        if(variant=="skuheader")Add(p,row,C.HeaderItem,"SKU ID");
        var data=Add(p,table,C.DataItem,"");
        Add(p,data,C.Button,"详细信息","compass_v2_product_performance");Add(p,data,C.Button,"导出数据");
        Add(p,data,C.Text,"全部");Add(p,data,C.Text,"今天");
        if(calendar){
            var area=Add(p,doc,C.Group,"");
            foreach(var text in new[]{"今天","最近 7 天","最近 30 天"})Add(p,area,C.Button,text);
            foreach(var text in new[]{"日","周","月","自定义"})Add(p,Add(p,area,C.Group,""),C.Text,text);
            for(int k=0;k<2;k++){
                var date=(month??new DateTime(from.Year,from.Month,1)).AddMonths(k);
                var cal=Add(p,area,C.Group,"");var title=Add(p,cal,C.Group,"");
                var yr=Add(p,title,C.Text,date.Year+"年");yr.Bounds=new Rect(120+k*280,60,54,19);
                if(k==1)Add(p,title,C.Text,"-");
                Add(p,title,C.Text,date.Month+"月");
                var first=new DateTime(date.Year,date.Month,1);
                var firstVisible=first.AddDays(-(int)first.DayOfWeek);
                for(int d=0;d<42;d++){
                    var it=Add(p,Add(p,cal,C.Group,""),C.Text,firstVisible.AddDays(d).Day.ToString());
                    it.Bounds=new Rect(52+k*280+(d%7)*30,105+(d/7)*30,17,18);
                }
            }
        }
        string url=Url(from,to);
        if(variant=="stale")url=Url(from,to.AddDays(1));
        return new ProductScreen(p,url,n=>n==start?from.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture):
            n==end?to.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture):variant=="search"?"keyword":"",
            n=>n==sku?variant=="sku":n==product?variant!="sku":n==video?variant=="video":n==all?variant!="video":false);
    }
}

internal static partial class Checks {
    static void ProductTests(string folder,string who){
        var d=new DateTime(2024,12,24);var e=d.AddDays(6);
        Func<int,Request> make=m=>new Request(new[]{who},d,e,folder,folder,m);
        string[] suffix={"","广告","视频","广告视频","商品","广告商品","视频商品","广告视频商品"};
        string[] flags={"","campaign","creative","both","product","campaign,product","product,creative","all"};
        for(int m=1;m<=7;m++){
            var rq=make(m);
            int[] kinds=Enumerable.Range(0,3).Where(k=>(m&(1<<k))!=0).ToArray();
            Test(rq.Kinds.SequenceEqual(kinds)&&rq.Keys.Distinct().Count()==kinds.Length&&rq.Multiple==(kinds.Length>1)&&
                Request.ReportOption(flags[m])==m&&Request.Stem(d,e,m).StartsWith("12.24-12.30")&&Request.Stem(d,e,m).EndsWith(suffix[m]),"report mask and filenames "+m);
            Test(Flow.ReportOrder(rq,1).All(k=>k!=2)&&Flow.ReportOrder(rq,0).SequenceEqual(kinds.Where(x=>x!=2)),"product entry independent of GMV Max "+m);
            var b=new Batch(rq,null,null);
            var entries=kinds.Select(k=>b.ArchiveEntry(new Original{Kind=k,Shop=who,Name=ShopMap.ReportName(who,k,rq.Period)})).ToList();
            Test(entries.Distinct().Count()==kinds.Length&&entries.All(n=>n.Contains("/")==rq.Multiple&&n.EndsWith(rq.Period+".xlsx")),"separate report paths "+m);
        }
        Reject(delegate{make(0);},"no reports prohibited");Reject(delegate{make(8);},"unknown report prohibited");
        Test(Request.Stem(new DateTime(2026,12,23),new DateTime(2026,12,29),1)=="12.23-12.29广告","single report selected range");
        Test(Request.Stem(new DateTime(2026,12,23),new DateTime(2026,12,29),3)=="12.23-12.29广告视频","two reports selected range");
        Test(Request.Stem(new DateTime(2026,12,23),new DateTime(2026,12,29),7)=="12.23-12.29广告视频商品","three reports selected range");
        Test(Request.Stem(d,d,4)=="12.24商品","single day shown once");
        Test(Request.Stem(new DateTime(2024,2,29),new DateTime(2024,3,2),4)=="2.29-3.02商品","cross-month inclusive range");
        Test(Request.Stem(new DateTime(2024,12,28),new DateTime(2025,1,3),3)=="2024.12.28-2025.1.03广告视频","cross-year filenames include both years");
        Reject(delegate{Request.Stem(e,d,4);},"invalid range hidden instead of using today's date");
        var q=make(7);
        foreach(string good in new[]{"product_list_20241224","product_list_20241224.xlsx","product_list_20241224 (10).xlsx","product_list_20241224(2)"}){
            Test(SaveReportDialog.NativeName(good,q,2)&&!SaveReportDialog.NativeName(good,q,0)&&!SaveReportDialog.NativeName(good,make(3),2),"product filename "+good);
        }
        foreach(string bad in new[]{"product_list_20241223.xlsx","product_list_20241224.xlsm","product_list_20241224.xlsx.exe","products_20241224.xlsx","product_list_20240230","sku_list_20241224.xlsx","xproduct_list_20241224.xlsx","product_list_20241224 (1) (2).xlsx"}){
            Test(!SaveReportDialog.NativeName(bad,q,2),"reject unrelated file "+bad);
        }
        Test(ProductFile.Period(new[]{"数据分析日期： 24/12/2024～30/12/2024"}).SequenceEqual(new[]{d,e}),"date banner DMY");
        Test(ProductFile.Period(new[]{"数据分析日期: 02/12/2024~08/12/2024"})[1].Month==12,"ambiguous day / month follows seller DMY");
        Test(ProductFile.Period(new[]{"分析日期: 2024-02-29"}).Distinct().Count()==1,"leap single day");
        Test(ProductFile.Period(new[]{"数据分析日期: 24/12/2024~21/12/2024"})==null,"inverted dates excluded");
        Test(ProductFile.Period(new[]{"数据分析日期: 31/12/2024~01/01/2025"})[1].Year==2025,"cross year banner");
        Reject(delegate{ProductFile.MatchPeriod(new[]{d,e.AddDays(-1)},q);},"same raw name but wrong end");
        Test(ProductFile.AllChannels(new[]{"","","全部","商家直播","商家视频","联盟","商家商品卡"})&&!ProductFile.AllChannels(new[]{"商家直播","商家视频","联盟","商家商品卡"}),"require all channels");
        string[] headers={"商品名","商品 ID","GMV 区间","GMV","订单数","SKU 订单数","商品曝光次数","商品点击量","商品点击率","GMV"};
        Test(ProductFile.Header(headers)==1,"product columns repeat by channel");
        Reject(delegate{ProductFile.Header(headers.Concat(new[]{"SKU ID"}).ToArray());},"SKU export rejected");
        Reject(delegate{ProductFile.Header(headers.Take(7).ToArray());},"incomplete product export rejected");
        Test(ProductFile.ValidId("1735055555555555555")&&!ProductFile.ValidId("1.735e18")&&!ProductFile.ValidId(null),"long product IDs are exact text");
        string url=ProductFixture.Url(d,e);
        Test(ProductRoute.RangeConsistent(url,d,e)&&!ProductRoute.RangeConsistent(url,d,e.AddDays(1)),"URL end excluded");
        Test(ProductRoute.RangeConsistent(ProductFixture.Url(d,d),d,d),"URL single-day end is tomorrow");
        foreach(string u in new[]{url+"&timeRange=",url+"&keyword=123",url+"&shop_region=US",url+"&redirect=example",url.Replace("seller-my.","seller-my.spoof."),url.Replace("https:","http:"),url.Replace("product-analysis","data-overview")})
            Test(!ProductRoute.RangeConsistent(u,d,e),"reject foreign route or conflicting parameters");
        foreach(string variant in new[]{"","sku","traffic","search","duplicate","filtered","skuheader","video","stale"}){
            var s=ProductFixture.Make(who,new IntPtr(44),d,e,false,variant);
            Test(s.Ready(q)==(variant=="")&&!s.Ready(make(3)),"verified product selection "+(variant==""?"and scoped row controls":variant));
        }
        var ids=new[]{"welcome","seller"};var cap=new[]{"home","seller-my.tiktok.com/compass/product-analysis"};
        var more=ids.Concat(new[]{"temp"}).ToArray();var extra=cap.Concat(new[]{"无标题"}).ToArray();
        Test(ProductRoute.TabProof(ids,ids,url,1,cap,false),"product tab restored");
        Test(ProductRoute.TabProof(ids,more,"about:blank",1,extra,true),"one native transient download tab accepted for Save As");
        Test(!ProductRoute.TabProof(ids,more,"about:blank",1,extra,false)&&!ProductRoute.TabProof(ids,more,"about:blank",1,new[]{"home",url,"order"},true)&&
            !ProductRoute.TabProof(ids,more,"https://example.com",1,extra,true),"unrelated tabs and blank page after save rejected");
        Test(!ProductRoute.TabProof(ids,new[]{"new","seller","temp"},"about:blank",1,extra,true)&&
             !ProductRoute.TabProof(ids,ids,url,1,new[]{url,url},false),"changed account or ambiguous product tabs rejected");
        var bg=new[]{"home","seller","other"};
        Test(ProductRoute.TabProof(bg,new[]{"home","seller","tmp","other"},"about:blank",1,new[]{"home",url,"无标题","other"},true),"blank inserted beside product with a later tab");
        Test(!ProductRoute.TabProof(bg,new[]{"home","seller","tmp","other"},"about:blank",1,new[]{"home",url,"无标题","other"},false)&&
            !ProductRoute.TabProof(bg,new[]{"home","tmp","seller","other"},"about:blank",1,new[]{"home","无标题",url,"other"},true)&&
            !ProductRoute.TabProof(bg,new string[0],url,1,new string[0],true),"fail closed after lost or unexpected tab");
        foreach(var first in new[]{new DateTime(2024,2,1),new DateTime(2024,12,1),new DateTime(2023,5,1)}){
            var p=ProductFixture.Make(who,new IntPtr(1),first,first.AddDays(3),true).P;
            Test(p.Calendar&&!p.ProductVerified&&ProductCalendar.Choice(p,"自定义")!=null&&ProductCalendar.Choice(p,"今天")!=null,"calendar recognized separately from product rows");
            for(var day=first;day<first.AddMonths(2);day=day.AddDays(1)){
                var n=CalendarTools.Day(p,day);
                Test(n!=null&&n.Text==day.Day.ToString()&&CalendarTools.Contains(p,n)&&((day.Month==first.Month)==(n.X<300)),"product calendar "+Common.Show(day));
            }
        }
        foreach(int mask in new[]{4,5,6,7}){
            var tmp=Path.Combine(folder,"selection-product-"+mask+".xml");
            var pref=new Prefs{PreferredReports=mask,TargetFile=tmp,Downloads=folder,Output=folder,Selection=new[]{who}};
            pref.Save();
            var loaded=Prefs.Load(true,tmp,folder);
            Test(loaded.PreferredReports==mask&&loaded.Selection.SequenceEqual(new[]{who}),"remember report selection "+mask);
        }
        var anons=new[]{"product_list_20241224.xlsx","product_list_20241224 (2).xlsx"};
        var payload=Fixture(new[]{"数据分析日期: 24/12/2024~30/12/2024"},new string[0],
            new[]{"","","","全部","商家直播","商家视频","联盟","商家商品卡"},headers,new[]{"测试","1801234567890123456"});
        var raw=Reader.Inspect(payload,anons[1],q,who);
        Test(raw.Kind==2&&raw.Count==1&&raw.Name==ShopMap.ReportName(who,2,q.Period)&&raw.Hash==Common.Digest(payload),"raw bytes preserved with complete date");
        Reject(delegate{Reader.Inspect(payload,anons[0],q,null,true);},"no ad ID inference for anonymous product");
        Reject(delegate{Reader.Inspect(payload,"product_list_20241225.xlsx",q,who);},"wrong start refused");
        Reject(delegate{Reader.Inspect(payload,anons[0],new Request(new[]{who},d,d,folder,folder,4),who);},"same name different end refused");
        Reject(delegate{Reader.Inspect(Fixture(new[]{"数据分析日期: 24/12/2024~30/12/2024"},
            new[]{"","","","全部","商家直播","商家视频","联盟","商家商品卡"},headers,new[]{"测试","1801234567890123456"},new[]{"另一个商品","1801234567890123456"}),anons[0],q,who);},"duplicate product id refused");
        Test(SupportLog.Reason("商品表的另存为窗口有变化")==EventCode.另存为待处理&&
            SupportLog.Reason("商品原表未通过校验")==EventCode.商品原件待核对&&
            SupportLog.Reason("商品日期未更新")==EventCode.商品日期未确认,"product diagnostic categories");
        var miss=new Batch(q,null,null);
        var log=new SupportLog(Path.Combine(folder,"private-product.xml"));
        log.Start(q,false,false,false);log.End(miss,EventCode.尚未完成);
        var report=log.Snapshot();
        Test(report.Contains("待补商品")&&report.Contains("广告视频和商品")&&!report.Contains(who)&&!report.Contains(folder),"redacted product progress");
        var today=Common.Today;
        var week=new Request(q.Shops,today.AddDays(-6),today,folder,folder,4);
        var prior=new Request(q.Shops,today.AddDays(-7),today.AddDays(-1),folder,folder,4);
        var active=ProductFixture.Make(who,new IntPtr(1),today,today,true).P;
        Test(Flow.ProductShortcut(active,week).Is("最近 7 天")&&Flow.ProductShortcut(active,prior)==null,"last 7 ending yesterday cannot use inclusive-today shortcut");
        active.Site="US";Test(Flow.ProductShortcut(active,week)==null,"do not assume today's date overseas");
    }
}
}
