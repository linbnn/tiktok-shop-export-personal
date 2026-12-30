// ZiNiao supplies the shop label. Discovery is deliberately independent of
// country coverage. A seller page needs separate origin and account checks.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
namespace MyShop {
internal static class Markets {
    static readonly Dictionary<string,string> regions=new Dictionary<string,string>(StringComparer.Ordinal);
    static readonly Dictionary<string,string> labels=new Dictionary<string,string>(StringComparer.Ordinal);
    static readonly Dictionary<string,string> codes=new Dictionary<string,string>(StringComparer.Ordinal);
    static readonly Dictionary<string,string> names=new Dictionary<string,string>(StringComparer.Ordinal);
    static readonly HashSet<string> countries=new HashSet<string>(StringComparer.Ordinal);
    static readonly Dictionary<string,string> actions=new Dictionary<string,string>(StringComparer.Ordinal);
    static readonly HashSet<string> repeated=new HashSet<string>(StringComparer.Ordinal);
    static readonly HashSet<string> changed=new HashSet<string>(StringComparer.Ordinal);
    static readonly object gate=new object();
    static readonly Regex platform=new Regex(@"^tiktokshop(?=$|[-_/():·【\[])",RegexOptions.CultureInvariant);
    static readonly Regex trailer=new Regex(@"(?:[-_/]*(?:本土店铺|跨境店铺|本土店|跨境店|本地店|本土|本地|跨境|全托管|半托管|跨境pop|pop|localshop|local|cross-?border|domestic|市场|站点|站))+$",RegexOptions.CultureInvariant);
    static readonly Regex origin=new Regex(@"^seller-([a-z]{2})\.tiktok\.com$",RegexOptions.CultureInvariant);
    static readonly HashSet<string> eu=new HashSet<string>("AT BE BG HR CY CZ DE DK EE ES FI FR GR HU IE IT LT LU LV MT NL PL PT RO SE SI SK".Split(' '));
    static readonly HashSet<string> sea=new HashSet<string>("ID MY PH SG TH VN KH BN MM TL LA".Split(' '));
    static Markets(){
        // A display dictionary, never a whitelist of ZiNiao account rows.
        foreach(string s in new[]{
            "MY|马来西亚|马来|大马|Malaysia","VN|越南|Vietnam|Viet Nam","PH|菲律宾|Philippines|Pilipinas","TH|泰国|Thailand",
            "SG|新加坡|Singapore","ID|印度尼西亚|印尼|Indonesia|Tokopedia","US|美国|美区|美國|United States|United States of America|USA",
            "GB|英国|英國|UK|United Kingdom|Great Britain","MX|墨西哥|Mexico|México","BR|巴西|Brazil|Brasil","JP|日本|Japan",
            "DE|德国|德國|Germany|Deutschland","FR|法国|法國|France","ES|西班牙|Spain|España","IT|意大利|義大利|Italy|Italia",
            "IE|爱尔兰|Ireland","AT|奥地利|Austria|Österreich","BE|比利时|Belgium|België|Belgique","NL|荷兰|Netherlands|Nederland",
            "PL|波兰|Poland|Polska","PT|葡萄牙|Portugal","CA|加拿大|Canada","AU|澳大利亚|澳洲|Australia","KR|韩国|South Korea|Korea",
            "AE|阿联酋|United Arab Emirates|UAE","SA|沙特阿拉伯|沙特|Saudi Arabia","TR|土耳其|Turkey|Türkiye","NZ|新西兰|New Zealand",
            "SE|瑞典|Sweden","DK|丹麦|Denmark","CH|瑞士|Switzerland","NO|挪威|Norway","FI|芬兰|Finland","CZ|捷克|Czechia",
            "GR|希腊|Greece","HU|匈牙利|Hungary","RO|罗马尼亚|Romania","IN|印度|India","CL|智利|Chile","CO|哥伦比亚|Colombia",
            "AR|阿根廷|Argentina","PE|秘鲁|Peru","ZA|南非|South Africa","HK|中国香港|香港|Hong Kong","TW|中国台湾|台湾|Taiwan"
        }){
            var parts=s.Split('|');string id=parts[0];
            names[id]=parts[1];countries.Add(id);
            foreach(var part in parts)codes[Common.Flat(part)]=id;
        }
        foreach(var ci in CultureInfo.GetCultures(CultureTypes.SpecificCultures)){
            try{
                var region=new RegionInfo(ci.Name);
                var id=region.TwoLetterISORegionName.ToUpperInvariant();
                if(!Regex.IsMatch(id,"^[A-Z]{2}$")||id=="ZZ"||id=="EU")continue;
                countries.Add(id);
                if(!names.ContainsKey(id))names[id]=id;
                foreach(string part in new[]{id,region.EnglishName,region.DisplayName}){
                    var key=Common.Flat(part);
                    if(key!=""&&!codes.ContainsKey(key))codes[key]=id;
                }
            }catch(ArgumentException){}
        }
    }
    static string Normalize(string s){return Common.Flat(s).Replace('–','-').Replace('—','-').Replace('‑','-').Replace('−','-');}
    internal static bool Platform(string s){
        if(String.IsNullOrWhiteSpace(s)||s.Length>150||s.IndexOfAny(new[]{'|','\r','\n','\0'})>=0||s.Contains("://"))return false;
        var normal=Normalize(s);
        if(Regex.IsMatch(normal,@"^tiktokshop[-_/:]*(?:ads|partnercenter|creatorcenter|affiliatecenter)(?:$|[-_/])"))return false;
        return platform.IsMatch(normal)||Regex.IsMatch(Common.Clean(s),@"^tik\s*tok\s*shop\s+\S",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    internal static string Segment(string s){
        var parts=(s??"").Split('|').Where(Platform).ToArray();
        return parts.Length==1?parts[0].Trim():"";
    }
    internal static string Code(string s){
        string id;
        return codes.TryGetValue(Common.Flat(s),out id)?id:"";
    }
    internal static string PlatformCode(string s){
        if(!Platform(s))return "";
        string rest=Normalize(s).Substring(10).Trim('-','_',':','/','·','(',')','[',']','【','】');
        var id=Code(trailer.Replace(rest,""));
        if(id!="")return id;
        var hits=Regex.Split(rest,@"[-_/:·()\[\]【】]+").Select(t=>Code(trailer.Replace(t,""))).Where(c=>c!="").Distinct().ToArray();
        return hits.Length==1?hits[0]:"";
    }
    internal static string Country(string code){
        string label;
        return names.TryGetValue(code??"",out label)?label:"";
    }
    internal static string Expected(string shop){
        string value;
        lock(gate)return regions.TryGetValue(Common.AccountKey(shop),out value)?value:"";
    }
    internal static string Caption(string shop){
        string key=Common.AccountKey(shop),value;
        lock(gate){
            if(repeated.Contains(key))return "同名";
            if(changed.Contains(key))return "站点变更";
            if(regions.TryGetValue(key,out value))return Country(value);
            if(labels.TryGetValue(key,out value)){
                var part=Regex.Replace(value,@"^TikTok\s*Shop[\s\-—–‑_:：/·]*","",RegexOptions.IgnoreCase).Trim();
                if(part.Length>0&&part.Length<=16)return part;
            }
            return "";
        }
    }
    internal static string ButtonState(string shop){
        string value;
        lock(gate)return actions.TryGetValue(Common.AccountKey(shop),out value)?value:"";
    }
    internal static string FullLabel(string shop){
        string value;
        lock(gate)return labels.TryGetValue(Common.AccountKey(shop),out value)?value:"";
    }
    internal static bool Search(string shop,string q){
        return q==""||Common.Flat(Caption(shop)).Contains(q)||Common.Flat(Expected(shop))==q||Common.Flat(FullLabel(shop)).Contains(q)||
            (Expected(shop)!=""&&Code(q)==Expected(shop));
    }
    internal static void Load(string shop,string id){
        string code=Code(id);
        if(code!="")lock(gate)regions[Common.AccountKey(shop)]=code;
    }
    internal static void Roster(IEnumerable<ZiRow> rows){
        var groups=rows.GroupBy(r=>Common.AccountKey(r.Name)).ToArray();
        lock(gate){
            repeated.Clear();labels.Clear();actions.Clear();
            foreach(var group in groups){
                if(group.Count()>1){repeated.Add(group.Key);continue;}
                var row=group.First();string label=row.Platform==null?"":row.Platform.Name;
                if(!Platform(label))continue;
                labels[group.Key]=label;actions[group.Key]=row.Action??"";
                var code=PlatformCode(label);
                if(code=="")continue;
                string saved;
                if(regions.TryGetValue(group.Key,out saved)&&saved!=code){changed.Add(group.Key);continue;}
                changed.Remove(group.Key);regions[group.Key]=code;
            }
        }
    }
    internal static void ForgetMissing(){
        var keep=new HashSet<string>(Common.Shops.Select(Common.AccountKey));
        lock(gate){
            foreach(var s in regions.Keys.Where(s=>!keep.Contains(s)).ToArray()){regions.Remove(s);changed.Remove(s);}
            repeated.RemoveWhere(s=>!keep.Contains(s));
            foreach(var s in labels.Keys.Where(s=>!keep.Contains(s)).ToArray()){labels.Remove(s);actions.Remove(s);}
        }
    }
    internal static string Problem(string shop,string site){
        var key=Common.AccountKey(shop);
        lock(gate){
            if(repeated.Contains(key))return "紫鸟中有多家同名店铺，请先在紫鸟区分店名，再重新获取。";
            if(changed.Contains(key))return "同名店铺的站点已变更。请核对紫鸟账号，确认后在「设置店名」移除旧记录并重新获取。";
            string expect=Expected(shop);
            if(site=="!"||(site!=""&&expect!=""&&site!=expect))
                return "所选店铺"+(expect==""?"":"（"+Country(expect)+"）")+"与商家中心站点"+(Country(site)==""?"":"（"+Country(site)+"）")+"不符。请切回对应站点后重试。";
            return "";
        }
    }
    internal static void Check(string shop,string site,bool remember=false){
        var error=Problem(shop,site);
        if(error!="")throw new Issue(error);
        if(remember&&site!=""&&Country(site)!="")Load(shop,site);
    }
    internal static string AsUrl(string raw){
        string value=(raw??"").Trim();
        return value.StartsWith("seller",StringComparison.OrdinalIgnoreCase)?"https://"+value:value;
    }
    internal static bool Seller(string url,out Uri uri,out string site){
        site="";uri=null;
        if(String.IsNullOrEmpty(url)||url.IndexOf('\\')>=0||!Uri.TryCreate(url,UriKind.Absolute,out uri)||
            uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!=""||uri.HostNameType!=UriHostNameType.Dns)return false;
        string host=uri.Host;
        var found=origin.Match(host);
        if(found.Success){
            var token=found.Groups[1].Value.ToUpperInvariant();
            if(token!="EU"){
                site=token=="UK"?"GB":token;
                if(!countries.Contains(site))return false;
            }
        }else if(host=="seller-id.tokopedia.com"||host=="seller.tokopedia.com")site="ID";
        else if(host!="seller.tiktokglobalshop.com"&&host!="seller.tiktok.com"&&host!="seller-sea.tiktok.com")return false;
        try{
            foreach(var kv in uri.Query.TrimStart('?').Split('&')){
                var fields=kv.Split(new[]{'='},2);
                string k=Uri.UnescapeDataString(fields[0]).ToLowerInvariant();
                if(k!="shop_region"&&k!="shopregion")continue;
                if(fields.Length!=2)return false;
                var region=Uri.UnescapeDataString(fields[1]).ToUpperInvariant();
                if(region=="UK")region="GB";
                if(!countries.Contains(region)||site!=""&&site!=region)return false;
                site=region;
            }
        }catch(UriFormatException){return false;}
        if(site!=""&&((host=="seller-eu.tiktok.com"&&!eu.Contains(site))||(host=="seller-sea.tiktok.com"&&!sea.Contains(site))))return false;
        return true;
    }
    internal static bool Seller(string url,out Uri uri){
        string site;return Seller(url,out uri,out site);
    }
    internal static string Site(string url){
        Uri uri;string site;
        return Seller(AsUrl(url),out uri,out site)?site:"!";
    }
    internal static string Merge(string first,string second){
        return first==""?second:second==""||first==second?first:"!";
    }
    internal static bool Compatible(string shop,string source,string next){
        var site=Merge(Site(source),Site(next));
        return site!="!"&&Problem(shop,site)=="";
    }
}
// Keep the actual accessibility label for the final recheck. These are
// equivalents for reading the product report, not a general translation layer.
internal static class Portal {
    static readonly Dictionary<string,string> ui=new Dictionary<string,string>(StringComparer.Ordinal);
    static readonly Dictionary<string,string> headers=new Dictionary<string,string>(StringComparer.Ordinal);
    static void Define(Dictionary<string,string> target,string[] rows){
        foreach(var row in rows){
            var fields=row.Split('|');
            foreach(string t in fields.Skip(1))target[Common.Flat(t)]=Common.Flat(fields[0]);
        }
    }
    static Portal(){
        Define(ui,new[]{
            "广告数据面板|Ads dashboard|Ad dashboard|Shop Ads dashboard","广告计划列表|Campaign list|Ad campaign list|Campaigns list",
            "商品 GMV Max|Product GMV Max","直播 GMV Max|LIVE GMV Max","主要账号|Primary account|Main account|Primary ad account",
            "广告计划|Campaign|Campaigns|Ad campaigns","商品|Product|Products","创意素材|Creative|Creatives",
            "作品 ID|Post ID|Video ID","TikTok 账号|TikTok account","探索状态|Exploration status","开/关|On/off|Off/on",
            "目标 ROI|Target ROI|ROI target","当前预算|Current budget","排期时间|Schedule|Scheduled time",
            "数据分组方式|Data grouping|Group data by|Data grouping method|Data breakdown|Group by",
            "按天|By day|Daily|By date","汇总|Summary|Aggregate|Aggregated","导出历史记录|Export history","导出|Export",
            "直播间|Live room","直播间 ID|LIVE room ID","直播间名称|LIVE room name","主播账号|Host account","直播时长|LIVE duration",
            "今天|Today","昨天|Yesterday","确认|Confirm|Apply","确定|OK","取消|Cancel","下载|Download",
            "店铺广告|Shop Ads","营销|Marketing","首页|Home","修改|Modify","创建广告|Create ads|Create ad","加热|Boost",
            "关闭广告|Turn off ads","暂停投放|Pause","删除|Delete","修改推广系列|Edit campaign","下一步|Next","开启广告|Turn on ads",
            "启用|Enable","编辑|Edit","移除|Remove","确定关闭|Confirm close","保存|Save","请完成验证|Complete verification",
            "登录已过期|Login expired|Session expired","登录超时|Login timed out","验证你的身份|Verify your identity"
        });
        Define(headers,new[]{
            "作品 ID|Post ID|Video ID","创意素材|Creative|Creatives|Creative name|Creative assets","广告计划名称|Campaign name",
            "SPU ID|SPU ID|Product ID","商品名称|Product name","TikTok 账号|TikTok account","创意作品类型|Creative type|Creative format",
            "发布时间|Publish time|Post time|Time posted","成本|Cost","净成本|Net cost","SKU 订单数|SKU orders|Orders (SKU)|Orders (SKUs)|Orders",
            "平均下单成本|Cost per order|Cost per order (SKU)","总收入|Gross revenue|Total revenue","商品广告曝光数|Product ad impressions",
            "商品广告点击数|Product ad clicks","商品广告点击率|Product ad click rate|Product ad CTR","广告转化率|Ad conversion rate",
            "货币|Currency","按天|By day|Day|Date|Daily|By date","ROI 保护|ROI protection","当前预算|Current budget","增长投资|Growth investment",
            "退款|Refund|Refunds","退款广告费用|Refunded ad cost|Refunded ad spend","效果目标|Performance goal|Optimization goal",
            "日预算|Daily budget","成本（联盟）|Cost (affiliate)|Affiliate cost","有效升级功能|Active upgrades",
            "优惠券成本|Coupon cost","优惠券带来的收入|Revenue from coupons","授权类型|Authorization type",
            "创意作品来源|Creative source","探索二级状态|Exploration substatus|Exploration secondary status","状态|Status",
            "广告视频播放达 2 秒播放率|2-second ad video view rate","广告视频播放达 6 秒播放率|6-second ad video view rate",
            "广告视频播放达 25% 播放率|25% ad video view rate","广告视频播放达 50% 播放率|50% ad video view rate",
            "广告视频播放达 75% 播放率|75% ad video view rate","广告视频完播率|Ad video completion rate|100% ad video view rate"
        });
    }
    internal static bool Is(string flat,string wanted){
        string key=Common.Flat(wanted);
        if(flat==key)return true;
        string value;
        return flat!=null&&ui.TryGetValue(flat,out value)&&value==key;
    }
    internal static string Header(string raw,bool creative){
        string flat=Common.Flat(raw),value;
        if(flat=="campaignid"||flat=="adcampaignid")return creative?"推广系列id":"广告计划id";
        return headers.TryGetValue(flat,out value)?value:flat;
    }
    const string month=@"(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)";
    static readonly Regex named=new Regex(@"(?<![\p{L}\d])(?:"+month+@"\s+\d{1,2},?\s+20\d{2}|\d{1,2}\s+"+month+@",?\s+20\d{2})(?![\p{L}\d])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static List<DateTime> NamedDates(string s){
        var result=new List<DateTime>();
        if(String.IsNullOrEmpty(s)||s.Length>160)return result;
        foreach(Match m in named.Matches(s)){
            DateTime parsed;
            if(!DateTime.TryParseExact(m.Value.Replace(",",""),new[]{"MMM d yyyy","MMMM d yyyy","d MMM yyyy","d MMMM yyyy"},
                CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out parsed))return new List<DateTime>();
            result.Add(parsed.Date);
        }
        return result;
    }
}
}
