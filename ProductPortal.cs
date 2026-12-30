// TikTok Shop / Data analytics / Product analytics / Details / By product.
// Use only named accessibility actions in the chosen, re-verified seller window.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Diagnostics;
using System.Windows.Automation;
using A=System.Windows.Automation.AutomationElement;
using C=System.Windows.Automation.ControlType;
using Scope=System.Windows.Automation.TreeScope;

namespace MyShop {
internal static class ProductRoute {
    static bool PathIs(string raw,string path){
        Uri u;
        if(!Markets.Seller(Markets.AsUrl(raw),out u)||u.AbsolutePath.TrimEnd('/')!=path||u.Fragment!="")return false;
        return !Regex.IsMatch(Uri.UnescapeDataString(u.Query),@"(?:^|[?&])(?:edit|create|detail|draft|upload|dialog|redirect|redirect_url|next|return_url)(?:=|&|$)",RegexOptions.IgnoreCase);
    }
    internal static bool IsProduct(string raw){return PathIs(raw,"/compass/product-analysis");}
    internal static bool IsOverview(string raw){return PathIs(raw,"/compass/data-overview");}
    internal static string Token(string caption){return (caption??"").Trim().Split(' ')[0];}
    internal static bool Tab(string caption){return IsProduct(Token(caption));}
    internal static bool RangeConsistent(string url,DateTime from,DateTime to){
        if(!IsProduct(url))return false;
        // The URL uses an exclusive end, while the UI and Excel are inclusive.
        var uri=new Uri(Markets.AsUrl(url));bool seen=false;
        foreach(var part in uri.Query.TrimStart('?').Split('&')){
            var pair=part.Split(new[]{'='},2);
            string k=Uri.UnescapeDataString(pair[0]).ToLowerInvariant();
            string v=pair.Length==2?Uri.UnescapeDataString(pair[1]):"";
            if(k=="timerange"){
                if(seen||v!=Common.Show(from)+"|"+Common.Show(to.AddDays(1)))return false;
                seen=true;
            }
            if(v!=""&&new[]{"search","keyword","searchkeyword","productid","product_id","productids","sku_id","filters","filter","seller_sku"}.Contains(k))return false;
        }
        return true;
    }
    internal static bool Named(string text,params string[] labels){
        string name=Common.Flat(text);
        return labels.Any(x=>Common.Flat(x)==name);
    }
    internal static bool Named(Item n,params string[] labels){return n!=null&&Named(n.Text,labels);}
    internal static bool Top(Item n){return Named(n,"商品数据分析","Product analytics","Products analytics","Product analysis");}
    internal static bool Details(Item n){return n!=null&&n.Role==C.MenuItem&&n.TagId=="compass_v2_product_performance"&&Named(n,"详细信息","Details","Product performance");}
    internal static bool MainLink(string name){return Named(name,"数据分析","Analytics","Data analytics","Shop analytics");}
    internal static bool HasLink(A side){
        return side!=null&&side.FindAll(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Hyperlink)).Cast<A>()
            .Any(x=>MainLink(x.Current.Name)&&IsOverview(Desktop.Value(x)));
    }
    internal static bool Accessible(Item n,bool calendar){
        if(n==null||!n.Enabled||!n.IsVisible||n.Text==""||n.Text.Length>60)return false;
        if(calendar)return ProductCalendar.Known(n)||Regex.IsMatch(n.Text,@"^(0?[1-9]|[12]\d|3[01])$");
        return Top(n)||Details(n)||Named(n,"按商品","By product","全部","All","开始日期","Start date","导出数据","Export data")||
            Regex.IsMatch(n.Text,@"^(?:最近|近|last)(?:7|30)(天|days)[:：]?$");
    }
    // A native product report can spawn one temporary blank tab. The exact
    // product tab and the other tabs must survive, in order, for this save.
    internal static int TemporaryIndex(string[] before,string[] after,int index){
        if(before==null||after==null||index<0||index>=before.Length||after.Length!=before.Length+1)return -1;
        // Chromium may insert a child tab beside its parent or at the end.
        var extra=Array.FindIndex(after,id=>!before.Contains(id));
        if(extra!=index+1&&extra!=after.Length-1)return -1;
        return before.SequenceEqual(after.Where((t,i)=>i!=extra))?extra:-1;
    }
    internal static bool TabProof(string[] before,string[] after,string active,int productIndex,string[] captions,bool saving){
        if(before==null||before.Length==0||after==null||captions==null||after.Length!=captions.Length||
           productIndex<0||productIndex>=before.Length||productIndex>=after.Length||before.Any(String.IsNullOrEmpty)||after.Any(String.IsNullOrEmpty)||
           before.Distinct().Count()!=before.Length||after.Distinct().Count()!=after.Length||
           !Tab(captions[productIndex])||captions.Count(Tab)!=1)return false;
        if(before.Length==after.Length)return before.SequenceEqual(after)&&IsProduct(active);
        int extra=TemporaryIndex(before,after,productIndex);
        return saving&&extra>=0&&Common.Flat(active)=="about:blank"&&Named(captions[extra],"无标题","Untitled","about:blank","空白页","");
    }
}

