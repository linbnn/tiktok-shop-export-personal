using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.IO;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace MyShop {
// Product Analytics is independent of GMV Max. Its filename has only the start
// date. The first worksheet row, not the filename, proves the full period.
internal static class ProductFile {
    internal const int Kind=2;
    static readonly Regex Native=new Regex(@"^product_list_(?<d>20[0-9]{6})(?: ?\([0-9]{1,4}\))?(?:\.xlsx)?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex Legacy=new Regex(@"^(?<label>.+?)[ _]+(?<d>20[0-9]{6})(?: ?\([0-9]{1,4}\))?\.xlsx$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex Dates=new Regex(@"^(?:数据分析日期|資料分析日期|分析日期|data\s*analysis\s*date|analytics\s*date|date\s*range)\s*:\s*(?<a>\d{1,4}[./-]\d{1,2}[./-]\d{1,4})(?:\s*(?:~|至|–|—|to|-)\s*(?<b>\d{1,4}[./-]\d{1,2}[./-]\d{1,4}))?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static bool Stamp(Match m,out DateTime day){
        return DateTime.TryParseExact(m.Success?m.Groups["d"].Value:"","yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day);
    }
    internal static bool IsNative(string name){
        DateTime day;
        return name!=null&&name.Length<=80&&Stamp(Native.Match(name),out day);
    }
    internal static bool ForStart(string name,DateTime start){
        DateTime day;
        return name!=null&&name.Length<=80&&Stamp(Native.Match(name),out day)&&day==start;
    }
    // Old files sometimes have "shop YYYYMMDD" instead. Require a known account
    // or its saved alias, and later require the product sheet and its date banner.
    internal static string NamedOwner(string name,out DateTime start){
        start=DateTime.MinValue;
        if(name==null||name.Length>185||IsNative(name))return null;
        var m=Legacy.Match(name);
        if(!Stamp(m,out start))return null;
        string label=Common.Flat(m.Groups["label"].Value.TrimEnd(' ','_'));
        var matches=Common.Shops.Where(s=>Common.Flat(s)==label||Common.Flat(Common.FileTitle(s))==label).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
    }
    internal static bool IsNamed(string name){
        DateTime day;return NamedOwner(name,out day)!=null;
    }
    internal static DateTime[] Period(string[] row){
        if(row==null||row.Length!=1)return null;
        string caption=Common.Clean(row[0]).Replace('～','~');
        var m=Dates.Match(caption);
        if(!m.Success)return null;
        string a=m.Groups["a"].Value,b=m.Groups["b"].Success?m.Groups["b"].Value:a;
        foreach(string fmt in new[]{"d/M/yyyy","yyyy/M/d","d-M-yyyy","yyyy-M-d","d.M.yyyy","yyyy.M.d"}){
            DateTime first,last;
            if(DateTime.TryParseExact(a,fmt,CultureInfo.InvariantCulture,DateTimeStyles.None,out first)&&
               DateTime.TryParseExact(b,fmt,CultureInfo.InvariantCulture,DateTimeStyles.None,out last)&&last>=first&&first.Year>=2020)
                return new[]{first,last};
        }
        return null;
    }
    internal static void MatchPeriod(DateTime[] period,Request q){
        if(period==null||period.Length!=2||period[0]!=q.Start||period[1]!=q.End)
            throw new Issue("商品数据分析日期和所选区间不一致，未收录。请核对表格第一行的起止日期。");
    }
    static bool In(string value,params string[] words){
        return words.Any(w=>value==Common.Flat(w));
    }
    // The group headers intentionally repeat, as do individual channel metrics.
    internal static bool AllChannels(string[] row){
        if(row==null||row.Length<4)return false;
        var keys=row.Select(Common.Flat).Where(k=>k!="").Distinct().ToArray();
        return keys.Length>=4&&In(keys[0],"全部","All","All channels")&&
            keys.Any(k=>In(k,"商家直播","Seller LIVE","Shop LIVE"))&&
            keys.Any(k=>In(k,"商家视频","Seller video","Seller videos","Shop video"))&&
            keys.Any(k=>In(k,"商家商品卡","Seller product card","Seller product cards","Shop product card","Product card"))&&
            keys.Any(k=>In(k,"联盟","Affiliate","Affiliates"));
    }
    internal static int Header(string[] row){
        var cols=row.Select(Common.Flat).ToArray();
        if(cols.Any(k=>In(k,"SKU ID","SKU","SKU 名称","SKU name","卖家 SKU","Seller SKU","商家 SKU","SKU 编码","SKU编号","广告计划 ID","作品 ID")))
            throw new Issue("请在商品数据分析中选「按商品」，未收录 SKU 或广告表。");
        int id=Array.FindIndex(cols,k=>In(k,"商品 ID","Product ID"));
        if(id!=1||!In(cols[0],"商品名","商品名称","商品","Product name","Product")||
            !cols.Contains("gmv")||!cols.Any(k=>In(k,"订单数","Orders","Order count"))||
            !cols.Any(k=>In(k,"SKU 订单数","SKU orders","SKU order count"))||
            !cols.Any(k=>In(k,"商品曝光次数","商品曝光数","Product impressions","Product impressions (total)"))||
            !cols.Any(k=>In(k,"商品点击量","商品点击数","Product clicks"))||
            !cols.Any(k=>In(k,"商品点击率","点击率","Product CTR","CTR")))
            throw new Issue("商品数据表头不完整，请从「商品数据分析 → 详细信息 → 按商品 → 全部」导出。");
        return id;
    }
    internal static bool ValidId(string value){return value!=null&&Regex.IsMatch(value,@"^[0-9]{10,25}$");}
}
internal static partial class Reader {
    // Catalog entries are only used to select dates and shops in the UI. The
    // actual input name and workbook are independently verified again on open.
    static string ProductLabel(string leaf,Func<Stream> open,long length){
        DateTime start;
        string account=ProductFile.NamedOwner(leaf,out start);
        if(account==null&&!ProductFile.IsNative(leaf))return null;
        if(length<=0||length>MaxFile)throw new Issue("商品原表大小不在校验范围内。");
        using(var s=open())
        using(var copy=new MemoryStream()){
            s.CopyTo(copy);copy.Position=0;
            using(var zip=new ZipArchive(copy,ZipArchiveMode.Read)){
                if(zip.Entries.Count>4096||zip.Entries.Sum(e=>e.Length)>300L*MB)throw new Issue("商品原表结构异常。");
                var sheets=zip.Entries.Where(e=>Regex.IsMatch(e.FullName,@"^xl/worksheets/sheet\d+\.xml$")).ToArray();
                if(sheets.Length!=1)throw new Issue("商品数据分析应为单工作表。");
                var shared=Strings(zip);
                using(var rd=Safe(sheets[0])){
                    while(!rd.EOF){
                        if(rd.NodeType!=XmlNodeType.Element||rd.LocalName!="row"){rd.Read();continue;}
                        var row=Row((XElement)XNode.ReadFrom(rd),shared);
                        if(row.Length==0)continue;
                        var period=ProductFile.Period(row);
                        if(period==null||!(account==null?ProductFile.ForStart(leaf,period[0]):start==period[0]))
                            throw new Issue("商品表的文件名日期与表格第一行不符，请检查原件。");
                        return (account??"Product list")+" "+Common.Show(period[0])+" - "+Common.Show(period[1])+".xlsx";
                    }
                }
            }
        }
        throw new Issue("商品原表缺少数据分析日期。");
    }
}
}
