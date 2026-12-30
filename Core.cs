// Original files only. Excel contents are read from memory, never edited.
using System;
using System.IO;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32;

namespace MyShop {
internal sealed class Issue : Exception {
    internal readonly int Line;
    internal Issue(string text,[System.Runtime.CompilerServices.CallerLineNumber] int line=0) : base(text) {Line=line;}
}
internal static class Common {
#if NETCOREAPP
    // Chinese non-Unicode ZIP member names are still common in desktop exports.
    static Common(){Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);}
#endif
    internal const string Prefix = "Tiktok（马来本土）-";
    internal static readonly Dictionary<string,string> Names=new Dictionary<string,string>(StringComparer.Ordinal);
    internal static readonly Dictionary<string,string> Locations=new Dictionary<string,string>(StringComparer.Ordinal);
    internal static string[] Shops {get{return Names.Keys.ToArray();}}
    internal static string Match(string account) {
        string id=AccountKey(account);
        return Shops.FirstOrDefault(s=>AccountKey(s)==id);
    }
    internal static string AddShop(string account,string alias=null) {
        account=(account??"").Trim();
        if(!IsReasonable(account))throw new Issue("请填写广告页「主要账号」上方的完整广告账户名。");
        string other=Match(account);
        if(other==null) {other=account;Names.Add(account,"");}
        if(alias!=null)Names[other]=alias.Trim();
        return other;
    }
    internal static bool IsReasonable(string name) {
        return !String.IsNullOrWhiteSpace(name) && name.Length<=128 && name.IndexOfAny(new[]{'\r','\n','\t','|','\0'})<0
            && !name.Contains("://") && !new[]{"主要账号","广告计划列表","管理账号","概览","广告数据面板","商品 GMV Max","店铺广告","广告计划","总收入","成本"}.Contains(name.Trim())
            && !name.Contains("UTC+") && !name.Contains("UTC-") && name!="-" && !name.Contains("…");
    }
    internal static string Alias(string account) {
        string name;
        if(Names.TryGetValue(account,out name) && name.Length>0)return name;
        string reduced=Regex.Replace(account,@"^TikTok\s*[（(][^()（）]{1,18}(?:本土|本地|跨境|本土店|跨境店)[)）]\s*[-－]\s*","",RegexOptions.IgnoreCase);
        return String.IsNullOrWhiteSpace(reduced)?account:reduced;
    }
    internal static readonly string Base = AppDomain.CurrentDomain.BaseDirectory;
    internal static readonly string[] Types = { "广告计划", "创意素材", "商品数据分析" };
    internal static readonly string[] ShortTypes = { "广告", "视频", "商品" };
    internal static readonly string[] DisplayTypes = { "广告计划", "视频素材", "商品数据分析" };
    internal static readonly Regex Dates = new Regex(@"(?<![0-9])(?<y>20\d{2})\s*(?:年|[./-])\s*(?<m>\d{1,2})\s*(?:月|[./-])\s*(?<d>\d{1,2})\s*日?", RegexOptions.CultureInvariant);
    internal static DateTime Today { get { return DateTime.UtcNow.AddHours(8).Date; } }
    internal static string Show(DateTime d) { return d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture); }
    internal static string Clean(string text) { return Regex.Replace((text ?? "").Normalize(NormalizationForm.FormKC), @"[\u200b-\u200f\ufeff]","").Trim(); }
    internal static string AccountKey(string text) {return Regex.Replace(Clean(text),@"\s+"," ").ToLowerInvariant();}
    internal static string Flat(string text) { return Regex.Replace(Clean(text),@"\s+","").ToLowerInvariant(); }
    internal static string DefaultTitle(string name) {
        return String.Concat((name??"").Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c)).Trim(' ','.');
    }
    internal static string FileTitle(string shop) {
        string alias;
        string label=Names.TryGetValue(shop,out alias) && !String.IsNullOrWhiteSpace(alias)?alias:shop;
        string safe=DefaultTitle(label);
        if(String.IsNullOrWhiteSpace(safe))throw new Issue("请先在「设置店名」里填写保存名称。");
        return safe;
    }
    internal static int RawKind(string name) {
        string baseName=Path.GetFileName((name??"").Replace('/','\\'));
        if(ProductFile.IsNative(baseName))return ProductFile.Kind;
        var dates=Dates.Matches(baseName);
        if(dates.Count<2)return -1;
        string prefix=Flat(baseName.Substring(0,dates[dates.Count-2].Index)).TrimEnd('(','_','-',':','[','（').Replace("_","").Replace("-","");
        if(prefix=="productlist")return ProductFile.Kind;
        if(prefix=="creativedataforproductcampaigns")return 1;
        if(new[]{"productcampaigndata","productcampaign","商品广告计划数据","商品推广系列数据","广告计划数据","商品广告计划","商品gmvmax广告计划数据"}.Contains(prefix))return 0;
        if(new[]{"creativedata","creativesdata","creative","创意素材数据","创意数据","创意作品数据","商品创意素材数据"}.Contains(prefix))return 1;
        return -1;
    }
    internal static List<DateTime> FileDates(string name) {
        var days=GetDates(Path.GetFileName((name??"").Replace('/','\\')));
        return days.Skip(Math.Max(0,days.Count-2)).ToList();
    }
    internal static string Key(string shop, int kind) { return shop + " / " + Types[kind]; }
    internal static string DayLabel(DateTime d) { return d.ToString("M.dd", CultureInfo.InvariantCulture); }
    internal static string DefaultDownload() {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        try {
            string path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
                "{374DE290-123F-4565-9164-39C4925E467B}",null) as string;
            if (!String.IsNullOrWhiteSpace(path)) {
                path=Environment.ExpandEnvironmentVariables(path);
                if (!path.StartsWith(@"\\") && Directory.Exists(path)) return path;
            }
        } catch { }
        if (Directory.Exists(@"D:\下载")) return @"D:\下载";
        return Path.Combine(home, "Downloads");
    }
    internal static DateTime ParseDay(string s) {
        DateTime d;
        if (DateTime.TryParseExact(Clean(s),new[]{"yyyy-MM-dd","yyyy/M/d","yyyy-M-d","yyyy/M/d H:mm:ss","yyyy-MM-dd HH:mm:ss"},CultureInfo.InvariantCulture,DateTimeStyles.None,out d)) return d.Date;
        throw new Issue("请填写有效的日期，例如 2026-12-28。");
    }
    internal static List<DateTime> GetDates(string str) {
        var days = new List<DateTime>();
        foreach (Match m in Dates.Matches(Clean(str))) {
            try { days.Add(new DateTime(Int32.Parse(m.Groups["y"].Value),Int32.Parse(m.Groups["m"].Value),Int32.Parse(m.Groups["d"].Value))); }
            catch (ArgumentOutOfRangeException) {return new List<DateTime>();}
        }
        return days.Count==0?Portal.NamedDates(str):days;
    }
    internal static string FileShop(string name) {
        string normal = Path.GetFileName((name??"").Replace('/','\\'));
        var dates=Dates.Matches(normal);
        if(dates.Count<2){
            DateTime d;
            return ProductFile.NamedOwner(normal,out d);
        }
        if(RawKind(normal)>=0)return null;
        var key=normal.Substring(0,dates[dates.Count-2].Index).Trim();
        if(!IsReasonable(key))return null;
        var exact=Match(key);
        var matches=Shops.Where(s=>Flat(FileTitle(s))==Flat(key)||Flat(s)==Flat(key)).Distinct().ToArray();
        if(matches.Length>1)throw new Issue("店铺文件名重复，请在「设置店名」区分保存名称。");
        return exact??matches.FirstOrDefault()??key;
    }
    internal static string Digest(byte[] b) {
        using (var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").ToLowerInvariant();
    }
    internal static string Local(string path) {
        if (String.IsNullOrWhiteSpace(path)) throw new Issue("请选择本机目录。");
        string p=Path.GetFullPath(path.Trim().Trim('"'));
        if (p.StartsWith(@"\\")) throw new Issue("请使用本机文件夹。");
        return p;
    }
    internal static string Nice(Exception e) {
        if (e is OperationCanceledException) return "已停止，没有继续提交导出。";
        if (e is UnauthorizedAccessException) return "没有文件夹读写权限，请检查下载与保存目录。";
        if (e is InvalidDataException || e is XmlException) return "文件不是可读的原始 Excel，可能还未下载完整。";
        if (e is IOException) return "文件暂时不可读写，请检查路径、占用情况和剩余空间。";
        return e.Message;
    }
}
// Local, optional cross-check for anonymous exports. Stores no raw campaign IDs.
internal static class ShopMap {
    static readonly Dictionary<string,HashSet<string>> history=new Dictionary<string,HashSet<string>>();
    static readonly HashSet<string> secondSpace=new HashSet<string>();
    internal static string ReportName(string shop,int kind,string range){
        return Common.FileTitle(shop)+(secondSpace.Contains(Common.Key(shop,kind))?"  ":" ")+range+".xlsx";
    }
    internal static void SetStyle(string shop,string flag){
        for(int k=0;k<2;k++){
            string key=Common.Key(shop,k);
            if(flag!=null&&flag.Length==2&&flag[k]=='2')secondSpace.Add(key);else secondSpace.Remove(key);
        }
    }
    internal static string Style(string shop){
        return (secondSpace.Contains(Common.Key(shop,0))?"2":"1")+(secondSpace.Contains(Common.Key(shop,1))?"2":"1");
    }
    internal static bool Has {get{return Common.Shops.Any(s=>history.ContainsKey(s)&&history[s].Count>0);}}
    internal static string Fingerprint(string id) {return Common.Digest(Encoding.UTF8.GetBytes("MY-GMVMax-v1/"+id));}
    internal static IEnumerable<string> Codes(IEnumerable<string> ids) {
        return ids.Where(s=>s!=null && Regex.IsMatch(s,@"^[1-9][0-9]{9,24}$")).Distinct().Select(Fingerprint);
    }
    internal static void Load(string shop,string fingerprints) {
        if(!history.ContainsKey(shop))history[shop]=new HashSet<string>();
        if(String.IsNullOrWhiteSpace(fingerprints))return;
        foreach(string code in fingerprints.Split(new[]{' ','\r','\n','\t'},StringSplitOptions.RemoveEmptyEntries).Take(2000))
            if(Regex.IsMatch(code,@"^[0-9a-f]{64}$"))history[shop].Add(code);
    }
    internal static string Save(string shop) {
        return history.ContainsKey(shop)?String.Join(" ",history[shop].OrderBy(x=>x).Take(2000)):"";
    }
    internal static void Learn(Batch ok) {
        if(ok.Missing.Length>0||String.IsNullOrEmpty(ok.ResultPath))return;
        foreach(var s in ok.Query.Shops){
            var ids=ok.Items.Values.Where(v=>v.Shop==s).SelectMany(v=>v.Campaigns).Distinct();
            var codes=new HashSet<string>(Codes(ids).Take(2000));
            if(history.ContainsKey(s))foreach(var c in history[s]){if(codes.Count>=2000)break;codes.Add(c);}
            history[s]=codes;
            foreach(var f in ok.Items.Values.Where(v=>v.Shop==s && Common.RawKind(v.DownloadName)<0)){
                if(f.DownloadName.Contains("  "+ok.Query.Period))secondSpace.Add(f.Key);
                else secondSpace.Remove(f.Key);
            }
        }
    }
    internal static string Identify(IEnumerable<string> ids) {
        if(!Has)return null;
        var set=new HashSet<string>(Codes(ids));
        var hits=Common.Shops.Where(s=>history.ContainsKey(s)&&history[s].Overlaps(set)).ToList();
        if(hits.Count>1)throw new Issue("这份表里的计划编号分别匹配到多家店，已暂停。请核对原件和店名。");
        return hits.FirstOrDefault();
    }
    internal static void ForgetMissing(){
        Markets.ForgetMissing();
        foreach(var key in history.Keys.Where(n=>!Common.Names.ContainsKey(n)).ToArray()){
            history.Remove(key);SetStyle(key,null);
        }
    }
}
internal sealed class Request {
    internal string[] Shops;
    internal readonly int Reports;
    internal bool Wants(int k){return (k>=0 && k<Common.Types.Length) && (Reports & (1<<k))!=0;}
    internal IEnumerable<int> Kinds {get{return Enumerable.Range(0,Common.Types.Length).Where(Wants);}}
    internal static int ReportOption(string s){
        switch((s??"").ToLowerInvariant()){
            case "both":return 3;
            case "campaign":return 1;
            case "creative":return 2;
            case "product":return 4;
            case "campaign,product":case "product,campaign":return 5;
            case "creative,product":case "product,creative":return 6;
            case "all":return 7;
            default:throw new Issue("请选择报表类型。--report 支持 campaign、creative、both、product、campaign,product、creative,product、all。");
        }
    }
    internal static string Label(DateTime first,DateTime last){
        if(first.Date>last.Date)throw new Issue("请核对报表的起止日期。");
        if(first.Date==last.Date)return Common.DayLabel(first);
        if(first.Year==last.Year)return Common.DayLabel(first)+"-"+Common.DayLabel(last);
        return first.ToString("yyyy.M.dd",CultureInfo.InvariantCulture)+"-"+last.ToString("yyyy.M.dd",CultureInfo.InvariantCulture);
    }
    internal static string Stem(DateTime first,DateTime last,int reports){
        string[] stems={"","广告"," 视频","广告视频","商品","广告商品","视频商品","广告视频商品"};
        if(reports<1||reports>=stems.Length)throw new Issue("请勾选要下载的报表。");
        return Label(first,last)+stems[reports];
    }
    internal string OutputStem(int reports){return Stem(Start,End,reports);}
    internal DateTime Start, End;
    internal string Downloads, Output;
    internal bool Assisted = false;
    internal bool OverrideDownloads = false;
    internal bool ResumeSave = false;
    internal bool PlainFolder = false;
    internal string Root(string shop) {
        string path;
        return !OverrideDownloads && Common.Locations.TryGetValue(shop,out path)?Common.Local(path):Downloads;
    }
    // ZiNiao may save under a dedicated account folder. Never recurse into unrelated directories.
    internal IEnumerable<string> SourceFolders(string shop) {
        string root=Root(shop);
        if(Directory.Exists(root))yield return root;
        if(!OverrideDownloads && Common.Locations.ContainsKey(shop))yield break;
        var parents=new List<string>{root,Path.Combine(root,"Super Browser"),Path.Combine(root,"SuperBrowser")};
        if(!OverrideDownloads && String.Equals(root,Common.DefaultDownload(),StringComparison.OrdinalIgnoreCase)){
            string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if(!String.IsNullOrWhiteSpace(desktop)&&!desktop.StartsWith(@"\\")&&Path.IsPathRooted(desktop)){
                parents.Add(Path.Combine(desktop,"Super Browser"));
                parents.Add(Path.Combine(desktop,"SuperBrowser"));
            }
        }
        foreach(var home in parents.Distinct(StringComparer.OrdinalIgnoreCase)) {
            foreach(var label in new[]{shop,Common.FileTitle(shop)}.Distinct(StringComparer.OrdinalIgnoreCase)) {
                if(label=="."||label==".."||label.Trim(' ','.')!=label||label.IndexOfAny(Path.GetInvalidFileNameChars())>=0)continue;
                string sub=Path.Combine(home,label);
                if(Directory.Exists(sub) && (new DirectoryInfo(sub).Attributes&FileAttributes.ReparsePoint)==0)yield return sub;
            }
        }
    }
    internal string Period { get {return Common.Show(Start)+" - "+Common.Show(End);} }
    internal bool SameRange(string name) {
        var d=Common.FileDates(name);
        return d.Count==2 && d[0]==Start && d[1]==End;
    }
    // Only a matching start date is available before a native product file
    // arrives. Batch.Add still requires both dates from the inspected workbook.
    internal bool CandidateName(string name,int kind){
        return kind==ProductFile.Kind?ProductFile.ForStart(name,Start):SameRange(name);
    }
    internal bool ImportRange(string name){
        DateTime first;
        if(ProductFile.IsNative(name))return ProductFile.ForStart(name,Start);
        return ProductFile.NamedOwner(name,out first)!=null?first==Start:SameRange(name);
    }
    internal bool Multiple {get{return (Reports&(Reports-1))!=0;}}
    internal Request(string[] shops, DateTime start, DateTime end, string downloads, string output, int reports=3) {
        if(reports<1||reports>7)throw new Issue("请至少勾选一类报表。");
        Reports=reports;
        if (shops==null || shops.Length==0 || shops.Any(x=>!Common.Shops.Contains(x)) || shops.Distinct().Count()!=shops.Length)
            throw new Issue("请勾选至少一家店，并检查是否重复。");
        if(shops.Select(Common.FileTitle).Select(Common.Flat).Distinct().Count()!=shops.Length || shops.Any(s=>shops.Any(t=>s!=t && Common.Flat(Common.FileTitle(s))==Common.Flat(t))))
            throw new Issue("有两家店的保存名称相同。请点「设置店名」，为它们设置不同的名字。");
        Shops=shops; Start=start.Date; End=end.Date;
        if(shops.Any(s=>Common.RawKind(Common.FileTitle(s)+" "+Period+".xlsx")>=0))throw new Issue("店名与后台导出标题相同。请在「设置店名」里换一个保存名称。");
        if (End<Start || End>Common.Today || Start.Year<2020) throw new Issue("请检查起止日期。结束日期不能早于开始日期或晚于今天。");
        Downloads=Common.Local(downloads); Output=Common.Local(output);
    }
    internal string[] Keys { get {return Shops.SelectMany(s=>Kinds.Select(k=>Common.Key(s,k))).ToArray();} }
}
internal sealed class Original {
    internal string Shop, Name, Hash, DownloadName;
    internal TemporaryDownload Temporary;
    internal int Kind, Count, Columns;
    internal string[] Headers;
    internal byte[] Bytes;
    internal int Zeros;
    internal bool CompleteNumbers=true;
    internal decimal Cost, Orders, Revenue;
    internal string Currency;
    internal HashSet<string> Campaigns = new HashSet<string>();
    internal string Key { get {return Common.Key(Shop,Kind);} }
    internal string Summary {
        get { return String.Format("{0}  ·  {1} 行 / {2} 列", Key, Count, Columns); }
    }
}
internal static partial class Reader {
    const int MB=1024*1024;
    const int MaxFile=48*MB;
    static readonly string[][] Must={
        new[]{"广告计划 ID","按天","广告计划名称","成本","净成本","SKU 订单数","总收入","ROI","货币"},
        new[]{"作品 ID","创意素材","推广系列ID","广告计划名称","SPU ID","商品名称","创意作品类型","成本","SKU 订单数","总收入","商品广告曝光数","商品广告点击数","货币"}
    };
    static readonly string[] CampaignStandard={"广告计划 ID","按天","广告计划名称","ROI 保护","shop_roi2_qcpx_spillover_shopping_value","当前预算","成本","净成本","增长投资","退款","退款广告费用","效果目标","日预算","成本（联盟）","SKU 订单数","平均下单成本","总收入","ROI","有效升级功能","货币"};
    static readonly string[] CreativeStandard={"作品 ID","创意素材","推广系列ID","广告计划名称","SPU ID","商品名称","TikTok 账号","创意作品类型","发布时间","成本","SKU 订单数","平均下单成本","总收入","ROI","商品广告曝光数","商品广告点击数","商品广告点击率","广告转化率","广告视频播放达 2 秒播放率","广告视频播放达 6 秒播放率","广告视频播放达 25% 播放率","广告视频播放达 50% 播放率","广告视频播放达 75% 播放率","广告视频完播率","授权类型","创意作品来源","探索二级状态","状态","成本（联盟）","货币"};
    internal static string HeaderDiff(Original f) {
        if(f.Kind==ProductFile.Kind)return ""; // grouped columns validated in ProductFile.Header
        var baseline=(f.Kind==1?CreativeStandard:CampaignStandard).ToList();
        var names=f.Headers.Select(h=>Portal.Header(h,f.Kind==1)).ToList();
        if(f.Kind==0 && (names.Contains("优惠券成本")||names.Contains("优惠券带来的收入")))baseline.InsertRange(4,new[]{"优惠券成本","优惠券带来的收入"});
        var missing=baseline.Where(k=>!names.Contains(Common.Flat(k))).ToList();
        var added=f.Headers.Where(k=>!baseline.Select(Common.Flat).Contains(Portal.Header(k,f.Kind==1))).ToList();
        var diff=new List<string>();
        if(missing.Count>0)diff.Add("较样本缺少「"+String.Join("、",missing)+"」");
        if(added.Count>0)diff.Add("较样本新增「"+String.Join("、",added)+"」");
        if(diff.Count==0 && !names.SequenceEqual(baseline.Select(Common.Flat)))diff.Add("列顺序与样本不同");
        return String.Join("，",diff);
    }
    static XmlReader Safe(ZipArchiveEntry ent) {
        if (ent.Length>200L*MB) throw new Issue("Excel 数据超过单次本地校验上限。");
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput=true, MaxCharactersInDocument=220L*MB };
        return XmlReader.Create(ent.Open(), settings);
    }
    static List<string> Strings(ZipArchive z) {
        var output=new List<string>();
        var e=z.GetEntry("xl/sharedStrings.xml");
        if(e==null) return output;
        using(var rd=Safe(e)) {
            while(!rd.EOF){
                if(rd.NodeType==XmlNodeType.Element && rd.LocalName=="si"){
                    var item=(XElement)XNode.ReadFrom(rd);
                    output.Add(String.Concat(item.Descendants().Where(x=>x.Name.LocalName=="t").Select(x=>x.Value)));
                } else rd.Read();
            }
        }
        return output;
    }
    static string[] Row(XElement r, List<string> shared) {
        var list = new List<string>();
        foreach (var cell in r.Elements().Where(e=>e.Name.LocalName=="c")) {
            int col=0;
            foreach(char c in (string)cell.Attribute("r")??"") {
                if(c<'A'||c>'Z')break;
                col=col*26+c-64;
                if(col>1024)throw new Issue("表格列数异常。");
            }
            if (col==0)col=list.Count+1;
            while(list.Count<col) list.Add("");
            var type=(string)cell.Attribute("t")??"";
            var val=cell.Elements().FirstOrDefault(t=>t.Name.LocalName=="v");
            string v=val==null?"":val.Value;
            int index;
            if(type=="s"){
                if(!Int32.TryParse(v,out index)||index<0||index>=shared.Count)throw new InvalidDataException();
                v=shared[index];
            }
            if(type=="inlineStr")v=String.Concat(cell.Descendants().Where(t=>t.Name.LocalName=="t").Select(t=>t.Value));
            list[col-1]=v.Trim();
        }
        while(list.Count>0 && list[list.Count-1]=="")list.RemoveAt(list.Count-1);
        return list.ToArray();
    }
    static string Value(string[] row,int col){return col>=0 && col<row.Length?row[col]:"";}
    static DateTime CellDate(string value) {
        double n;
        if (Double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out n) && n>40000 && n<90000) return DateTime.FromOADate(n).Date;
        var dates=Common.GetDates(value);
        if(dates.Count!=1)throw new Issue("广告计划的「按天」列有无法识别的日期。");
        return dates[0];
    }
    static decimal Number(string v, Original f) {
        decimal n;
        if(Decimal.TryParse(v,NumberStyles.Number | NumberStyles.AllowExponent,CultureInfo.InvariantCulture,out n))return n;
        f.CompleteNumbers=false;return 0;
    }
    internal static Original Inspect(byte[] bytes, string name, Request req,string sourceShop=null,bool autoIdentify=false) {
        name=Path.GetFileName(name.Replace('/','\\'));
        int rawKind=Common.RawKind(name);
        string shop=rawKind>=0?sourceShop:Common.FileShop(name);
        bool productNative=ProductFile.IsNative(name),productNamed=ProductFile.IsNamed(name);
        if(rawKind==ProductFile.Kind&&sourceShop==null)throw new Issue("商品表没有店名，请一次选择一家店的商品原件，确认归属后再整理。");
        bool looking=autoIdentify && rawKind>=0 && sourceShop==null;
        if(looking)shop=req.Shops[0]; // placeholder until campaign IDs have been matched
        if(shop==null || !req.Shops.Contains(shop)||(sourceShop!=null && sourceShop!=shop)) throw new Issue("无法为文件确定店铺，请只勾选对应的一家店。");
        if(!req.ImportRange(name))throw new Issue(shop+" 的文件名日期与所选区间不一致。");
        if(bytes.LongLength>MaxFile)throw new Issue(shop+" 的单表超过 48 MB。");
        var f=new Original { Bytes=bytes, Shop=shop, DownloadName=name, Name=rawKind<0&&!productNamed?name:ShopMap.ReportName(shop,productNamed?ProductFile.Kind:rawKind,req.Period), Hash=Common.Digest(bytes), Kind=-1 };
        using (var ms=new MemoryStream(bytes,false))
        using (var z=new ZipArchive(ms,ZipArchiveMode.Read)) {
            if(z.Entries.Count>4096 || z.Entries.Sum(x=>x.Length)>300L*MB || z.GetEntry("xl/workbook.xml")==null)
                throw new Issue(shop+" 的工作簿结构异常，已停止处理。");
            var sheets=z.Entries.Where(x=>Regex.IsMatch(x.FullName,@"^xl/worksheets/sheet\d+\.xml$")).ToList();
            if(sheets.Count!=1)throw new Issue(shop+" 的文件应为后台直接下载的单工作表。");
            var shared=Strings(z);
            int day=-1,cid=-1,cost=-1,orders=-1,revenue=-1,cur=-1;
            bool grouped=false;
            var productIds=new HashSet<string>();
            using(var reader=Safe(sheets[0])) {
                while(!reader.EOF) {
                    if(reader.NodeType!=XmlNodeType.Element || reader.LocalName!="row"){reader.Read();continue;}
                    var row=Row((XElement)XNode.ReadFrom(reader),shared);
                    if(row.Length==0)continue;
                    if(f.Kind<0){
                        var period=ProductFile.Period(row);
                        if(period!=null){
                            if(rawKind>=0&&rawKind!=ProductFile.Kind)throw new Issue(shop+" 的文件与下载类型不符。");
                            ProductFile.MatchPeriod(period,req);
                            f.Kind=ProductFile.Kind;f.Name=ShopMap.ReportName(shop,f.Kind,req.Period);
                            f.CompleteNumbers=false;
                            continue;
                        }
                        if(rawKind==ProductFile.Kind||productNamed||productNative)
                            throw new Issue("商品原表缺少正确的数据分析日期，请使用后台导出的 Excel。");
                        bool post=row.Any(h=>Portal.Header(h,true)==Common.Flat("作品 ID"));
                        var keys=row.Select(h=>Portal.Header(h,post)).ToList();
                        f.Kind=keys.Contains(Common.Flat("作品 ID")) ? 1 : keys.Contains(Common.Flat("广告计划 ID"))?0:-1;
                        if(f.Kind<0)throw new Issue(shop+" 的工作表无法归为原版计划表或素材表。请将商家中心切换为简体中文，再导出原表。");
                        if(rawKind>=0 && rawKind!=f.Kind)throw new Issue(shop+" 的表头与下载类型不一致。");
                        string[] miss=Must[f.Kind].Where(x=>!keys.Contains(Common.Flat(x))).ToArray();
                        if(miss.Length>0)throw new Issue(f.Key+" 缺少「"+String.Join("、",miss)+"」。请核对分组和导出类型。");
                        if(keys.Where(x=>x!="").GroupBy(x=>x).Any(g=>g.Count()>1)) throw new Issue(f.Key+" 存在重复列名。");
                        f.Headers=row;f.Columns=row.Length;
                        day=keys.IndexOf("按天");
                        cid=keys.IndexOf(Common.Flat(f.Kind==1?"推广系列ID":"广告计划 ID"));
                        cost=keys.IndexOf("成本"); orders=keys.IndexOf(Common.Flat("SKU 订单数"));
                        revenue=keys.IndexOf("总收入"); cur=keys.IndexOf("货币");
                        continue;
                    }
                    if(f.Kind==ProductFile.Kind){
                        if(!grouped){
                            if(!ProductFile.AllChannels(row))throw new Issue("商品数据未包含全部渠道，请选择「按商品 → 全部」。");
                            grouped=true;continue;
                        }
                        if(f.Headers==null){
                            cid=ProductFile.Header(row);f.Headers=row;f.Columns=row.Length;continue;
                        }
                        string product=Value(row,cid);
                        if(!ProductFile.ValidId(product)||!productIds.Add(product))
                            throw new Issue("商品原表含无效或重复商品 ID，请检查是否为「按商品」的完整原表。");
                        f.Count++;continue;
                    }
                    string id=Value(row,cid);
                    if(String.IsNullOrWhiteSpace(id))throw new Issue(f.Key+" 有缺少计划 ID 的记录。");
                    f.Campaigns.Add(id);
                    if(day>=0){
                        DateTime d=CellDate(Value(row,day));
                        if(d<req.Start || d>req.End)throw new Issue(f.Key+" 内有区间外记录 "+Common.Show(d)+"，已排除。");
                    }
                    string currency=Value(row,cur);
                    if(!String.IsNullOrEmpty(f.Currency) && f.Currency!=currency)throw new Issue(f.Key+" 包含多种币种，请人工核对。");
                    f.Currency=currency;
                    decimal amount=Number(Value(row,cost),f);
                    f.Cost+=amount;
                    if(amount==0 && Value(row,cost)!="-" && Value(row,cost)!="")f.Zeros++;
                    f.Orders+=Number(Value(row,orders),f);
                    f.Revenue+=Number(Value(row,revenue),f);
                    f.Count++;
                }
            }
        }
        if(f.Kind<0||f.Headers==null)throw new Issue(shop+" 的工作簿不含完整表头。");
        if(f.Kind==ProductFile.Kind)return f;
        string owner=ShopMap.Identify(f.Campaigns);
        if(looking){
            if(owner==null)throw new Issue("有一份未改名的原件无法自动认店。请每次只选同一家店的原表，按提示指定店铺。");
            f.Shop=owner;f.Name=ShopMap.ReportName(owner,f.Kind,req.Period);
        }else if(owner!=null&&owner!=shop)throw new Issue("这份报表的计划编号属于「"+owner+"」，与当前店铺「"+shop+"」不符，已暂停。");
        return f;
    }
    internal static byte[] ReadFile(string path) {
        using (var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(input.Length>MaxFile)throw new Issue("单张表超过 48 MB，未读取。");
            using(var mem=new MemoryStream()){input.CopyTo(mem);return mem.ToArray();}
        }
    }
    internal static List<string> Filenames(string[] files,int reports=3){
        var names=new List<string>();
        foreach(string raw in files){
            string file=Common.Local(raw);
            if(file.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)){
                using(var stream=File.OpenRead(file))
                using(var z=new ZipArchive(stream,ZipArchiveMode.Read,false,Encoding.GetEncoding(936))){
                    if(z.Entries.Count>1000)throw new Issue("压缩包文件超过一千个，请分批选择。");
                    long productBytes=0;
                    foreach(var e in z.Entries){
                        string leaf=Path.GetFileName(e.FullName.Replace('/','\\'));
                        if(leaf.StartsWith("~$")||!leaf.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase))continue;
                        if((reports&4)!=0&&(ProductFile.IsNative(leaf)||ProductFile.IsNamed(leaf))){
                            if((productBytes+=e.Length)>200L*MB)throw new Issue("商品原件过大，请分批整理。");
                            names.Add(ProductLabel(leaf,e.Open,e.Length));
                        }else names.Add(leaf);
                    }
                }
            }else{
                string leaf=Path.GetFileName(file);
                if((reports&4)!=0&&(ProductFile.IsNative(leaf)||ProductFile.IsNamed(leaf)))
                    names.Add(ProductLabel(leaf,delegate{return File.OpenRead(file);},new FileInfo(file).Length));
                else names.Add(leaf);
            }
        }
        return names.Where(n=>n.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase) && !n.StartsWith("~$") && Common.FileDates(n).Count==2 && (Common.FileShop(n)!=null||Common.RawKind(n)>=0)).ToList();
    }
    internal static IEnumerable<Original> Open(string[] files, Request req, Action<string> log,string assigned=null) {
        long total=0;
        foreach(string raw in files) {
            string file=Common.Local(raw);
            if(file.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)) {
                using(var stream=File.OpenRead(file))
                using(var zip=new ZipArchive(stream,ZipArchiveMode.Read,false,Encoding.GetEncoding(936))) {
                    if(zip.Entries.Count>1000)throw new Issue("压缩包文件过多，请只选店铺原件。");
                    foreach(var e in zip.Entries) {
                        string name=Path.GetFileName(e.FullName.Replace('/','\\'));
                        if(!name.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase) || name.StartsWith("~$"))continue;
                        if(Common.RawKind(name)>=0&&!req.Wants(Common.RawKind(name)))continue;
                        string shop=Common.RawKind(name)>=0?assigned:Common.FileShop(name);
                        if(shop==null && Common.RawKind(name)<0) {log("未识别店名，已忽略一份表格。"); continue;}
                        if(shop!=null && !req.Shops.Contains(shop)) continue;
                        if(!req.ImportRange(name)) {log(shop+" 的一份表格日期不符，未收录。");continue;}
                        total+=e.Length;
                        if(e.Length>MaxFile||total>200L*MB)throw new Issue("原件大小超过当前校验范围。");
                        using(var s=e.Open())
                        using(var m=new MemoryStream()){
                            s.CopyTo(m);
                            var item=Inspect(m.ToArray(),name,req,shop,true);
                            if(!req.Wants(item.Kind))continue;
                            if(req.Shops.Contains(item.Shop))yield return item;
                            else log("已跳过未勾选店铺的原件。");
                        }
                    }
                }
            }else if(file.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase)){
                string n=Path.GetFileName(file);
                if(Common.RawKind(n)>=0&&!req.Wants(Common.RawKind(n)))continue;
                string shop=Common.RawKind(n)>=0?assigned:Common.FileShop(n);
                if((shop==null&&Common.RawKind(n)<0)||(shop!=null&&!req.Shops.Contains(shop))||!req.ImportRange(n)) {log("已忽略一份店名或日期不匹配的原件。");continue;}
                total+=new FileInfo(file).Length;
                if(total>200L*MB)throw new Issue("原件总量过大。");
                var item=Inspect(ReadFile(file),n,req,shop,true);
                if(!req.Wants(item.Kind))continue;
                if(req.Shops.Contains(item.Shop))yield return item;
                else log("已跳过未勾选店铺的原件。");
            }else throw new Issue("仅支持 .zip 和 .xlsx。");
        }
    }
}
internal sealed class Batch {
    internal readonly Request Query;
    internal readonly Dictionary<string,Original> Items=new Dictionary<string,Original>();
    internal readonly List<string> Warnings=new List<string>();
    internal readonly Action<string> Log;
    internal readonly Action<Original> Acquired;
    internal string ResultPath, FolderPath;
    // Multiple periods share one output group, allocated on first verified save.
    internal Func<string> OutputOnSave;
    internal bool OutputsConfirmed;
    internal int RemovedTemporary;
    // An explicit user import is never treated as temporary even after resuming a batch.
    internal void ProtectImports(IEnumerable<string> paths) {
        var incoming=new HashSet<string>(paths.Select(Path.GetFullPath),StringComparer.OrdinalIgnoreCase);
        foreach(var f in Items.Values)
            if(f.Temporary!=null && incoming.Contains(f.Temporary.Target))f.Temporary=null;
    }
    internal string CloseSummary="";
    void SaveFolder(){
        if(!Query.PlainFolder || ResultPath==null)return;
        string prefix=Path.GetFullPath(Query.Output).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        string root=Path.GetFullPath(Path.ChangeExtension(ResultPath,null));
        if(!root.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||File.Exists(root)||Directory.Exists(root))throw new Issue("同名目录已存在。");
        Directory.CreateDirectory(root);
        foreach(var src in Items.Values){
            var path=Path.GetFullPath(Path.Combine(root,ArchiveEntry(src).Replace('/',Path.DirectorySeparatorChar)));
            if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new Issue("文件名超出本次保存目录。");
            string sub=Path.GetDirectoryName(path);
            Directory.CreateDirectory(sub);
            if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0||(File.GetAttributes(sub)&FileAttributes.ReparsePoint)!=0)
                throw new Issue("保存目录位置发生变化。");
            using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                f.Write(src.Bytes,0,src.Bytes.Length);
                f.Flush(true);
            }
            if(Common.Digest(Reader.ReadFile(path))!=src.Hash)throw new Issue("Excel 副本校验不通过。");
        }
        FolderPath=root;
        Log("可直接查看 Excel  "+root);
    }
    internal Batch(Request q, Action<string> logger, Action<Original> acquired) {
        Query=q; Log=logger??delegate(string s){};Acquired=acquired??delegate(Original f){};
    }
    internal void Warn(string message) { Warnings.Add(message); Log("请留意  "+message); }
    internal string[] Missing {get{return Query.Keys.Where(k=>!Items.ContainsKey(k)).ToArray();}}
    internal bool Has(string shop,int kind) {return Items.ContainsKey(Common.Key(shop,kind));}
    internal void Add(Original f) {
        if(!Query.Wants(f.Kind))throw new Issue("收到了未选择的报表类型，已停止收录。");
        if (!Query.Shops.Contains(f.Shop)||!Query.SameRange(f.Name)) throw new Issue("店铺或日期未通过复核。");
        if(Items.ContainsKey(f.Key)) {
            if(Items[f.Key].Hash!=f.Hash)
                throw new Issue(f.Key+" 有两份不同版本。请只选择需要保留的那一份。");
            Log("重复文件内容相同，只收入一份  "+f.Key);return;
        }
        if(f.Count>0 && Items.Values.Any(x=>x.Shop!=f.Shop&&x.Hash==f.Hash))
            throw new Issue("不同店铺出现完全相同的原件，未自动归属。请检查下载来源。");
        Items.Add(f.Key,f); Acquired(f);Log("已收齐此表  "+f.Summary);
        var diff=Reader.HeaderDiff(f);
        if(diff!="")Warn(f.Key+" "+diff+"。已保留原件。");
        if(f.Count==0)Warn(f.Key+" 只有表头。");
    }
    internal void Validate(){
        if(Missing.Length>0)throw new Issue("还缺 "+Missing.Length+" 份原件  "+String.Join("，",Missing)+"。未生成完整包。");
        if(!Query.Wants(0)||!Query.Wants(1))return;
        foreach(var s in Query.Shops) {
            var a=Items[Common.Key(s,0)]; var v=Items[Common.Key(s,1)];
            if(!String.IsNullOrEmpty(a.Currency)&&!String.IsNullOrEmpty(v.Currency)&&a.Currency!=v.Currency)
                throw new Issue(s+" 两表币种不一致，未打包。");
            if(a.Campaigns.Count>0 && v.Campaigns.Count>0 && !a.Campaigns.Overlaps(v.Campaigns))
                throw new Issue(s+" 两表的计划 ID 完全没有交集，请核对账号。");
            if(a.CompleteNumbers && v.CompleteNumbers && a.Count>0 && v.Count>0) {
                if(a.Orders!=v.Orders) Warn(s+" 两表订单数不同，原样保留，请复核下载时间。");
                if(Math.Abs(a.Cost-v.Cost)>.05m || Math.Abs(a.Revenue-v.Revenue)>.05m)
                    Warn(s+" 两表加总有差异，已保留原数，请复核平台统计口径。");
            }
        }
    }
    internal string ArchiveEntry(Original f) {
        string folder=Query.OutputStem(1<<f.Kind);
        string name=Regex.Replace(f.Name,@"\s*\(\d+\)(?=\.xlsx$)","",RegexOptions.IgnoreCase);
        if (name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || name.Length>180 || !name.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase))
            throw new Issue("请保留后台原始 Excel 文件名。");
        return Query.Multiple?folder+"/"+name:name;
    }
    internal void VerifyArchive(ZipArchive zip) {
        if(zip.Entries.Count!=Items.Count)throw new Issue("压缩包文件数量不符，已停止保存。");
        foreach(var src in Items.Values) {
            var e=zip.GetEntry(ArchiveEntry(src));
            if(e==null||e.Length!=src.Bytes.LongLength)throw new Issue(src.Key+" 压缩后大小不符。");
            using(var s=e.Open())
                if(TemporaryDownload.Hash(s)!=src.Hash)throw new Issue(src.Key+" 压缩后内容不符，已停止保存。");
        }
    }
    internal string Save(CancellationToken stop=default(CancellationToken)) {
        stop.ThrowIfCancellationRequested();
        Validate();
        FolderPath=null;ResultPath=null;OutputsConfirmed=false;RemovedTemporary=0;
        if(OutputOnSave!=null)Query.Output=OutputOnSave();
        Directory.CreateDirectory(Query.Output);
        var temp=Path.Combine(Query.Output, ".gmv-"+Guid.NewGuid().ToString("N")+".part");
        bool own=false;
        try {
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                own=true;
                using(var zip=new ZipArchive(f,ZipArchiveMode.Create,true,Encoding.UTF8)){
                    foreach(string key in Query.Keys.OrderBy(k=>Items[k].Kind)) {
                        Original src=Items[key];var e=zip.CreateEntry(ArchiveEntry(src),CompressionLevel.Fastest);
                        using(var s=e.Open()){s.Write(src.Bytes,0,src.Bytes.Length);}
                    }
                }
                f.Flush(true);
            }
            using(var f=File.OpenRead(temp))
            using(var zip=new ZipArchive(f,ZipArchiveMode.Read,false,Encoding.UTF8)){
                VerifyArchive(zip);
            }
            string stem=Query.OutputStem(Query.Reports);
            for(int i=1;i<10000;i++) {
                string path=Path.Combine(Query.Output,stem+(i==1?"":" ("+i+")")+".zip");
                if(File.Exists(path)||Directory.Exists(path)||(Query.PlainFolder&&(Directory.Exists(Path.ChangeExtension(path,null))||File.Exists(Path.ChangeExtension(path,null)))))continue;
                try{File.Move(temp,path);}catch(IOException){if(File.Exists(path))continue;throw;}
                own=false;
                ResultPath=path;
                try{SaveFolder();}catch(Exception ex){Warn("ZIP 已校验通过，单独的 Excel 文件夹未能完整保存。请使用 ZIP。"+Common.Nice(ex));}
                OutputsConfirmed=FolderPath!=null;
                if(OutputsConfirmed)TemporaryDownload.Release(this,stop);
                if(OutputsConfirmed)Log("已逐份校验，"+Items.Count+" 份 Excel 内容与下载原件一致。");
                return path;
            }
            throw new Issue("同名压缩包太多，请换一个保存目录。");
        }finally{ if(own && File.Exists(temp)){try{File.Delete(temp);}catch(IOException){}} }
    }
}
internal sealed class FreshFiles {
    readonly string shop;
    string[] folders;
    DateTime nextRefresh;
    readonly Request q;
    readonly int kind;
    readonly Dictionary<string,string> baseline=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> partialBaseline=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> waiting=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> rejected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    internal string LastProblem="";
    internal string Expected;
    internal FreshFiles(Request request,string account,int type) {
        q=request;shop=account;kind=type;
        Refresh();
        if(folders.Length==0)throw new Issue("请选择紫鸟实际保存 Excel 的文件夹。可在「设置店名」里指定单店的下载位置。");
        foreach(var f in Candidates())baseline[f.FullName]=Fingerprint(f);
        // A completely idle partial already present before this request is not
        // evidence of a new download. New, recent, locked or changed files are.
        try{
            foreach(var part in Partials()){
                string stamp=IdlePartial(part);
                if(stamp!=null)partialBaseline[part.FullName]=stamp;
            }
        }catch(IOException){partialBaseline.Clear();}
        catch(UnauthorizedAccessException){partialBaseline.Clear();}
    }
    IEnumerable<FileInfo> Partials(){
        foreach(var folder in folders)
            foreach(var part in new DirectoryInfo(folder).EnumerateFiles("*.crdownload",SearchOption.TopDirectoryOnly)){
                var name=Path.GetFileNameWithoutExtension(part.Name);
                if(q.CandidateName(name,kind)&&Common.RawKind(name)==kind)yield return part;
            }
    }
    static string IdlePartial(FileInfo file){
        try{
            if(!file.Exists||(file.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0||
                file.LastWriteTimeUtc>DateTime.UtcNow.AddMinutes(-5)||file.CreationTimeUtc>DateTime.UtcNow.AddMinutes(-5))return null;
            string prior=Fingerprint(file);
            using(var open=File.Open(file.FullName,FileMode.Open,FileAccess.Read,FileShare.Read)){
                file.Refresh();
                return file.Exists&&prior==Fingerprint(file)&&open.Length==file.Length?prior:null;
            }
        }catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
    }
    static string Fingerprint(FileInfo f) { return f.Length+"/"+f.LastWriteTimeUtc.Ticks+"/"+f.CreationTimeUtc.Ticks; }
    void Refresh(){
        folders=q.SourceFolders(shop).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        nextRefresh=DateTime.UtcNow.AddSeconds(3);
    }
    // Read directly from the confirmed Save As location, even across drives.
    IEnumerable<FileInfo> Candidates() {
        if(Expected!=null){
            var file=new FileInfo(Expected);
            if(file.Exists && (file.Attributes&FileAttributes.ReparsePoint)==0 && q.CandidateName(file.Name,kind) && Common.RawKind(file.Name)==kind)yield return file;
            yield break;
        }
        if(DateTime.UtcNow>=nextRefresh)Refresh();
        foreach(string folder in folders)
        foreach(var f in new DirectoryInfo(folder).EnumerateFiles("*.xlsx",SearchOption.TopDirectoryOnly)) {
            if(Expected!=null&&!String.Equals(f.FullName,Expected,StringComparison.OrdinalIgnoreCase))continue;
            if(!f.Name.StartsWith("~$") && q.CandidateName(f.Name,kind) && (Common.RawKind(f.Name)==kind || Common.FileShop(f.Name)==shop)
               && (f.Attributes&FileAttributes.ReparsePoint)==0) yield return f;
        }
    }
    // A partial transfer is local activity, even when a stale history entry says failed.
    internal bool ReceivedAnything(){
        if(Expected!=null||waiting.Count!=0||LastProblem!="")return true;
        foreach(var f in Candidates()){
            string prev;
            try{if(!baseline.TryGetValue(f.FullName,out prev)||prev!=Fingerprint(f))return true;}
            catch(IOException){return true;}
        }
        try{
            foreach(var part in Partials()){
                string prior;
                if(!partialBaseline.TryGetValue(part.FullName,out prior)||IdlePartial(part)!=prior)return true;
            }
        }catch(IOException){return true;}
        catch(UnauthorizedAccessException){return true;}
        return false;
    }
    internal Original Read() {
        var list=new List<Original>();
        var unstable=false;
        foreach(var f in Candidates()){
            string stamp;
            string key=f.FullName;
            try { stamp=Fingerprint(f); }catch(IOException){continue;}
            string prev;
            if((baseline.TryGetValue(key,out prev) && prev==stamp) || rejected.Contains(key+"|"+stamp)) continue;
            if(!waiting.TryGetValue(key,out prev)||prev!=stamp){
                waiting[key]=stamp;unstable=true;continue;
            }
            try{
                var cur=Reader.Inspect(Reader.ReadFile(key),f.Name,q,shop);
                f.Refresh();
                if(!f.Exists||Fingerprint(f)!=stamp){unstable=true;continue;}
                if(cur.Kind==kind)list.Add(cur);
                else{LastProblem="下载的是另一类报表，未收录。";rejected.Add(key+"|"+stamp);}
            }catch(Issue e){LastProblem=e.Message;rejected.Add(key+"|"+stamp);}
            catch(InvalidDataException){LastProblem="工作簿尚未写完。";}
            catch(XmlException){LastProblem="工作簿尚未写完。";}
            catch(IOException){LastProblem="文件仍被占用。";}
        }
        if(list.Select(x=>x.Hash).Distinct().Count()>1)throw new Issue("收到多个不同版本，已暂停。请从已有文件选择正确的一份。");
        return unstable?null:list.FirstOrDefault();
    }
}
}
