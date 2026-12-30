// Optional test. These are private, invisible in-process WPF controls.
// Only the HwndSource created below is ever accessed by this test.
using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Interop;
using System.Windows.Threading;
using A=System.Windows.Automation.AutomationElement;
using K=System.Windows.Automation.Peers.AutomationControlType;
using C=System.Windows.Automation.ControlType;
using P=System.Windows.Automation.Peers.PatternInterface;
namespace MyShop {
internal static class SidebarCheck {
    const string Home="https://seller-my.tiktok.com/homepage?shop_region=MY";
    const string Ads="https://seller-my.tiktok.com/ads-creation?origin=SC_ads_tab_button_PC&shop_region=MY";
    sealed class View:StackPanel {
        public K Kind;
        public string Label,Id,Address;
        public Action OnInvoke;
        internal View(K k,string label="",string id="",string address=null,Action press=null){
            Kind=k;Label=label;Id=id;Address=address;OnInvoke=press;
            MinWidth=10;MinHeight=8;
        }
        internal View Put(params View[] items){
            foreach(var v in items)Children.Add(v);
            return this;
        }
        protected override AutomationPeer OnCreateAutomationPeer(){return new Peer(this);}
    }
    sealed class Peer:FrameworkElementAutomationPeer,IValueProvider,IInvokeProvider {
        readonly View v;
        internal Peer(View view):base(view){v=view;}
        protected override bool IsControlElementCore(){return true;}
        protected override bool IsContentElementCore(){return true;}
        protected override string GetClassNameCore(){return "OfflineTest";}
        protected override string GetNameCore(){return v.Label;}
        protected override string GetAutomationIdCore(){return v.Id;}
        protected override K GetAutomationControlTypeCore(){return v.Kind;}
        public override object GetPattern(P p){
            if(p==P.Invoke&&v.OnInvoke!=null)return this;
            if(p==P.Value&&v.Address!=null)return this;
            return base.GetPattern(p);
        }
        public string Value{get{return v.Address;}}
        public bool IsReadOnly{get{return true;}}
        public void SetValue(string s){throw new NotSupportedException();}
        public void Invoke(){if(v.OnInvoke!=null)v.OnInvoke();}
    }
    static int ads,marketing,other;
    static void Wrong(){Interlocked.Increment(ref other);}
    static void Right(){Interlocked.Increment(ref ads);}
    static View Header(){
        return new View(K.Group,"","menu",null,delegate{Interlocked.Increment(ref marketing);}).Put(new View(K.Text,"营销"));
    }
    static View Menu(int mode){
        var side=new View(K.Group,"","sidebar");
        var link=new View(K.Hyperlink,"店铺广告","",mode==5?"https://seller-vn.tiktok.com/ads-creation":Ads,mode==2?(Action)Right:Wrong);
        var child=new View(K.MenuItem,"店铺广告","",null,Right);
        if(mode==1)return side.Put(Header());
        if(mode==3)return side.Put(link.Put(child),new View(K.Hyperlink,"店铺广告","",Ads,Wrong));
        if(mode==4)child.IsEnabled=false;
        if(mode==6)child.Label="创建广告";
        if(mode==7)link.Address="https://seller-my.tiktok.com/ads-creation/create";
        if(mode==8)link.Put(new View(K.Button,"报名","",null,Wrong));
        if(mode==9){child.OnInvoke=null;link.OnInvoke=Right;}
        return side.Put(mode==2?link:link.Put(child));
    }
    static View Document(int mode){
        var doc=new View(K.Document,"Test document","RootWebArea",Home);
        var popup=new View(K.Window,"","popup").Put(new View(K.Text,"A completely new spring event!"),
            new View(K.Button,"店铺广告","",null,Wrong),new View(K.Button,"Go live!","",null,Wrong),
            new View(K.Hyperlink,"Join now","","https://example.invalid/",Wrong));
        if(mode==10)popup.Put(new View(K.Text,"Accept new terms"));
        if(mode==11)popup.Put(new View(K.Edit));
        if(mode==12)popup.Put(new View(K.Text,"验证码"));
        if(mode==13||mode==14)popup.Put(new View(K.Group,"","sidebar").Put(new View(K.Hyperlink,"店铺广告","",Ads,Wrong)));
        if(mode==15)popup.Put(new View(K.CheckBox,"I consent"));
        if(mode==16)popup.Put(new View(K.CheckBox,"不再提醒"));
        if(mode==17)doc.Put(new View(K.Text,"未保存更改"));
        if(mode==18)doc.Put(new View(K.Window,"").Put(new View(K.Image,"")));
        if(mode==19)doc.Put(new View(K.Window,"Login required"));
        if(mode!=20)doc.Put(popup);
        if(mode!=13)doc.Put(Menu(mode));
        return doc;
    }
    internal static void Run(Action<bool,string> test) {
        ads=marketing=other=0;
        var ready=new ManualResetEventSlim(false);
        HwndSource host=null;
        Exception error=null;
        IntPtr handle=IntPtr.Zero;
        var provider=new Thread(new ThreadStart(delegate{
            try{
                var options=new HwndSourceParameters("Offline menu checks"){
                    WindowStyle=unchecked((int)0x80000000),ExtendedWindowStyle=0x08000080,Width=420,Height=600
                };
                using(host=new HwndSource(options)){
                    handle=host.Handle;ready.Set();
                    Dispatcher.Run();
                }
            }catch(Exception e){error=e;ready.Set();}
        }));
        provider.IsBackground=true;provider.SetApartmentState(ApartmentState.STA);provider.Start();
        if(!ready.Wait(5000)||error!=null)throw new Exception("Cannot initialize local WPF test surface",error);
        var dispatcher=host.Dispatcher;
        try{
            for(int i=0;i<=20;i++){
                int mode=i;
                dispatcher.Invoke(new Action(delegate{
                    var wrapper=new View(K.Pane,"offline").Put(Document(mode));
                    host.RootVisual=wrapper;
                    wrapper.Measure(new Size(420,600));
                    wrapper.Arrange(new Rect(0,0,420,600));
                    wrapper.UpdateLayout();
                }));
                var root=A.FromHandle(handle);
                var doc=root.FindFirst(TreeScope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
                if(doc==null)throw new Exception("Local test document absent, role "+root.Current.ControlType.ProgrammaticName);
                bool notice;
                EventCode reason;
                bool blocked=Desktop.ActiveEdit(doc,Home,out notice,out reason);
                string step="UIA case "+mode+" ";
                if(new[]{10,11,12,15,17,19}.Contains(mode)){
                    test(blocked,step+"protected dialog or unsaved work stops navigation");
                    if(mode==10||mode==15)test(reason==EventCode.协议或授权,step+"consent category only");
                    if(mode==12)test(reason==EventCode.登录或验证,step+"verification category only");
                    continue;
                }
                test(!blocked&&notice==(mode!=20),step+"promotional content does not block discovery");
                var side=Desktop.Navigation(doc);
                if(mode==13){test(side==null,step+"reject sidebar in popup");continue;}
                test(side!=null,step+"true sidebar found");
                var target=Desktop.ReadAdRoute(side,Home);
                if(mode==1){
                    var header=Desktop.MarketingGroup(side);
                    test(header!=null&&target==null,step+"real expandable marketing menu");
                    ((InvokePattern)header.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                }else if(mode>=3&&mode<=8){
                    test(target==null&&Desktop.MarketingGroup(side)==null,step+"ambiguous or unusable ad entry rejected");
                }else{
                    var again=Desktop.ReadAdRoute(Desktop.Navigation(doc),Home);
                    test(target!=null&&target.Same(again),step+"same ad destination twice");
                    again.Command.Invoke();
                }
                dispatcher.Invoke(new Action(delegate{}),DispatcherPriority.ApplicationIdle);
                test(other==0,step+"no popup or unrelated button invoked");
            }
            test(ads==7&&marketing==1&&other==0,"UIA route invocation counts: ads="+ads+" marketing="+marketing+" other="+other);
            // Use the same cached control tree as the report reader. Options
            // are plain text nested in a provider with a default action.
            int launches=0,plans=0,videos=0,armed=0;
            Action settle=delegate{dispatcher.Invoke(new Action(delegate{}),DispatcherPriority.ApplicationIdle);};
            Func<A> document=delegate{
                var root=A.FromHandle(handle);
                return root.FindFirst(TreeScope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
            };
            for(int index=0;index<5;index++){
                int scenario=index;
                bool campaign=scenario!=1;
                dispatcher.Invoke(new Action(delegate{
                    var doc=new View(K.Document,"Reports","fixture");
                    doc.Put(new View(K.Text,"广告数据面板"),new View(K.Text,"本地测试店"),new View(K.Text,"主要账号"),
                        new View(K.TabItem,"本地测试店"),new View(K.Text,"广告计划列表"),new View(K.Text,"商品 GMV Max"),
                        new View(K.Button,"2026年12月28日 2026年12月28日"),new View(K.Text,"广告计划"),
                        new View(K.Text,"商品"),new View(K.Text,"创意素材"),new View(K.Text,"数据分组方式"));
                    doc.Put(new View(K.Group,"","summary",null,delegate{Interlocked.Increment(ref videos);}).Put(new View(K.Text,"汇总")));
                    if(campaign){
                        Action action=delegate{Interlocked.Increment(ref plans);};
                        if(scenario==4)action=null;
                        var wrapper=new View(K.Group,"","day",null,action).Put(new View(K.Text,"按天"));
                        if(scenario==2)wrapper.Put(new View(K.Button,"修改","",null,Wrong));
                        doc.Put(wrapper);
                        if(scenario==3)doc.Put(new View(K.Text,"按天"));
                    }
                    doc.Put(new View(K.Text,"导出历史记录"),new View(K.Button,"导出","",null,delegate{Interlocked.Increment(ref launches);}),
                        new View(K.HeaderItem,campaign?"开/关":"作品 ID"),new View(K.Button,"修改","",null,Wrong));
                    var parent=new View(K.Pane,"fixture root").Put(doc);
                    host.RootVisual=parent;parent.Measure(new Size(420,600));parent.Arrange(new Rect(0,0,420,600));parent.UpdateLayout();
                }));
                settle();
                var page=Page.Snapshot(document(),handle,"MY");
                int k=campaign?0:1;
                test(page.ProductView&&page.Shop=="本地测试店"&&page.Report==k&&page.Menu,"offline UIA report recognized "+scenario);
                var group=page.Option(campaign?"按天":"汇总");
                if(scenario<2){
                    test(page.DirectOption(group)&&page.Perform(group,false,true,delegate{armed++;}),"direct group confirmed and invoked "+scenario);
                    settle();
                    test(page.Perform(page.ExportButton(),false,true),"direct report menu action "+scenario);
                    settle();
                }else test(!page.DirectOption(group)&&!page.Perform(group,false,true,delegate{armed++;}),"ambiguous or unsafe UIA group ignored "+scenario);
            }
            test(launches==2&&plans==1&&videos==1&&armed==2&&other==0,"private report controls: one invocation per group, zero unrelated actions");
            // Only the never-shown test HwndSource created by this method is
            // queried. No native picker is opened and no real file is saved.
            int saves=0;
            for(int i=0;i<6;i++){
                int mode=i;
                dispatcher.Invoke(new Action(delegate{
                    var group=new StackPanel();
                    var input=new TextBox{Text="Creative data 2026-12-28 - 2026-12-28.xlsx",IsReadOnly=mode==2};
                    AutomationProperties.SetName(input,"文件名(N):");AutomationProperties.SetAutomationId(input,"1001");
                    var button=new Button{Content=mode==1?"打开":"保存(S)",IsEnabled=mode!=3};
                    AutomationProperties.SetAutomationId(button,"1");
                    button.Click+=delegate{Interlocked.Increment(ref saves);};
                    group.Children.Add(input);group.Children.Add(button);
                    var combo=new ComboBox{ItemsSource=new[]{"Microsoft Excel 工作表 (*.xlsx)"},SelectedIndex=0};
                    AutomationProperties.SetAutomationId(combo,"FileTypeControlHost");group.Children.Add(combo);
                    if(mode==4){
                        var extra=new Button{Content="保存(S)"};AutomationProperties.SetAutomationId(extra,"1");group.Children.Add(extra);
                    }
                    if(mode==5){
                        var extra=new TextBox{Text="unrelated"};AutomationProperties.SetAutomationId(extra,"1001");group.Children.Add(extra);
                    }
                    host.RootVisual=group;group.Measure(new Size(420,600));group.Arrange(new Rect(0,0,420,600));group.UpdateLayout();
                }));
                SaveReportDialog.Fields fields=null;
                bool ambiguous=false;
                try{fields=SaveReportDialog.Fields.Read(A.FromHandle(handle));}
                catch(Issue){ambiguous=true;}
                if(mode==0){
                    test(fields!=null&&fields.Unchanged()&&fields.Type!=null&&fields.Box.Current.Value.EndsWith(".xlsx"),
                        "isolated UIA Save As: field, save button and type in one filtered search");
                    fields.Box.SetValue("Creative data 2026-12-28 - 2026-12-28 (1).xlsx");
                    test(SaveReportDialog.MatchesTyped(()=>fields.Box.Current.Value,"Creative data 2026-12-28 - 2026-12-28 (1).xlsx",
                        "Creative data 2026-12-28 - 2026-12-28.xlsx",CancellationToken.None,Thread.Sleep),
                        "isolated UIA Save As: exact filename read back");
                    fields.Action.Invoke();
                    dispatcher.Invoke(new Action(delegate{}),DispatcherPriority.ApplicationIdle);
                }else test(fields==null&&ambiguous==(mode>=4),"isolated UIA Save As: reject wrong, read-only, disabled or duplicate control "+mode);
            }
            test(saves==1,"offline dialog controls: exactly one invocation over six fixtures");
        }finally{
            dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
            provider.Join(5000);
        }
    }
}
}