internal static class ProductCalendar {
    internal static bool Known(Item n){
        return ProductRoute.Named(n,"今天","最近 7 天","最近 30 天","近 7 天","近 30 天","日","自定义","确认","确定",
            "上个月","上一月","上月","previous month","prev month","下个月","下一月","下月","next month",
            "Today","Last 7 days","Last 30 days","Day","Custom","Custom range","Apply","Confirm","OK");
    }
    internal static List<Item> Area(Page p){
        if(p==null||!p.Compass)return new List<Item>();
        var first=p.Nodes.Where(n=>n.Role==C.Button&&!Page.InData(n)&&ProductRoute.Named(n,"今天","Today")).Take(2).ToArray();
        if(first.Length!=1)return new List<Item>();
        foreach(var root in first[0].Parents(12).Skip(1)){
            if(root.Role==C.Document||root.TagId=="main"||root.End-root.Index>850)break;
            if(root.End-root.Index<14)continue;
            var items=p.Nodes.GetRange(root.Index,root.End-root.Index);
            if(items.Any(n=>ProductRoute.Named(n,"最近 7 天","近 7 天","Last 7 days"))&&
               items.Any(n=>ProductRoute.Named(n,"最近 30 天","近 30 天","Last 30 days"))&&
               items.Any(n=>ProductRoute.Named(n,"自定义","Custom","Custom range"))&&
               items.Count(n=>(n.Role==C.Text||n.Role==C.Button||n.Role==C.DataItem||n.Role==C.Custom)&&n.Text.Length<=2&&Regex.IsMatch(n.Text,@"^\d{1,2}$"))>=27&&
               !items.Any(n=>n.Role==C.Edit||n.Role==C.Hyperlink||n.Role==C.CheckBox))return items;
        }
        return new List<Item>();
    }
    internal static Item Choice(Page p,params string[] names){
        var hits=Area(p).Where(n=>n.Enabled&&ProductRoute.Named(n,names)).ToList();
        var leaves=hits.Where(n=>!hits.Any(x=>n.Index<x.Index&&n.End>x.Index)).ToArray();
        return leaves.Length==1?leaves[0]:null;
    }
    internal static Item Arrow(Page p,DateTime day){
        var named=CalendarTools.Move(p,day);
        if(named!=null)return named;
        var area=Area(p);
        var months=CalendarTools.MonthTitles(area);
        if(months.Count!=2||months[0].Key.AddMonths(1)!=months[1].Key||!months.All(t=>t.Value.IsVisible))return null;
        var left=months[0].Value;var right=months[1].Value;
        int dir=day<months[0].Key?-1:day>=months[1].Key.AddMonths(1)?1:0;
        if(dir==0||right.X-left.X<150)return null;
        // The vendor also uses small, unlabeled UIA groups for the two month
        // and two year arrows. Only a full symmetric pair is safe to operate.
        var buttons=area.Where(n=>(n.Role==C.Group||n.Role==C.Button)&&n.Text==""&&n.Enabled&&n.IsVisible&&
            n.End-n.Index<=3&&n.Bounds.Width>=8&&n.Bounds.Width<=45&&n.Bounds.Height<=41&&
            Math.Abs(n.Y-left.Y)<12&&n.Can(InvokePattern.Pattern)).ToList();
        var prev=buttons.Where(n=>n.X<left.X-15).OrderBy(n=>n.X).ToList();
        var next=buttons.Where(n=>n.X>right.X+65).OrderBy(n=>n.X).ToList();
        if(prev.Count!=2||next.Count!=2||prev[1].X-prev[0].X<8||next[1].X-next[0].X<8)return null;
        return dir<0?prev[1]:next[0];
    }
}
internal sealed class ProductScreen {
    internal readonly Page P;
    internal readonly string Source;
    internal readonly Item Main,Heading,Details,ByProduct,Panel,All,Picker,Start,End,Export,Query;
    internal bool Filtered,OnProduct,AllActive,DataHeaders,Popup;
    internal static bool Inside(Item n,Item root){return n!=null&&root!=null&&n.Index>root.Index&&n.Index<root.End;}
    internal static Item Only(IEnumerable<Item> query){var a=query.Take(2).ToArray();return a.Length==1?a[0]:null;}
    internal static bool? Selected(Item n){
        if(n==null||n.Element==null)return null;
        object pattern;
        if(n.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern))return ((SelectionItemPattern)pattern).Current.IsSelected;
        if(n.Element.TryGetCurrentPattern(TogglePattern.Pattern,out pattern))return ((TogglePattern)pattern).Current.ToggleState==ToggleState.On;
        return null;
    }
    static bool Day(string raw,out DateTime d){
        return DateTime.TryParseExact((raw??"").Trim(),new[]{"yyyy/M/d","yyyy-M-d","d/M/yyyy","d MMM yyyy","MMM d, yyyy"},CultureInfo.InvariantCulture,DateTimeStyles.None,out d);
    }
    internal ProductScreen(Page p,string url,Func<Item,string> value=null,Func<Item,bool?> selected=null){
        P=p;Source=url;p.ProductVerified=false;p.Report=-1;
        if(value==null)value=delegate(Item a){return a.Element.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string;};
        if(selected==null)selected=Selected;
        Main=Only(p.Nodes.Where(n=>n.TagId=="main"));
        if(Main==null)return;
        var controls=p.Nodes.Where(n=>Inside(n,Main)&&!Page.InData(n)&&!n.Under(C.Window)).ToList();
        Heading=Only(controls.Where(n=>ProductRoute.Top(n)&&n.Under(C.Menu)&&(n.Role==C.Text||n.Role==C.MenuItem)));
        Details=Only(controls.Where(n=>ProductRoute.Details(n)&&n.Parents(10).Any(a=>a.TagId=="leftNavMenu")));
        if(!ProductRoute.IsProduct(url))return;
        Picker=Only(controls.Where(n=>n.TagId=="page-title-datepicker"));
        Start=Only(controls.Where(n=>Inside(n,Picker)&&n.Role==C.Edit&&ProductRoute.Named(n,"开始日期","Start date")));
        End=Only(controls.Where(n=>Inside(n,Picker)&&n.Role==C.Edit&&ProductRoute.Named(n,"结束日期","End date")));
        DateTime start,end;
        p.Days.Clear();
        if(Start!=null&&End!=null&&Day(value(Start),out start)&&Day(value(End),out end)&&start<=end){
            p.Days.Add(start);p.Days.Add(end);
        }
        ByProduct=Only(controls.Where(n=>n.Role==C.TabItem&&ProductRoute.Named(n,"按商品","By product")));
        var sku=Only(controls.Where(n=>n.Role==C.TabItem&&ProductRoute.Named(n,"按 SKU","By SKU")));
        if(ByProduct==null||sku==null||Details==null)return;
        Panel=Only(controls.Where(n=>ProductRoute.Named(n,"按商品","By product")&&n.Role!=C.TabItem&&
            (n.TagId.Contains("-panel-")||n.Role==C.Pane)&&n.Index>ByProduct.Index));
        OnProduct=Panel!=null&&selected(sku)!=true&&selected(ByProduct)!=false;
        if(!OnProduct)return;
        var pool=controls.Where(n=>Inside(n,Panel)).ToList();
        All=Only(pool.Where(n=>n.Role==C.RadioButton&&ProductRoute.Named(n,"全部","All")));
        var radios=pool.Where(n=>n.Role==C.RadioButton).ToArray();
        AllActive=All!=null&&selected(All)==true&&!radios.Any(n=>n!=All&&selected(n)==true);
        Query=Only(pool.Where(n=>n.Role==C.Edit&&ProductRoute.Named(n,"搜索商品名称或 ID","Search product name or ID","Search by product name or ID","Search product name/ID")));
        var filter=Only(pool.Where(n=>n.Role==C.Button&&ProductRoute.Named(n,"筛选","Filter","Filters")));
        var query=Query==null?null:value(Query);
        Filtered=query==null||!String.IsNullOrWhiteSpace(query)||filter==null||
            pool.Any(n=>ProductRoute.Named(n,"清除筛选","重置筛选","清除全部筛选","Clear filters","Clear all filters"))||
            (filter!=null&&pool.Any(n=>Inside(n,filter)&&Regex.IsMatch(n.Text,@"[1-9]")));
        Export=Only(pool.Where(n=>n.Role==C.Button&&ProductRoute.Named(n,"导出数据","Export data")));
        var table=Only(p.Nodes.Where(n=>Inside(n,Panel)&&(n.Role==C.Table||n.Role==C.DataGrid)&&!Page.InData(n)));
        if(table!=null&&Export!=null&&table.Index>Export.Index){
            var firstRow=table.Index+1;
            var firstItem=p.Nodes.Skip(firstRow).Take(table.End-firstRow).FirstOrDefault(n=>n.Role==C.DataItem);
            var cols=p.Nodes.Where(n=>Inside(n,table)&&(n.Role==C.HeaderItem||n.Under(C.Header)||
                (n.Role==C.DataItem&&Inside(n,firstItem)))).ToList();
            DataHeaders=cols.Any(n=>ProductRoute.Named(n,"商品","Product","Products"))&&cols.Any(n=>n.Is("GMV"))&&
                cols.Any(n=>ProductRoute.Named(n,"订单数","Orders"))&&cols.Any(n=>ProductRoute.Named(n,"SKU 订单数","SKU orders"))&&
                !cols.Any(n=>ProductRoute.Named(n,"SKU ID","SKU 名称","SKU name"));
        }
        Popup=p.Calendar;
        p.ProductVerified=AllActive&&!Filtered&&DataHeaders&&Export!=null&&Export.Enabled&&
            p.Days.Count==2&&!Popup&&ProductRoute.RangeConsistent(url,p.Days[0],p.Days[1]);
        if(p.ProductVerified)p.Report=2;
    }
    internal bool Ready(Request q){
        return P.ProductVerified&&P.Shop!=null&&q.Wants(2)&&q.Shops.Contains(P.Shop)&&P.Matches(q)&&
            P.Site!=""&&P.Site!="!"&&Markets.Problem(P.Shop,P.Site)==""&&!P.NeedRegion;
    }
}

