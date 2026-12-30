using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using System.Xml;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

namespace MyShop {
internal sealed class Prefs {
    internal string Downloads,Output;
    internal volatile bool BackgroundFirst=true;
    internal bool ShowOnFinish=true;
    internal int PreferredReports=3;
    // null is an older profile or a new installation. An explicit empty selection stays empty.
    internal string[] Selection=null;
    internal static readonly string FilePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MYShopOriginals","settings.xml");
    internal string TargetFile=FilePath;
    internal static Prefs Load(bool useSaved,string target=null,string seedFolder=null) {
        var w=new Prefs {Downloads=Common.DefaultDownload(),TargetFile=target??FilePath};
        w.Output=Path.Combine(w.Downloads,"广告视频原表");
        if(!useSaved)return w;
        try {
            var localSeed=Path.Combine(seedFolder??Common.Base,"我的店铺.xml");
            string settings=File.Exists(w.TargetFile)?w.TargetFile:localSeed;
            if(File.Exists(settings)){
                var s=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8000000};
                XElement root;
                using(var rd=XmlReader.Create(settings,s)){root=XElement.Load(rd);}
                w.BackgroundFirst=(string)root.Attribute("backgroundFirst")!="off";
                w.ShowOnFinish=(string)root.Attribute("showOnFinish")!="off";
                int selectedReports;
                if(Int32.TryParse((string)root.Attribute("reportTypes"),out selectedReports)&&selectedReports>0&&selectedReports<=7)
                    w.PreferredReports=selectedReports;
                if((string)root.Attribute("selection")=="saved")w.Selection=root.Elements("account")
                    .Where(e=>(string)e.Attribute("picked")=="yes").Select(e=>(string)e.Attribute("name"))
                    .Where(n=>Common.IsReasonable(n)).ToArray();
                var dl=(string)root.Element("downloads");var output=(string)root.Element("output");
                if(!String.IsNullOrWhiteSpace(dl))w.Downloads=Common.Local(dl);
                if(!String.IsNullOrWhiteSpace(output))w.Output=Common.Local(output);
                foreach(var e in root.Elements("account")){
                    string name=(string)e.Attribute("name");
                    if(Common.IsReasonable(name)){
                        string shop=Common.AddShop(name,(string)e.Attribute("alias"));
                        Markets.Load(shop,(string)e.Attribute("site"));
                        ShopMap.Load(shop,(string)e.Element("matches"));
                        ShopMap.SetStyle(shop,(string)e.Attribute("space"));
                        string location=(string)e.Attribute("folder");
                        if(!String.IsNullOrWhiteSpace(location))Common.Locations[shop]=Common.Local(location);
                    }
                }
            }else{
                string seed=Path.Combine(seedFolder??Common.Base,"我的店铺.txt");
                if(File.Exists(seed)){
                    foreach(var s in File.ReadAllLines(seed,Encoding.UTF8)){
                        var pair=s.Split('|');
                        if(Common.IsReasonable(pair[0]))Common.AddShop(pair[0],pair.Length>1?pair[1]:null);
                    }
                }
            }
        }catch{}
        return w;
    }
    internal void Save(){
        WriteSettings(Common.Names,Common.Locations,Selection);
    }
    // Write the complete draft to disk before replacing the live shop list.
    // A sharing violation, a full disk or a denied path must leave the editor intact.
    internal void WriteSettings(IDictionary<string,string> names,IDictionary<string,string> paths,string[] selected){
        Directory.CreateDirectory(Path.GetDirectoryName(TargetFile));
        var xml=new XElement("options",new XElement("downloads",Downloads),new XElement("output",Output));
        xml.SetAttributeValue("backgroundFirst",BackgroundFirst?"on":"off");
        xml.SetAttributeValue("showOnFinish",ShowOnFinish?"on":"off");
        xml.SetAttributeValue("reportTypes",PreferredReports);
        if(selected!=null)xml.SetAttributeValue("selection","saved");
        foreach(string name in names.Keys){
            var e=new XElement("account",new XAttribute("name",name),new XAttribute("alias",names[name]));
            if(selected!=null&&selected.Contains(name))e.SetAttributeValue("picked","yes");
            string location;
            if(paths.TryGetValue(name,out location))e.SetAttributeValue("folder",location);
            e.SetAttributeValue("space",ShopMap.Style(name));
            string site=Markets.Expected(name);
            if(site!="")e.SetAttributeValue("site",site);
            string codes=ShopMap.Save(name);
            if(codes!="")e.Add(new XElement("matches",codes));
            xml.Add(e);
        }
        string temp=TargetFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                xml.Save(stream);stream.Flush(true);
            }
            if(File.Exists(TargetFile))File.Replace(temp,TargetFile,null);
            else File.Move(temp,TargetFile);
        }finally{if(File.Exists(temp))try{File.Delete(temp);}catch{}}
    }
}
internal static class RunLock {
    internal static void Execute(Action action){
        bool held=false;
        using(var m=new Mutex(false,@"Local\MYShopOriginals_2026_Export")){
            try{
                try{held=m.WaitOne(0);}catch(AbandonedMutexException){held=true;}
                if(!held)throw new Issue("已有一个导出任务在运行，请等它完成。");
                action();
            }finally{if(held)m.ReleaseMutex();}
        }
    }
}
internal static class Entry {
    [STAThread]
    public static int Main(string[] args) {
        var culture=(CultureInfo)CultureInfo.GetCultureInfo("zh-CN").Clone();
        culture.DateTimeFormat.ShortDatePattern="yyyy-MM-dd";
        Thread.CurrentThread.CurrentCulture=culture;Thread.CurrentThread.CurrentUICulture=culture;
        CultureInfo.DefaultThreadCurrentCulture=culture;CultureInfo.DefaultThreadCurrentUICulture=culture;
        if(args.Length>0) {
            try{Console.OutputEncoding=new UTF8Encoding(false);}catch{}
            int code=1;
            var worker=new Thread(new ThreadStart(delegate(){
                try{code=Command(args);}
                catch(Exception e){Console.Error.WriteLine("未完成　"+Common.Nice(e));code=2;}
            }));
            worker.SetApartmentState(ApartmentState.MTA);worker.Start();worker.Join();return code;
        }
        try{
            var app=new Application();
            var ui=new PanelController(Prefs.Load(true));
            ui.EnableCleanupChecks();
            return app.Run(ui.Ui);
        }catch(Exception e){
            MessageBox.Show("无法打开下载助手。\n"+e.GetBaseException().Message,"店铺广告下载",MessageBoxButton.OK,MessageBoxImage.Warning);return 3;
        }
    }
    internal static bool CloseOption(string[] args){
        if(!args.Contains("--close-opened"))return false;
        if(args.Length==0||(args[0]!="--export"&&args[0]!="--export-selected")||args.Count(a=>a=="--close-opened")!=1)
            throw new Issue("--close-opened 只能在下载时指定一次。");
        string value=WithArg(args,"--close-opened","no");
        if(value=="yes")return true;
        if(value=="no")return false;
        throw new Issue("--close-opened 请填写 yes 或 no。");
    }
    internal static string WithArg(string[] args,string key,string fallback){
        int i=Array.IndexOf(args,key);
        if(i<0)return fallback;
        if(i+1==args.Length || args[i+1].StartsWith("--"))throw new Issue(key+" 缺少参数。");
        return args[i+1];
    }
    internal static string[] Choose(string[] a, IEnumerable<string> defaults){
        string[] wanted=a.Select((v,i)=>new {v,i}).Where(p=>p.v=="--shop").Select(p=>{
            if(p.i+1>=a.Length||a[p.i+1].StartsWith("--"))throw new Issue("请填写完整的广告账户名。");
            return a[p.i+1];
        }).ToArray();
        if(wanted.Length>0)return wanted.Select(s=>Common.AddShop(s)).Distinct().ToArray();
        return defaults.Select(s=>Common.AddShop(s)).Distinct().ToArray();
    }
    internal static string[] SavedChoice(Prefs pref,string[] args){
        if(args.Contains("--shop"))throw new Issue("使用上次勾选时不能再指定 --shop。");
        if(pref.Selection==null||pref.Selection.Length==0)
            throw new Issue("还没有保存勾选的店铺。请先在下载助手中勾选，或用 --export --shop 明确指定。");
        return pref.Selection.Distinct().ToArray();
    }
    static int Command(string[] args) {
        string cmd=args[0];
        if(cmd=="--version"){
            Console.WriteLine("ShopExport "+typeof(Entry).Assembly.GetName().Version.ToString(3));
#if NETCOREAPP
            Console.WriteLine(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription+" / "+
                System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture+" / win-x64");
#else
            Console.WriteLine(".NET Framework / "+(Environment.Is64BitProcess?"x64":"x86"));
#endif
            return 0;
        }
        if(new[]{"--help","-h","/?"}.Contains(cmd)) {
            Console.WriteLine("店铺广告下载  |  Windows 本机工具");
            Console.WriteLine("--client                   获取紫鸟账号列表中的TikTok Shop 店名与启动状态");
            Console.WriteLine("--scan                     查找已打开的店铺和可启动的紫鸟账号");
            Console.WriteLine("--open --shop 完整广告账户名       只打开这一家的广告页");
            Console.WriteLine("--date-only --shop 完整广告账户名 --from yyyy-MM-dd --to yyyy-MM-dd");
            Console.WriteLine("--prepare --shop 完整广告账户名 --date yyyy-MM-dd --report both   核对报表与分组，不提交下载");
            Console.WriteLine("--check 原件.zip            只校验，不改写任何文件");
            Console.WriteLine("--pack 原件.zip --out 目录   按店铺和日期核验并另存原件包");
            Console.WriteLine("--export --shop 完整广告账户名 [--shop 另一家] [--date yyyy-MM-dd]");
            Console.WriteLine("--export-selected          下载上次在本机勾选的店铺，可选 --date 和 --report");
            Console.WriteLine("--report campaign | creative | both | product | campaign,product | creative,product | all    默认 both 为广告与视频，product 为商品数据分析");
            Console.WriteLine("--close-opened yes | no    校验并保存后关闭本次新开的店铺窗口，默认 no");
            Console.WriteLine("--resume --shop 完整广告账户名 --date yyyy-MM-dd  接续同店未保存报表");
            Console.WriteLine("多日选择 --from yyyy-MM-dd --to yyyy-MM-dd，目录用 --downloads 和 --out");
            return 0;
        }
        bool closeNew=CloseOption(args);
        if(cmd=="--client"){Launcher.Diagnose(Console.WriteLine);return 0;}
        if(cmd=="--windows"){
            Prefs.Load(true);
            foreach(var hwnd in Desktop.Windows()){
                try{foreach(var message in Desktop.WindowReport(hwnd))Console.WriteLine(message);}
                catch(Exception e){if(!Desktop.MayRead(e))throw;Console.WriteLine("有窗口暂时不可读取。");}
            }
            return 0;
        }
        if(cmd=="--open"){
            if(args.Length!=3||args[1]!="--shop")throw new Issue("请明确指定一个广告账户。");
            Prefs.Load(true);
            var account=Common.AddShop(args[2]);
            RunLock.Execute(delegate{
                Launcher.Accounts(CancellationToken.None);
                Markets.Check(account,"");
                var targets=Desktop.Pages().Where(t=>t.Shop==account).ToList();
                if(targets.Count==0)targets.Add(Launcher.Ensure(account,CancellationToken.None,Console.WriteLine));
                if(targets.Count!=1)throw new Issue("没有唯一可用的目标店铺窗口。");
                Desktop.OpenAds(targets[0],CancellationToken.None,Console.WriteLine);
                var view=Page.Read(targets[0].Window);
                if(view==null||view.Shop!=account||!view.ProductView)throw new Issue("未能核对广告页面。");
                Flow.CheckSite(view,account);
                Console.WriteLine("已就绪  "+view.Shop+"  "+Flow.Describe(view));
            });
            return 0;
        }
        bool savedChoice=cmd=="--export-selected";
        if(savedChoice)cmd="--export";
        bool dateOnly=cmd=="--date-only",prepareOnly=cmd=="--prepare";
        bool resume=cmd=="--resume";
        if(resume||dateOnly||prepareOnly)cmd="--export";
        bool fromFiles=cmd=="--check"||cmd=="--pack";
        if(!fromFiles && cmd!="--export" && cmd!="--scan" && cmd!="--diagnose")throw new Issue("请使用 --help 查看命令。");
        int first=fromFiles?2:1;
        for(int i=first;i<args.Length;i+=2){
            if(!new[]{"--from","--to","--date","--downloads","--out","--shop","--report","--close-opened"}.Contains(args[i])||i+1>=args.Length||args[i+1].StartsWith("--"))
                throw new Issue("请检查参数 "+args[i]+"。");
        }
        if(args.Count(v=>v=="--report")>1)throw new Issue("--report 只能指定一次。");
        int reports=Request.ReportOption(WithArg(args,"--report","both"));
        var pref=Prefs.Load(!fromFiles);
        if(cmd=="--scan"||cmd=="--diagnose"){
            var pages=Desktop.Pages();
            string[] roster=cmd=="--scan"?Launcher.Accounts(CancellationToken.None):new string[0];
            string[] matches=Choose(args,pages.Select(p=>p.Shop).Concat(roster));
            foreach(var pg in pages.Where(p=>matches.Contains(p.Shop))){
                if(cmd=="--diagnose")foreach(var line in pg.Describe())Console.WriteLine(line);
                else Console.WriteLine(pg.Shop+"　"+Markets.Caption(pg.Shop)+"　"+Flow.Describe(pg));
            }
            int extra=0;
            foreach(var account in matches.Where(s=>pages.All(p=>!Launcher.Same(s,p.Shop)))){
                int n=roster.Count(r=>Launcher.Same(account,r));if(n==0)continue;
                Console.WriteLine(account+"　"+Markets.Caption(account)+"　"+(n==1?"已在账号列表":"同名需核对"));extra++;
            }
            if(extra==0&&!pages.Any(t=>matches.Contains(t.Shop))){Console.WriteLine("未识别到店铺。请将紫鸟停在「账号」或打开 TikTok Shop 店铺广告页。");return 4;}
            return 0;
        }
        var names=new List<string>();
        string input=null;
        if(fromFiles){
            input=WithArg(args,cmd,null);
            if(args.Contains("--shop"))Choose(args,new string[0]);
            names=Reader.Filenames(new[]{input},reports).Where(n=>Common.RawKind(n)<0||(reports & (1<<Common.RawKind(n)))!=0).ToList();
            if(names.Count==0)throw new Issue("没有找到符合所选报表类型的 Excel 原件。");
        }
        string[] shops=savedChoice?SavedChoice(pref,args):Choose(args,names.Select(Common.FileShop).Where(s=>s!=null).ToArray());
        if(shops.Length==0)throw new Issue("请用 --shop 明确指定要处理的广告账户。");
        var day=Common.Today.AddDays(-1);
        var dates=fromFiles?Common.FileDates(names.First()):new List<DateTime>{day,day};
        string single=WithArg(args,"--date",null);
        if(single!=null && (args.Contains("--from")||args.Contains("--to")))throw new Issue("指定单日或区间其中一种即可。");
        if(args.Contains("--from")!=args.Contains("--to"))throw new Issue("需同时填写 --from 和 --to。");
        if(fromFiles && single==null && !args.Contains("--from") && names.Any(s=>!Common.FileDates(s).SequenceEqual(dates)))
            throw new Issue("原件含多个日期区间。请用 --from 和 --to 选定一个区间。");
        string from=single??WithArg(args,"--from",Common.Show(dates[0])), to=single??WithArg(args,"--to",Common.Show(dates[1]));
        var req=new Request(shops,Common.ParseDay(from),Common.ParseDay(to),
            WithArg(args,"--downloads",pref.Downloads),WithArg(args,"--out",pref.Output),reports);
        req.OverrideDownloads=args.Contains("--downloads");
        if(resume&&req.Wants(ProductFile.Kind))throw new Issue("已有的商品保存框请手动核对后整理原件。");
        if(resume && shops.Length!=1)throw new Issue("接续上次未保存的下载时，只能明确指定一个广告账户。");
        req.ResumeSave=resume;req.PlainFolder=!fromFiles;
        var batch=new Batch(req,Console.WriteLine,null);
        if(fromFiles){
            foreach(var f in Reader.Open(new[]{input},req,Console.WriteLine,shops.Length==1&&args.Contains("--shop")?shops[0]:null))batch.Add(f);
        }else{
            var cts=new CancellationTokenSource();
            try{Console.CancelKeyPress+=delegate(object sender,ConsoleCancelEventArgs ev){ev.Cancel=true;cts.Cancel();};}catch{}
            Launcher.Accounts(cts.Token);
            var flow=new Flow(batch,cts.Token,delegate(string shop,string state){Console.WriteLine(shop+"　"+state);},null);
            if(dateOnly){RunLock.Execute(flow.DateOnly);return 0;}
            if(prepareOnly){RunLock.Execute(flow.PrepareOnly);return 0;}
            flow.CloseNewStores=closeNew;
            var saved=flow.ExportAndSave();
            Console.WriteLine("压缩包　"+saved);
            return 0;
        }
        if(cmd=="--check"){
            batch.Validate();
            Console.WriteLine("校验通过　"+req.Period+"　"+batch.Items.Count+" 份原件");
        }else{
            string result=batch.Save();
            Console.WriteLine("压缩包　"+result);
        }
        return 0;
    }
}
}
