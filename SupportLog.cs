// A shareable trace is built from typed events, never from the UI transcript.
// Keep only the most recent task. Never persist names, paths, arbitrary strings,
// exception messages, account numbers, or content from a web page.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MyShop {
internal enum EventCode {
    定位码,开始下载,整理已有原表,补齐缺失表格,开启完成后关店,按天广告计划,汇总视频素材,广告和视频,报表日期,
    处理所选店铺,重新检查店铺窗口,在紫鸟中查找店铺,正在展开紫鸟账号页,正在核对紫鸟窗口状态,
    正在刷新紫鸟账号列表,重新读取紫鸟账号列表,启动店铺,等待紫鸟更新启动按钮,正在重新核对店铺和启动按钮,
    等待商家中心,已找到店铺窗口,等待商家中心登录,打开商家中心,展开报表并重新核对,核对需要处理的页面提示,
    只读推广提示已保留,展开营销菜单,等待店铺广告入口加载,选中已有广告页,打开店铺广告,加载商品广告报表,等待初次加载完成,
    已核对广告页,设置列表日期,重新核对日期,准备广告计划,准备创意素材,切换至广告计划,切换至创意素材,
    重试切换,重新打开导出菜单,已提交导出,等待广告计划文件,等待创意素材文件,保存广告计划,保存创意素材,核对导出失败记录,
    重试广告计划,重试创意素材,请求下载已生成的报表,广告原件已校验,视频原件已校验,核对关店条件,已关闭店铺,已保留店铺,
    等你确认,已处理继续,跳过这家,稍后自动复查,正在打包,校验通过并打包,已停止,尚未完成,待补广告,待补视频,部分文件已收到,
    登录或验证,协议或授权,编辑或表单,需要人工确认,界面尚未就绪,站点不一致,广告账户不符,账号已停用,同名店铺,
    紫鸟启动超时,紫鸟列表未更新,未找到账号列表,店铺窗口变化,广告入口不可用,广告页面未就绪,报表切换失败,
    日期未确认,表头或报表不符,菜单未就绪,导出分组错误,后台无法导出,未确认提交,另存为待处理,未收到文件,多份文件冲突,下载目录不可用,
    文件校验失败,保存结果待核对,打包失败,文件读写异常,无写入权限,操作超时,界面更新中,其他错误,获取店铺失败,未识别到账号,已读取账号,
    识别到只读提示,入口缺失或不唯一,入口不可调用,出现提醒或警告,
    后台优先已开启,后台优先已关闭,等键盘和鼠标空闲后继续,继续核对店铺和报表,待人工处理先继续其他店,已检测到另存为,已确认保存,
    正在后台核对报表,已在最小化状态核对菜单,后台读取未就绪,后台展开报表,店铺窗口进入前台,保存窗口进入前台,后台展开账号列表,已保留原窗口,已调用导出等待回执,正在生成相同报表,
    等键盘空闲后继续,键盘等待不可用,
    从商品分析页进入,从数据概览页进入,从订单列表进入,从商品列表进入,从商家中心进入,从本店首页重新进入,已回到本店首页,
    正在核对广告链接,正在核对折叠菜单,本店首页未就绪,广告链接不可用,营销菜单未出现广告入口,营销菜单不可用,
    按商品全部渠道,广告和商品,视频和商品,广告视频和商品,进入商品数据分析,选择按商品,核对全部渠道,设置商品日期,核对商品日期,
    已核对商品页面,已提交商品导出,等待商品文件,保存商品原表,核对商品原件,商品原件已校验,待补商品,商品入口未就绪,商品日期未确认,商品原件待核对
}
internal sealed class SupportLog {
    const int Max=1000;
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly string Version=typeof(SupportLog).Assembly.GetName().Version.ToString(3);
    sealed class Record {
        internal DateTime At;
        internal EventCode Event;
        internal int Shop,A,B;
        internal string Encode(){
            return String.Format(Inv,"{0:yyyyMMddHHmmssfff}|{1}|{2}|{3}|{4}",At,Event,Shop,A,B);
        }
        internal static Record Read(string line){
            var v=line.Split('|');
            var e=new Record();
            if(v.Length!=5||!DateTime.TryParseExact(v[0],"yyyyMMddHHmmssfff",Inv,DateTimeStyles.None,out e.At)||
               !Exact(v[1],out e.Event)||!Number(v[2],out e.Shop)||!Number(v[3],out e.A)||!Number(v[4],out e.B))return null;
            if(e.Event==EventCode.报表日期){
                DateTime d;
                if(!DateTime.TryParseExact(v[3],"yyyyMMdd",Inv,DateTimeStyles.None,out d)||
                   !DateTime.TryParseExact(v[4],"yyyyMMdd",Inv,DateTimeStyles.None,out d))return null;
            }else if(e.A>99999||e.B>99999)return null;
            return e.Shop<=9999?e:null;
        }
        static bool Number(string v,out int x){return Int32.TryParse(v,NumberStyles.None,Inv,out x)&&x>=0;}
        internal string Display(){
            string who=Shop==0?"任务":("店铺 "+Shop.ToString("D2",Inv));
            string note=Event.ToString();
            if(Event==EventCode.定位码)note+="  M"+A.ToString(Inv)+"-"+B.ToString("0000",Inv);
            else if(Event==EventCode.报表日期)note+="  "+Day(A)+" 至 "+Day(B);
            else if(Event==EventCode.开始下载||Event==EventCode.整理已有原表||Event==EventCode.补齐缺失表格)note+="  "+A+" 家  目标 "+B+" 份";
            else if(Event==EventCode.重试广告计划||Event==EventCode.重试创意素材||Event==EventCode.重试切换)note+="  第 "+A+" 次";
            else if(Event==EventCode.尚未完成||Event==EventCode.校验通过并打包||Event==EventCode.已停止||Event==EventCode.部分文件已收到)
                note+="  已校验 "+A+" / "+B+" 份";
            else if(Event==EventCode.出现提醒或警告)note+="  "+A+" 项";
            else if(Event==EventCode.已确认保存)note+="  检测到保存框至调用保存约 "+A+" 毫秒";
            return At.ToString("MM-dd HH:mm:ss.fff",Inv)+"  "+who+"  "+note;
        }
    }
    static string Day(int d){return DateTime.ParseExact(d.ToString(Inv),"yyyyMMdd",Inv).ToString("yyyy-MM-dd",Inv);}
    static int Day(DateTime d){return Int32.Parse(d.ToString("yyyyMMdd",Inv),Inv);}
    static bool Exact(string text,out EventCode e){
        return Enum.TryParse<EventCode>(text,out e)&&Enum.IsDefined(typeof(EventCode),e)&&e.ToString()==text;
    }
    readonly string cache;
    readonly List<Record> records=new List<Record>();
    string[] shops=new string[0];
    bool trimmed,writeFailed,active;
    int roster=-1,windows;
    DateTime scanAt;
    EventCode scanState;
    internal SupportLog(string settings){
        if(!String.IsNullOrWhiteSpace(settings))cache=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settings)),"latest-task-v1.log");
    }
    internal void Scan(int found,int pages,bool failed=false){
        scanAt=DateTime.Now;roster=Math.Max(0,found);windows=Math.Max(0,pages);
        scanState=failed?EventCode.获取店铺失败:found==0?EventCode.未识别到账号:EventCode.已读取账号;
    }
    internal void Start(Request req,bool importing,bool resume,bool close,bool append=false){
        if((!append&&!resume)||!active){records.Clear();trimmed=false;writeFailed=false;}
        active=true;shops=req.Shops.ToArray();
        Add(importing?EventCode.整理已有原表:resume?EventCode.补齐缺失表格:EventCode.开始下载,null,shops.Length,req.Keys.Length);
        Add(EventCode.报表日期,null,Day(req.Start),Day(req.End));
        Add(new[]{EventCode.其他错误,EventCode.按天广告计划,EventCode.汇总视频素材,EventCode.广告和视频,
            EventCode.按商品全部渠道,EventCode.广告和商品,EventCode.视频和商品,EventCode.广告视频和商品}[req.Reports]);
        if(close)Add(EventCode.开启完成后关店);
    }
    internal void Add(EventCode e,string shop=null,int a=0,int b=0){
        if(!active)return;
        var item=new Record{At=DateTime.Now,Event=e,Shop=shop==null?0:Array.IndexOf(shops,shop)+1,A=a,B=b};
        if(records.Count>=Max){records.RemoveAt(4);trimmed=true;}
        records.Add(item);Persist();
    }
    internal void Phase(string shop,string phase){
        // Only exact phase names or controlled retry counts reach the trace.
        EventCode code;
        if(phase=="保留首页提示，直接进入店铺广告")code=EventCode.只读推广提示已保留;
        else if(phase=="已完成 · 已关闭")code=EventCode.已关闭店铺;
        else if(phase=="已完成 · 保留窗口")code=EventCode.已保留店铺;
        else if(phase=="已重新核对，启动店铺")code=EventCode.启动店铺;
        else if(phase=="紫鸟正在启动，等待店铺窗口")code=EventCode.等待商家中心;
        else if(phase=="原窗口刚刚关闭，重新检查启动状态")code=EventCode.重新检查店铺窗口;
        else if(!Exact(phase,out code)){
            foreach(string prefix in new[]{"重试广告计划","重试创意素材","重试切换"})
                for(int i=1;i<=2;i++)if(phase==prefix+" "+i+"/2"&&Exact(prefix,out code)){Add(code,shop,i);return;}
            return;
        }
        if(code!=EventCode.报表日期)Add(code,shop);
    }
    // Only assign codes to this program's known source files. A stack frame,
    // exception message or local compiler path is never included in the output.
    static int Module(Exception error){
        try{
            var frames=new System.Diagnostics.StackTrace(error,false).GetFrames();
            if(frames!=null)foreach(var frame in frames){
                var m=frame.GetMethod();
                var t=m==null?null:m.DeclaringType;
                if(t==null||t.Assembly!=typeof(SupportLog).Assembly)continue;
                while(t.DeclaringType!=null)t=t.DeclaringType;
                if(t==typeof(ProductPortal)||t==typeof(ProductScreen)||t==typeof(ProductRoute)||t==typeof(ProductCalendar))return 10;
                if(t==typeof(Flow)&&m.Name.Contains("Product"))return 11;
                if(t==typeof(Desktop)||t==typeof(Page)||t==typeof(SidebarNotice))return 1;
                if(t==typeof(Launcher))return 2;
                if(t==typeof(Flow)||t==typeof(ExportTrail)||t==typeof(QuietMode)||t==typeof(QuietReport))return 3;
                if(t==typeof(Markets))return 4;
                if(t==typeof(SaveReportDialog)||t==typeof(Access))return 5;
                if(t==typeof(Batch)||t==typeof(ProductFile)||t==typeof(Reader)||t==typeof(Request)||t==typeof(Common)||t==typeof(FreshFiles))return 6;
                if(t==typeof(PanelController))return 7;
                if(t==typeof(Prefs)||t==typeof(RunLock))return 8;
                if(t==typeof(TemporaryDownload))return 9;
                return 0;
            }
        }catch(Exception){}
        return 0;
    }
    internal void Fault(Exception error,string shop=null){
        if(error==null||error is OperationCanceledException)return;
        int line=error is Issue?((Issue)error).Line:error is ShopLaunchTimeout?((ShopLaunchTimeout)error).Line:
                 error is ReportUnavailable?((ReportUnavailable)error).Line:0;
        Add(Failure(error),shop);
        if(line>0&&line<10000)Add(EventCode.定位码,shop,Module(error),line);
    }
    internal static EventCode Failure(Exception problem){
        if(problem is ShopDisabled)return EventCode.账号已停用;
        if(problem is ShopLaunchTimeout)return ((ShopLaunchTimeout)problem).Stale?EventCode.紫鸟列表未更新:EventCode.紫鸟启动超时;
        if(problem is UnauthorizedAccessException)return EventCode.无写入权限;
        if(problem is DirectoryNotFoundException)return EventCode.下载目录不可用;
        if(problem is InvalidDataException)return EventCode.文件校验失败;
        if(problem is IOException)return EventCode.文件读写异常;
        if(problem is TimeoutException)return EventCode.操作超时;
        if(problem is OperationCanceledException)return EventCode.已停止;
        if(problem is Issue||problem is ReportUnavailable)return Reason(problem.Message);
        return Desktop.MayRead(problem)?EventCode.界面更新中:EventCode.其他错误;
    }
    internal static EventCode Reason(string hint){
        string m=hint??"";
        if(m.Contains("相同日期和类型的报表仍在生成"))return EventCode.正在生成相同报表;
        if(m.Contains("协议或授权"))return EventCode.协议或授权;
        if(m.Contains("编辑或表单"))return EventCode.编辑或表单;
        if(m.Contains("同名"))return EventCode.同名店铺;
        if(m.Contains("站点")||m.Contains("国家"))return EventCode.站点不一致;
        if(m.Contains("广告账户")||m.Contains("账号已改变"))return EventCode.广告账户不符;
        if(m.Contains("账号列表")||m.Contains("紫鸟主程序"))return EventCode.未找到账号列表;
        if(m.Contains("未收到"))return EventCode.未收到文件;
        if(m.Contains("另存为"))return EventCode.另存为待处理;
        if(m.Contains("商品原表")||m.Contains("商品表的")||m.Contains("商品数据表头")||m.Contains("商品数据分析日期"))return EventCode.商品原件待核对;
        if(m.Contains("商品日期")||m.Contains("商品日历"))return EventCode.商品日期未确认;
        if(m.Contains("商品数据分析")||m.Contains("按商品")||m.Contains("商品分析页"))return EventCode.商品入口未就绪;
        if(m.Contains("广告入口")||m.Contains("广告页未打开")||m.Contains("营销菜单"))return EventCode.广告入口不可用;
        if(m.Contains("未就绪")||m.Contains("表格还在加载"))return EventCode.广告页面未就绪;
        if(m.Contains("无法导出"))return EventCode.后台无法导出;
        if(m.Contains("切换报表")||m.Contains("未能切换"))return EventCode.报表切换失败;
        if(m.Contains("导出菜单")||m.Contains("报表菜单"))return EventCode.菜单未就绪;
        if(m.Contains("分组"))return EventCode.导出分组错误;
        if(m.Contains("下载位置")||m.Contains("下载目录不存在"))return EventCode.下载目录不可用;
        if(m.Contains("没有找到新")||m.Contains("新文件"))return EventCode.未收到文件;
        if(m.Contains("表头")||m.Contains("商品 GMV")||m.Contains("直播报表"))return EventCode.表头或报表不符;
        if(m.Contains("日期")||m.Contains("区间")||m.Contains("右上角设为"))return EventCode.日期未确认;
        if(m.Contains("登录")||m.Contains("验证"))return EventCode.登录或验证;
        if(m.Contains("弹窗")||m.Contains("需要你处理"))return EventCode.需要人工确认;
        if(m.Contains("窗口")||m.Contains("页面已经变化"))return EventCode.店铺窗口变化;
        if(m.Contains("导出")||m.Contains("提交"))return EventCode.未确认提交;
        if(m.Contains("多份")||m.Contains("两份内容"))return EventCode.多份文件冲突;
        if(m.Contains("ZIP")||m.Contains("打包"))return EventCode.打包失败;
        if(m.Contains("校验")||m.Contains("原件")||m.Contains("文件"))return EventCode.文件校验失败;
        return EventCode.其他错误;
    }
    internal void End(Batch batch,EventCode state){
        if(batch==null||!active)return;
        for(int i=0;i<shops.Length;i++)foreach(int k in batch.Query.Kinds)
            if(!batch.Has(shops[i],k))Add(k==0?EventCode.待补广告:k==1?EventCode.待补视频:EventCode.待补商品,shops[i]);
        if(batch.Warnings.Count>0)Add(EventCode.出现提醒或警告,null,batch.Warnings.Count);
        Add(state,null,batch.Items.Count,batch.Query.Keys.Length);
    }
    // A failed local checkpoint must never interrupt the requested exports.
    void Persist(){
        if(cache==null||writeFailed)return;
        string temp=cache+"."+Guid.NewGuid().ToString("N")+".new";
        bool created=false;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(cache));
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                using(var w=new StreamWriter(stream,Encoding.UTF8)){
                    w.WriteLine("Trace1|"+Version+"|"+(trimmed?"1":"0"));
                    foreach(var e in records)w.WriteLine(e.Encode());
                }
            }
            if(File.Exists(cache))File.Replace(temp,cache,null);
            else File.Move(temp,cache);
            created=false;
        }catch(Exception){writeFailed=true;}
        finally{if(created)try{File.Delete(temp);}catch{}}
    }
    List<Record> Prior(out string version,out bool cut){
        version=Version;cut=false;
        try{
            if(cache==null||!File.Exists(cache))return null;
            var f=new FileInfo(cache);
            if(f.Length>180000||(f.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            var lines=File.ReadAllLines(cache,Encoding.UTF8);
            if(lines.Length<2||lines.Length>Max+1)return null;
            var v=lines[0].Split('|');
            System.Version parsed;
            if(v.Length!=3||v[0]!="Trace1"||!System.Version.TryParse(v[1],out parsed)||
               parsed.Build<0||parsed.Revision>=0||parsed.Major>999||parsed.Minor>999||parsed.Build>999)return null;
            var prior=lines.Skip(1).Select(Record.Read).ToList();
            if(prior.Any(e=>e==null))return null;
            version=parsed.ToString(3);cut=v[2]=="1";return prior;
        }catch(Exception){return null;}
    }
    internal string Snapshot(){
        bool cut=trimmed;
        string ver=Version;
        var data=active?records:Prior(out ver,out cut);
        var b=new StringBuilder();
        b.AppendLine("店铺广告下载助手  ·  诊断日志  ·  "+Version);
        b.AppendLine("生成于 "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",Inv)+"  本机时间");
        b.AppendLine("店铺编号按任务勾选顺序排列。日志不含店名、路径、网页原文或报表内容。");
        if(roster>=0)b.AppendLine("本次获取  "+scanAt.ToString("MM-dd HH:mm:ss",Inv)+"  "+scanState+"  账号列表 "+roster+" 家  可识别页面 "+windows+" 个");
        if(data==null||data.Count==0)return b.AppendLine("没有可用的下载任务记录。").ToString();
        b.AppendLine();
        b.AppendLine((active?"本次任务":"上次任务")+"  "+data[0].At.ToString("yyyy-MM-dd",Inv)+"  版本 "+ver);
        if(cut)b.AppendLine("记录较长，仅保留开头和最近步骤。");
        if(writeFailed)b.AppendLine("上次本地写入失败，本次使用内存记录。");
        // A point-in-time sample only. The OS may raise a window between checks.
        // No names, window titles, other application identifiers or input data.
        if(data.Any(e=>e.Event==EventCode.后台优先已开启||e.Event==EventCode.后台优先已关闭||e.Event==EventCode.已确认保存)){
            var timed=data.Where(e=>e.Event==EventCode.已确认保存).Select(e=>e.A).ToList();
            b.AppendLine("窗口观察  "+(cut?"仅统计保留的步骤  ":"")+"最小化核对 "+data.Count(e=>e.Event==EventCode.已在最小化状态核对菜单)+
                " 次  后台展开报表 "+data.Count(e=>e.Event==EventCode.后台展开报表)+" 次  等待键盘空闲 "+data.Count(e=>e.Event==EventCode.等键盘空闲后继续)+" 次");
            int legacy=data.Count(e=>e.Event==EventCode.等键盘和鼠标空闲后继续);
            if(legacy>0)b.AppendLine("旧版等待键鼠空闲 "+legacy+" 次");
            b.AppendLine("前台抽样  观察到 "+data.Where(e=>e.Event==EventCode.店铺窗口进入前台&&e.Shop>0).Select(e=>e.Shop).Distinct().Count()+
                " 家店铺窗口进入前台，检测到保存框在前台 "+data.Count(e=>e.Event==EventCode.保存窗口进入前台)+" 次。短暂变化可能未采到。");
            if(timed.Count>0)b.AppendLine("已调用保存 "+timed.Count+" 次  从检测到保存框至调用保存，平均约 "+
                Math.Round(timed.Average()).ToString(Inv)+" 毫秒，最长 "+timed.Max()+" 毫秒。未测量窗口完整可见时间。");
            b.AppendLine();
        }
        foreach(var e in data)b.AppendLine(e.Display());
        return b.ToString();
    }
    internal string Export(string folder,DateTime time) {
        string stem="店铺诊断日志_"+time.ToString("yyyyMMdd_HHmmss",Inv);
        var bytes=new UTF8Encoding(false).GetBytes(Snapshot());
        for(int i=0;i<100;i++){
            string path=Path.Combine(folder,stem+(i==0?"":"_"+(i+1))+".txt");
            FileStream stream;
            try{stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);}
            catch(IOException){if(File.Exists(path))continue;throw;}
            using(stream){
                var bom=Encoding.UTF8.GetPreamble();
                stream.Write(bom,0,bom.Length);
                stream.Write(bytes,0,bytes.Length);
            }
            return path;
        }
        throw new IOException("同名日志过多，请稍后再试。");
    }
}
}