internal interface IProductPortal {
    ProductScreen Enter();
    ProductScreen Read();
    bool Act(ProductScreen screen,Item target,bool calendar,Action dispatch=null);
    void Capture(ProductScreen screen);
    void CheckPrompt(IntPtr picker);
    bool Returned();
}
internal sealed class ProductPortal:IProductPortal {
    readonly IntPtr window;
    readonly string shop,site;
    readonly uint thread,pid;
    readonly Request req;
    readonly CancellationToken stop;
    string[] tabs;
    int tabIndex=-1;
    string origin;
    internal ProductPortal(Page entry,Request request,CancellationToken token){
        window=entry.Window;shop=entry.Shop;site=entry.Site;req=request;stop=token;
        thread=Desktop.GetWindowThreadProcessId(window,out pid);
        if(!req.Shops.Contains(shop)||!req.Wants(ProductFile.Kind)||entry.NeedRegion||entry.DisabledAccount||
           !Identity()||site=="!")throw new Issue("请核对商品数据分析的店铺窗口后再试。");
        Markets.Check(shop,site,true);
    }
    bool Identity(){
        uint live;
        return pid!=0&&thread!=0&&Desktop.GetWindowThreadProcessId(window,out live)==thread&&live==pid&&
            Desktop.IsZiNiao(window)&&Launcher.Same(Desktop.WindowName(window),shop);
    }
    void Wait(int ms){if(stop.WaitHandle.WaitOne(ms))stop.ThrowIfCancellationRequested();}
    static string[] Keys(List<A> list){return list.Select(t=>String.Join(".",t.GetRuntimeId())).ToArray();}
    static string[] Names(List<A> list){return list.Select(t=>t.Current.Name??"").ToArray();}
    static bool Chosen(List<A> list,int index){
        if(index<0||index>=list.Count)return false;
        object pattern;
        for(int k=0;k<list.Count;k++){
            if(list[k].TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern)&&
               ((SelectionItemPattern)pattern).Current.IsSelected!=(k==index))return false;
        }
        return true;
    }
    static string Location(A root){
        var address=Desktop.BrowserPart(root,C.Edit,"view_1012");
        if(address==null||address.Current.HasKeyboardFocus)return "";
        return Desktop.Value(address);
    }
    static string Host(string url){Uri u;return Markets.Seller(Markets.AsUrl(url),out u)?u.Host:"";}
    bool Compatible(string url){
        var region=Markets.Site(Markets.AsUrl(url));
        return Host(url)!=""&&(origin==null||Host(url)==origin)&&region!=""&&
            (site==""||region==site)&&Markets.Problem(shop,region)=="";
    }
    // An absent document is a normal part of page transitions. A changed account,
    // URL, focused text editor or unrelated modal is never a navigation target.
    A ReadDocument(out A root,out string url){
        stop.ThrowIfCancellationRequested();
        root=null;url="";
        if(!Identity()||!Desktop.IsWindowEnabled(window)||SaveReportDialog.Find(window)!=IntPtr.Zero)
            throw new Issue("商品数据分析窗口有变化或有待处理的弹窗。");
        root=A.FromHandle(window);
        var doc=root.FindFirst(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
        if(doc==null)return null;
        url=Desktop.SellerUrl(root,doc);
        if(String.IsNullOrWhiteSpace(url)||url=="about:blank")return null;
        if(!Compatible(url)||(!Desktop.ListRoute(url)&&!Desktop.Target(url)))
            throw new Issue("当前页面不适合进入商品数据分析，请先打开该店商家中心。");
        string actual=Location(root);
        if(!Compatible(actual)||Host(actual)!=Host(url)||new Uri(Markets.AsUrl(actual)).AbsolutePath.TrimEnd('/')!=new Uri(url).AbsolutePath.TrimEnd('/'))return null;
        if(origin==null)origin=Host(url);
        bool notice;
        if(Desktop.ActiveEdit(doc,url,out notice))throw new Issue("店铺有编辑操作、验证或其他弹窗，已保留当前页面。");
        return doc;
    }
    ProductScreen Snapshot(A root,A doc,string url){
        if(doc==null||(!ProductRoute.IsProduct(url)&&!ProductRoute.IsOverview(url)))return null;
        var p=Page.Snapshot(doc,window,Markets.Site(url),true);p.Shop=shop;
        if(p.DisabledAccount)throw new ShopDisabled();
        if(Flow.Blocked(p))throw new Issue("请先完成该店登录或验证。");
        var screen=new ProductScreen(p,url);
        if(!Identity()||Desktop.SellerUrl(root,doc)!=url)return null;
        return screen;
    }
    public ProductScreen Read(){
        A root;string url;
        var doc=ReadDocument(out root,out url);
        if(doc==null)return null;
        if(!ProductRoute.IsProduct(url))throw new Issue("商品分析页被切换，已保留其他页面。");
        return Snapshot(root,doc,url);
    }
    void Guard(ProductScreen s,Item n){
        A root;string url;var doc=ReadDocument(out root,out url);
        if(doc==null||url!=s.Source||s.P.Shop!=shop||s.P.Window!=window||!Automation.Compare(s.P.Nodes[0].Element,doc)||
           !n.Element.Current.IsEnabled||n.Element.Current.ControlType!=n.Role||
           Common.Flat(n.Element.Current.Name)!=n.Text||!Desktop.InSurface(n.Element,doc))
            throw new Issue("商品数据分析控件已变化，请稍后补齐。");
        if(n==s.Export){
            if(tabs==null||!s.Ready(req)||!Proof(root,false))
                throw new Issue("商品数据分析的店铺或页面发生变化，未提交导出。");
            // Re-read the filter and date of the actual, still attached controls.
            var verified=Snapshot(root,doc,url);
            if(verified==null||!verified.Ready(req)||!Automation.Compare(verified.Export.Element,n.Element)||
               !Identity()||Desktop.SellerUrl(root,doc)!=url||!Proof(root,false))
                throw new Issue("商品日期或渠道已改变，未提交导出。");
        }
        stop.ThrowIfCancellationRequested();
    }
    static bool Allowed(ProductScreen s,Item n,bool calendar){
        if(n==null||!n.Enabled||Page.InData(n)||n.Under(C.Window)||!s.P.Nodes.Contains(n))return false;
        if(calendar)return s.Popup&&CalendarTools.Contains(s.P,n)&&
            (ProductRoute.Accessible(n,true)||n.Text==""&&n.Can(InvokePattern.Pattern));
        if(n==s.Details||n==s.Heading)return !s.Popup;
        if(!ProductRoute.IsProduct(s.Source)||s.Popup)return false;
        return n==s.ByProduct||n==s.All||n==s.Start||n==s.Export||
            ProductScreen.Inside(n,s.Picker)&&n.Role==C.Text&&Regex.IsMatch(n.Text,@"^(?:最近|近|last)(?:7|30)(天|days)[:：]?$");
    }
    public bool Act(ProductScreen s,Item n,bool calendar,Action dispatch=null){
        if(!Allowed(s,n,calendar)||n.Element==null)return false;
        Action check=delegate{Guard(s,n);if(dispatch!=null)dispatch();};
        object pat;
        if((n==s.ByProduct||n==s.All)&&n.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pat)){
            check();((SelectionItemPattern)pat).Select();return true;
        }
        foreach(var a in n.Parents(3)){
            if(a!=n){
                // Clickable menu / date wrappers are sometimes exposed instead of their caption.
                if(n==s.Export||n==s.All||n==s.ByProduct||n==s.Details||a.Role!=C.Group&&a.Role!=C.Pane||
                    a.End-a.Index>12||a.Element==null||a.TagId=="main"||!a.Enabled)break;
                bool picker=(n==s.Start||ProductScreen.Inside(n,s.Picker))&&(a==s.Picker||ProductScreen.Inside(a,s.Picker));
                if(!picker&&s.P.Nodes.Any(b=>ProductScreen.Inside(b,a)&&b!=n&&
                   (b.Text!=""&&b.Text!=n.Text||b.Role==C.Button||b.Role==C.Edit||b.Role==C.Hyperlink||b.Role==C.CheckBox)))break;
                if(picker&&s.P.Nodes.Any(b=>ProductScreen.Inside(b,a)&&(b.Role==C.Hyperlink||b.Role==C.Button||b.Role==C.CheckBox)))break;
            }
            if(a.Element.TryGetCurrentPattern(InvokePattern.Pattern,out pat)){
                if(a!=n&&!Desktop.InSurface(n.Element,a.Element))return false;
                check();((InvokePattern)pat).Invoke();return true;
            }
        }
        return Access.ProductAction(window,n,calendar,check);
    }
    void EnterLink(A root,A doc,string url){
        A parent=Desktop.Navigation(doc);
        if(parent==null)throw new Issue("请在该店打开「数据分析 → 商品数据分析」。");
        var links=parent.FindAll(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Hyperlink)).Cast<A>()
            .Where(a=>ProductRoute.MainLink(a.Current.Name)).Take(2).ToArray();
        if(links.Length!=1)throw new Issue("没有找到唯一的商品数据分析入口。");
        var link=links[0];
        string dest=Desktop.Value(link);
        if(!Desktop.InSurface(link,parent)||!link.Current.IsEnabled||(!ProductRoute.IsOverview(dest)&&!ProductRoute.IsProduct(dest))||
           !Compatible(dest)||link.FindFirst(Scope.Descendants,new OrCondition(new PropertyCondition(A.ControlTypeProperty,C.Hyperlink),
           new PropertyCondition(A.ControlTypeProperty,C.Button),new PropertyCondition(A.ControlTypeProperty,C.Edit),new PropertyCondition(A.ControlTypeProperty,C.CheckBox)))!=null)
            throw new Issue("商品数据分析的站点或入口无法核实。");
        var menus=link.FindAll(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.MenuItem));
        if(menus.Count>1)throw new Issue("商品数据分析入口不唯一。");
        var node=menus.Count==1?menus[0]:link;
        object command;
        if(!ProductRoute.MainLink(node.Current.Name)||!Desktop.InSurface(node,parent)||!node.Current.IsEnabled||
           !node.TryGetCurrentPattern(InvokePattern.Pattern,out command)&&!link.TryGetCurrentPattern(InvokePattern.Pattern,out command))
            throw new Issue("请先在本店打开商品数据分析页，未找到可调用的侧栏入口。");
        A live;string current;var check=ReadDocument(out live,out current);
        if(check==null||current!=url||!Automation.Compare(check,doc)||Desktop.Value(link)!=dest||
           !Desktop.InSurface(link,Desktop.Navigation(check)))throw new Issue("数据分析入口已变动，未操作。");
        stop.ThrowIfCancellationRequested();
        ((InvokePattern)command).Invoke();
    }
    public ProductScreen Enter(){
        var time=Stopwatch.StartNew();
        bool navigated=false,heading=false,details=false;
        while(time.Elapsed.TotalSeconds<37){
            stop.ThrowIfCancellationRequested();
            A root;string url;A doc;
            try{doc=ReadDocument(out root,out url);}catch(Exception e){if(!Desktop.MayRead(e))throw;Wait(390);continue;}
            if(doc==null){Wait(390);continue;}
            bool product=ProductRoute.IsProduct(url);
            if(!navigated&&!product){
                var match=Desktop.BrowserTabs(root).Where(t=>ProductRoute.Tab(t.Current.Name)).ToArray();
                if(match.Length>1)throw new Issue("这家店开了多个商品分析页，请只保留需要的页面。");
                navigated=true;
                if(match.Length==1){
                    object select;var tab=match[0];
                    string token=ProductRoute.Token(tab.Current.Name);
                    if(Host(token)!=origin||Markets.Merge(site,Markets.Site(token))=="!"||!tab.Current.IsEnabled||
                       !tab.TryGetCurrentPattern(SelectionItemPattern.Pattern,out select)||!Identity()||Desktop.SellerUrl(root,doc)!=url)
                       throw new Issue("已有商品分析页的站点或窗口无法核实。");
                    stop.ThrowIfCancellationRequested();((SelectionItemPattern)select).Select();Wait(550);continue;
                }
                if(!ProductRoute.IsOverview(url)){EnterLink(root,doc,url);Wait(650);continue;}
            }
            navigated=true;
            ProductScreen s;
            try{s=Snapshot(root,doc,url);}catch(Exception e){if(!Desktop.MayRead(e))throw;Wait(400);continue;}
            if(s!=null){
                if(product&&s.ByProduct!=null&&s.Details!=null&&s.P.Days.Count==2)return s;
                if(!details&&s.Details!=null&&(!product||s.ByProduct==null&&s.Picker==null&&time.Elapsed.TotalSeconds>10)){
                    details=true;
                    if(!Act(s,s.Details,false))throw new Issue("无法选择商品数据分析的「详细信息」。");
                    Wait(800);continue;
                }
                if(!product&&!heading&&s.Heading!=null){
                    heading=true;
                    if(!Act(s,s.Heading,false))throw new Issue("无法调用「商品数据分析」菜单，请手动打开一次。");
                    Wait(800);continue;
                }
            }
            Wait(450);
        }
        throw new Issue("没有等到商品数据分析的「详细信息 → 按商品」，请查看该店是否有登录或权限提示。");
    }
    bool Proof(A root,bool saving){
        var list=Desktop.BrowserTabs(root);string current=Location(root);
        if(!ProductRoute.TabProof(tabs,Keys(list),current,tabIndex,Names(list),saving))return false;
        var token=ProductRoute.Token(list[tabIndex].Current.Name);
        if(Host(token)!=origin||Markets.Merge(site,Markets.Site(token))=="!")return false;
        if(list.Count==tabs.Length)return Chosen(list,tabIndex)&&Compatible(current)&&ProductRoute.RangeConsistent(current,req.Start,req.End);
        return Chosen(list,ProductRoute.TemporaryIndex(tabs,Keys(list),tabIndex));
    }
    public void Capture(ProductScreen s){
        if(!s.Ready(req)||!Identity()||s.P.Window!=window||s.P.Shop!=shop||tabs!=null)throw new Issue("商品数据分析尚未核对，未导出。");
        var root=A.FromHandle(window);
        var list=Desktop.BrowserTabs(root);
        var names=Names(list);
        tabs=Keys(list);tabIndex=Array.FindIndex(names,ProductRoute.Tab);
        if(!Proof(root,false))throw new Issue("无法确认唯一的商品分析页，未提交导出。");
    }
    public void CheckPrompt(IntPtr picker){
        stop.ThrowIfCancellationRequested();
        if(picker==IntPtr.Zero||tabs==null||!Identity()||SaveReportDialog.Find(window)!=picker||!Proof(A.FromHandle(window),true))
            throw new Issue("商品表的另存为窗口与原店铺不一致，已保留原窗口。");
    }
    public bool Returned(){
        if(tabs==null||!Identity()||!Desktop.IsWindowEnabled(window)||!Proof(A.FromHandle(window),false))return false;
        var s=Read();
        return s!=null&&s.Ready(req)&&Proof(A.FromHandle(window),false);
    }
    internal static Page ReturnPage(IntPtr h,string name){
        if(!Desktop.IsZiNiao(h)||!Desktop.IsWindowEnabled(h)||!Launcher.Same(Desktop.WindowName(h),name)||SaveReportDialog.Find(h)!=IntPtr.Zero)return null;
        var root=A.FromHandle(h);var doc=root.FindFirst(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
        string url=Desktop.SellerUrl(root,doc),address=Location(root),market=Markets.Site(url);
        bool notice;
        if(!ProductRoute.IsProduct(url)||!ProductRoute.IsProduct(address)||Host(url)!=Host(address)||market==""||
           Markets.Site(Markets.AsUrl(address))!=market||Markets.Problem(name,market)!=""||Desktop.ActiveEdit(doc,"",out notice))return null;
        var p=Page.Snapshot(doc,h,market,true);p.Shop=name;
        var s=new ProductScreen(p,url);
        return s.P.ProductVerified&&!Flow.Blocked(p)&&!p.DisabledAccount&&ProductRoute.RangeConsistent(address,p.Days[0],p.Days[1])&&
            Desktop.SellerUrl(root,doc)==url&&Launcher.Same(Desktop.WindowName(h),name)?p:null;
    }
    internal static bool ReadyForClose(IntPtr h,string name,Request q){
        var p=ReturnPage(h,name);
        return p!=null&&p.Shop==name&&q.Shops.Contains(name)&&q.Wants(2)&&p.Matches(q)&&p.ProductVerified;
    }
}
}
