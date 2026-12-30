// Development checks. Does not open or operate a browser and never edits the input.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using C=System.Windows.Automation.ControlType;

namespace MyShop {
internal static partial class Checks {
    static int passed;
    static void Test(bool condition,string title) {
        if(!condition)throw new Exception("FAILED " + title);
        ++passed;Console.WriteLine("PASS "+title);
    }
    static void Reject(Action action,string title) {
        try{action();}catch(Issue){Test(true,title);return;}
        Test(false,title);
    }
    static void Screen(PanelController ui,string filename,int width,int height) {
        var container=(Grid)ui.Ui.Content;
        container.Background=ui.Ui.Background;
        var size=new Size(width,height);
        container.Measure(size);
        container.Arrange(new Rect(size));
        container.UpdateLayout();
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(container);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(filename))png.Save(stream);
    }
    static Item Node(Page p,C role,string text) {
        var el=new Item {Name=text,Text=Common.Flat(text),Role=role,Help="",Enabled=true,Index=p.Nodes.Count,End=p.Nodes.Count+1};
        p.Nodes.Add(el);return el;
    }
    static bool Passive(params string[] text){
        var n=new SidebarNotice();
        foreach(string label in text)n.Observe(C.Text,label);
        return n.Passive;
    }
    static bool Card(C role,string label){
        var n=new SidebarNotice();
        n.Observe(C.Window,"2027 · New launch");
        n.Observe(C.Button,"Join campaign");
        n.Observe(role,label);
        return n.Passive;
    }
    static void SidebarTests(){
        string home="https://seller-my.tiktok.com/homepage?shop_region=MY";
        string ads="https://seller-my.tiktok.com/ads-creation?shop_region=MY";
        Test(SidebarNotice.Supports(home)&&SidebarNotice.Supports("https://seller-sg.tiktok.com/order")&&
             SidebarNotice.Supports("https://seller-us.tiktok.com/product/manage")&&!SidebarNotice.Supports("https://seller-my.tiktok.com/setup"),
             "only an existing trusted read-only Seller Center view can use the sidebar with an overlay");
        foreach(string path in new[]{"/account/login","/homepage?redirect=bad","/homepage?edit=1","/product/create","/ads-creation","/verify","/setup?shop_region=MY"})
            Test(!SidebarNotice.Supports("https://seller-my.tiktok.com"+path),"no popup exception on "+path);
        Test(!SidebarNotice.Supports("https://unknown.invalid/homepage")&&!SidebarNotice.Supports("http://seller-my.tiktok.com/homepage")&&
             !SidebarNotice.Supports("https://seller-my.tiktok.com/homepage?shop_region=US"),"incorrect or ambiguous seller rejected");
        Test(Desktop.CompatibleAdTarget(home,ads)&&Desktop.CompatibleAdTarget(home,"https://seller.tiktok.com/ads-creation/dashboard?shop_region=MY")&&
             !Desktop.CompatibleAdTarget(home,"https://seller-us.tiktok.com/ads-creation")&&
             !Desktop.CompatibleAdTarget(home,"https://seller-my.tiktok.com/ads-creation?redirect=x")&&
             !Desktop.CompatibleAdTarget(home,"https://seller-my.tiktok.com/ads-creation/create")&&
             !Desktop.CompatibleAdTarget(home,"https://seller-my.tiktok.com/homepage")&&
             !Desktop.CompatibleAdTarget(home,"https://unknown.invalid/ads-creation"),
             "a promotional destination, create page or other region is not accepted");
        Test(Passive("Cuba Potongan Harga dalam LIVE","Benarkan penonton bekerjasama untuk menurunkan harga dalam masa nyata. Tetapkan harga terendah anda, peserta sasaran, kuantiti dan tempoh, kemudian mulakan Potongan Harga semasa LIVE.","Tutup","Mulakan")&&
             Passive("Cuba Tawaran Bersama LIVE","Benarkan pembeli bergabung dalam masa nyata untuk memperoleh harga tawaran anda. Tetapkan harga, saiz kumpulan, inventori aktiviti dan tempoh, kemudian mulakan Tawaran Bersama semasa LIVE.","Mulakan","Tutup"),
             "both original LIVE cards remain compatible");
        Test(Passive("Ep.4: demo","Faham","Teruskan")&&
             Passive("Kemas Kini Dasar Terkini Anda","Ikuti kemas kini dasar terkini dan ketahui kesannya terhadap kedai anda. Elakkan pelanggaran dan lindungi prestasi kedai anda!","Teruskan","Tutup"),
             "existing tutorial and read-only bulletin remain compatible");
        string[] campaigns={"新年促销 任意标题","Cuba Tawaran Bersama LIVE","Mega growth week","ใหม่สำหรับร้านค้าของคุณ","Ventes flash","大促や特典","Ưu đãi mới","Descuentos para compradores","Aktion für Ihren Shop","Campanha da semana","Nuova campagna","Promo toko terbaru"};
        int changes=0;
        foreach(string copy in campaigns){
            foreach(var btn in new[]{"Tutup","现在报名","Open campaign","OK","试用","Shop Ads","Mulakan","Ver detalhes","Sell more","下一页"}){
                var popup=new SidebarNotice();
                popup.Observe(C.Window,copy);
                popup.Observe(C.Text,"Updated "+(++changes)+" ✨");
                popup.Observe(C.Hyperlink,"More details");
                popup.Observe(C.Button,btn);
                popup.Observe(C.Button,"");
                popup.Observe(C.Button,"Learn more");
                Test(popup.Passive,"new layout or localized copy "+changes+" only permits the sidebar");
            }
        }
        var image=new SidebarNotice();
        image.Observe(C.Window,"");image.Observe(C.Image,"");
        Test(image.Passive&&!Passive("")&&Card(C.Hyperlink,"查看说明"),"image-only promotions and non-actionable links never supply a target");
        Test(Card(C.CheckBox,"今日不再提醒")&&Card(C.CheckBox,"Don’t show this again")&&Card(C.CheckBox,"Jangan tunjukkan lagi")&&
             !Card(C.CheckBox,"")&&!Card(C.CheckBox,"选择全部")&&!Card(C.CheckBox,"I accept the terms"),
             "only clear reminder preferences may be left untouched");
        foreach(var role in new[]{C.Edit,C.Slider,C.Spinner,C.RadioButton,C.ComboBox,C.Calendar,C.DataGrid,C.Tab,C.Tree,C.Document,C.MenuItem})
            Test(!Card(role,"launch"),"forms and embedded interactive surfaces blocked: "+role.ProgrammaticName);
        var password=new SidebarNotice();password.Observe(C.Custom,"",true);password.Observe(C.Button,"go");
        Test(!password.Passive,"password surface blocks navigation without reading any value");
        foreach(string text in new[]{"需要登录","請登錄","验证你的身份","请完成验证","输入验证码","同意服务条款","协议更新","未保存的更改",
               "你要放弃修改吗","请签署","是否确认支付","确认删除","账号已停用","Your verification code","Terms and conditions","Accept new terms","Sign in","Log in",
               "Unsaved changes","Save changes","Enter OTP","Complete CAPTCHA","Sahkan identiti","Terma dan Syarat","Setuju","Accéder à la connexion",
               "Konfirmasi verifikasi","Kata laluan","Đăng nhập","เข้าสู่ระบบ","Nutzungsbedingungen","Iniciar sesión","利用規約","약관"})
            Test(!Passive("LIVE",text,"Close"),"a promotional heading never overrides a protected prompt: "+text);
        foreach(string action in new[]{"同意","授 权","保存","支付确认","Delete","Confirm","Terima","Sahkan","Setuju","Accept?"})
            Test(!Card(C.Button,action),"protected button: "+action);
        Test(!Passive("更新","同","意","继续")&&!Passive("验\u200B证码"),"split and zero-width consent or verification prompt");
        Test(!Passive(new string('a',9000))&&!Passive(Enumerable.Repeat("x",513).ToArray()),"oversized dialog is not a notice");
    }
    static void LauncherTests(){
        Test(Launcher.AccountDimensions(true,160,28)&&Launcher.AccountDimensions(false,990,725)&&!Launcher.AccountDimensions(false,160,28),"minimized workbench is discoverable, small popovers excluded");
        Test(Launcher.Route("file:///C:/test/assets/renderer/workbench/index.html#/workbench/account?")&&!Launcher.Route("https://shop.invalid/assets/renderer/workbench/index.html#/workbench/account?")&&
          !Launcher.Route("file:///C:/test/assets/renderer/workbench/index.html#/workbench/cloud"),"only the local account workbench");
        Test(Desktop.WelcomeUrl("chrome-extension://nhknikdpkoonnbkohmlcambipaiemnhm/index.html")&&
          !Desktop.WelcomeUrl("chrome-extension://example/index.html")&&!Desktop.WelcomeUrl("https://example/index.html"),"built-in account home allowlist");
        Test(Desktop.WelcomeUrl("chrome-extension://oilkkecllafgkiekkoaoidkeicfbmpce/index.html"),"confirmed ZiNiao 157 account welcome page");
        string rotating="chrome-extension://dmmadhnmapmfdmmpjgaadfdhmljopcig/index.html";
        Test(Desktop.HomeAddress(rotating)&&!Desktop.WelcomeUrl(rotating),"different local extension ID requires independent browser checks");
        Test(!Desktop.HomeAddress("https://example.com/index.html")&&!Desktop.HomeAddress(rotating+"?redirect=elsewhere")&&
             !Desktop.HomeAddress(rotating.Replace("index.html","other.html"))&&!Desktop.HomeAddress("chrome-extension://fake/index.html"),"unrelated origins and non-home documents rejected");
        Test(Desktop.HomeBrand("跨境电商账号安全提速系统","示例 | TikTok Shop-马来西亚-本土 | 线路")&&
             !Desktop.HomeBrand("https://unknown","TikTok Shop-马来西亚-本土")&&Desktop.HomeBrand("跨境电商账号安全提速系统","TikTok Shop-新加坡-本土"),"known address label and correct browser platform required");
        Test(!Desktop.WelcomeUrl("chrome-extension://oilkkecllafgkiekkoaoidkeicfbmpce/index.html/other")&&
            !Desktop.WelcomeUrl("chrome-extension://oilkkecllafgkiekkoaoidkeicfbmpce.example/index.html")&&
            !Desktop.WelcomeUrl("https://oilkkecllafgkiekkoaoidkeicfbmpce/index.html")&&
            !Desktop.WelcomeUrl("chrome-extension://unrelated@oilkkecllafgkiekkoaoidkeicfbmpce/index.html"),"other extension hosts, origins and subpaths remain blocked");
        Test(Desktop.Homepage("https://seller-my.tiktok.com/homepage?shop_region=MY")&&
          !Desktop.Homepage("https://seller-my.tiktok.com/product/manage")&&Desktop.Homepage("https://seller-sg.tiktok.com/homepage"),"tutorial exception only on confirmed seller home");
        const string store="https://seller-my.tiktok.com";
        const string productView=store+"/compass/product-analysis?shop_region=MY&timeRange=2026-12-01%7C2026-12-30";
        const string homeView=store+"/homepage?shop_region=MY";
        foreach(string page in new[]{productView,store+"/order",store+"/product/manage?shop_region=MY",store+"/compass/data-overview"})
            Test(Desktop.SameHome(page,homeView)&&Desktop.SameHome(page,store+"/homepage"),"approved same-site fallback "+page);
        foreach(string page in new[]{homeView,store+"/setup",store+"/order/edit",store+"/product/manage?draft=1",store+"/finance",store+"/account/login",store+"/ads-creation"})
            Test(!Desktop.SameHome(page,homeView),"no home fallback for non-list "+page);
        foreach(string target in new[]{"https://seller-sg.tiktok.com/homepage","https://seller.tiktok.com/homepage?shop_region=MY",homeView+"&next=anything",homeView+"#detail",store+"/homepage?shop_region=VN",store+"/homepage/edit",store+"/homepage?redirect=x",store+"/account/login"})
            Test(!Desktop.SameHome(productView,target),"different site, redirect, extra parameter or unsafe target "+target);
        Test(!Desktop.SameHome("https://seller.tiktok.com/order","https://seller.tiktok.com/homepage"),"ambiguous shared site must not trigger fallback");
        SidebarTests();
        Test(Markets.Platform("TikTok Shop-马来西亚-本土")&&Markets.Platform("TikTok Shop-新加坡-本土")&&!Markets.Platform("其他-马来西亚-本土"),"all TikTok Shop sites are listed");
        const string adsLink="https://seller-my.tiktok.com/ads-creation?shop_region=MY";
        Test(Desktop.ReadyAdLink(adsLink,"店铺广告","店铺广告",true,true)&&
            Desktop.ReadyAdLink(adsLink,"Shop Ads","Shop Ads",true,true)&&
            !Desktop.ReadyAdLink(adsLink,"店铺广告","",true,true)&&
            !Desktop.ReadyAdLink(adsLink,"店铺广告","创建广告",true,true)&&
            !Desktop.ReadyAdLink(adsLink,"店铺广告","店铺广告",false,true)&&
            !Desktop.ReadyAdLink(adsLink,"店铺广告","店铺广告",true,false),
            "missing child, unrelated, disabled or unready ad controls must not trigger navigation");
        Test(Desktop.StableAdLink(adsLink,adsLink)&&!Desktop.StableAdLink(null,adsLink)&&
            !Desktop.StableAdLink(adsLink,null)&&!Desktop.StableAdLink(adsLink,adsLink+"&extra=1")&&
            !Desktop.StableAdLink("https://seller-my.tiktok.com/ads-creation/create","https://seller-my.tiktok.com/ads-creation/create")&&
            !Desktop.StableAdLink(adsLink,"https://seller-sg.tiktok.com/ads-creation?shop_region=SG"),
            "the ad destination must be stable, read-only and unchanged across reads");
        var sample=new Page();
        var doc=Node(sample,C.Document,"账号");
        Action<string,string,string> entry=delegate(string title,string market,string verb){
            var row=Node(sample,C.Custom,"");row.Parent=doc;
            var label=Node(sample,C.Text,title);label.Parent=row;
            var region=Node(sample,C.Text,market);region.Parent=row;
            if(verb!="")Node(sample,C.Button,verb).Parent=row;
            row.End=sample.Nodes.Count;
        };
        const string my="TikTok Shop-马来西亚-本土";
        const string masked="Tiktok（马来本土）-样例店";
        // Reproduces the 2.1.2 false positive. Its old broad search could
        // identify the owner label itself as a second country suffix.
        Test(Markets.PlatformCode("TikTok Shop-"+masked)=="MY"&&
            Desktop.HomeSiteLabel("TikTok Shop-","马来西亚-本土",masked,my)==my&&
            Desktop.HomeSiteLabel("TikTok Shop-",masked,masked,my)=="","country in shop name is never the region label");
        Test(Desktop.HomeSiteLabel("TikTok Shop-","马来西亚-本土",masked,"")==my&&
            Desktop.HomeSiteLabel("",my,masked,my)==my&&
            Desktop.HomeSiteLabel("TikTok Shop-","US-Local","美国本土店","TikTok Shop-US-Local")=="TikTok Shop-US-Local"&&
            Desktop.HomeSiteLabel("TikTok Shop-","东南亚-跨境","跨境店","TikTok Shop-东南亚-跨境")=="TikTok Shop-东南亚-跨境","split and single platform headings support other sites");
        Test(Desktop.HomeSiteLabel("TikTok Shop-","泰国-本土",masked,my)==""&&
            Desktop.HomeSiteLabel("TikTok Shop-","马来西亚-跨境",masked,my)==""&&
            Desktop.HomeSiteLabel("","马来西亚-本土",masked,my)==""&&
            Desktop.HomeSiteLabel("TikTok Shop-","跨境电商推广",masked,"")==""&&
            Desktop.HomeSiteLabel("","TikTok Shop-",masked,"")==""&&
            Desktop.HomeSiteLabel("TikTok Shop-","",masked,my)=="","wrong site, incomplete heading and unrelated text remain blocked");
        // Cold start with a minimized workbench returning last session's 切换.
        Test(Launcher.Recover(0,"切换",true,false,false,1)==Launcher.Recovery.Present&&
            Launcher.Recover(0,"启动",true,false,false,1)==Launcher.Recovery.Present&&
            Launcher.Recover(0,"打开",true,false,false,1)==Launcher.Recovery.Present,
            "minimized workbench must be restored before using a cached row");
        Test(Launcher.Recover(0,"切换",true,true,false,2)==Launcher.Recovery.Wait&&
            Launcher.Recover(0,"启动",true,true,false,2)==Launcher.Recovery.Wait&&
            Launcher.Recover(0,"启动",false,false,false,1)==Launcher.Recovery.None,
            "do not keep fighting a minimized list or refresh a ready normal list");
        Test(Launcher.Recover(0,"切换",false,false,false,1)==Launcher.Recovery.Present&&
            Launcher.Recover(0,"切换",false,true,false,2)==Launcher.Recovery.Sync&&
            Launcher.Recover(0,"切换",false,true,true,3)==Launcher.Recovery.None&&
            Launcher.NextLaunch(0,"切换",true,false,3,4)==Launcher.LaunchStep.Refresh,
            "visible stale switch reveals and refreshes once without invoking switch");
        Test(Launcher.Recover(0,"启动",false,true,false,2)==Launcher.Recovery.Sync&&
            Launcher.Recover(0,"启动",false,true,true,3)==Launcher.Recovery.None&&
            Launcher.NextLaunch(0,"",false,false,3,4,1)==Launcher.LaunchStep.Refresh&&
            Launcher.NextLaunch(0,"",false,false,4,6,2)==Launcher.LaunchStep.Refresh&&
            Launcher.NextLaunch(0,"",false,false,5,7,3)==Launcher.LaunchStep.Stop&&
            Launcher.NextLaunch(0,"启动",true,false,5,7,0)==Launcher.LaunchStep.Start,
            "a refresh can temporarily clear the roster and later return a real start action");
        Test(Launcher.Recover(1,"切换",true,false,false,1)==Launcher.Recovery.None&&
            Launcher.Recover(0,"",true,false,false,1)==Launcher.Recovery.None&&
            Launcher.Recover(0,"启动中",false,true,false,2)==Launcher.Recovery.None&&
            Launcher.Recover(0,"删除",false,true,false,2)==Launcher.Recovery.None,
            "no refresh if window appeared, store is starting, missing or not eligible");
        Test(Launcher.AccountSession.CanReturn(true,true,false,7,7)&&
            !Launcher.AccountSession.CanReturn(true,true,false,7,8)&&
            !Launcher.AccountSession.CanReturn(true,false,false,7,7)&&
            !Launcher.AccountSession.CanReturn(false,true,false,7,7)&&
            !Launcher.AccountSession.CanReturn(true,true,true,7,7)&&
            !Launcher.AccountSession.CanReturn(true,true,false,null,null),
            "only return an untouched, identified primary account window without modals");
        Test(new ShopLaunchTimeout("stale",true).Stale&&!new ShopLaunchTimeout("already started").Stale,
            "only a stale switch without a launch request may be deferred");
        var fake=new Page();
        var bar=Node(fake,C.Document,"账号");
        Node(fake,C.Text,"已启动").Parent=bar;
        var frame=Node(fake,C.Group,"");frame.Parent=bar;
        var icon=Node(fake,C.Image,"sync");icon.Parent=frame;frame.End=icon.End;
        var duplicate=Node(fake,C.Image,"nearby");duplicate.Parent=bar;
        var shopLabel=Node(fake,C.Text,"样例一");shopLabel.Parent=bar;
        var loaded=new Launcher();loaded.Nodes.AddRange(fake.Nodes);
        var row1=new ZiRow{Name="样例一",Label=shopLabel,Action="切换",Platform=new Item{Name=my}};
        loaded.Rows.Add(row1);
        Test(loaded.SyncImage()==icon&&Launcher.Matches(loaded,row1),"unique toolbar sync inside the local roster");
        duplicate.Name="sync";
        Test(loaded.SyncImage()==null,"more than one toolbar sync icon fails closed");
        duplicate.Name="other";frame.Role=C.Button;
        Test(loaded.SyncImage()==null,"sync-looking image inside a different button is not a refresh");
        frame.Role=C.Group;icon.Name="search";
        Test(loaded.SyncImage()==null,"search or missing sync is not clicked");
        icon.Name="sync";loaded.Nodes[1].Name="无关标题";
        Test(loaded.SyncImage()==null,"a toolbar marker is required");
        loaded.Nodes[1].Name="批量操作";row1.Label=frame;
        Test(loaded.SyncImage()==null,"an image after the first store label is ineligible");
        row1.Label=shopLabel;
        Test(!Launcher.Matches(loaded,new ZiRow{Name="样例一",Action="启动",Platform=new Item{Name=my}})&&
            !Launcher.Matches(loaded,new ZiRow{Name="样例一",Action="切换",Platform=new Item{Name="TikTok Shop-英国-本土"}})&&
            !Launcher.Matches(loaded,new ZiRow{Name="样例一补店",Action="切换",Platform=new Item{Name=my}}),
            "state, site or shop changes invalidate the old refresh target");
        Test(Launcher.NextLaunch(0,"切换",true,false,1,0)==Launcher.LaunchStep.Refresh&&
            Launcher.NextLaunch(0,"启动中",true,false,2,1.5)==Launcher.LaunchStep.Refresh&&
            Launcher.NextLaunch(0,"启动",true,false,3,4)==Launcher.LaunchStep.Start,"stale switch becomes available after account closure");
        Test(Launcher.NextLaunch(1,"启动",true,false,2,1)==Launcher.LaunchStep.Found&&
            Launcher.NextLaunch(0,"启动",true,true,2,1)==Launcher.LaunchStep.Found&&
            Launcher.NextLaunch(0,"启动",false,false,2,1)==Launcher.LaunchStep.Refresh&&
            Launcher.NextLaunch(0,"打开",true,false,2,1)==Launcher.LaunchStep.Start,"a late arriving window or a pending start never gets a second launch");
        Test(Launcher.NextLaunch(0,"切换",true,false,9,21)==Launcher.LaunchStep.Stop&&
            Launcher.NextLaunch(0,"",false,false,3,3)==Launcher.LaunchStep.Stop&&
            Launcher.NextLaunch(0,"",false,false,1,0)==Launcher.LaunchStep.Refresh&&
            Launcher.NextLaunch(0,"启动",false,false,6,27)==Launcher.LaunchStep.Stop,"missing account, stale and disabled buttons have bounded retries");
        Reject(delegate{Launcher.NextLaunch(2,"启动",true,false,1,0);},"multiple windows block even a valid start button");
        Reject(delegate{Launcher.NextLaunch(0,"删除",true,false,1,0);},"unrecognized account actions are never called");
        entry("A 店",my,"启动");entry("A 店补店",my,"切换");entry("未配对店",my,"");
        entry("外站","TikTok Shop-越南-本土","启动");entry("控制例外",my,"移除");
        entry("标点与空格","TikTok Shop — 英国 — 跨境","切换");
        entry("自定义名字","TikTok Shop-新区域-本地店","启动中");
        entry("Charlie","TikTok Shop","打开");
        entry("非商家平台","TikTok Ads-美国-本土","启动");
        entry("相近名称","TikTok Shopping-泰国-本土","切换");
        entry("别的平台","Shopee-马来西亚-本土","切换");
        entry("美国店","TikTok Shop-US-Local","启动");
        entry("跨境一店","TikTok Shop-东南亚-跨境","切换");
        entry("TikTok Shop-手工命名","TikTok Shop 法国 本土","启动");
        entry("附属平台","TikTok Shop Partner Center","启动");
        doc.End=sample.Nodes.Count;
        var list=new Launcher();
        list.Nodes.AddRange(sample.Nodes);list.Collect();
        Test(list.Rows.Count==9&&list.Rows.Select(r=>r.Name).SequenceEqual(new[]{"A 店","A 店补店","外站","标点与空格","自定义名字","Charlie","美国店","跨境一店","TikTok Shop-手工命名"}),"multi-market roster includes closed and opened shops and unknown regions, excludes other platforms");
        Markets.Roster(list.Rows);
        Test(Markets.Expected("外站")=="VN"&&Markets.Expected("标点与空格")=="GB"&&Markets.Expected("美国店")=="US"&&Markets.Expected("自定义名字")=="","site is read from platform label and never guessed from the shop name");
        Test(Markets.Expected("TikTok Shop-手工命名")=="FR"&&Markets.ButtonState("跨境一店")=="切换"&&Markets.ButtonState("外站")=="启动","a custom title starting with TikTok Shop is not a platform label");
        Test(Markets.Search("外站","越南")&&Markets.Search("外站","vn")&&Markets.Search("标点与空格","uk")&&Markets.Search("跨境一店","东南亚"),"search by country, ISO and regional platform");
        Reject(delegate{Markets.Check("美国店","GB");},"wrong shop region blocks a download");
        Reject(delegate{Flow.CheckSite(new Page{NeedRegion=true},"跨境一店");},"a shared dashboard without a country cannot export");
        Markets.Roster(list.Rows.Concat(list.Rows));
        Reject(delegate{Markets.Check("外站","VN");},"duplicate shop names cannot be used even if a window is open");
        Markets.Roster(list.Rows);
        Test(Markets.Problem("外站","VN")=="","unique shop works again after refreshing");
        Markets.Roster(new[]{new ZiRow{Name="美国店",Platform=new Item{Name="TikTok Shop-新加坡-本土"}}});
        Reject(delegate{Markets.Check("美国店","SG");},"a cached shop cannot silently move to a different country");
        Markets.Roster(new ZiRow[0]);Markets.ForgetMissing();
        Test(Launcher.StartLabel(Launcher.Exact(list.Rows,"Charlie").Action)&&!Launcher.StartLabel("切换")&&!Launcher.StartLabel("删除"),"only explicit launch or open buttons can start a shop");
        Test(Launcher.Exact(list.Rows,"a 店").Action=="启动"&&Launcher.Exact(list.Rows,"A")==null,"complete names required, no substring selection");
        Reject(delegate{Launcher.Exact(list.Rows.Concat(list.Rows),"A 店");},"duplicate launcher names refused");
        Test(list.HasAccountView()&&!list.Nodes.Any(n=>n.Is("批量操作")),"staff without the bulk action button can still be recognized");
        Test(!new Launcher().HasAccountView(),"empty workbench is not treated as an account list");
        Test(Launcher.NextStep(0,0,0).Contains("主窗口")&&Launcher.NextStep(1,0,0).Contains("账号")&&
            Launcher.NextStep(1,1,0).Contains("筛选")&&Launcher.NextStep(1,1,3)=="","actionable diagnosis for absent client, wrong tab and filtered list");
        var pasted=PanelController.ParseNames("店铺名称\r\n A店 \r\nB 店\n\nB  店\n\"C（马来）\"\r\nc(马来)",new[]{"A店"});
        Test(pasted.SequenceEqual(new[]{"B 店","C（马来）"}),"single column import excludes header, blanks, old names and duplicates");
        Reject(delegate{PanelController.ParseNames("A店\t第二列",new string[0]);},"reject multi-column paste to avoid importing unintended data");
        Reject(delegate{PanelController.ParseNames("https://invalid.test",new string[0]);},"reject links in shop name column");
        Test(PanelController.ParseNames("   \n  ",new string[0]).Length==0,"empty paste cannot add a store");
    }
    static byte[] Fixture(params string[][] rows){
        using(var mem=new MemoryStream()){
            using(var zip=new ZipArchive(mem,ZipArchiveMode.Create,true)){
                using(var book=new StreamWriter(zip.CreateEntry("xl/workbook.xml").Open()))book.Write("<workbook/>");
                using(var sheet=new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open())){
                    sheet.Write("<worksheet><sheetData>");
                    foreach(var row in rows){
                        sheet.Write("<row>");
                        foreach(var v in row)sheet.Write("<c t=\"inlineStr\"><is><t>"+System.Security.SecurityElement.Escape(v)+"</t></is></c>");
                        sheet.Write("</row>");
                    }
                    sheet.Write("</sheetData></worksheet>");
                }
            }
            return mem.ToArray();
        }
    }
    static void International(){
        var p=new Page{Site="GB"};
        Node(p,C.Text,"Ads dashboard");Node(p,C.TabItem,"Campaigns");Node(p,C.Text,"Corner Store");Node(p,C.Text,"Primary account");
        Node(p,C.TabItem,"Corner Store");Node(p,C.Text,"Campaign list");Node(p,C.Text,"Product GMV Max");Node(p,C.Text,"LIVE GMV Max");
        Node(p,C.Button,"Dec 28, 2026 - Dec 28, 2026");Node(p,C.Text,"Campaigns");Node(p,C.Text,"Products");Node(p,C.Text,"Creatives");
        Node(p,C.Text,"Data grouping");Node(p,C.Text,"Summary");Node(p,C.Text,"By day");Node(p,C.Text,"Export history");Node(p,C.Button,"Export");
        Node(p,C.HeaderItem,"Target ROI");p.Identify();
        Test(p.Shop=="Corner Store"&&p.Report==0&&p.Range=="2026-12-28"&&p.Menu&&p.ProductView&&p.ExportButton()!=null&&p.Option("按天")!=null,"English dashboard identifies one ad account and campaign export");
        var creative=new Page{Site="GB"};
        foreach(var t in p.Nodes.Take(p.Nodes.Count-1))Node(creative,t.Role,t.Name);
        Node(creative,C.HeaderItem,"Post ID");Node(creative,C.HeaderItem,"TikTok account");creative.Identify();
        Test(creative.Report==1&&creative.ProductView&&creative.FilterTab(1).Name=="Creatives"&&creative.Option("汇总")!=null,"English creative report uses summary");
        Node(creative,C.HeaderItem,"Live room ID");
        Test(!creative.ProductView,"English LIVE report blocked");
        DateTime month;
        Test(CalendarTools.ParseMonth("December 2026",out month)&&month==new DateTime(2026,12,1)&&
            CalendarTools.ParseMonth("Jan 2027",out month)&&month==new DateTime(2027,1,1)&&
            Common.GetDates("28 Dec 2026 - 29 December 2026").Count==2&&Common.GetDates("01/02/2026").Count==0,"English calendar uses unambiguous days only");
        var account=Common.AddShop("Sample market");
        var date=new DateTime(2026,12,28);
        var request=new Request(new[]{account},date,date,Path.GetTempPath(),Path.GetTempPath());
        var h1=new[]{"Campaign ID","By day","Campaign name","Cost","Net cost","Orders (SKU)","Gross revenue","ROI","Currency"};
        var r1=new[]{"1881234567890123","2026-12-28","Winter","8.50","8.00","3","35.25","4.15","GBP"};
        var h2=new[]{"Post ID","Creative","Campaign ID","Campaign name","Product ID","Product name","Creative type","Cost","SKU orders","Gross revenue","Product ad impressions","Product ad clicks","Currency"};
        var r2=new[]{"7771234567890123456","Original","1881234567890123","Winter","123","Sample","Video","8.50","3","35.25","432","50","GBP"};
        var ad=Fixture(h1,r1);var video=Fixture(h2,r2);
        var adName="Product campaign data (2026-12-28 - 2026-12-28).xlsx";
        var postName="Creative data 2026-12-28 - 2026-12-28.xlsx";
        var f=Reader.Inspect(ad,adName,request,account);
        var g=Reader.Inspect(video,postName,request,account);
        Test(f.Kind==0&&f.Cost==8.50m&&f.Currency=="GBP"&&f.Orders==3&&f.Revenue==35.25m&&f.Headers.SequenceEqual(h1)&&Common.Digest(ad)==f.Hash,"English plan keeps source headers and bytes");
        Test(g.Kind==1&&g.Campaigns.SetEquals(f.Campaigns)&&g.Cost==f.Cost&&g.Orders==3&&g.Headers.SequenceEqual(h2)&&Common.Digest(video)==g.Hash,"English creative keeps source headers and bytes");
        Reject(delegate{Reader.Inspect(video,adName,request,account);},"English creative cannot masquerade as a plan");
        r1[1]="2026-12-27";
        Reject(delegate{Reader.Inspect(Fixture(h1,r1),adName,request,account);},"English out-of-range dates refused");
        h2[11]="Other metric";
        Reject(delegate{Reader.Inspect(Fixture(h2,r2),postName,request,account);},"English mandatory fields remain mandatory");
        Common.Names.Remove(account);Markets.ForgetMissing();
    }
    static void PageTests(){
        International();
        var old=new HashSet<IntPtr>{new IntPtr(35)};
        Test(Launcher.NewWindow(true,old,new IntPtr(36))&&!Launcher.NewWindow(false,old,new IntPtr(36))&&
            !Launcher.NewWindow(true,old,new IntPtr(35))&&!Launcher.NewWindow(true,null,new IntPtr(36))&&
            !Launcher.NewWindow(true,new HashSet<IntPtr>(),new IntPtr(36)),"only newly created helper-launched windows are owned");
        var landing="Tiktok（马来本...|TikTok Shop-马来西亚-本土";
        var ads="seller-my.tiktok.com/ads-creation?origin=SC_ads_tab_button_PC";
        Test(Desktop.SafeTabNames(new[]{ads})&&Desktop.SafeTabNames(new[]{landing,ads})&&
            Desktop.SafeTabNames(new[]{landing,"TikTok Shop Seller Center | Malaysia"}),"welcome plus the report or the report alone");
        Test(!Desktop.SafeTabNames(new[]{landing,"seller-th.tiktok.com/ads-creation"})&&!Desktop.SafeTabNames(new[]{landing,"TikTok Shop Seller Center | Thailand"}),"mismatched site leaves the window open");
        Test(!Desktop.SafeTabNames(new[]{landing,ads,ads})&&!Desktop.SafeTabNames(new[]{"seller-my.tiktok.com/order",ads})&&
            !Desktop.SafeTabNames(new[]{landing,"seller-my.tiktok.com/ads-creation/create"})&&!Desktop.SafeTabNames(new[]{ads,"Draft"})&&
            !Desktop.SafeTabNames(new string[0]),"extra tabs and unrelated pages are protected");
        Test(!Entry.CloseOption(new[]{"--export"})&&!Entry.CloseOption(new[]{"--export","--close-opened","no"})&&
            Entry.CloseOption(new[]{"--export-selected","--close-opened","yes"})&&Entry.CloseOption(new[]{"--export","--close-opened","yes"}),"closing explicitly opt-in for online downloads");
        Reject(delegate{Entry.CloseOption(new[]{"--export","--close-opened","on"});},"ambiguous close value denied");
        Reject(delegate{Entry.CloseOption(new[]{"--export","--close-opened","yes","--close-opened","no"});},"conflicting flags denied");
        foreach(string command in new[]{"--check","--pack","--scan","--open","--resume","--date-only"})
            Reject(delegate{Entry.CloseOption(new[]{command,"--close-opened","yes"});},"no closing for "+command);
        var disabled=new Page();Node(disabled,C.Text,"账号已停用");
        Test(!disabled.DisabledAccount,"do not treat an isolated banner as account deactivation");
        string[] buttons={"关闭","确定","取消"}, reminder={"不再提醒"}, prompt={"提示","是否确认关闭当前窗口？"};
        Test(Desktop.OpenedStore.PlainClose("提示",prompt,buttons,reminder,true)&&
            Desktop.OpenedStore.PlainClose("提示",new[]{"是否确认关闭当前窗口?"},new[]{"确定","取消"},reminder,true),
            "ordinary single-window close with unchanged reminder is recognizable");
        Test(!Desktop.OpenedStore.PlainClose("提示",new[]{"是否确认关闭所有窗口？"},buttons,reminder,true)&&
            !Desktop.OpenedStore.PlainClose("提示",new[]{"是否确认关闭当前窗口？","未保存的数据将会丢失"},buttons,reminder,true)&&
            !Desktop.OpenedStore.PlainClose("提示",prompt,new[]{"确定","设置","取消"},reminder,true)&&
            !Desktop.OpenedStore.PlainClose("提示",prompt,buttons,reminder,false)&&
            !Desktop.OpenedStore.PlainClose("提示",prompt,buttons,new[]{"自动保存"},true)&&
            !Desktop.OpenedStore.PlainClose("确认操作",prompt,buttons,reminder,true),
            "reject global close, unsaved work, unrelated controls and persistent setting changes");
        Node(disabled,C.Text,"你的账号已被 TikTok Shop 停用。请在");
        Test(disabled.DisabledAccount,"seller deactivation recognized from report access block");
        disabled.ListStart=4;Test(!disabled.DisabledAccount,"never block accessible historic reports on a banner");
        Test(Desktop.Target("https://seller-my.tiktok.com/ads-creation/dashboard?shop_region=MY"),"MY dashboard");
        var labels=new[]{"马来西亚","泰国","越南","新加坡","菲律宾","印尼","美国","英国","墨西哥","巴西","日本","德国","法国","意大利","西班牙","爱尔兰","比利时","荷兰","奥地利","波兰","沙特阿拉伯","加拿大","澳大利亚","阿联酋"};
        var ids="MY TH VN SG PH ID US GB MX BR JP DE FR IT ES IE BE NL AT PL SA CA AU AE".Split(' ');
        for(int i=0;i<ids.Length;i++){
            var code=ids[i];var label=labels[i];
            var root="https://seller-"+code.ToLowerInvariant()+".tiktok.com";
            var address=root+"/ads-creation/dashboard?shop_region="+code;
            Test(Markets.PlatformCode("TikTok Shop-"+label+"-本土")==code&&Markets.PlatformCode("TIKTOK SHOP — "+label+" — 跨境")==code&&
                Desktop.ListRoute(root+"/order")&&Desktop.Target(address)&&Markets.Site(address)==code&&Desktop.SellerLogin(root+"/account/login")&&
                !Desktop.Target(root+"/ads-creation/create")&&!Desktop.ListRoute(root+"/product/edit"),"synthetic platform and seller routes "+code);
        }
        Test(Markets.Site("seller-uk.tiktok.com/ads-creation?shop_region=GB")=="GB"&&Markets.Site("seller-gb.tiktok.com/ads-creation?shop_region=UK")=="GB","UK and GB aliases");
        Test(Desktop.Target("https://seller-eu.tiktok.com/ads-creation?shop_region=IT")&&Markets.Site("seller-eu.tiktok.com/ads-creation?shopRegion=FR")=="FR"&&
            Markets.Site("seller.tiktokglobalshop.com/ads-creation?shop_region=SG")=="SG"&&Markets.Site("seller-id.tokopedia.com/ads-creation")=="ID","shared headers and country-specific seller channels");
        Test(!Desktop.Target("https://seller-eu.tiktok.com/ads-creation?shop_region=US")&&!Desktop.Target("https://seller-us.tiktok.com/ads-creation?shop_region=TH")&&
            !Desktop.Target("https://seller.tiktok.com/ads-creation?shop_region=GB&shop_region=DE")&&!Desktop.Target("https://seller-us.tiktok.com/ads-creation?%73hop_region=DE")&&
            !Desktop.Target("https://seller-us.tiktok.com:1234/ads-creation")&&!Desktop.Target("https://seller-us.tiktok.com/ads-creation?edit=1")&&
            !Desktop.Target("https://seller-zz.tiktok.com/ads-creation")&&!Desktop.Target("https://seller-ca.tiktok.com.invalid/ads-creation"),"origin, country, repeated query and edit guards");
        Test(Desktop.SafeTabNames(new[]{"A | TikTok Shop-英国-跨境","TikTok Shop Seller Center | United Kingdom"})&&
            !Desktop.SafeTabNames(new[]{"A | Other-英国-跨境","TikTok Shop Seller Center | United Kingdom"}),"safe closure generalized to known shop windows only");
        Test(Desktop.Target("seller-my.tiktok.com/ads-creation"),"address without protocol");
        Test(!Desktop.Target("https://seller-my.tiktok.com.other.invalid/ads-creation")&&!Desktop.Target("https://seller-my.tiktok.com@other.invalid/ads-creation"),"unrelated origin rejected");
        Test(!Desktop.Target("https://seller-my.tiktok.com/order")&&!Desktop.Target("http://seller-my.tiktok.com/ads-creation")&&!Desktop.Target("https://seller-my.tiktok.com:3000/ads-creation/dashboard"),"wrong page, protocol, port rejected");
        Test(!Desktop.Target("https://seller-my.tiktok.com/ads-creation/create")&&!Desktop.Target("https://seller-my.tiktok.com/ads-creation/dashboard/new"),"campaign edit pages rejected");
        DateTime dt;
        Test(CalendarTools.ParseMonth("2026 十二月",out dt)&&dt==new DateTime(2026,12,1)&&CalendarTools.ParseMonth("2027年1月",out dt)&&dt==new DateTime(2027,1,1),"month labels");
        Test(!CalendarTools.ParseMonth("2027 13月",out dt),"invalid month rejected");
        var p=new Page();
        Node(p,C.Text,"广告数据面板");Node(p,C.TabItem,"活动");Node(p,C.Text,"示例账户 2");Node(p,C.Text,"主要账号");
        Node(p,C.Text,"管理账号");Node(p,C.TabItem,"示例账户 2");Node(p,C.Text,"广告计划列表");
        Node(p,C.Text,"商品 GMV Max");Node(p,C.Text,"直播 GMV Max");Node(p,C.Button,"2026年12月28日 2026年12月28日");
        Node(p,C.Text,"广告计划");Node(p,C.Text,"商品");Node(p,C.Text,"创意素材");Node(p,C.Text,"数据分组方式");
        Node(p,C.Text,"汇总");Node(p,C.Text,"按天");Node(p,C.Text,"导出历史记录");
        Node(p,C.ListItem,"Product campaign data (2026-12-28 - 2026-12-28)");Node(p,C.Button,"导出");
        Node(p,C.HeaderItem,"开/关");Node(p,C.HeaderItem,"目标 ROI");p.Identify();
        Test(p.Shop=="示例账户 2"&&p.Report==0&&p.Range=="2026-12-28"&&p.Menu&&p.ProductView,"account, campaign and date selection");
        Test(p.ExportButton()!=null && p.FilterTab(1).Name=="创意素材" && p.FilterTab(0).Name=="广告计划","report controls");
        Test(!p.Perform(null)&&!p.Perform(p.Nodes.Last()),"no action against an unverified control");
        var fakeShop=Common.AddShop(p.Shop);
        var wanted=new Request(new[]{fakeShop},Common.Today.AddDays(-9),Common.Today.AddDays(-9),Path.GetTempPath(),Path.GetTempPath());
        var guard=new Request(new[]{fakeShop},p.Days[0],p.Days[1],Path.GetTempPath(),Path.GetTempPath());
        p.Window=new IntPtr(123);
        Test(Desktop.OpenedStore.Verified(p,p.Window,fakeShop,guard,0)&&!Desktop.OpenedStore.Verified(p,p.Window,fakeShop,guard,1)&&
            !Desktop.OpenedStore.Verified(p,p.Window,"another",guard,0)&&!Desktop.OpenedStore.Verified(p,new IntPtr(456),fakeShop,guard,0)&&
            !Desktop.OpenedStore.Verified(p,p.Window,fakeShop,wanted,0),"same window, account, report and date required to close");
        var before=new Page{Shop=p.Shop,Report=p.Report,Window=p.Window,Days=new List<DateTime>(p.Days)};
        Test(Flow.Reverted(before,p,wanted,0),"only a return to the last confirmed interval permits a retry");
        before.Window=new IntPtr(80);
        Test(!Flow.Reverted(before,p,wanted,0),"different window cannot trigger date retry");before.Window=p.Window;
        before.Shop="other";
        Test(!Flow.Reverted(before,p,wanted,0),"different store cannot trigger date retry");before.Shop=p.Shop;
        before.Report=1;
        Test(!Flow.Reverted(before,p,wanted,0),"different report cannot trigger date retry");before.Report=p.Report;
        before.Days[0]=before.Days[0].AddDays(-3);
        Test(!Flow.Reverted(before,p,wanted,0),"unrelated date change cannot trigger retry");
        Common.Names.Remove(fakeShop);
        var fp=new Page();
        Node(fp,C.Text,"广告数据面板");Node(fp,C.Text,"本地示例");Node(fp,C.Text,"主要账号");Node(fp,C.TabItem,"本地示例");Node(fp,C.Text,"广告计划列表");
        Node(fp,C.Text,"商品 GMV Max");Node(fp,C.Text,"广告计划");Node(fp,C.Text,"商品");Node(fp,C.Text,"创意素材");
        var table=Node(fp,C.Table,"");var head=Node(fp,C.DataItem,"");head.Parent=table;
        foreach(var label in new[]{"开/关","广告计划名称","当前预算","目标 ROI"})Node(fp,C.DataItem,label).Parent=head;
        head.End=fp.Nodes.Count;
        var body=Node(fp,C.DataItem,"");body.Parent=table;Node(fp,C.Text,"作品 ID").Parent=body;body.End=table.End=fp.Nodes.Count;
        fp.Identify();
        Test(fp.Report==0&&fp.ProductView,"nested Windows table header ignores row labels");
        Test(Desktop.ListRoute("https://seller-my.tiktok.com/product/manage?shop_region=MY") && Desktop.ListRoute("https://seller-my.tiktok.com/homepage"),"read-only seller list routes");
        Test(Desktop.SellerLogin("https://seller-my.tiktok.com/account/login?source=home")&&
             !Desktop.SellerLogin("https://example.com/account/login")&&!Desktop.SellerLogin("https://seller-my.tiktok.com/homepage")&&
             !Desktop.ListRoute("https://seller-my.tiktok.com/account/login"),"login URL is detectable but not a navigation target");
        Test(Desktop.ListRoute("https://seller-my.tiktok.com/setup?shop_region=MY")&&
             !Desktop.ListRoute("https://seller-my.tiktok.com/setup/edit")&&!Desktop.ListRoute("https://seller-my.tiktok.com/setup?edit=1")&&
             Desktop.ListRoute("https://seller-sg.tiktok.com/setup"),"only plain seller setup allows sidebar navigation");
        Test(!Desktop.ListRoute("https://seller-my.tiktok.com/product/manage?edit=1") && !Desktop.ListRoute("https://seller-my.tiktok.com/product/create") &&
             !Desktop.ListRoute("https://seller-sg.tiktok.com/order?shop_region=MY")&&!Desktop.ListRoute("https://seller-my.tiktok.com/finance"),"non-list, edited forms and unrelated pages refused");
        Test(Desktop.AdTabLabel("seller-my.tiktok.com/ads-creation?origin=SC_ads_tab_button_PC - Chromium")&&!Desktop.AdTabLabel("seller-my.tiktok.com/order"),"known advertising tab only");
        var q=new Page();
        Node(q,C.Text,"广告数据面板");Node(q,C.Text,"示例账户 3");Node(q,C.Text,"主要账号");
        Node(q,C.TabItem,"示例账户 3");Node(q,C.Text,"广告计划列表");Node(q,C.Text,"商品 GMV Max");
        Node(q,C.Button,"2026年12月21日 - 2026年12月28日");Node(q,C.HeaderItem,"作品 ID");
        Node(q,C.HeaderItem,"商品名称");Node(q,C.HeaderItem,"探索状态");q.Identify();
        Test(q.Shop=="示例账户 3"&&q.Report==1&&!q.ProductView&&q.Days[0]==new DateTime(2026,12,21)&&q.Days[1]==new DateTime(2026,12,28),"creative report range");
        var m=new Page();
        foreach(int day in new[]{28,29,30,31}.Concat(Enumerable.Range(1,29)).Concat(Enumerable.Range(1,9)))Node(m,C.Text,day.ToString());
        var month=CalendarTools.FullMonth(m.Nodes,new DateTime(2024,2,29));
        Test(month!=null&&month.Count==29&&month[28].Index==32,"leap day and adjacent month");
        Test(CalendarTools.FullMonth(m.Nodes,new DateTime(2026,12,1))==null,"incomplete calendar rejected");
        var second=new List<Item>(m.Nodes);second.AddRange(m.Nodes);
        Test(CalendarTools.FullMonth(second,new DateTime(2024,2,1))==null,"ambiguous months rejected");
        Test(Common.RawKind("Product campaign data (2026-12-28 - 2026-12-28) (2).xlsx")==0&&
             Common.RawKind("Creative data 2026-12-28 - 2026-12-28.xlsx")==1,"download titles with browser suffix");
        Test(Common.FileDates("示例 2025-01-01 2026-11-01 - 2026-11-02.xlsx").SequenceEqual(new[]{new DateTime(2026,11,1),new DateTime(2026,11,2)}),"date inside a shop name");
        Test(Common.GetDates("2026-02-29 - 2026-03-02").Count==0,"invalid dates rejected");
    }
    // Only isolated fixtures are used. A management ticket is never created for a user's input.
    static TemporaryDownload Stage(Batch b,Original source,string native){
        var q=b.Query;
        string nativeName=(source.Kind==0?"Product campaign data ":"Creative data ")+q.Period+".xlsx";
        string target=SaveReportDialog.Destination(native,nativeName);
        string part=Path.Combine(native,Guid.NewGuid().ToString("D")+".tmp");
        var scan=new FreshFiles(q,source.Shop,source.Kind){Expected=target};
        var started=DateTime.UtcNow.AddSeconds(-1);
        using(var file=new FileStream(part,FileMode.CreateNew,FileAccess.Write))file.Write(source.Bytes,0,source.Bytes.Length);
        var t=TemporaryDownload.Native(q,source.Shop,source.Kind,target,started);
        if(t==null)throw new Exception("Unable to confirm test download "+native);
        File.Move(part,target);
        if(scan.Read()!=null)throw new Exception("Unstable file accepted");
        var read=scan.Read();
        if(read==null||!t.Bind(read)||read.Hash!=source.Hash)throw new Exception("Temporary workbook could not be bound");
        b.Add(read);
        return t;
    }
    static void TempTests(Batch samples,string folder) {
        var root=Directory.CreateDirectory(Path.Combine(folder,"scratch")).FullName;
        var native=Directory.CreateDirectory(Path.Combine(root,"native")).FullName;
        var incoming=Directory.CreateDirectory(Path.Combine(root,"incoming")).FullName;
        var outDir=Path.Combine(root,"out");
        var day=samples.Query;
        var one=day.Shops.First();
        var plan=samples.Items[Common.Key(one,0)];
        var video=samples.Items[Common.Key(one,1)];
        var all=new Request(day.Shops,day.Start,day.End,incoming,outDir){PlainFolder=true};
        var old=Path.Combine(native,"Product campaign data "+day.Period+".xlsx");
        var old2=Path.Combine(incoming,"Creative data "+day.Period+" (1) (1).xlsx");
        var sibling=Path.Combine(native,"Product campaign data "+day.Period+" (321).xlsx");
        File.WriteAllBytes(old,plan.Bytes);File.WriteAllBytes(old2,video.Bytes);File.WriteAllBytes(sibling,plan.Bytes);
        var sample=new Batch(all,null,null);
        var tickets=samples.Items.Values.Select(f=>Stage(sample,f,native)).ToList();
        Test(tickets.All(t=>File.Exists(t.Target))&&tickets.Select(t=>t.Target).Distinct().Count()==all.Keys.Length&&
            Directory.GetFiles(incoming).Length==1,"temporary access creates no second raw copy even on a shared download path");
        Test(TemporaryDownload.Native(all,one,0,old,DateTime.MinValue)==null&&TemporaryDownload.Native(all,"unknown",1,old2,DateTime.UtcNow)==null,
            "temporary names require the selected shop and a fresh automatic submission");
        Test(tickets.All(t=>!t.Available()),"temporary path cannot overwrite a file");
        sample.Save();
        Test(sample.OutputsConfirmed&&sample.RemovedTemporary==all.Keys.Length&&tickets.All(t=>!File.Exists(t.Target))&&
            sample.Items.Values.All(f=>f.Temporary==null),"temporary files removed only after both final copies verified for every store");
        Test(Directory.GetFiles(sample.FolderPath,"*.xlsx",SearchOption.AllDirectories).Length==all.Keys.Length&&
            Directory.GetFiles(incoming).SequenceEqual(new[]{old2})&&Directory.GetFiles(native).Length==2&&
            File.ReadAllBytes(old).SequenceEqual(plan.Bytes)&&File.ReadAllBytes(old2).SequenceEqual(video.Bytes)&&
            File.ReadAllBytes(sibling).SequenceEqual(plan.Bytes),"temporary cleanup preserves old files, exact lookalikes and manual copies");
        using(var zip=ZipFile.OpenRead(sample.ResultPath)){
            Test(zip.Entries.Count==all.Keys.Length&&sample.Items.Values.All(f=>!sample.ArchiveEntry(f).Contains("Product campaign data")&&
                File.ReadAllBytes(Path.Combine(sample.FolderPath,sample.ArchiveEntry(f))).SequenceEqual(f.Bytes)),
                "temporary markers never enter final names or workbook content");
        }
        var pair=new Request(new[]{one},day.Start,day.End,incoming,outDir){PlainFolder=true};
        var partly=new Batch(pair,null,null);
        var first=Stage(partly,plan,native);
        Reject(delegate{partly.Save();},"temporary cleanup blocked on incomplete batch");
        Test(File.Exists(first.Target),"temporary source survives a missing report");
        var second=Stage(partly,video,native);
        bool cancelled=false;
        try{partly.Save(new CancellationToken(true));}catch(OperationCanceledException){cancelled=true;}
        Test(cancelled&&File.Exists(first.Target)&&File.Exists(second.Target),"temporary sources survive cancellation");
        partly.Save();
        Test(partly.RemovedTemporary==2&&!File.Exists(first.Target)&&!File.Exists(second.Target),"temporary cleanup after successful resume of same batch");
        var solo=new Request(new[]{one},day.Start,day.End,incoming,outDir,1){PlainFolder=true};
        var resume=new Request(new[]{one},day.Start,day.End,incoming,outDir,1){PlainFolder=true,ResumeSave=true};
        var pack=new Request(new[]{one},day.Start,day.End,incoming,outDir,1);
        Test(TemporaryDownload.Native(resume,one,0,old,DateTime.UtcNow)==null&&TemporaryDownload.Native(pack,one,0,old,DateTime.UtcNow)==null&&
            TemporaryDownload.Native(solo,one,1,old2,DateTime.UtcNow)==null,"temporary protection for pending Save As, ZIP-only and unselected reports");
        foreach(var mode in new[]{"edited","replaced","busy","partial","manual","zip","excel","savefail","cancel","ok"}){
            var b=new Batch(solo,null,null);
            var t=Stage(b,plan,native);
            var source=t.Target;
            if(mode=="edited") {
                var copy=(byte[])plan.Bytes.Clone();copy[copy.Length-1]^=1;
                var stamp=File.GetLastWriteTimeUtc(source);
                File.WriteAllBytes(source,copy);File.SetLastWriteTimeUtc(source,stamp);
            }
            if(mode=="replaced"){
                var stamp=File.GetLastWriteTimeUtc(source);
                File.Move(source,source+".old");File.WriteAllBytes(source,plan.Bytes);File.SetLastWriteTimeUtc(source,stamp);
            }
            if(mode=="partial")File.WriteAllBytes(source+".crdownload",new byte[1]);
            if(mode=="manual")b.ProtectImports(new[]{source});
            if(mode=="zip"||mode=="excel"||mode=="cancel"){
                var f=b.Items.Values.Single();
                var receipt=f.Temporary;f.Temporary=null;
                b.Save();f.Temporary=receipt;
                if(mode=="zip")File.WriteAllBytes(b.ResultPath,new byte[]{1,2,3});
                if(mode=="excel")File.WriteAllBytes(Path.Combine(b.FolderPath,b.ArchiveEntry(f)),new byte[]{3,2,1});
                TemporaryDownload.Release(b,new CancellationToken(mode=="cancel"));
                Test(File.Exists(source)&&b.RemovedTemporary==0&&(mode=="cancel"||!b.OutputsConfirmed),"temporary guard on final "+mode);
                continue;
            }
            if(mode=="savefail"){
                var keep=solo.Output;
                solo.Output=old;
                bool threw=false;
                try{b.Save();}catch(IOException){threw=true;}finally{solo.Output=keep;}
                Test(threw&&File.Exists(source)&&File.Exists(old),"temporary guard on inaccessible output");continue;
            }
            using(var hold=mode=="busy"?File.Open(source,FileMode.Open,FileAccess.Read,FileShare.Read):null)b.Save();
            Test(mode=="ok"?!File.Exists(source)&&b.RemovedTemporary==1:File.Exists(source)&&b.RemovedTemporary==0,
                "temporary handle isolation "+mode);
        }
        // Simulate a Chromium GUID.tmp -> workbook rename, in a different actual folder
        // for every account. The origin of a path is never inferred from its shop name.
        var localBatch=new Batch(all,null,null);
        var localPaths=new List<string>();
        for(int i=0;i<day.Shops.Length;i++){
            var shop=day.Shops[i];
            var here=Directory.CreateDirectory(Path.Combine(root,"z"+i)).FullName;
            foreach(var k in all.Kinds){
                var orig=samples.Items[Common.Key(shop,k)];
                var name=(k==0?"Product campaign data ":"Creative data ")+day.Period+" (2).xlsx";
                var target=Path.Combine(here,name);
                var browserTemp=Path.Combine(here,Guid.NewGuid().ToString("D")+".tmp");
                var started=DateTime.UtcNow.AddSeconds(-2);
                File.WriteAllBytes(browserTemp,orig.Bytes);
                var ticket=TemporaryDownload.Native(all,shop,k,target,started);
                if(ticket==null)throw new Exception("No native ticket for "+name);
                File.Move(browserTemp,target);
                var got=Reader.Inspect(Reader.ReadFile(target),name,all,shop);
                if(!ticket.Bind(got))throw new Exception("Native rename not matched");
                localBatch.Add(got);localPaths.Add(target);
            }
        }
        localBatch.Save();
        Test(localBatch.RemovedTemporary==all.Keys.Length&&localPaths.All(path=>!File.Exists(path))&&localBatch.OutputsConfirmed,
            "native ticket follows a real rename per shop and per report in separate folders");
        var safety=Directory.CreateDirectory(Path.Combine(root,"isolation")).FullName;
        string rawName="Product campaign data "+day.Period+".xlsx";
        string guessed=Path.Combine(safety,rawName);
        string probe=Path.Combine(safety,Guid.NewGuid().ToString("D")+".tmp");
        var since=DateTime.UtcNow.AddSeconds(-2);
        File.WriteAllBytes(probe,plan.Bytes);
        Test(TemporaryDownload.Native(solo,one,0,guessed,DateTime.MinValue)==null&&
            TemporaryDownload.Native(solo,one,0,guessed,DateTime.UtcNow.AddMinutes(1))==null&&
            TemporaryDownload.Native(solo,one,1,guessed,since)==null&&
            TemporaryDownload.Native(resume,one,0,guessed,since)==null,"native ticket rejects pre-existing, resumed and wrong-kind downloads");
        var candidate=TemporaryDownload.Native(solo,one,0,guessed,since);
        File.WriteAllBytes(guessed,plan.Bytes);
        var foreign=Reader.Inspect(Reader.ReadFile(guessed),rawName,solo,one);
        Test(candidate!=null&&!candidate.Bind(foreign)&&foreign.Temporary==null&&File.Exists(guessed)&&
            TemporaryDownload.Native(solo,one,0,guessed,since)==null,"native ticket rejects an identical file with another file ID");
        File.WriteAllBytes(Path.Combine(safety,Guid.NewGuid().ToString("D")+".tmp"),plan.Bytes);
        Test(TemporaryDownload.Native(solo,one,0,Path.Combine(safety,"Product campaign data "+day.Period+" (2).xlsx"),since)==null,
            "native ticket refuses ambiguous simultaneous downloads");
        var noPicker=new Batch(solo,null,null);
        var monitor=new FreshFiles(solo,one,0);
        var ordinary=Path.Combine(incoming,Path.GetFileName(old));
        File.WriteAllBytes(ordinary,plan.Bytes);
        monitor.Read();noPicker.Add(monitor.Read());noPicker.Save();
        Test(File.Exists(ordinary)&&noPicker.RemovedTemporary==0,"temporary cleanup never takes ownership from directory observation");
    }
    static void FileTests(string source,string folder){
        var files=new[]{source};
        var names=Reader.Filenames(files);
        var shops=names.Select(Common.FileShop).Where(x=>x!=null).Distinct().Select(s=>Common.AddShop(s)).ToArray();
        Test(shops.Length>0 && names.Count==shops.Length*2,"two input reports per store");
        var days=Common.FileDates(names.First());
        var req=new Request(shops,days[0],days[1],folder,folder);
        var batch=new Batch(req,Console.WriteLine,null);
        foreach(var f in Reader.Open(files,req,Console.WriteLine))batch.Add(f);
        batch.Validate();
        Test(batch.Items.Count==shops.Length*2&&batch.Missing.Length==0,"all expected originals");
        Test(batch.Items.Values.All(f=>Reader.HeaderDiff(f)==""),"original columns match");
        Test(batch.Items.Values.Any(f=>f.Zeros>0),"zero-cost rows retained");
        req.PlainFolder=true;
        var zip=batch.Save();
        Test(Path.GetFileName(zip)==req.OutputStem(3)+".zip"&&batch.FolderPath==Path.ChangeExtension(zip,null),
            "archive and Excel folder both use selected period");
        Test(batch.Items.Values.All(f=>batch.ArchiveEntry(f).StartsWith(req.OutputStem(1<<f.Kind)+"/")),
            "per-report subfolders use selected period");
        Test(batch.FolderPath!=null&&batch.Items.Values.All(f=>File.ReadAllBytes(Path.Combine(batch.FolderPath,batch.ArchiveEntry(f))).SequenceEqual(f.Bytes)),"unpacked originals also byte-identical");
        Test(Path.GetFullPath(zip)!=Path.GetFullPath(source),"input left intact");
        Test(Flow.CanFinish(batch,true,CancellationToken.None)&&!Flow.CanFinish(batch,false,CancellationToken.None)&&
            !Flow.CanFinish(batch,true,new CancellationToken(true)),"verified batch, explicit opt-in and no cancellation required");
        var completedFolder=batch.FolderPath;batch.FolderPath=null;
        Test(!Flow.CanFinish(batch,true,CancellationToken.None),"failed Excel copy never closes the store");batch.FolderPath=completedFolder;
        var pack=Reader.Open(new[]{zip},req,Console.WriteLine).ToList();
        Test(pack.Count==batch.Items.Count && pack.All(f=>f.Bytes.SequenceEqual(batch.Items[f.Key].Bytes)),"every archived byte identical");
        var another=batch.Save();
        Test(zip!=another && File.Exists(zip),"existing ZIP is not overwritten");
        Test(Path.GetFileName(another)==req.OutputStem(3)+" (2).zip"&&batch.FolderPath==Path.ChangeExtension(another,null),
             "repeated download adds matching suffix to selected-date ZIP and folder");
        var one=shops[0];
        var plan=batch.Items[Common.Key(one,0)];
        var creative=batch.Items[Common.Key(one,1)];
        Test(Request.ReportOption("both")==3&&Request.ReportOption("CAMPAIGN")==1&&Request.ReportOption("creative")==2,"command line report choices");
        Reject(delegate{Request.ReportOption("unknown");},"unknown report flag refused");
        Reject(delegate{new Request(shops,days[0],days[1],folder,folder,0);},"empty report selection refused");
        foreach(int kind in new[]{0,1}){
            var solo=new Request(shops,days[0],days[1],folder,Path.Combine(folder,"only-"+kind),1<<kind){PlainFolder=true};
            Test(solo.Keys.Length==shops.Length && !solo.Wants(1-kind) && solo.Wants(kind),"file count matches one per store "+kind);
            var selectedBatch=new Batch(solo,null,null);
            Reject(delegate{selectedBatch.Add(kind==0?creative:plan);},"unselected type refused "+kind);
            foreach(var selectedFile in Reader.Open(files,solo,selectedBatch.Log))selectedBatch.Add(selectedFile);
            var result=selectedBatch.Save();
            Test(selectedBatch.Missing.Length==0&&selectedBatch.Items.Count==shops.Length&&selectedBatch.Items.Values.All(v=>v.Kind==kind),"single type complete "+kind);
            Test(Directory.GetFiles(selectedBatch.FolderPath,"*.xlsx").Length==shops.Length&&Directory.GetDirectories(selectedBatch.FolderPath).Length==0,"single type is flat "+kind);
            var again=Reader.Open(new[]{result},solo,selectedBatch.Log).ToList();
            Test(again.Count==shops.Length&&again.All(v=>v.Bytes.SequenceEqual(batch.Items[v.Key].Bytes)),"single report package preserves all bytes "+kind);
            Test(Path.GetFileName(result)==solo.OutputStem(1<<kind)+".zip","file naming for report option "+kind);
        }
        var incomplete=new Batch(req,null,null);
        Test(!Flow.CanFinish(incomplete,true,CancellationToken.None),"incomplete batch keeps every window");
        incomplete.Add(plan);
        incomplete.Add(plan);
        Test(incomplete.Items.Count==1,"identical files deduplicated");
        Reject(delegate{incomplete.Save();},"missing reports prevent packing");
        var alt=new Original { Shop=one,Kind=0,Count=1,Name=plan.Name,Hash="different" };
        Reject(delegate{incomplete.Add(alt);},"conflicting originals rejected");
        if(shops.Length>1){
            var wrong=new Original { Shop=shops[1],Kind=0,Count=1,Name=plan.Name,Hash=plan.Hash };
            Reject(delegate{incomplete.Add(wrong);},"same data across different stores rejected");
            Reject(delegate{Reader.Inspect(plan.Bytes,plan.Name,req,shops[1]);},"account mismatch rejected");
        }
        TempTests(batch,folder);
        var newShop=Common.AddShop("其他同事的广告账户","马来店 A");
        Test(Common.FileTitle(newShop)=="马来店 A" && Common.FileShop("马来店 A "+req.Period+".xlsx")==newShop,"custom store alias");
        var cr=new Request(new[]{newShop},days[0],days[1],folder,folder);
        string name0="Product campaign data ("+req.Period+").xlsx";
        string name1="Creative data "+req.Period+".xlsx";
        Reject(delegate{Reader.Inspect(plan.Bytes,name0,cr);},"unassigned anonymous download rejected");
        Reject(delegate{Reader.Inspect(creative.Bytes,name0,cr,newShop);},"wrong header type rejected");
        var earlier=new Request(new[]{newShop},days[0].AddDays(-2),days[0].AddDays(-2),folder,folder);
        Reject(delegate{Reader.Inspect(plan.Bytes,name0,earlier,newShop);},"wrong date in filename rejected");
        Reject(delegate{Reader.Inspect(plan.Bytes,"Product campaign data ("+earlier.Period+").xlsx",earlier,newShop);},"wrong date in workbook rejected");
        Test(SaveReportDialog.NativeName("Product campaign data "+req.Period,cr,0) && SaveReportDialog.NativeName("Creative data "+req.Period+" (1)",cr,1),"native Save As titles");
        Test(!SaveReportDialog.NativeName("Product campaign data "+req.Period,cr,1)&& !SaveReportDialog.NativeName(name1,earlier,1) &&
             !SaveReportDialog.NativeName("Creative data "+req.Period+".exe",cr,1) && !SaveReportDialog.NativeName("..\\Creative data "+req.Period,cr,1),"wrong or unsafe dialog rejected");
        File.WriteAllBytes(Path.Combine(folder,name0),plan.Bytes);
        Test(SaveReportDialog.Destination(folder,name0).EndsWith(" (1).xlsx"),"no overwrite in save dialog");
        var scan=new FreshFiles(cr,newShop,0);
        Test(scan.Read()==null && scan.Read()==null,"old file excluded");
        File.WriteAllBytes(Path.Combine(folder,Path.GetFileNameWithoutExtension(name0)+" (1).xlsx"),plan.Bytes);
        Test(scan.Read()==null,"wait for complete writes");
        var entry=scan.Read();
        Test(entry!=null && entry.Name=="马来店 A "+req.Period+".xlsx" && entry.Hash==plan.Hash,"new anonymous download renamed without edits");
        var scan1=new FreshFiles(cr,newShop,1);
        string temp=Path.Combine(folder,name1);
        File.WriteAllBytes(temp,new byte[]{80,75,3,4});
        Test(scan1.Read()==null && scan1.Read()==null,"truncated XLSX not accepted");
        File.WriteAllBytes(temp,creative.Bytes);
        Test(scan1.Read()==null,"changed length restarts stability check");
        var entry1=scan1.Read();
        Test(entry1!=null && entry1.Kind==1 && entry1.Hash==creative.Hash,"finished creative file accepted");
        var cb=new Batch(cr,null,null);
        cb.Add(entry);cb.Add(entry1);
        using(var z=ZipFile.OpenRead(cb.Save()))Test(z.Entries.Count==2&&z.Entries.All(v=>v.Name==entry.Name) && z.Entries.Select(v=>v.FullName).Distinct().Count()==2,"same alias, separate report folders");
        ShopMap.Learn(batch);
        var seed=new System.Xml.Linq.XElement("options");
        foreach(var account in shops)seed.Add(new System.Xml.Linq.XElement("account",
            new System.Xml.Linq.XAttribute("name",account),new System.Xml.Linq.XAttribute("space",ShopMap.Style(account)),new System.Xml.Linq.XElement("matches",ShopMap.Save(account))));
        Test(batch.Items.Values.All(f=>ShopMap.ReportName(f.Shop,f.Kind,req.Period)==f.Name),"preserve imported name spacing for fresh reports");
        seed.Save(Path.Combine(folder,"我的店铺.xml"));
        Test(ShopMap.Has&&ShopMap.Identify(plan.Campaigns)==one&&ShopMap.Identify(creative.Campaigns)==one,"local store history matches both report types");
        Test(ShopMap.Identify(new[]{"0","-",""})==null,"empty IDs never used to infer a store");
        Reject(delegate{Reader.Inspect(creative.Bytes,name1,cr,newShop);},"history blocks assigning another store's file");
        var sourcePair=Reader.Open(new[]{Path.Combine(folder,name0),Path.Combine(folder,name1)},req,Console.WriteLine).ToArray();
        Test(sourcePair.Length==2&&sourcePair.All(f=>f.Shop==one),"anonymous files assigned using plan history");
        if(shops.Length>1)Reject(delegate{ShopMap.Identify(plan.Campaigns.Concat(batch.Items[Common.Key(shops[1],0)].Campaigns));},"mixed ownership rejected");
        string special=Path.Combine(folder,"single-store");
        Directory.CreateDirectory(special);
        Common.Locations[newShop]=special;
        Test(cr.SourceFolders(newShop).Single()==special,"per-store download directory");
        Common.Locations.Remove(newShop);
        var collision=Common.AddShop("重复测试","马来店 A");
        Reject(delegate{new Request(new[]{newShop,collision},days[0],days[1],folder,folder);},"duplicate display names rejected");
        Reject(delegate{new Request(new[]{one},days[0],days[0].AddDays(-2),folder,folder);},"reversed dates rejected");
    }
    static void AnonymousTests(string folder,string source,string raw){
        Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
        Prefs.Load(true,Path.Combine(folder,"anonymous.xml"),folder);
        var originalDates=Common.FileDates(Reader.Filenames(new[]{source})[0]);
        var inputs=Directory.GetFiles(raw,"*.xlsx").OrderByDescending(n=>Path.GetFileName(n)).ToArray();
        Test(inputs.Length==Common.Shops.Length*2 && inputs.All(path=>Common.FileShop(path)==null && Common.RawKind(path)>=0),"native downloads have no store prefix");
        var req=new Request(Common.Shops,originalDates[0],originalDates[1],raw,Path.Combine(folder,"anonymous")){PlainFolder=true};
        var batch=new Batch(req,null,null);
        foreach(var item in Reader.Open(inputs,req,batch.Log))batch.Add(item);
        var zip=batch.Save();
        Test(batch.Missing.Length==0&&batch.Items.Count==inputs.Length,"shuffled anonymous reports mapped to every expected store");
        var expected=Reader.Filenames(new[]{source}).OrderBy(n=>n).ToArray();
        Test(Reader.Filenames(new[]{zip}).OrderBy(n=>n).SequenceEqual(expected),"anonymous mapping reproduces all personal names");
        var hashes=inputs.Select(path=>Common.Digest(Reader.ReadFile(path))).OrderBy(n=>n);
        Test(hashes.SequenceEqual(batch.Items.Values.Select(f=>f.Hash).OrderBy(n=>n)),"no bytes lost or duplicated when sorting raw files");
    }
    static void WaitForUi(PanelController panel){
        var dispatcher=new System.Windows.Threading.DispatcherFrame();
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var ticker=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(80)};
        ticker.Tick+=delegate{if(!panel.IsWorking||watch.Elapsed.TotalSeconds>70)dispatcher.Continue=false;};
        ticker.Start();System.Windows.Threading.Dispatcher.PushFrame(dispatcher);ticker.Stop();
        Test(!panel.IsWorking,"background worker returned to UI");
    }
    static Button DayCell(PanelController ui,DateTime date){
        return new[]{"LeftGrid","RightGrid"}.SelectMany(n=>((System.Windows.Controls.Primitives.UniformGrid)ui.Ui.FindName(n))
            .Children.OfType<Button>()).SingleOrDefault(b=>((DateTime)b.Tag)==date);
    }
    static void DateTests(PanelController ui,string folder){
        var from=(DatePicker)ui.Ui.FindName("FromDay");var to=(DatePicker)ui.Ui.FindName("ToDay");
        var layer=(Grid)ui.Ui.FindName("DateLayer");
        var form=(Grid)ui.Ui.FindName("FormArea");
        var today=Common.Today;
        var first=new DateTime(today.Year,today.Month,1);
        var earlier=first.AddDays(-2);
        Action<Button> tap=delegate(Button b){
            if(b==null||!b.IsEnabled)throw new Exception("Unexpected disabled date control");
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        Action<string> press=delegate(string id){tap((Button)ui.Ui.FindName(id));};
        press("CustomDates");
        Test(layer.Visibility==Visibility.Visible&&!form.IsEnabled,"date chooser isolates unfinished dates from start button");
        Test(!((Button)ui.Ui.FindName("NextMonth")).IsEnabled&&!((Button)ui.Ui.FindName("NextYear")).IsEnabled,"cannot page beyond current month");
        var next=DayCell(ui,today.AddDays(1));
        Test(next==null||!next.IsEnabled,"future days unavailable");
        var selected=today.AddDays(-4);
        tap(DayCell(ui,selected));
        Test(from.SelectedDate==today.AddDays(-1)&&to.SelectedDate==today.AddDays(-1),"day selection waits for confirmation");
        Screen(ui,Path.Combine(folder,"singleday.png"),1044,765);
        press("ApplyDates");
        Test(layer.Visibility==Visibility.Collapsed&&form.IsEnabled&&from.SelectedDate==selected&&to.SelectedDate==selected,"one click selects exactly one custom day");
        press("CustomDates");
        press("PrevYear");
        Test(DayCell(ui,first.AddYears(-1))!=null,"calendar year navigation");
        press("NextYear");press("PrevMonth");
        Test(DayCell(ui,first)==null&&DayCell(ui,earlier)!=null,"previous month shows prior pair");
        press("MonthNow");
        Test(DayCell(ui,first)!=null&&DayCell(ui,earlier)!=null,"back to current month and adjacent dates");
        tap(DayCell(ui,first));tap(DayCell(ui,earlier));
        Test(((TextBlock)ui.Ui.FindName("PickedDays")).Text.Contains("3 天"),"reverse endpoints are sorted and counted inclusively");
        press("CancelDates");
        Test(from.SelectedDate==selected&&to.SelectedDate==selected&&form.IsEnabled,"cancel keeps previous dates");
        press("CustomDates");
        var end=first.AddDays(Math.Min(4,today.Day-1));
        tap(DayCell(ui,earlier));tap(DayCell(ui,end));
        Screen(ui,Path.Combine(folder,"dates.png"),1044,765);
        Screen(ui,Path.Combine(folder,"datecompact.png"),804,480);
        press("ApplyDates");
        Test(from.SelectedDate==earlier&&to.SelectedDate==end&&((Button)ui.Ui.FindName("Start")).IsEnabled,"apply custom period crossing months");
        Test(((TextBlock)ui.Ui.FindName("Summary")).Text.Contains("8 份"),"several days produce one original per report and shop");
        Screen(ui,Path.Combine(folder,"range-applied.png"),1044,765);
        press("CustomDates");press("PrevMonth");
        var start=first.AddMonths(-2).AddDays(19);
        tap(DayCell(ui,start));
        press("NextMonth");
        tap(DayCell(ui,first));
        press("ApplyDates");
        Test(from.SelectedDate==start&&to.SelectedDate==first,"month navigation keeps first date while picking an end");
        Test(PanelController.MonthPair(new DateTime(2019,8,1),today)==new DateTime(2020,1,1)&&PanelController.MonthPair(today,today)==first.AddMonths(-1),"calendar boundaries clamped for old and new months");
        press("Yesterday");
        Test(from.SelectedDate==today.AddDays(-1)&&from.SelectedDate==to.SelectedDate,"quick preset after custom period");
    }
    static Page HistoryPage(string who,int kind,string states,bool nested=false){
        var p=new Page{Window=new IntPtr(771),Site="MY"};
        Node(p,C.Text,"广告数据面板");Node(p,C.Text,who);Node(p,C.Text,"主要账号");Node(p,C.TabItem,who);Node(p,C.Text,"广告计划列表");
        Node(p,C.Text,"商品 GMV Max");Node(p,C.Button,"2026年12月28日 2026年12月28日");
        Node(p,C.Text,"广告计划");Node(p,C.Text,"商品");Node(p,C.Text,"创意素材");Node(p,C.Text,"数据分组方式");
        Node(p,C.Text,"汇总");if(kind==0)Node(p,C.Text,"按天");Node(p,C.Text,"导出历史记录");
        foreach(char state in states){
            string range=state=='X'?"2026-12-24 - 2026-12-24":"2026-12-28 - 2026-12-28";
            string type=kind==0?"Product campaign data ("+range+")":"Creative data "+range;
            string mark=state=='F'||state=='X'?"无法导出":state=='P'?"导出中":state=='E'?"Export failed":"";
            var row=Node(p,C.ListItem,type+(nested?"":mark));
            if(nested)Node(p,C.Text,mark).Parent=row;
            Node(p,C.Image,"").Parent=row;row.End=p.Nodes.Count;
        }
        Node(p,C.Button,"导出");Node(p,C.HeaderItem,kind==0?"开/关":"作品 ID");p.Identify();return p;
    }
    static Page TabPage(string who,int type){
        var p=HistoryPage(who,type,"");
        var heading=p.Find("数据分组方式");
        heading.Text="";heading.Name="";
        return p;
    }
    // A deterministic, private model of a merchant report. Each read returns
    // a new snapshot. A call to a grouping action from the probe fails the test.
    sealed class QuietFixture {
        internal int Kind,Switches,Opens,Closes,Probes,Navigation,Reads,SimulatedMs,DateOpens,Chosen,Confirms;
        internal bool Menu,Calendar,Frozen,Unsupported;
        internal string Who,Site="MY",History="R";
        internal DateTime First,Last;
        internal Action<Page,int> Alter;
        internal CancellationToken Token=CancellationToken.None;
        internal Action<int> OnWait;
        internal QuietFixture(string name,int type,bool menu){
            Who=name;Kind=type;Menu=menu;First=Last=new DateTime(2026,12,28);
        }
        internal Page Read(){
            Page p=Menu?HistoryPage(Who,Kind,History):TabPage(Who,Kind);
            p.Site=Site;p.Days[0]=First;p.Days[1]=Last;
            if(Calendar){Node(p,C.Text,"今天");Node(p,C.Text,"昨天");Node(p,C.Button,"取消");Node(p,C.Button,"确认");}
            Reads++;if(Alter!=null)Alter(p,Reads);
            return p;
        }
        bool Act(Page p,Item node,bool calendar){
            Navigation++;
            if(node==null||node.Is("按天")||node.Is("汇总"))throw new Exception("Unsafe probe action");
            if(calendar){
                if(!p.Calendar||!CalendarTools.Contains(p,node))throw new Exception("Outside the date picker");
                if(node.Is("今天")||node.Is("昨天")){
                    Chosen++;
                    if(!Frozen)First=Last=Common.Today.AddDays(node.Is("昨天")?-1:0);
                }else if(node.Is("确认")){Confirms++;if(!Frozen)Calendar=false;}
                else throw new Exception("Unexpected calendar action");
                return true;
            }
            if(node==p.DateButton){DateOpens++;if(!Frozen)Calendar=true;return true;}
            if(node==p.ExportButton()){
                if(Menu)Closes++;else Opens++;
                if(!Frozen)Menu=!Menu;
                return true;
            }
            if(node==p.FilterTab(1-Kind)){Switches++;if(!Frozen)Kind=1-Kind;return true;}
            throw new Exception("Unexpected probe action");
        }
        internal Page Prepare(Request q,int target){
            var probe=new QuietReport(q,Read,Act,delegate(Page live,Item option){
                if(option!=live.Option(target==0?"按天":"汇总"))throw new Exception("Wrong group");
                Probes++;return !Unsupported;
            },delegate(int ms){SimulatedMs+=ms;if(OnWait!=null)OnWait(ms);},Token);
            return probe.TryMenu(Read(),target);
        }
    }
    static void KeyboardWaitTests(){
        // Detached clock and fabricated messages only. These tests never open
        // an input sink, send input, query the user's keys or browse a shop.
        var on=TypingSignal.Keyboard(new IntPtr(101));
        var off=TypingSignal.Keyboard(IntPtr.Zero);
        Test(on.Page==1&&on.Usage==6&&on.Flags==0x100&&on.Target==new IntPtr(101)&&
            off.Page==1&&off.Usage==6&&off.Target==IntPtr.Zero&&off.Flags==1,
            "keyboard notification only, detach with zero target");
        var mouse=new TypingSignal.Subscription{Page=1,Usage=2,Flags=0x100,Target=new IntPtr(77)};
        var page=new TypingSignal.Subscription{Page=1,Usage=0,Flags=0x20,Target=new IntPtr(77)};
        Test(TypingSignal.MayRegister(new[]{mouse},1)&&!TypingSignal.MayRegister(new[]{on},1)&&
            !TypingSignal.MayRegister(new[]{mouse,page},2)&&!TypingSignal.MayRegister(new[]{on},UInt32.MaxValue),
            "preserve existing device registrations, skip on uncertainty");
        var input=new TypingSignal();
        var quiet=new QuietMode(()=>true,input.Last);
        var none=CancellationToken.None;
        var phases=new List<string>();
        int[] pointer={0x200,0x201,0x202,0x203,0x204,0x205,0x206,0x207,0x208,0x209,0x20A,0x20B,0x20C,0x20D,0x20E};
        uint now=20000;
        foreach(int m in pointer){
            input.Notice(m,now++);
            Test(!input.Last().HasValue&&!quiet.TypingAt(now)&&!quiet.Wait(none,phases.Add)&&phases.Count==0,
                "pointer message does not gate opening or export "+m);
        }
        bool blocked=false;
        for(int i=0;i<50000;i++){
            input.Notice(pointer[i%pointer.Length],now++);
            blocked|=quiet.TypingAt(now);
        }
        Test(!blocked&&!input.Last().HasValue,"continuous mouse activity never sets a deadline");
        uint key=now;
        input.Notice(0x00FF,key);
        int spins=0;
        bool yielded=QuietMode.YieldWhileBusy(()=>true,()=>quiet.TypingAt(now),delegate{
            now+=10;input.Notice(pointer[spins%pointer.Length],now);
            if(++spins>200)throw new Exception("pointer extended the keyboard pause");
        },none,phases.Add,null);
        Test(yielded&&now-key==1400&&input.Last()==key&&phases.SequenceEqual(new[]{"等键盘空闲后继续","继续核对店铺和报表"}),
            "clicking and scrolling do not extend 1400 ms keyboard deadline");
        input.Notice(0xff,now);
        input.Notice(0xff,now+1370);
        input.Notice(0x20A,now+2769);
        Test(quiet.TypingAt(now+2769)&&!quiet.TypingAt(now+2770),"further keyboard activity alone resets the clock");
        input.Dispose();input.Dispose();
        Test(!input.Last().HasValue&&!quiet.TypingAt(now+2769)&&!new QuietMode(()=>true).Wait(none,phases.Add),
            "switching off, task end, or missing keyboard feed cannot fall back to pointer idle");
        input.Notice(0xff,UInt32.MaxValue-100);
        input.Notice(0x200,1299);
        Test(quiet.TypingAt(1298)&&!quiet.TypingAt(1299),"mouse near tick rollover does not renew typing pause");
        input.Dispose();
    }
    static void QuietTests(string who,Request req,string folder){
        KeyboardWaitTests();
        var none=CancellationToken.None;
        Test(!QuietMode.Off.Enabled&&new QuietMode(()=>true).Enabled,"quiet mode is controlled by a live per-window setting");
        Test(!QuietMode.Recent(3000,null)&&QuietMode.Recent(3000,1601)&&!QuietMode.Recent(3000,1600)&&
            QuietMode.Recent(0,UInt32.MaxValue-750)&&!QuietMode.Recent(40,UInt32.MaxValue-2100)&&
            QuietMode.Recent(900,910),"idle threshold, clock jitter and 32-bit tick rollover");
        var notes=new List<string>();int cycles=0;
        Test(QuietMode.YieldWhileBusy(()=>true,()=>cycles<20,()=>cycles++,none,notes.Add,null)&&cycles==20&&
            notes.SequenceEqual(new[]{"等键盘空闲后继续","继续核对店铺和报表"}),"yield to input without logging each sample");
        notes.Clear();cycles=0;
        Test(QuietMode.YieldWhileBusy(()=>cycles<3,()=>true,()=>cycles++,none,notes.Add,null)&&cycles==3,
            "turning quiet mode off releases an idle wait");
        cycles=0;
        Test(QuietMode.YieldWhileBusy(()=>true,()=>true,()=>cycles++,none,notes.Add,()=>cycles>=2)&&cycles==2,
            "native modal immediately interrupts quiet wait");
        bool cancelled=false;
        using(var stop=new CancellationTokenSource()){
            try{QuietMode.YieldWhileBusy(()=>true,()=>true,stop.Cancel,stop.Token,notes.Add,null);}
            catch(OperationCanceledException){cancelled=true;}
        }
        Test(cancelled,"cancel breaks even continuous input");
        Test(!QuietMode.DeferredReason("已有一个另存为窗口，点继续。").Contains("点继续")&&
            QuietMode.DeferredReason("请核对再点继续。").Contains("补齐缺失表格"),"quiet assistance never points to a hidden Continue button");
        Test(Desktop.CanLower(true,true,false,false,false,5,5)&&
            !Desktop.CanLower(false,true,false,false,false,5,5)&&!Desktop.CanLower(true,false,false,false,false,5,5)&&
            !Desktop.CanLower(true,true,true,false,false,5,5)&&!Desktop.CanLower(true,true,false,true,false,5,5)&&
            !Desktop.CanLower(true,true,false,false,true,5,5)&&!Desktop.CanLower(true,true,false,false,false,5,7)&&
            !Desktop.CanLower(true,true,false,false,false,null,null)&&
            (Desktop.BehindFlags&0x213)==0x213,"only a verified restored and inactive window may be placed behind without activation, move or resize");
        for(int target=0;target<=1;target++){
            foreach(int start in new[]{0,1})foreach(bool open in new[]{false,true}){
                var model=new QuietFixture(who,start,open);
                var ready=model.Prepare(req,target);
                Test(ready!=null&&ready.Matches(req)&&ready.Report==target&&Flow.ValidGroup(ready,target)&&
                    model.Switches==(target==start?0:1)&&model.Opens==1&&model.Closes==(open?1:0)&&model.Probes==1,
                    "minimized navigation only, no submission, start="+start+" requested="+target+" menu="+open);
            }
            var stuck=new QuietFixture(who,target,false){Frozen=true};
            Test(stuck.Prepare(req,target)==null&&stuck.Opens==1&&stuck.Probes==0&&stuck.SimulatedMs<2500,
                "frozen menu has bounded fallback, no re-click "+target);
            var old=new QuietFixture(who,target,true){Frozen=true};
            Test(old.Prepare(req,target)==null&&old.Closes==1&&old.Opens==0&&old.Probes==0,
                "old menu without a live close transition cannot pass "+target);
            var unsupported=new QuietFixture(who,target,false){Unsupported=true};
            Test(unsupported.Prepare(req,target)==null&&unsupported.Probes==1,"unavailable direct option fails before submission "+target);
            var pending=new QuietFixture(who,target,false){History="PR"};
            Test(pending.Prepare(req,target)==null&&pending.Probes==0,"running history blocks the minimized path "+target);
            var change=new QuietFixture(who,target,false);
            change.Alter=delegate(Page page,int count){if(count==4)change.History="FR";};
            Test(change.Prepare(req,target)==null&&change.Probes==0,"history changed during proof, no submission "+target);
            var single=new Request(new[]{who},req.Start,req.End,folder,folder,target==0?2:1);
            var other=new QuietFixture(who,target,false);
            Test(other.Prepare(single,target)==null&&other.Navigation==0,"unchecked report excluded before navigation "+target);
            var validators=new Action<Page>[] {
                p=>p.Shop="other shop",p=>p.NeedRegion=true,p=>p.Site="SG",p=>p.Window=new IntPtr(11),
                p=>p.Pending=2,p=>p.Report=-1,p=>p.Days[0]=req.Start.AddDays(-1),
                p=>p.ExportButton().Enabled=false,p=>Node(p,C.Text,"验证你的身份"),
                p=>Node(p,C.HeaderItem,"直播间"),p=>Node(p,C.Window,"请登录"),p=>Node(p,C.Text,"Live campaign data")
            };
            for(int i=0;i<validators.Length;i++){
                var caseModel=new QuietFixture(who,target,false);
                caseModel.Alter=delegate(Page page,int count){if(count>=2)validators[i](page);};
                Test(caseModel.Prepare(req,target)==null&&caseModel.Navigation==0,
                    "identity, content or date changed before action "+target+"/"+i);
                caseModel=new QuietFixture(who,target,false);
                caseModel.Alter=delegate(Page page,int count){if(count>=5)validators[i](page);};
                Test(caseModel.Prepare(req,target)==null&&caseModel.Probes==0,
                    "identity, content or date changed at final check "+target+"/"+i);
            }
        }
        using(var stop=new CancellationTokenSource()){
            var model=new QuietFixture(who,0,false){Token=stop.Token};
            model.OnWait=delegate(int ms){stop.Cancel();};cancelled=false;
            try{model.Prepare(req,0);}catch(OperationCanceledException){cancelled=true;}
            Test(cancelled&&model.Navigation==0,"cancellation after sampling prevents any navigation");
        }
        foreach(int relative in new[]{-1,0}){
            var date=Common.Today.AddDays(relative);
            var q=new Request(new[]{who},date,date,folder,folder);
            foreach(string site in new[]{"MY","SG","US","GB","ID","DE"}){
                var m=new QuietFixture(who,0,false){Site=site,First=date.AddDays(-6),Last=date};
                var p=m.Prepare(q,0);
                bool local=site=="MY"||site=="SG";
                Test(local?(p!=null&&p.Matches(q)&&m.DateOpens==1&&m.Chosen==1&&m.Confirms==1):
                    (p==null&&m.Navigation==0),"only use approved local calendar shortcuts "+site+" "+relative);
            }
        }
        var longRange=new Request(new[]{who},req.Start.AddDays(-6),req.End,folder,folder);
        var multi=new QuietFixture(who,1,false);
        Test(multi.Prepare(longRange,1)==null&&multi.Navigation==0,"custom range uses verified calendar fallback");
        multi=new QuietFixture(who,1,false){First=longRange.Start,Site="DE"};
        Test(multi.Prepare(longRange,1)!=null&&multi.DateOpens==0,"matching overseas range does not change dates");
        int completed=0;
        var shops=new[]{who,Common.AddShop("模拟甲"),Common.AddShop("模拟甲补店"),Common.AddShop("模拟乙")};
        var batch=new Request(shops,req.Start,req.End,folder,folder);
        var random=new Random(918);
        for(int run=0;run<50;run++){
            foreach(var store in shops){
                int initial=random.Next(2);
                var m=new QuietFixture(store,initial,random.Next(2)==1);
                foreach(int kind in Flow.ReportOrder(batch,initial)){
                    var proof=m.Prepare(batch,kind);
                    if(proof==null||proof.Report!=kind||proof.Shop!=store||!proof.Matches(batch)||!Flow.ValidGroup(proof,kind))
                        throw new Exception("Simulated batch crossed reports");
                    completed++;
                }
                if(m.Probes!=2||m.Switches!=1||m.Opens!=2)throw new Exception("Extra action in simulated batch");
            }
        }
        Test(completed==400,"50 simulated four-store queues, 400 fresh report proofs without duplicate navigation");
        foreach(string name in shops.Skip(1))Common.Names.Remove(name);
        Markets.ForgetMissing();
    }
    static void DialogTests(string who,Request req,string folder) {
        CancellationToken none=CancellationToken.None;
        int max=0;
        for(int arrival=0;arrival<=600;arrival++){
            int elapsed=0;
            IntPtr result=Flow.WatchSave(()=>elapsed>=arrival?new IntPtr(777):IntPtr.Zero,ms=>elapsed+=ms,600,none);
            if(result.ToInt32()!=777||elapsed<arrival||elapsed-arrival>=Flow.ModalSlice)throw new Exception("Missed simulated modal");
            max=Math.Max(max,elapsed-arrival);
        }
        Test(max==74,"601 simulated modal timings, maximum scheduled delay 74 ms before native/UIA latency");
        int time=0,reads=0;
        var absent=Flow.WatchSave(delegate{reads++;return IntPtr.Zero;},ms=>time+=ms,601,none);
        Test(absent==IntPtr.Zero&&reads==10&&time==601,"dialog polling is bounded when the common dialog never appears");
        using(var stop=new CancellationTokenSource()){
            bool interrupted=false;int checks=0;
            try{Flow.WatchSave(delegate{checks++;return IntPtr.Zero;},ms=>stop.Cancel(),600,stop.Token);}
            catch(OperationCanceledException){interrupted=true;}
            Test(interrupted&&checks==1,"stop interrupts modal polling after one slice");
        }
        Test(SaveReportDialog.StandardLabels("文件名(N):","保存(S)")&&SaveReportDialog.StandardLabels("文件名","保存")&&
            SaveReportDialog.StandardLabels("File name:","Save")&&SaveReportDialog.StandardLabels("file name","Save(&S)")&&
            !SaveReportDialog.StandardLabels("搜索","保存")&&!SaveReportDialog.StandardLabels("文件名","打开")&&
            !SaveReportDialog.StandardLabels("File name","Save all")&&!SaveReportDialog.StandardLabels("File name","Delete"),
            "exact standard Save labels, never open or another operation");
        Test(SaveReportDialog.ExcelType("Microsoft Excel 工作表 (*.xlsx)","test")&&
            SaveReportDialog.ExcelType("Excel Workbook","test")&&SaveReportDialog.ExcelType("所有文件 (*.*)","test.xlsx")&&
            !SaveReportDialog.ExcelType("所有文件 (*.*)","test")&&!SaveReportDialog.ExcelType("CSV (*.csv)","test.xlsx")&&
            !SaveReportDialog.ExcelType("Excel 宏 (*.xlsm)","test.xlsx")&&!SaveReportDialog.ExcelType("Application (*.exe)","test.xlsx"),
            "only Excel or explicit xlsx under a non-conflicting filter");
        int attempt=0;time=0;
        string ready=SaveReportDialog.WaitReady<string>(delegate{
            attempt++;
            if(attempt==1)throw new ElementNotAvailableException();
            return attempt==5?"ready":null;
        },()=>true,none,ms=>time+=ms);
        Test(ready=="ready"&&attempt==5&&time==300,"delayed construction, transient inaccessible field then ready");
        attempt=0;
        Test(SaveReportDialog.WaitReady<string>(delegate{attempt++;return null;},()=>attempt<2,none,ms=>{})==null&&attempt==2,
            "if dialog ownership changes, no more field reads");
        attempt=0;
        Test(SaveReportDialog.WaitReady<string>(delegate{attempt++;return null;},()=>true,none,ms=>{})==null&&attempt==20,
            "unready dialog bounded, no synthetic fallback");
        Reject(delegate{SaveReportDialog.WaitReady<string>(delegate{throw new Issue("duplicated control");},()=>true,none,ms=>{});},
            "ambiguous dialog stops without retrying the operation");
        time=0;
        Test(SaveReportDialog.MatchesTyped(()=>"new.xlsx","new.xlsx","old.xlsx",none,ms=>time+=ms)&&time==0,
            "immediate filename confirmation has no fixed delay");
        Test(SaveReportDialog.MatchesTyped(()=>time<80?"old.xlsx":"new.xlsx","new.xlsx","old.xlsx",none,ms=>time+=ms)&&time==80,
            "asynchronous file name readback");
        time=0;
        Test(!SaveReportDialog.MatchesTyped(()=>"manual.xlsx","new.xlsx","old.xlsx",none,ms=>time+=ms)&&time==0&&
            !SaveReportDialog.MatchesTyped(()=>"","new.xlsx","old.xlsx",none,ms=>time+=ms)&&time==320,
            "new user edit or unconfirmed name never authorizes saving");
        string dir=Path.Combine(folder,"modal-test");
        Directory.CreateDirectory(dir);
        foreach(int kind in new[]{0,1}){
            string stem=(kind==0?"Product campaign data ("+req.Period+")":"Creative data "+req.Period);
            var name=stem+" (1).xlsx";
            var full=Path.Combine(dir,name);
            Test(SaveReportDialog.Destination(dir,name)==full&&SaveReportDialog.NativeName(name,req,kind),"free browser suffix kept "+kind);
            File.WriteAllText(full,"protected");
            var older=Path.Combine(dir,stem+" (2).xlsx.crdownload");
            File.WriteAllText(older,"partial");
            Directory.CreateDirectory(Path.Combine(dir,stem+" (3).xlsx"));
            Directory.CreateDirectory(Path.Combine(dir,stem+" (4).xlsx.crdownload"));
            string next=SaveReportDialog.Destination(dir,name);
            Test(next==Path.Combine(dir,stem+" (5).xlsx")&&File.ReadAllText(full)=="protected"&&File.ReadAllText(older)=="partial"&&
                !File.Exists(next)&&SaveReportDialog.NativeName(Path.GetFileName(next),req,kind),"single new suffix, file, directory and partial preserved "+kind);
            Reject(delegate{SaveReportDialog.Destination(dir,"..\\"+name);},"no path injection into Save As "+kind);
            string root=Path.Combine(dir,"pending-"+kind);
            Directory.CreateDirectory(root);
            var q=new Request(new[]{who},req.Start,req.End,root,root);
            string part=Path.Combine(root,stem+".xlsx.crdownload");
            var yesterday=DateTime.UtcNow.AddDays(-1);
            File.WriteAllText(part,"recent");
            File.SetLastWriteTimeUtc(part,yesterday);
            Test(new FreshFiles(q,who,kind).ReceivedAnything(),"newly created partial remains active even with old modification date "+kind);
            File.SetCreationTimeUtc(part,yesterday);File.SetLastWriteTimeUtc(part,yesterday);
            var old=new FreshFiles(q,who,kind);
            Test(!old.ReceivedAnything()&&File.ReadAllText(part)=="recent","unchanged old inactive partial cannot block a proven retry "+kind);
            using(var writer=File.Open(part,FileMode.Open,FileAccess.Write,FileShare.None)){
                Test(old.ReceivedAnything()&&new FreshFiles(q,who,kind).ReceivedAnything(),"locked old transfer blocks both prior and new watches "+kind);
            }
            File.AppendAllText(part," extra");
            Test(old.ReceivedAnything(),"resumed old transfer blocks retry "+kind);
            File.SetLastWriteTimeUtc(part,yesterday);
            var active=new FreshFiles(q,who,kind);
            File.WriteAllText(Path.Combine(root,stem+" (1).xlsx.crdownload"),"second");
            Test(active.ReceivedAnything()&&File.ReadAllText(part)=="recent extra","second activity never ignored and existing bytes preserved "+kind);
        }
    }
    static void ReportWindowTests(string folder){
        Test(Desktop.ReportWindow.MayMinimize(true,739U,739U)&&!Desktop.ReportWindow.MayMinimize(true,739U,743U)&&
            !Desktop.ReportWindow.MayMinimize(true,null,null)&&Desktop.ReportWindow.MayMinimize(false,3U,9U),
            "restore only an unattended foreground report, never interrupt input");
        string one=Common.AddShop("窗口实测示例");
        var d=new DateTime(2026,12,28);var req=new Request(new[]{one},d,d,folder,folder);
        QuietTests(one,req,folder);
        DialogTests(one,req,folder);
        Test(Flow.ReportOrder(req,1).SequenceEqual(new[]{1,0})&&Flow.ReportOrder(req,0).SequenceEqual(new[]{0,1}),
            "active report is collected first in both directions");
        Test(Flow.ReportOrder(new Request(new[]{one},d,d,folder,folder,1),1).SequenceEqual(new[]{0})&&
             Flow.ReportOrder(new Request(new[]{one},d,d,folder,folder,2),0).SequenceEqual(new[]{1}),
            "report order never adds an unselected type");
        var home=new Page{Window=new IntPtr(771),Shop=one,Site="MY",Pending=2};
        var candidate=new Page{Window=home.Window,Shop=one,Site="MY",Pending=1};
        var plan=TabPage(one,0);var video=TabPage(one,1);
        Test(Desktop.ReportWindow.Suitable(home,candidate)&&Desktop.ReportWindow.Stable(home,home)&&
            !Desktop.ReportWindow.Stable(home,candidate)&&Desktop.ReportWindow.Suitable(home,plan)&&
            !Desktop.ReportWindow.Suitable(plan,home),"minimized seller home may settle on its own dashboard, never vice versa");
        Test(Desktop.ReportWindow.Suitable(plan,video)&&!Desktop.ReportWindow.Stable(plan,video)&&
            Desktop.ReportWindow.Stable(video,TabPage(one,1)),"repaint may expose the other table, wait for consecutive snapshots");
        var region=TabPage(one,1);region.NeedRegion=true;
        Test(!Desktop.ReportWindow.Suitable(video,region)&&!Desktop.ReportWindow.Suitable(null,region)&&
             !Desktop.ReportWindow.Stable(null,null),"cannot restore an ambiguous window or country");
        Test(!Desktop.ReportWindow.Suitable(plan,TabPage("another account",0)),"never restore another store");
        var transient=TabPage(one,0);transient.Report=-1;
        Test(!Desktop.ReportWindow.Suitable(plan,transient),"unrecognized table is not ready after restore");
        foreach(int src in new[]{0,1}){
            var initial=TabPage(one,src);var same=TabPage(one,src);
            int target=1-src;
            Test(Flow.CanSwitch(initial,same,target)&&!Flow.CanSwitch(initial,same,src)&&
                !Flow.CanSwitch(initial,TabPage(one,target),target),"same tab may retry, destination never clicked twice "+src);
            Test(!Flow.CanSwitch(initial,HistoryPage(one,src,"R"),target)&&!Flow.CanSwitch(initial,same,-1),
                "open popover and invalid report prevent another switch "+src);
            Test(Flow.MayOpenMenu(initial,same,req,src)&&!Flow.MayOpenMenu(initial,HistoryPage(one,src,""),req,src)&&
                !Flow.MayOpenMenu(initial,TabPage(one,target),req,src),"may reopen only the menu of the same active report "+src);
            same.Site="SG";
            Test(!Flow.CanSwitch(initial,same,target)&&!Flow.MayOpenMenu(initial,same,req,src)&&
                !Desktop.ReportWindow.Suitable(initial,same),"country change blocks restore, switch and menu "+src);
            same=TabPage(one,src);same.Window=new IntPtr(788);
            Test(!Flow.CanSwitch(initial,same,target)&&!Flow.MayOpenMenu(initial,same,req,src)&&
                !Desktop.ReportWindow.Suitable(initial,same),"window change blocks restore, switch and menu "+src);
            same=TabPage(one,src);same.Shop="other";
            Test(!Flow.CanSwitch(initial,same,target)&&!Flow.MayOpenMenu(initial,same,req,src),"shop change blocks switch and menu "+src);
            same=TabPage(one,src);same.Days[0]=d.AddDays(-1);
            Test(!Flow.CanSwitch(initial,same,target)&&!Flow.MayOpenMenu(initial,same,req,src)&&
                !Desktop.ReportWindow.Stable(initial,same),"date change blocks post-switch actions "+src);
            same=TabPage(one,src);same.FilterTab(target).Enabled=false;
            Test(!Flow.CanSwitch(initial,same,target),"disabled tab never activated "+src);
            same=TabPage(one,src);Node(same,C.Text,"请完成验证");
            Test(!Flow.CanSwitch(initial,same,target)&&!Flow.MayOpenMenu(initial,same,req,src),"verification stops tab and menu retry "+src);
            same=TabPage(one,src);same.ExportButton().Enabled=false;
            Test(!Flow.MayOpenMenu(initial,same,req,src),"disabled export control is never retried "+src);
        }
        Reject(delegate{Entry.CloseOption(new[]{"--prepare","--close-opened","yes"});},"prepare only never closes shops");
        Common.Names.Remove(one);Markets.ForgetMissing();
    }
    static void RetryTests(string folder){
        string who=Common.AddShop("重试测试账户");
        string directory=Path.Combine(folder,"receipt-tests");
        Directory.CreateDirectory(directory);
        var d=new DateTime(2026,12,28);var req=new Request(new[]{who},d,d,directory,directory);
        foreach(int kind in new[]{0,1}){
            var prior=HistoryPage(who,kind,"FRRRRR");
            var trail=new ExportTrail(prior,req,kind);
            Item row;
            Test(Flow.ValidGroup(prior,kind)&&!Flow.ValidGroup(prior,1-kind),"unchanged grouping required for retry "+kind);
            Test(trail.Inspect(prior,out row)==Receipt.Unchanged&&row==null,"screenshot old failure with five same-day successes is ignored "+kind);
            Test(trail.Inspect(HistoryPage(who,kind,"XFRRRRR"),out row)==Receipt.Unchanged,"failure on wrong date never retried "+kind);
            var fresh=HistoryPage(who,kind,"FFRRRRR");
            Test(ExportTrail.StableHistory(prior,HistoryPage(who,kind,"FRRRRR",true),kind,req)&&
                !ExportTrail.StableHistory(prior,fresh,kind,req)&&
                !ExportTrail.StableHistory(HistoryPage(who,kind,""),prior,kind,req),"history must settle before taking the pre-export snapshot "+kind);
            Test(trail.Inspect(fresh,out row)==Receipt.Failed&&!fresh.DownloadRow(row)&&!trail.Confirmed(fresh,Receipt.Failed,2,0)&&
                !trail.Confirmed(fresh,Receipt.Failed,3,0)&&trail.Confirmed(fresh,Receipt.Failed,4,0),"new failed row must stay failed and is never downloaded "+kind);
            Test(trail.Inspect(HistoryPage(who,kind,"FFRRRR",true),out row)==Receipt.Failed,"capped history and split child status recognized "+kind);
            Test(trail.Inspect(HistoryPage(who,kind,"RFRRRR"),out row)==Receipt.Download&&row!=null,"new success preferred over earlier error "+kind);
            var waiting=HistoryPage(who,kind,"PFRRRR");
            var tracking=new ExportTrail(prior,req,kind);
            Test(tracking.Inspect(waiting,out row)==Receipt.Processing&&tracking.Inspect(HistoryPage(who,kind,"EFRRRR"),out row)==Receipt.Failed,"busy to failed transition in English "+kind);
            Test(tracking.Inspect(prior,out row)==Receipt.Unchanged&&row==null,"a withdrawn task cannot revive a stale failed export "+kind);
            var oldOk=HistoryPage(who,kind,"RRRRR");
            var vanished=new ExportTrail(oldOk,req,kind);
            Test(vanished.Inspect(HistoryPage(who,kind,"PRRRRR"),out row)==Receipt.Processing&&
                vanished.Inspect(oldOk,out row)==Receipt.Unchanged&&row==null,"pending task vanished, never download a prior file "+kind);
            Test(vanished.Inspect(HistoryPage(who,kind,"FRRRRR"),out row)==Receipt.Failed&&
                vanished.Inspect(HistoryPage(who,kind,"FFRRRR"),out row)==Receipt.Unchanged,"one new failed export is distinct from two unrelated inserts "+kind);
            Test(new ExportTrail(waiting,req,kind).Inspect(HistoryPage(who,kind,"FPRRRR"),out row)==Receipt.Unchanged,"old transfer in progress cannot become a retry "+kind);
            var firstTry=new ExportTrail(prior,req,kind);
            var fail1=HistoryPage(who,kind,"FFRRRR");
            var fail2=HistoryPage(who,kind,"FFFRRR");
            var fail3=HistoryPage(who,kind,"FFFFRR");
            Test(firstTry.Inspect(fail1,out row)==Receipt.Failed&&!firstTry.Confirmed(fail1,Receipt.Failed,1,0)&&
                firstTry.Confirmed(fail1,Receipt.Failed,3.2,0)&&ExportTrail.CanRepeat(0,true,false,false,false,false),"first retry waits for confirmation "+kind);
            var try2=new ExportTrail(fail1,req,kind);
            Test(try2.Inspect(fail1,out row)==Receipt.Unchanged&&try2.Inspect(fail2,out row)==Receipt.Failed&&
                !try2.Confirmed(fail2,Receipt.Failed,1,1)&&!try2.Confirmed(fail2,Receipt.Failed,5.9,1)&&
                try2.Confirmed(fail2,Receipt.Failed,6.1,1)&&ExportTrail.CanRepeat(1,true,false,false,false,false),"second retry waits longer and requires a different failed submission "+kind);
            var try3=new ExportTrail(fail2,req,kind);
            Test(try3.Inspect(fail2,out row)==Receipt.Unchanged&&try3.Inspect(fail3,out row)==Receipt.Failed&&
                !try3.Confirmed(fail3,Receipt.Failed,2,2)&&try3.Confirmed(fail3,Receipt.Failed,4,2)&&
                !ExportTrail.CanRepeat(2,true,false,false,false,false),"third failure ends this report without a fourth submission "+kind);
            Test(try3.Inspect(HistoryPage(who,kind,"RFFFRR"),out row)==Receipt.Download&&row!=null,"final attempt can recover and returns only the new successful report "+kind);
            Test(!try3.Confirmed(fail3,Receipt.Processing,4.2,2)&&!try3.Confirmed(fail3,Receipt.Failed,7,2),"interrupted failure stops the confirmation timer "+kind);
            Test(new ExportTrail(fresh,req,kind).Inspect(fresh,out row)==Receipt.Unchanged,"retry resets its history baseline "+kind);
            Test(trail.Inspect(HistoryPage(who,1-kind,"FFRRRRR"),out row)==Receipt.Unchanged,"wrong report cannot be retried "+kind);
            fresh.Site="SG";Test(trail.Inspect(fresh,out row)==Receipt.Unchanged,"country changes disarm a retry "+kind);
            fresh.Site="MY";fresh.Window=new IntPtr(772);Test(trail.Inspect(fresh,out row)==Receipt.Unchanged,"window changed while retrying "+kind);
            fresh.Window=prior.Window;fresh.Shop="other";Test(trail.Inspect(fresh,out row)==Receipt.Unchanged,"shop changed while retrying "+kind);
            fresh.Shop=who;fresh.Days[0]=d.AddDays(-1);Test(trail.Inspect(fresh,out row)==Receipt.Unchanged,"report dates changed while retrying "+kind);
            Test(new ExportTrail(null,req,kind).Inspect(prior,out row)==Receipt.Unchanged,"pending Save As never submits a retry "+kind);
            var snap=new FreshFiles(req,who,kind);
            Test(!snap.ReceivedAnything(),"no pending file for "+kind);
            string temp=Path.Combine(directory,(kind==0?"Product campaign data":"Creative data")+" ("+req.Period+").xlsx.crdownload");
            File.WriteAllBytes(temp,new byte[0]);
            Test(snap.ReceivedAnything(),"matching partial file blocks resubmission "+kind);
        }
        Test(ExportTrail.CanRepeat(0,true,false,false,false,false)&&ExportTrail.CanRepeat(1,true,false,false,false,false)&&
             !ExportTrail.CanRepeat(2,true,false,false,false,false)&&!ExportTrail.CanRepeat(0,false,false,false,false,false)&&
             !ExportTrail.CanRepeat(0,true,true,false,false,false)&&!ExportTrail.CanRepeat(0,true,false,true,false,false)&&
             !ExportTrail.CanRepeat(0,true,false,false,true,false)&&!ExportTrail.CanRepeat(0,true,false,false,false,true),"two retries at most, no override after save, cancel or manual handoff");
        Common.Names.Remove(who);Markets.ForgetMissing();
    }
    static void NameTests(string folder){
        string dir=Path.Combine(folder,"store-name-roundtrip");Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,"local.xml");
        string a=Common.AddShop(Common.Prefix+"测试甲");
        string b=Common.AddShop("试用 B","原来自定");
        string c=Common.AddShop("试用 C");
        Common.Locations[b]=dir;Markets.Load(a,"MY");
        var initial=new Prefs{TargetFile=path,Downloads=dir,Output=dir,Selection=new[]{a,c}};
        var ui=new PanelController(initial);
        var show=(CheckBox)ui.Ui.FindName("ShowOnFinish");
        Test(show.IsChecked==true&&initial.ShowOnFinish,"show results once is on by default");
        show.IsChecked=false;show.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,show));
        Test(!initial.ShowOnFinish&&!Prefs.Load(true,path,dir).ShowOnFinish,"show results preference persisted immediately");
        var toggle=(CheckBox)ui.Ui.FindName("BackgroundFirst");
        Test(toggle.IsChecked==true&&initial.BackgroundFirst,"personal mode defaults to background-first");
        toggle.IsChecked=false;toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,toggle));
        Test(!initial.BackgroundFirst&&File.ReadAllText(path).Contains("backgroundFirst=\"off\""),"background choice is immediately persisted");
        Func<string,string,TextBox[]> form=delegate(string account,string alias){
            string customPath;
            var field=new TextBox{Text=account,Tag=Common.Locations.TryGetValue(account,out customPath)?customPath:null};
            return new[]{field,PanelController.NameEntry(field,alias,Brushes.Black,Brushes.Gray)};
        };
        var first=form(a,"");var second=form(b,"原来自定");var third=form(c,"");
        Test(first[1].Text==a&&PanelController.EnteredName(first[1])=="","old empty alias shows the real default name");
        first[1].Text="temp";first[1].Text=a;third[1].Text="新名称 C";
        var draft=new[]{first,second,third};
        ui.SaveNameRows(draft);
        Test(Common.Names[a]==a&&Common.Names[b]=="原来自定"&&Common.Names[c]=="新名称 C"&&File.Exists(path),"explicit equal name and both kinds of alias survive save");
        Test(((TextBlock)ui.Ui.FindName("Status")).Text=="店名已保存","name save has direct feedback");
        ui.ShowScan(new List<Page>(),initial.Selection,Common.Shops,new[]{a,b,c});
        Test(Common.Names[a]==a&&Common.Names[c]=="新名称 C","refresh did not erase saved names");
        Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
        var loaded=Prefs.Load(true,path,dir);
        Test(loaded.Selection.SequenceEqual(new[]{a,c})&&Common.Locations[b]==dir&&Markets.Expected(a)=="MY","shop choice, location and region survive name editor save");
        Test(Common.Names[a]==a&&Common.Names[c]=="新名称 C"&&form(a,Common.Names[a])[1].Text==a&&form(c,Common.Names[c])[1].Text=="新名称 C","reopen settings after cold preference load");
        Test(ShopMap.ReportName(a,0,"2026-12-28 - 2026-12-28").StartsWith(a+" ")&&ShopMap.ReportName(c,1,"2026-12-28 - 2026-12-28").StartsWith("新名称 C "),"actual campaign and creative filenames follow the chosen names");
        var again=new PanelController(loaded);
        show=(CheckBox)again.Ui.FindName("ShowOnFinish");
        Test(!loaded.ShowOnFinish&&show.IsChecked==false,"show results off survived cold start");
        show.IsChecked=true;show.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,show));
        Test(loaded.ShowOnFinish&&Prefs.Load(true,path,dir).ShowOnFinish,"show results can be restored");
        var nextToggle=(CheckBox)again.Ui.FindName("BackgroundFirst");
        Test(nextToggle.IsChecked==false&&!loaded.BackgroundFirst,"quiet switch preserved after rename and cold start");
        nextToggle.IsChecked=true;nextToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,nextToggle));
        Test(loaded.BackgroundFirst&&File.ReadAllText(path).Contains("backgroundFirst=\"on\""),"background restored without losing names");
        var conflict=form(c,Common.Names[b]);string original=Common.Digest(File.ReadAllBytes(path));
        Reject(delegate{again.SaveNameRows(new[]{first,second,conflict});},"duplicate alias cannot replace settings");
        Test(Common.Digest(File.ReadAllBytes(path))==original&&Common.Names[c]=="新名称 C","invalid edit did not mutate existing settings");
        third[1].Text="写入失败时的文字";
        loaded.TargetFile=Path.Combine(path,"cannot-save.xml");
        Reject(delegate{again.SaveNameRows(draft);},"write failure keeps editor open with a useful error");
        Test(Common.Names[c]=="新名称 C"&&third[1].Text=="写入失败时的文字"&&Common.Digest(File.ReadAllBytes(path))==original,"unsaved draft remains editable while disk and active names stay intact");
        loaded.TargetFile=path;third[1].Clear();again.SaveNameRows(draft);
        Test(Common.Names[c]==""&&Common.FileTitle(c)==c&&form(c,Common.Names[c])[1].Text==c,"clear alias restores visible default on reopen");
        Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
    }
    static void LogTests(string folder){
        var dir=Path.Combine(folder,"support-tests");Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"settings.xml");
        const string secret="ExampleHiddenShop853";
        string a=Common.AddShop(secret,"自定保存名称460");
        string other=Common.AddShop("HiddenSecond029");
        var req=new Request(new[]{a,other},Common.Today.AddDays(-7),Common.Today.AddDays(-1),dir,folder);
        var log=new SupportLog(file);
        log.Scan(12,4);
        Test(log.Snapshot().Contains("账号列表 12 家")&&log.Snapshot().Contains("没有可用的下载任务记录"),"initial scan can be exported without a job");
        log.Start(req,false,false,true);
        log.Add(EventCode.处理所选店铺,a);
        log.Phase(a,"保留首页提示，直接进入店铺广告");
        log.Phase(a,"从商品分析页进入");
        log.Phase(a,"正在核对折叠菜单");
        log.Phase(a,"从本店首页重新进入");
        log.Phase(a,"已回到本店首页");
        log.Phase(a,"打开店铺广告");
        Test(log.Snapshot().Contains("从商品分析页进入")&&log.Snapshot().Contains("从本店首页重新进入")&&
            log.Snapshot().Contains("已回到本店首页")&&log.Snapshot().Contains("正在核对折叠菜单"),"anonymous navigation stages");
        log.Phase(a,"等键盘空闲后继续");
        log.Add(EventCode.已在最小化状态核对菜单,a);
        log.Add(EventCode.保存窗口进入前台,other);
        log.Add(EventCode.已确认保存,other,176);
        log.Add(EventCode.已确认保存,a,234);
        log.Add(EventCode.店铺窗口进入前台,a);log.Add(EventCode.店铺窗口进入前台,a);
        string focus=new SupportLog(file).Snapshot();
        Test(focus.Contains("观察到 1 家店铺")&&focus.Contains("保存框在前台 1 次")&&focus.Contains("平均约 205 毫秒")&&
            focus.Contains("最长 234 毫秒")&&focus.Contains("最小化核对 1 次")&&!focus.Contains(secret),"anonymous focus summary survives restart and deduplicates stores");
        Test(log.Snapshot().Contains("176 毫秒")&&log.Snapshot().Contains("等键盘空闲后继续")&&
            log.Snapshot().Contains("店铺 01  已在最小化状态核对菜单")&&log.Snapshot().Contains("店铺 02  保存窗口进入前台"),
            "quiet diagnostic phases and Save timing only use anonymous store indexes");
        Test(focus.Contains("等待键盘空闲 1 次")&&!focus.Contains("鼠标空闲"),"current logs describe only keyboard pauses");
        log.Phase(a,"等键盘和鼠标空闲后继续");
        log.Add(EventCode.键盘等待不可用);
        string compat=new SupportLog(file).Snapshot();
        Test(compat.Contains("旧版等待键鼠空闲 1 次")&&compat.Contains("键盘等待不可用")&&compat.Contains("等待键盘空闲 1 次"),
             "legacy idle phases remain readable without conflating keyboard and pointer");
        log.Add(EventCode.广告原件已校验,a);
        log.Phase(other,"重试切换 1/2");
        log.Phase(other,"重试创意素材 2/2");
        string raw=secret+@" C:\fake\private\file.xlsx https://test.invalid/?access_token=hidden 顾客名甲 #4482061 "+other;
        log.Phase(a,raw);
        log.Add(SupportLog.Failure(new IOException(raw)),other);
        log.Fault(new Issue("请完成登录或验证 "+raw),other);
        try{throw new ReportUnavailable("后台无法导出"+raw);}catch(ReportUnavailable e){log.Fault(e,a);}
        log.Add(SupportLog.Reason("后台仍显示「无法导出」"+raw),other);
        string partial=log.Snapshot();
        Test(partial.Contains("店铺 01  只读推广提示已保留")&&partial.Contains("店铺 02  重试切换  第 1 次")&&
            partial.Contains("店铺 02  重试创意素材  第 2 次")&&partial.Contains("登录或验证")&&partial.Contains("后台无法导出")&&partial.Contains("定位码  M")&&
            partial.Contains("文件读写异常")&&partial.Contains(Common.Show(req.Start))&&partial.Contains(Common.Show(req.End)),
            "diagnostics include dates, anonymous shop position, modal, retries and error categories while running");
        var interrupted=new SupportLog(file).Snapshot();
        Test(interrupted.Contains("上次任务")&&interrupted.Contains("重试创意素材")&&interrupted.Contains("登录或验证"),
            "last diagnostic snapshot survives a stopped process without UI transcript");
        var batch=new Batch(req,null,null);
        log.End(batch,EventCode.尚未完成);
        var now=DateTime.Now;
        var exported=log.Export(dir,now);
        var second=log.Export(dir,now);
        string snapshot=File.ReadAllText(exported,Encoding.UTF8);
        Test(exported!=second&&File.Exists(second)&&snapshot.Contains("待补广告")&&snapshot.Contains("待补视频")&&snapshot.Contains("已校验 0 / 4 份"),"same-second log exports are unique and show missing reports");
        Test(File.ReadAllBytes(exported).Take(3).SequenceEqual(new byte[]{239,187,191}),"plain UTF-8 TXT with BOM for Windows");
        string priorFile=Path.Combine(dir,"latest-task-v1.log");
        foreach(var value in new[]{secret,"自定保存名称460",other,dir,"C:\\fake","file.xlsx","test.invalid","access_token","4482061","顾客名甲"})
            Test(!(snapshot+interrupted+File.ReadAllText(priorFile)).Contains(value),"no raw data in shared or local diagnostic "+Array.IndexOf(new[]{secret,other},value));
        var pref=new Prefs{TargetFile=file,Output=folder,Downloads=dir};
        var panel=new PanelController(pref);
        ((TextBox)panel.Ui.FindName("Details")).Text=raw;
        string saved=panel.WriteLog(dir,now,false);
        Test(!File.ReadAllText(saved).Contains(secret)&&File.ReadAllText(saved).Contains("上次任务")&&
            ((Button)panel.Ui.FindName("ExportLog")).IsEnabled&&((Border)panel.Ui.FindName("LogSaved")).Visibility==Visibility.Visible&&
            ((TextBlock)panel.Ui.FindName("LogTip")).Text.Contains(Path.GetFileName(saved)),"GUI export writes a safe snapshot and shows location without copying Details");
        panel.Ui.Width=850;panel.Ui.Height=600;
        Screen(panel,Path.Combine(dir,"log-preview.png"),834,561);
        log.Start(req,false,true,false);
        Test(log.Snapshot().Contains("补齐缺失表格")&&log.Snapshot().Contains("重试创意素材"),"retry retains earlier task diagnostics");
        log.Start(req,false,false,false);
        Test(!log.Snapshot().Contains("重试创意素材")&&!new SupportLog(file).Snapshot().Contains("重试创意素材"),"new task replaces only the last local trace");
        File.AppendAllText(priorFile,Environment.NewLine+raw,Encoding.UTF8);
        var corrupt=new SupportLog(file).Snapshot();
        Test(!corrupt.Contains(secret)&&corrupt.Contains("没有可用的下载任务记录"),"tampered or invalid trace is never included in a shared log");
        var unwritable=new SupportLog(Path.Combine(exported,"test.xml"));
        unwritable.Start(req,false,false,false);
        Test(unwritable.Snapshot().Contains("使用内存记录"),"local diagnostic write failure does not interrupt data collection");
        Test(SupportLog.Reason("请在这里核对协议或授权")==EventCode.协议或授权&&
            SupportLog.Reason("未收到符合店铺、日期、表头的新原件。请检查下载目录或另存为提示。")==EventCode.未收到文件&&
            SupportLog.Failure(new UnauthorizedAccessException())==EventCode.无写入权限&&
            SupportLog.Failure(new ShopLaunchTimeout("test",true))==EventCode.紫鸟列表未更新,"separate permission, timeout, download and consent diagnoses");
        Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
    }
    static void UiTests(string folder,string source,bool discover){
        Common.Names.Clear();ShopMap.ForgetMissing();
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        LogTests(folder);ReportWindowTests(folder);RetryTests(folder);NameTests(folder);
        var pref=new Prefs{Downloads=@"D:\下载",Output=@"D:\下载\广告视频原表",TargetFile=Path.Combine(folder,"examples.xml")};
        var blank=new PanelController(pref);
        Test(!((Button)blank.Ui.FindName("Start")).IsEnabled && ((Button)blank.Ui.FindName("Import")).IsEnabled,"empty setup offers import but prevents empty export");
        Screen(blank,Path.Combine(folder,"empty.png"),1044,765);
        var simulated=new[]{"示例店 A","示例店 B","美妆专营店","汽车用品店"}.Select(n=>new Page{Shop=Common.Prefix+n,Report=0,Days=new List<DateTime>{Common.Today.AddDays(-1),Common.Today.AddDays(-1)}}).ToList();
        var ui=blank;
        ui.ShowScan(simulated,new string[0],new string[0]);
        Test(Common.Shops.Length==4 && File.Exists(pref.TargetFile),"unconfigured first use detects shops and saves locally");
        var start=(Button)ui.Ui.FindName("Start");
        var left=(DatePicker)ui.Ui.FindName("FromDay");var right=(DatePicker)ui.Ui.FindName("ToDay");
        Test(start.IsEnabled&&left.SelectedDate==Common.Today.AddDays(-1)&&left.SelectedDate==right.SelectedDate,"defaults to yesterday");
        Test(((TextBlock)ui.Ui.FindName("Summary")).Text.Contains("8 份"),"four selected shops show eight originals");
        Screen(ui,Path.Combine(folder,"standard.png"),1044,765);
        var preview=new PanelController(pref);
        ProductTests(folder,Common.Shops[0]);
        var requests=new Request(Common.Shops,Common.Today.AddDays(-1),Common.Today.AddDays(-1),folder,folder);
        var partial=new Batch(requests,null,null);
        foreach(string shop in requests.Shops.Skip(1)){
            foreach(int kind in new[]{0,1}){
                if(shop==requests.Shops[2]&&kind==1)continue;
                var original=new Original{Kind=kind,Shop=shop,Count=kind==0?24:132};partial.Items[original.Key]=original;
            }
        }
        var reasons=new Dictionary<string,EventCode>{{requests.Shops[0],EventCode.登录或验证},{requests.Shops[1],EventCode.另存为待处理},
                                                    {requests.Shops[2],EventCode.后台无法导出}};
        preview.ShowRecovery(partial,reasons);
        var cards=(StackPanel)preview.Ui.FindName("RecoveryRows");
        var rows=cards.Children.Cast<StackPanel>().Select(x=>String.Join(" ",x.Children.Cast<TextBlock>().Select(t=>t.Text))).ToArray();
        Test(rows.Length==2&&rows[0].Contains("登录")&&rows[0].Contains("广告计划、视频素材")&&!rows[1].Contains("广告计划")&&
            rows[1].Contains("视频素材")&&rows[1].Contains("平台未能")&&((TextBlock)preview.Ui.FindName("Hint")).Text.Contains("2 家店"),
            "action list shows missing stores and types only, with specific recovery steps");
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var panelType=typeof(PanelController);
        panelType.GetField("working",flags).SetValue(preview,partial);
        var liveIssues=(Dictionary<string,EventCode>)panelType.GetField("issues",flags).GetValue(preview);
        foreach(var reason in reasons)liveIssues[reason.Key]=reason.Value;
        panelType.GetMethod("Busy",flags).Invoke(preview,new object[]{true,false});
        Test(((CheckBox)preview.Ui.FindName("BackgroundFirst")).IsEnabled&&!((CheckBox)preview.Ui.FindName("CloseOpened")).IsEnabled&&
            !((CheckBox)preview.Ui.FindName("PlanReport")).IsEnabled,"quiet switch remains available while store and report choices are locked");
        foreach(var item in partial.Items.Values)panelType.GetMethod("Mark",flags).Invoke(preview,new object[]{item});
        panelType.GetMethod("End",flags).Invoke(preview,new object[]{"尚未收到全部原表。",false});
        Test(((Button)preview.Ui.FindName("Start")).Content.ToString()=="补齐缺失表格"&&
            ((TextBlock)preview.Ui.FindName("Status")).Text.Contains("还缺 3 份")&&
            ((TextBlock)preview.Ui.FindName("Summary")).Text.Contains("只补缺少的 3 份")&&cards.Children.Count==2,
            "partial task ends without a modal and offers resume for three missing originals");
        Screen(preview,Path.Combine(folder,"incomplete.png"),1044,765);
        ((ScrollViewer)preview.Ui.FindName("Body")).ScrollToEnd();
        Screen(preview,Path.Combine(folder,"incomplete.png"),1044,765);
        preview.ShowRecovery(partial,new Dictionary<string,EventCode>());
        Test(cards.Children.Count==0&&((Border)preview.Ui.FindName("Recovery")).Visibility==Visibility.Collapsed,"stale recovery steps cleared");
        var planToggle=(CheckBox)ui.Ui.FindName("PlanReport");var videoToggle=(CheckBox)ui.Ui.FindName("VideoReport");
        var summary=(TextBlock)ui.Ui.FindName("Summary");
        var saveLabel=(TextBlock)ui.Ui.FindName("Filename");
        Test(planToggle.IsChecked==true&&videoToggle.IsChecked==true,"initial selection defaults to both reports");
        var productToggle=(CheckBox)ui.Ui.FindName("ProductReport");
        Test(productToggle!=null&&productToggle.IsChecked==false,"product off on first run");
        productToggle.IsChecked=true;
        Test(start.IsEnabled&&summary.Text.Contains("12 份")&&saveLabel.Text.EndsWith("广告视频商品.zip"),"four stores, three reports");
        ((Button)ui.Ui.FindName("WeekToday")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(left.SelectedDate==Common.Today.AddDays(-6)&&right.SelectedDate==Common.Today,"inclusive today uses calendar 7 days");
        Test(saveLabel.Text==Request.Label(Common.Today.AddDays(-6),Common.Today)+"广告视频商品.zip","new preview uses inclusive dates");
        Screen(ui,Path.Combine(folder,"products.png"),1044,765);
        Screen(ui,Path.Combine(folder,"products-small.png"),832,530);
        planToggle.IsChecked=false;
        Test(summary.Text.Contains("8 份")&&saveLabel.Text.EndsWith("视频商品.zip"),"mixed creative and product");
        videoToggle.IsChecked=false;
        Test(start.IsEnabled&&summary.Text.Contains("4 份")&&saveLabel.Text.EndsWith("商品.zip"),"product-only");
        ((Button)ui.Ui.FindName("Week")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(left.SelectedDate==Common.Today.AddDays(-7)&&right.SelectedDate==Common.Today.AddDays(-1),"7 complete days till yesterday unchanged");
        Test(saveLabel.Text==Request.Label(Common.Today.AddDays(-7),Common.Today.AddDays(-1))+"商品.zip","previous week preview uses both dates");
        planToggle.IsChecked=true;
        Test(summary.Text.Contains("8 份")&&saveLabel.Text.EndsWith("广告商品.zip"),"mixed plan and product");
        videoToggle.IsChecked=true;productToggle.IsChecked=false;
        ((Button)ui.Ui.FindName("Yesterday")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(saveLabel.Text==Common.DayLabel(Common.Today.AddDays(-1))+"广告视频.zip","yesterday preview does not use today");
        left.SelectedDate=new DateTime(2026,12,23);right.SelectedDate=new DateTime(2026,12,29);
        videoToggle.IsChecked=false;
        Test(saveLabel.Text=="12.23-12.29广告.zip","selected dates match the reported incident");
        Screen(ui,Path.Combine(folder,"name-preview.png"),1044,765);
        videoToggle.IsChecked=true;
        ((Button)ui.Ui.FindName("Yesterday")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var close=(CheckBox)ui.Ui.FindName("CloseOpened");
        Test(close!=null&&close.IsChecked==false&&close.IsEnabled,"download and close is off on first launch");
        close.IsChecked=true;
        Test(planToggle.IsChecked==true&&videoToggle.IsChecked==true&&start.IsEnabled,"opt-in leaves report selection unchanged");
        Screen(ui,Path.Combine(folder,"close-on.png"),1044,765);close.IsChecked=false;
        videoToggle.IsChecked=false;
        Test(start.IsEnabled&&summary.Text.Contains("4 份")&&saveLabel.Text.EndsWith("广告.zip"),"campaign-only count and file name");
        planToggle.IsChecked=false;
        Test(!start.IsEnabled&&summary.Text.Contains("0 份"),"no report disables start");
        videoToggle.IsChecked=true;
        Test(start.IsEnabled&&summary.Text.Contains("4 份")&&saveLabel.Text.EndsWith("视频.zip"),"creative-only count and file name");
        Screen(ui,Path.Combine(folder,"creative-only.png"),1044,765);
        planToggle.IsChecked=true;
        var filter=(TextBox)ui.Ui.FindName("Filter");
        filter.Text="美妆";
        ((Button)ui.Ui.FindName("SelectAll")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(summary.Text.Contains("3 家"),"filtered deselect keeps unrelated shops");
        ((Button)ui.Ui.FindName("SelectAll")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(summary.Text.Contains("4 家"),"filtered select only matching stores");
        filter.Text="no such example store";
        Test(!((Button)ui.Ui.FindName("SelectAll")).IsEnabled&&((TextBlock)ui.Ui.FindName("NoShops")).Visibility==Visibility.Visible,"empty search state");
        ((Button)ui.Ui.FindName("ClearSearch")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(filter.Text==""&&summary.Text.Contains("4 家"),"clear search preserves checked stores");
        var paths=(StackPanel)ui.Ui.FindName("AdvancedPaths");
        Test(paths.Visibility==Visibility.Collapsed,"optional download source hidden by default");
        ((Button)ui.Ui.FindName("Advanced")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(paths.Visibility==Visibility.Visible,"download source available under more settings");
        ((Button)ui.Ui.FindName("Advanced")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(left.Template.FindName("LargeCalendar",left) is Button && left.Template.FindName("PART_TextBox",left) is System.Windows.Controls.Primitives.DatePickerTextBox && left.Template.FindName("PART_Popup",left)==null,"date picker template has calendar and text entry");

        ((Button)ui.Ui.FindName("Week")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(left.SelectedDate==Common.Today.AddDays(-7)&&right.SelectedDate==Common.Today.AddDays(-1),"seven complete days");
        Screen(ui,Path.Combine(folder,"compact.png"),828,532);
        ((Button)ui.Ui.FindName("Today")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(left.SelectedDate==Common.Today&&right.SelectedDate==Common.Today,"today shortcut");
        right.SelectedDate=Common.Today.AddDays(-1);
        Test(!start.IsEnabled,"invalid date disables export");
        ((Button)ui.Ui.FindName("Yesterday")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ((Button)ui.Ui.FindName("SelectAll")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(!start.IsEnabled&&((TextBlock)ui.Ui.FindName("Summary")).Text.Contains("0 家"),"clear selection");
        ((Button)ui.Ui.FindName("SelectAll")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(start.IsEnabled,"select all");
        ((Button)ui.Ui.FindName("ShowDetails")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(((TextBox)ui.Ui.FindName("Details")).Visibility==Visibility.Visible,"progress details");
        var rosters=Common.Shops;
        var previous=new[]{rosters[0],rosters[1]};
        ui.ShowScan(simulated.Take(1).ToList(),previous,rosters,rosters);
        Test(summary.Text.Contains("2 家")&&summary.Text.Contains("4 份"),"refresh retains chosen closed shops without adding others");
        Test(((TextBlock)ui.Ui.FindName("Status")).Text.Contains("1 家"),"selected offline store will launch");
        Common.AddShop(Common.Shops[0],"保存名示例");Common.Locations[Common.Shops[0]]=folder;pref.Save();
        Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
        var again=Prefs.Load(true,pref.TargetFile,folder);
        Test(again.Selection!=null&&previous.SequenceEqual(again.Selection),"last explicitly chosen stores remembered");
        var remembered=new PanelController(again);
        Test(((TextBlock)remembered.Ui.FindName("Summary")).Text.Contains("2 家"),"reopening uses previous choices");
        var added=new[]{"海风生活馆","Mint Studio","旅途小店","Cedar Goods","Day One","轻装家居","蓝湾商店","Poppy Store"}.Select(x=>Common.Prefix+x).ToArray();
        var larger=rosters.Concat(added).ToArray();
        Common.Names[rosters[0]]="";
        var separate=new Prefs{Downloads=pref.Downloads,Output=pref.Output,Selection=rosters,TargetFile=Path.Combine(folder,"12shops.xml")};
        var sampleRegions="MY TH US GB PH SG VN ID DE FR JP MX".Split(' ');
        Markets.Roster(larger.Select((s,i)=>new ZiRow{Name=s,Platform=new Item{Name="TikTok Shop-"+Markets.Country(sampleRegions[i])+"-本土"}}));
        var twelve=new PanelController(separate);
        twelve.ShowScan(simulated.Take(2).ToList(),rosters,rosters,larger);
        Test(((TextBlock)twelve.Ui.FindName("Summary")).Text.Contains("4 家")&&((TextBlock)twelve.Ui.FindName("ShopCount")).Text.Contains("12 家"),"new unstarted stores visible and unchecked");
        Screen(twelve,Path.Combine(folder,"roster.png"),1044,765);
        var siteSearch=(TextBox)twelve.Ui.FindName("Filter");
        var storeRows=((StackPanel)twelve.Ui.FindName("StoreRows")).Children.OfType<CheckBox>().ToArray();
        siteSearch.Text="美国";
        Test(storeRows.Count(x=>x.Visibility==Visibility.Visible)==1&&storeRows[2].Visibility==Visibility.Visible,"country search leaves only matching accounts");
        siteSearch.Text="UK";
        Test(storeRows.Count(x=>x.Visibility==Visibility.Visible)==1&&storeRows[3].Visibility==Visibility.Visible&&storeRows.Count(x=>x.IsChecked==true)==4,"country filter preserves hidden multi-selection");
        Screen(twelve,Path.Combine(folder,"filtered.png"),1044,765);
        var scopeOnly=(Button)twelve.Ui.FindName("ClearShops");
        Test(scopeOnly.Content.ToString()=="只选结果"&&scopeOnly.Visibility==Visibility.Visible&&((TextBlock)twelve.Ui.FindName("Status")).Text.Contains("还有 3 家"),"filter warns about hidden checked stores");
        scopeOnly.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(storeRows.Count(x=>x.IsChecked==true)==1&&storeRows[3].IsChecked==true&&separate.Selection.SequenceEqual(new[]{rosters[3]}),"one click selects only the filtered market");
        siteSearch.Clear();
        twelve.ShowScan(simulated.Take(2).ToList(),rosters,larger,larger);
        Test(((TextBlock)twelve.Ui.FindName("ShopTip")).Text.Contains("12 个站点"),"site count visible without a required drop-down");
        DateTests(twelve,folder);
        PeriodTests(twelve,folder);
        ResultFilesChecks.Run(folder,twelve.Ui);
        var clear=(Button)twelve.Ui.FindName("ClearShops");
        Test(clear.Visibility==Visibility.Visible,"one click to clear a partial roster");
        Test(Entry.SavedChoice(separate,new string[0]).SequenceEqual(rosters),"reuse the saved subset, not the entire roster");
        Reject(delegate{Entry.SavedChoice(separate,new[]{"--shop","A"});},"saved and explicit choices may not be mixed");
        Reject(delegate{Entry.SavedChoice(new Prefs(),new string[0]);},"new profiles cannot export every account by default");
        clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(!((Button)twelve.Ui.FindName("Start")).IsEnabled&&clear.Visibility==Visibility.Collapsed,"clear partial selection disables export");
        Reject(delegate{Entry.SavedChoice(separate,new string[0]);},"empty saved choices stay empty");
        Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
        var firstRun=new Prefs{Downloads=pref.Downloads,Output=folder,TargetFile=Path.Combine(folder,"team-empty.xml")};
        var teamUi=new PanelController(firstRun);
        var allClosed=new List<Page>();
        teamUi.ShowScan(allClosed,new string[0],new string[0],larger);
        Test(Common.Shops.Length==larger.Length&&firstRun.Selection.Length==0&&
            !((Button)teamUi.Ui.FindName("Start")).IsEnabled,"fresh coworker sees the whole roster even when all stores are closed");
        var uiRows=((StackPanel)teamUi.Ui.FindName("StoreRows")).Children.OfType<CheckBox>().ToArray();
        Test(uiRows.Length==12&&uiRows.All(b=>b.IsChecked==false)&&((TextBlock)teamUi.Ui.FindName("ShopTip")).Text.Contains("12 家"),"automatic discovery does not select any closed shop");
        ((Button)teamUi.Ui.FindName("SelectAll")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(firstRun.Selection.Length==12&&((TextBlock)teamUi.Ui.FindName("Summary")).Text.Contains("24 份"),"one action selects the entire detected account list");
        var subset=new[]{larger[1],larger[2]};
        teamUi.ShowScan(allClosed,subset,larger,new string[0],Launcher.NextStep(1,0,0));
        Test(((TextBlock)teamUi.Ui.FindName("ShopTip")).Text.Contains("已保存")&&
            !((TextBlock)teamUi.Ui.FindName("ShopTip")).Text.Contains("已连接")&&
            ((TextBlock)teamUi.Ui.FindName("Summary")).Text.Contains("2 家"),"cache is explicitly labeled when client cannot be read");
        teamUi.ShowScan(allClosed,subset,larger,larger);
        Test(firstRun.Selection.SequenceEqual(subset)&&((TextBlock)teamUi.Ui.FindName("ShopTip")).Text.Contains("已连接"),"reconnecting keeps chosen stores");
        Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
        again=Prefs.Load(true,pref.TargetFile,folder);
        Test(Common.Shops.Length==4&&Common.FileTitle(Common.Shops[0])=="保存名示例"&&Common.Locations[Common.Shops[0]]==folder&&again.Downloads==pref.Downloads,"settings persist aliases and per-store locations");
        Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
        if(source!=null){
            var here=Prefs.Load(true,Path.Combine(folder,"private.xml"),folder);
            here.Downloads=folder;here.Output=Path.Combine(folder,"UI-archive");
            var real=new PanelController(here);
            var selected=Common.FileDates(Reader.Filenames(new[]{source})[0]);
            ((DatePicker)real.Ui.FindName("FromDay")).SelectedDate=selected[0];
            ((DatePicker)real.Ui.FindName("ToDay")).SelectedDate=selected[1];
            Test(Common.Shops.Length>0&&ShopMap.Has,"private account seed loaded");
            real.ImportSet(new[]{source});
            Test(((Button)real.Ui.FindName("ExportLog")).IsEnabled&&!((Button)real.Ui.FindName("Scan")).IsEnabled,"log available while regular controls are locked");
            WaitForUi(real);
            var main=(Button)real.Ui.FindName("Start");
            var status=(TextBlock)real.Ui.FindName("Status");
            if(!status.Text.StartsWith("已完成"))Console.WriteLine(status.Text+" "+((TextBlock)real.Ui.FindName("Hint")).Text);
            Test(main.IsEnabled&&main.Content.ToString()=="打开压缩包"&&status.Text.StartsWith("已完成"),"GUI import to verified ZIP end to end");
            Test(Directory.GetFiles(here.Output,"*.zip").Length==1&&Directory.GetFiles(here.Output,"*.xlsx",SearchOption.AllDirectories).Length==2*Common.Shops.Length,"GUI publishes ZIP and original folder");
            var after=new SupportLog(here.TargetFile).Snapshot();
            Test(after.Contains("校验通过并打包")&&after.Contains("已校验 "+Common.Shops.Length*2+" / "+Common.Shops.Length*2+" 份")&&
                 after.Split(new[]{"广告原件已校验"},StringSplitOptions.None).Length==Common.Shops.Length+1&&
                 after.Split(new[]{"视频原件已校验"},StringSplitOptions.None).Length==Common.Shops.Length+1&&
                 !Common.Shops.Any(x=>after.Contains(x))&&!after.Contains(folder)&&!after.Contains(".xlsx"),"actual GUI task log has exact anonymous counts and no input data");
            Screen(real,Path.Combine(folder,"verified.png"),1044,765);
            ((Button)real.Ui.FindName("Reset")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Test(main.IsEnabled&&main.Content.ToString()=="开始下载","reset after completed job");
        }
        if(discover){
            Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
            var fresh=new Prefs{Downloads=Common.DefaultDownload(),Output=folder,TargetFile=Path.Combine(folder,"test-scan.xml")};
            var actual=new PanelController(fresh);
            ((Button)actual.Ui.FindName("Scan")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForUi(actual);
            Console.WriteLine("Detected "+Common.Shops.Length+" / "+((TextBlock)actual.Ui.FindName("Status")).Text);
            Test(Common.Shops.Length>0&&fresh.Selection!=null&&((Button)actual.Ui.FindName("Start")).IsEnabled==(fresh.Selection.Length>0),"fresh UI recognizes live stores without a seed");
            var tally=((TextBlock)actual.Ui.FindName("ShopTip")).Text;
            Console.WriteLine("Live roster "+tally+" / chosen "+fresh.Selection.Length);
            if(tally.Contains("已连接")){
                var closedOnly=Common.Shops;
                Common.Names.Clear();Common.Locations.Clear();ShopMap.ForgetMissing();
                var emptyTeam=new Prefs{Downloads=Common.DefaultDownload(),Output=folder,TargetFile=Path.Combine(folder,"list-only.xml")};
                var noAds=new PanelController(emptyTeam);
                noAds.ShowScan(new List<Page>(),new string[0],new string[0],closedOnly);
                Test(Common.Shops.Length==closedOnly.Length&&emptyTeam.Selection.Length==0,"live-name simulation with all ad windows absent");
            }
            Screen(actual,Path.Combine(folder,"discovered.png"),1044,765);
        }
        app.Shutdown();
    }
    [STAThread] public static int Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("zh-CN");
            Thread.CurrentThread.CurrentUICulture=Thread.CurrentThread.CurrentCulture;
            string home=Path.Combine(Path.GetFullPath(args[0]),"check-"+DateTime.Now.ToString("HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,5));
            Directory.CreateDirectory(home);
            Console.WriteLine("Test path "+home);
            LauncherTests();PageTests();
            if(args.Contains("--sidebar-check"))SidebarCheck.Run(Test);
            string source=args.Length>1&&!args[1].StartsWith("--")?args[1]:null;
            if(source!=null)FileTests(source,home);
            int raw=Array.IndexOf(args,"--raw-dir");
            if(raw>1&&raw+1<args.Length)AnonymousTests(home,args[1],args[raw+1]);
            UiTests(home,source,args.Contains("--live-scan"));
            Console.WriteLine("ALL PASS "+passed);
            return 0;
        }catch(Exception ex){
            Console.Error.WriteLine(ex.ToString());return 1;
        }
    }
}
}
