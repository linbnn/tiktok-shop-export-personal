// Operates only on the selected Seller Center page in an already-open ZiNiao window.
// No browser profile access, keyboard input, activation, or global mouse input.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using A=System.Windows.Automation.AutomationElement;
using C=System.Windows.Automation.ControlType;
using Scope=System.Windows.Automation.TreeScope;

namespace MyShop {
internal sealed class ShopDisabled : Exception {
    internal ShopDisabled():base("TikTok 显示「账号已停用」，当前没有可导出的报表。已保留店铺窗口，请检查店铺健康状态。"){}
}
// A notice never supplies a destination or an action. Read only its public
// labels and control types. Do not request control values, focus or patterns.
internal sealed class SidebarNotice {
    static readonly Regex Attention=new Regex(
        @"登录|登入|登錄|验证码|驗證|验证|校验身份|人机检查|重新认证|安全检查|授权|授權|同意|协议|協議|条款|條款|签署|簽署|隐私政策|密码|密碼|未保存|尚未儲存|放弃修改|保存更改|确认支付|支付确认|确认删除|确认提交|账号已停用|账户受限|必须完成|需要你确认|确认操作"+
        @"|\b(?:log[\s-]?(?:in|on)|sign[\s-]?in|password|passcode|captcha|otp|2fa|verification|verify|authentication|authori[sz](?:e|ation)|identity check|security check|session expired|account suspended|consent|agreement|agree|accept|terms|privacy policy|mandatory|unsaved|save changes|discard changes|confirm (?:payment|deletion|your|identity)|are you sure|action required)\b"+
        @"|\b(?:log masuk|kata laluan|kod pengesahan|pengesahan|sahkan identiti|saya setuju|setuju|terma|syarat|perjanjian|belum disimpan|simpan perubahan|kata sandi|verifikasi|masuk kembali|menyetujui|persetujuan|ketentuan|đăng nhập|xác minh|mật khẩu|đồng ý|điều khoản|iniciar sesión|iniciar sessão|contraseña|verifi(?:ca|que)|aceptar|aceitar|términos|termos|anmelden|zustimmen|einwilligung|passwort|nutzungsbedingungen|connexion|accepter|consentement|mot de passe|conditions d'utilisation|accedi|accetto|condizioni d'uso)\b"+
        @"|เข้าสู่ระบบ|ยืนยันตัวตน|รหัสผ่าน|ข้อตกลง|ยอมรับ|ログイン|本人確認|利用規約|同意する|로그인|약관|본인 인증",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex ExplicitAction=new Regex(
        @"^(?:确认|确定提交|确定删除|继续支付|保存|删除|放弃|批准|允许|接受|提交|继续验证|绑定|解绑|退出登录|confirm|save|submit|discard|delete|authorize|allow|approve|pay now|sahkan|simpan|padam|hantar|benarkan|terima|konfirmasi|izinkan)$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex DismissPreference=new Regex(
        @"^(?:(?:今日|今天|本周|下次|以后)?不再(?:提醒|显示|提示|弹出)(?:此消息|此提示)?|(?:do not|don['’]t|never) (?:show|remind)(?: me| this| this again| me again| again| me today)?|jangan (?:tunjukkan|paparkan|ingatkan saya|tampilkan)(?: ini)? lagi)$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    bool content,blocked,hasPassword;
    int count;
    readonly StringBuilder labels=new StringBuilder();
    internal void Observe(C role,string label,bool password=false) {
        if(blocked)return;
        if(password){hasPassword=blocked=true;return;}
        if(++count>512 || role==null || role==C.Edit || role==C.Document || role==C.ComboBox ||
           role==C.RadioButton || role==C.Slider || role==C.Spinner || role==C.Calendar ||
           role==C.DataGrid || role==C.DataItem || role==C.Tree || role==C.Tab || role==C.MenuItem) {
            blocked=true;return;
        }
        string text=Common.AccountKey(label);
        if(text.Length>8192 || labels.Length+text.Length>32768){blocked=true;return;}
        if(text.Length>0)labels.Append(' ').Append(text);
        if(role==C.CheckBox&&!DismissPreference.IsMatch(text) ||
           (role==C.Button||role==C.Hyperlink)&&ExplicitAction.IsMatch(text)){
            blocked=true;return;
        }
        if(role==C.Image || text.Length>0)content=true;
    }
    internal bool Passive {
        get{
            if(blocked||!content)return false;
            // Include the dialog title itself, buttons and captions split over text nodes.
            string text=labels.ToString();
            return !Attention.IsMatch(text) &&
                !Regex.IsMatch(Common.Flat(text),@"未保存|放弃修改|条款|協議|协议|同意|验证码|验证|登录|登入|密码|授[权權]");
        }
    }
    internal static bool Supports(string url) {
        return Desktop.ListRoute(url)&&new Uri(url).AbsolutePath.TrimEnd('/')!="/setup";
    }
    internal EventCode BlockReason {
        get{
            if(hasPassword)return EventCode.登录或验证;
            string text=Common.AccountKey(labels.ToString());
            if(Regex.IsMatch(text,@"登录|登入|登錄|验证|驗證|密码|password|captcha|\botp\b|log[\s-]?in|sign[\s-]?in|verify|verification|log masuk|pengesahan|sahkan identiti|xác minh|đăng nhập|ยืนยันตัวตน"))
                return EventCode.登录或验证;
            if(Regex.IsMatch(text,@"同意|条款|协议|授[权權]|隐私|agreement|\bagree\b|accept|terms|consent|setuju|terma|syarat|perjanjian|đồng ý|nutzungsbedingungen"))
                return EventCode.协议或授权;
            return blocked?EventCode.编辑或表单:EventCode.需要人工确认;
        }
    }
    internal static bool Read(A popup,out EventCode reason) {
        var request=new CacheRequest{TreeFilter=Automation.RawViewCondition,TreeScope=Scope.Subtree};
        request.Add(A.ControlTypeProperty);request.Add(A.NameProperty);request.Add(A.IsPasswordProperty);
        var note=new SidebarNotice();
        note.Visit(popup.GetUpdatedCache(request),0);
        bool result=note.Passive;
        reason=result?EventCode.识别到只读提示:note.BlockReason;
        return result;
    }
    void Visit(A el,int depth){
        if(blocked)return;
        if(el==null||depth>40){blocked=true;return;}
        var cache=el.Cached;
        // A nested dialog or a document rendered inside this one is not an informational card.
        if(depth>0&&cache.ControlType==C.Window){blocked=true;return;}
        Observe(cache.ControlType,cache.Name,cache.IsPassword);
        if(blocked)return;
        var children=el.CachedChildren;
        if(children!=null)foreach(A child in children)Visit(child,depth+1);
    }
}
internal static partial class Desktop {
    private delegate bool Each(IntPtr hwnd,IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each fn, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int command);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int WindowStyle(IntPtr hwnd,int index);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    internal static bool InFront(IntPtr h){return h!=IntPtr.Zero&&h==GetForegroundWindow();}
    internal static bool StoreInFront(){
        var h=GetForegroundWindow();
        return h!=IntPtr.Zero&&IsZiNiao(h)&&InFront(h);
    }
    internal const uint BehindFlags=0x0001|0x0002|0x0010|0x0200|0x4000; // no size/move/activation/owner change, async
    internal static bool CanLower(bool restoredHere,bool same,bool foreground,bool pinned,bool modal,uint? before,uint? after){
        return restoredHere&&same&&!foreground&&!pinned&&!modal&&before.HasValue&&before==after;
    }
    // Only lower a previously iconic ZiNiao surface after verified restoration.
    // Do not activate a different app or interfere with an operator's new input.
    internal static bool KeepBehind(IntPtr hwnd,bool restoredHere,uint? stamp,Func<bool> same){
        if(hwnd==IntPtr.Zero||!restoredHere||!stamp.HasValue||!same()||IsIconic(hwnd)||InFront(hwnd))return false;
        const int ExStyle=-20,TopMost=8;
        bool pinned=(WindowStyle(hwnd,ExStyle)&TopMost)!=0;
        bool modal=!IsWindowEnabled(hwnd)||Owned(hwnd).Any(w=>OwnedTitle(w).Length!=0);
        if(!CanLower(restoredHere,same(),InFront(hwnd),pinned,modal,stamp,ReportWindow.LastActivity()))return false;
        return SetWindowPos(hwnd,new IntPtr(1),0,0,0,0,BehindFlags);
    }
    // A minimized Chromium renderer can keep an old accessibility tree alive.
    // Restore only the verified store. Re-read the actual screen before acting.
    internal sealed class ReportWindow : IDisposable {
        readonly IntPtr hwnd;
        readonly string shop;
        readonly uint pid,thread;
        bool changed;
        int attempts;
        // Compare only the session's last input tick. Never read or store the input itself.
        [StructLayout(LayoutKind.Sequential)]
        struct InputStamp { internal uint Size,Tick; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref InputStamp value);
        uint? atRestore;
        internal static uint? LastActivity(){
            var stamp=new InputStamp{Size=(uint)Marshal.SizeOf(typeof(InputStamp))};
            return GetLastInputInfo(ref stamp)?(uint?)stamp.Tick:null;
        }
        internal static bool MayMinimize(bool foreground,uint? before,uint? now){
            // Chromium can bring itself to the foreground when a report tab is invoked.
            // If the operator touched the foreground window, keep it as they left it.
            return !foreground||(before.HasValue&&now.HasValue&&before==now);
        }
        readonly QuietMode quiet;
        bool foregroundSeen;
        internal ReportWindow(Page entry,QuietMode mode=null){
            hwnd=entry.Window;shop=entry.Shop;
            quiet=mode??QuietMode.Off;
            foregroundSeen=InFront(hwnd);
            thread=GetWindowThreadProcessId(hwnd,out pid);
        }
        internal bool EnteredFront(){
            if(foregroundSeen||!InFront(hwnd))return false;
            foregroundSeen=true;
            return true;
        }
        internal bool LiveMinimized(){
            return quiet.Enabled&&IsIconic(hwnd)&&SameWindow()&&SaveReportDialog.Find(hwnd)==IntPtr.Zero;
        }
        bool SameWindow(){
            uint current;
            return thread!=0&&pid!=0&&GetWindowThreadProcessId(hwnd,out current)==thread&&current==pid&&
                IsZiNiao(hwnd)&&IsWindowEnabled(hwnd)&&Launcher.Same(WindowName(hwnd),shop);
        }
        internal static bool Suitable(Page entry,Page live){
            if(entry==null||live==null||entry.Window==IntPtr.Zero||entry.Window!=live.Window||
                String.IsNullOrWhiteSpace(entry.Shop)||entry.Shop!=live.Shop||entry.NeedRegion||live.NeedRegion||
                entry.Site=="!"||live.Site=="!"||entry.Site!=""&&entry.Site!=live.Site)return false;
            if(live.Pending!=0)return entry.Pending!=0&&(live.Pending==1||live.Pending==2||live.Pending==3);
            return live.ProductView&&(live.Report==0||live.Report==1)&&live.Days.Count==2;
        }
        internal static bool Stable(Page one,Page two) {
            return Suitable(one,two)&&one.Pending==two.Pending&&one.Report==two.Report&&
                one.Site==two.Site&&one.Calendar==two.Calendar&&one.Menu==two.Menu&&one.Days.SequenceEqual(two.Days);
        }
        Page Snapshot(){
            if(!SameWindow())return null;
            var p=Page.Read(hwnd);
            if(p!=null&&p.DisabledAccount)throw new ShopDisabled();
            return p!=null?p:Candidate(hwnd);
        }
        internal Page Ready(Page entry,CancellationToken stop,Action<string> phase){
            stop.ThrowIfCancellationRequested();
            if(entry==null||entry.Window!=hwnd||entry.Shop!=shop)throw new Issue("店铺窗口已变化，未操作。");
            if(!IsIconic(hwnd)||SaveReportDialog.Find(hwnd)!=IntPtr.Zero)return entry;
            if(attempts++>=2)throw new Issue("店铺窗口多次被收起，请保持该店窗口展开后补齐原表。");
            quiet.Wait(stop,phase,delegate{return !IsIconic(hwnd)||!IsWindowEnabled(hwnd);});
            stop.ThrowIfCancellationRequested();
            var original=Snapshot();
            if(!Suitable(entry,original))throw new Issue("无法核对最小化的店铺窗口，已跳过这家。");
            Markets.Check(shop,original.Site,true);
            phase(quiet.Enabled?"后台展开报表":"展开报表并重新核对");
            stop.ThrowIfCancellationRequested();
            if(!SameWindow()||SaveReportDialog.Find(hwnd)!=IntPtr.Zero)throw new Issue("有弹窗或窗口变化，未自动展开。");
            bool retryPlacement=false;
            if(IsIconic(hwnd)){
                atRestore=LastActivity();
                if(!ShowWindowAsync(hwnd,4))throw new Issue("店铺窗口未能展开，请稍后补齐原表。");
                changed=true;
                if(quiet.Enabled){
                    // Don't leave a newly raised surface above the work area for
                    // the full rendering timeout while the web page settles.
                    for(int i=0;i<12&&IsIconic(hwnd);i++)
                        if(stop.WaitHandle.WaitOne(25))stop.ThrowIfCancellationRequested();
                    retryPlacement=!KeepBehind(hwnd,changed,atRestore,SameWindow);
                }
            }
            Page prior=null;
            var timer=Stopwatch.StartNew();
            while(timer.Elapsed.TotalSeconds<14){
                if(stop.WaitHandle.WaitOne(prior==null?650:500))stop.ThrowIfCancellationRequested();
                if(IsIconic(hwnd)){prior=null;continue;}
                try{
                    var current=Snapshot();
                    if(current!=null&&current.Shop!=null&&current.Shop!=shop)throw new Issue("窗口已切到其他店铺，未继续操作。");
                    if(!Suitable(entry,current)){prior=null;continue;}
                    Markets.Check(shop,current.Site,true);
                    if(retryPlacement){
                        // A busy browser can take longer than 300 ms to restore.
                        // Allow just one more attempt, using the original activity stamp.
                        retryPlacement=false;
                        if(quiet.Enabled)KeepBehind(hwnd,changed,atRestore,SameWindow);
                    }
                    if(timer.Elapsed.TotalSeconds>=1.35&&Stable(prior,current)){
                        stop.ThrowIfCancellationRequested();
                        return current;
                    }
                    prior=current;
                }catch(Exception e){if(!MayRead(e))throw;prior=null;}
            }
            throw new Issue("展开后没有读到稳定的店铺页面，未提交。请稍后补齐原表。");
        }
        public void Dispose(){
            if(!changed)return;
            changed=false;
            try{
                if(!SameWindow()||IsIconic(hwnd)||SaveReportDialog.Find(hwnd)!=IntPtr.Zero)return;
                var active=GetForegroundWindow();
                if(Owned(hwnd).Any(h=>h==active||OwnedTitle(h).Length>0))return;
                var page=Page.Read(hwnd)??ProductPortal.ReturnPage(hwnd,shop);
                if(page!=null&&page.Shop==shop&&!page.Calendar&&page.Report>=0&&(page.ProductView||page.ProductVerified)&&
                   !page.NeedRegion&&Markets.Problem(shop,page.Site)==""&&SameWindow()&&
                   MayMinimize(GetForegroundWindow()==hwnd,atRestore,LastActivity()))
                    ShowWindowAsync(hwnd,7);
            }catch{
                // Restoring prior presentation is best effort. Never mask a report result.
            }
        }
    }
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint id);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder s,int n);
    internal static bool IsZiNiao(IntPtr hwnd) {
        if(!IsWindowVisible(hwnd)) return false;
        uint pid;GetWindowThreadProcessId(hwnd,out pid);
        if(pid==0) return false;
        try{
            using(var p=Process.GetProcessById((int)pid))
                if(!String.Equals(p.ProcessName,"ziniaobrowser",StringComparison.OrdinalIgnoreCase))return false;
            var name=new StringBuilder(256);GetClassName(hwnd,name,name.Capacity);
            return name.ToString().StartsWith("Chrome_WidgetWin_");
        }catch{return false;}
    }
    [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr hwnd,uint code);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder s,int n);
    internal static List<IntPtr> Owned(IntPtr owner){
        var owned=new List<IntPtr>();
        EnumWindows(delegate(IntPtr hwnd,IntPtr data){
            if(!IsWindowVisible(hwnd)||hwnd==owner)return true;
            var current=hwnd;
            for(int i=0;i<6 && current!=IntPtr.Zero;i++){
                current=GetWindow(current,4);
                if(current==owner){owned.Add(hwnd);break;}
            }
            return true;
        },IntPtr.Zero);
        return owned;
    }
    internal static string OwnedTitle(IntPtr hwnd) {
        var s=new StringBuilder(100);GetWindowText(hwnd,s,s.Capacity);
        return s.ToString();
    }
    internal static IEnumerable<string> DownloadStatus(IntPtr hwnd) {
        yield return "窗口  "+(IsIconic(hwnd)?"最小化":"已展开")+"  "+(IsWindowEnabled(hwnd)?"可交互":"有弹窗待处理");
        var dialog=SaveReportDialog.Find(hwnd);
        if(dialog!=IntPtr.Zero)yield return "另存为  已识别";
        if(!IsIconic(hwnd)){
            var owned=Owned(hwnd);
            yield return "窗口状态  "+(GetForegroundWindow()==hwnd?"前台":"后台")+"  附属窗口 "+owned.Count+"  有标题 "+owned.Count(h=>OwnedTitle(h).Length>0);
        }
    }
    internal static List<IntPtr> Windows(){
        var all=new List<IntPtr>();
        EnumWindows(delegate(IntPtr hwnd,IntPtr data){if(IsZiNiao(hwnd))all.Add(hwnd);return true;},IntPtr.Zero);
        return all;
    }
    internal static HashSet<IntPtr> AllWindowHandles(){
        var all=new HashSet<IntPtr>();
        // Include hidden windows so restoring a pre-existing account cannot grant ownership.
        if(!EnumWindows(delegate(IntPtr h,IntPtr unused){all.Add(h);return true;},IntPtr.Zero))return null;
        return all;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool PostMessage(IntPtr hwnd,uint msg,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
    internal static bool SafeTabNames(string[] names){
        if(names==null||names.Length<1||names.Length>2||names.Any(String.IsNullOrWhiteSpace))return false;
        // Only a ZiNiao welcome tab followed by this one report, or the report alone.
        // No background Seller Center pages, order tabs, drafts or second ad targets.
        if(names.Length==2){
            var parts=names[0].Split('|');
            if(parts.Length!=2||String.IsNullOrWhiteSpace(parts[0])||!Markets.Platform(parts[1]))return false;
        }
        string last=names.Last();
        string landing=names.Length==2?Markets.PlatformCode(names[0].Split('|')[1]):"";
        string report;
        if(AdTabLabel(last)||ProductRoute.Tab(last))report=Markets.Site(last.Trim().Split(' ')[0]);
        else{
            string[] caption=last.Split('|');
            if(caption.Length!=2||caption[0].Trim()!="TikTok Shop Seller Center")return false;
            report=Markets.Code(caption[1]);if(report=="")return false;
        }
        return Markets.Merge(landing,report)!="!";
    }
    static string[] CleanTabs(A root){
        var tabs=BrowserTabs(root);
        string[] labels=tabs.Select(t=>Regex.Replace(t.Current.Name??"",@"\s+-\s+内存用量.*$","").Trim()).ToArray();
        if(!SafeTabNames(labels))return null;
        object select;
        if(tabs.Last().TryGetCurrentPattern(SelectionItemPattern.Pattern,out select)&&!((SelectionItemPattern)select).Current.IsSelected)return null;
        return tabs.Select(t=>String.Join(".",t.GetRuntimeId())).ToArray();
    }
    // This object lives only for one export. Never recover a closing target by name.
    internal sealed class OpenedStore {
        readonly string shop;
        readonly IntPtr handle;
        readonly uint pid,tid;
        string[] tabs;
        int report=-1;
        internal OpenedStore(string name,IntPtr window){
            shop=name;handle=window;tid=GetWindowThreadProcessId(handle,out pid);
        }
        bool SameWindow(){return SameIdentity()&&IsWindowEnabled(handle);}
        static bool SameTabs(string[] earlier,string[] now){
            return earlier!=null && now!=null && earlier.SequenceEqual(now);
        }
        internal void Observe(Page p){
            try{
                if(p.Window==handle&&p.Shop==shop&&p.ProductView&&SameWindow())ObserveProduct();
                else {tabs=null;observedReport=true;}
            }catch{tabs=null;}
        }
        internal void Completed(int lastKind){report=lastKind;}
        internal static bool Verified(Page p,IntPtr hwnd,string shop,Request req,int last){
            return p!=null && !p.NeedRegion && Markets.Problem(shop,p.Site)=="" && hwnd!=IntPtr.Zero && p.Window==hwnd && p.Shop==shop && req.Shops.Contains(shop) &&
                req.Wants(last) && p.Report==last && p.ProductView && p.Matches(req) && !p.Calendar &&
                !p.Nodes.Any(x=>!Page.InData(x)&&(x.Is("请完成验证")||x.Is("验证你的身份")||x.Is("登录已过期")||x.Is("登录超时")));
        }
        // Accept only the new native confirmation for the exact owned window.
        // Never handle a web page, unsaved-work warning, or persistent option.
        internal static bool PlainClose(string heading,string[] text,string[] buttons,string[] checks,bool uncheckedReminder){
            if(heading!="提示"||!uncheckedReminder||!checks.SequenceEqual(new[]{"不再提醒"}))return false;
            var body=text.Where(x=>!String.IsNullOrWhiteSpace(x)&&x!="提示"&&x!="不再提醒").ToArray();
            if(body.Length!=1||Common.Clean(body[0])!="是否确认关闭当前窗口?")return false;
            return buttons.Count(s=>s=="确定")==1&&buttons.Count(s=>s=="取消")==1&&
                buttons.Count(s=>s=="关闭")<=1&&buttons.All(s=>s=="确定"||s=="取消"||s=="关闭");
        }
        bool SameIdentity(){
            uint now;
            return pid>0&&tid>0&&tid==GetWindowThreadProcessId(handle,out now)&&pid==now&&
                IsZiNiao(handle)&&Launcher.Same(WindowName(handle),shop);
        }
        bool NativeModal(A modal,A root,HashSet<IntPtr> old){
            if(modal==null||modal.Current.ProcessId!=pid||modal.Current.Name!="提示")return false;
            var child=new IntPtr(modal.Current.NativeWindowHandle);
            if(child!=IntPtr.Zero&&child!=handle&&old!=null&&old.Contains(child))return false;
            if(child!=IntPtr.Zero&&child!=handle&&old!=null&&!old.Contains(child)&&Owned(handle).Contains(child)){
                uint childPid;GetWindowThreadProcessId(child,out childPid);
                if(childPid==pid)return true;
            }
            // Some versions expose a window as a native child in the accessibility tree.
            for(int i=0;i<12 && modal!=null;i++){
                if(modal.Current.ControlType==C.Document)return false;
                if(Automation.Compare(root,modal))return true;
                modal=TreeWalker.RawViewWalker.GetParent(modal);
            }
            return false;
        }
        static bool ReminderOff(A item){
            object pattern;
            if(item.TryGetCurrentPattern(TogglePattern.Pattern,out pattern))return ((TogglePattern)pattern).Current.ToggleState==ToggleState.Off;
            object state=item.GetCurrentPropertyValue(TogglePattern.ToggleStateProperty,true);
            return state is ToggleState&&(ToggleState)state==ToggleState.Off;
        }
        Action MatchClose(A dialog,A root,HashSet<IntPtr> old,CancellationToken stop) {
            if(!NativeModal(dialog,root,old))return null;
            var children=dialog.FindAll(Scope.Descendants,System.Windows.Automation.Condition.TrueCondition).Cast<A>().ToList();
            if(children.Count>55||children.Any(a=>a.Current.ControlType==C.Document||a.Current.ControlType==C.Edit||
                a.Current.ControlType==C.Hyperlink||a.Current.ControlType==C.RadioButton||a.Current.ControlType==C.ComboBox||
                a.Current.ControlType==C.Window))return null;
            var buttons=children.Where(a=>a.Current.ControlType==C.Button).ToArray();
            var checks=children.Where(a=>a.Current.ControlType==C.CheckBox).ToArray();
            var texts=children.Where(a=>a.Current.ControlType==C.Text).Select(a=>a.Current.Name.Trim()).ToArray();
            if(!PlainClose(dialog.Current.Name,texts,buttons.Select(a=>a.Current.Name).ToArray(),
                checks.Select(a=>a.Current.Name).ToArray(),checks.Length==1&&ReminderOff(checks[0])))return null;
            var question=children.Single(a=>a.Current.ControlType==C.Text&&Common.Clean(a.Current.Name)=="是否确认关闭当前窗口?");
            var ok=buttons.Single(a=>a.Current.Name=="确定");
            object pattern;
            if(!ok.Current.IsEnabled||ok.Current.IsOffscreen||ok.Current.ProcessId!=pid||
                !ok.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))return null;
            return delegate {
                if(stop.IsCancellationRequested||!SameIdentity()||IsWindowEnabled(handle)||!NativeModal(dialog,root,old)||
                    ok.Current.Name!="确定"||!ok.Current.IsEnabled||!ReminderOff(checks[0])||
                    Common.Clean(question.Current.Name)!="是否确认关闭当前窗口?")return;
                ((InvokePattern)pattern).Invoke();
            };
        }
        Action FindCloseConfirmation(HashSet<IntPtr> old,CancellationToken stop){
            if(old==null||stop.IsCancellationRequested||IsWindowEnabled(handle)||!SameIdentity())return null;
            var root=A.FromHandle(handle);if(root==null)return null;
            var matches=new List<A>();
            foreach(var h in Owned(handle)){
                if(old.Contains(h)||!IsWindowEnabled(h))continue;
                uint owner;GetWindowThreadProcessId(h,out owner);
                if(owner!=pid)continue;
                var popup=A.FromHandle(h);
                if(popup!=null&&popup.Current.Name=="提示")matches.Add(popup);
            }
            if(matches.Count==0){
                var dialogs=root.FindAll(Scope.Descendants,new AndCondition(new PropertyCondition(A.ControlTypeProperty,C.Window),new PropertyCondition(A.NameProperty,"提示")));
                foreach(A d in dialogs)if(NativeModal(d,root,old))matches.Add(d);
            }
            if(matches.Count>1)return null;
            if(matches.Count==1){
                var direct=MatchClose(matches[0],root,old,stop);
                if(direct!=null)return direct;
            }
            return null;
        }
        bool SamePopup(IntPtr target){
            uint current;
            return target!=IntPtr.Zero&&target!=handle&&GetWindowThreadProcessId(target,out current)!=0&&current==pid&&
                IsWindowEnabled(target)&&IsWindowVisible(target)&&Owned(handle).Contains(target)&&
                SameIdentity()&&!IsWindowEnabled(handle);
        }
        // Use the standalone native dialog first. Some builds report Invoke support
        // on a duplicate child that does not actually handle the confirmation.
        IntPtr[] PopupWindows(HashSet<IntPtr> old){
            return Owned(handle).Where(h=>!old.Contains(h)&&SamePopup(h)&&A.FromHandle(h).Current.Name=="提示").ToArray();
        }
        Action NativeConfirmation(IntPtr popup,CancellationToken stop){
            if(!SamePopup(popup)||stop.IsCancellationRequested)return null;
            var act=Launcher.NativeCloseConfirmation(popup);
            if(act==null)return null;
            return delegate{if(!stop.IsCancellationRequested&&SamePopup(popup))act();};
        }
        string WaitForClose(HashSet<IntPtr> old,CancellationToken stop,Action<string> note){
            var watch=Stopwatch.StartNew();
            bool answered=false;
            while(watch.Elapsed.TotalSeconds<15){
                if(!IsWindow(handle))return null;
                if(stop.WaitHandle.WaitOne(250))break;
                if(!IsWindow(handle))return null;
                if(!SameIdentity())return IsWindow(handle)?"窗口状态已变化":null;
                if(answered||IsWindowEnabled(handle)||watch.Elapsed.TotalSeconds<1.1)continue;
                try{
                    var windows=PopupWindows(old);
                    if(windows.Length>1)break;
                    Action confirm=windows.Length==1?NativeConfirmation(windows[0],stop):null;
                    if(confirm==null)confirm=FindCloseConfirmation(old,stop);
                    if(confirm==null||stop.IsCancellationRequested)continue;
                    answered=true;
                    note("已核实本店的「是否确认关闭当前窗口」，不更改提醒设置。");
                    confirm();
                }catch(Exception ex){if(!MayRead(ex))throw;}
            }
            return IsWindow(handle)?"紫鸟尚未关闭，请查看是否有确认提示":null;
        }
        internal void ObserveProduct(){
            try{
                var now=SameWindow()?CleanTabs(A.FromHandle(handle)):null;
                if(!observedReport)tabs=now;
                else if(!SameTabs(tabs,now))tabs=null;
                observedReport=true;
            }catch{tabs=null;observedReport=true;}
        }
        bool observedReport;
        string ProductClose(Request req,CancellationToken stop,Action<string> note){
            if(!req.Wants(2)||!ProductPortal.ReadyForClose(handle,shop,req))return "商品表页面、筛选、日期或账号已变动";
            if(!SameWindow()||!SameTabs(tabs,CleanTabs(A.FromHandle(handle))))return "标签页已变化";
            var old=new HashSet<IntPtr>(Owned(handle));
            if(stop.IsCancellationRequested||!SameWindow()||SaveReportDialog.Find(handle)!=IntPtr.Zero)return "已停止或窗口有变化";
            if(!PostMessage(handle,0x0010,IntPtr.Zero,IntPtr.Zero))return "紫鸟没有接受关闭请求";
            return WaitForClose(old,stop,note);
        }
        internal string Finish(Request req,CancellationToken stop,Action<string> note){
            if(stop.IsCancellationRequested)return "已停止";
            if(tabs==null)return "打开时有其他标签，或无法核实标签";
            if(!SameWindow()||!Launcher.StoreWindows(shop).SequenceEqual(new[]{handle}))return "店铺窗口已改变";
            if(report==2)return ProductClose(req,stop,note);
            if(!Verified(Page.Read(handle),handle,shop,req,report))return "当前报表、日期或账号已变动";
            var doc=Document(handle);
            bool notice;
            if(doc==null||ActiveEdit(doc,"",out notice)||SaveReportDialog.Find(handle)!=IntPtr.Zero)return "有编辑操作或弹窗待处理";
            var root=A.FromHandle(handle);
            var addr=BrowserPart(root,C.Edit,"view_1012");
            if(addr==null||addr.Current.HasKeyboardFocus||!Target(Value(addr))||Markets.Problem(shop,Markets.Site(Value(addr)))!="")return "地址栏正在编辑或页面已切换";
            if(!SameTabs(tabs,CleanTabs(root)))return "标签页已变化";
            if(!SameWindow()||stop.IsCancellationRequested)return "已停止或窗口有变化";
            var old=new HashSet<IntPtr>(Owned(handle));
            if(stop.IsCancellationRequested||!SameWindow())return "已停止或窗口有变化";
            if(!PostMessage(handle,0x0010,IntPtr.Zero,IntPtr.Zero))return "紫鸟没有接受关闭请求";
            return WaitForClose(old,stop,note);
        }
    }
    internal static bool Target(string raw){
        Uri uri;
        if(!Markets.Seller(Markets.AsUrl(raw),out uri))return false;
        if(Regex.IsMatch(Uri.UnescapeDataString(uri.Query+uri.Fragment),@"(?:^|[?&#])(edit|create|draft|redirect|redirect_url|return_url|next|upload|dialog|detail)(?:=|&|$)",RegexOptions.IgnoreCase))return false;
        string path=uri.AbsolutePath.TrimEnd('/');
        return path=="/ads-creation/dashboard" || path=="/ads-creation";
    }
    internal static string Value(A e){
        if(e==null)return "";
        try{return e.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string??"";}catch{return "";}
    }
    internal static A Document(IntPtr window) {
        if(!IsZiNiao(window))return null;
        var root=A.FromHandle(window);
        if(root==null)return null;
        var doc=root.FindFirst(Scope.Descendants, new PropertyCondition(A.ControlTypeProperty,C.Document));
        if(doc==null)return null;
        string uri=Value(doc);
        if(!String.IsNullOrWhiteSpace(uri))return Target(uri)?doc:null;
        var address=root.FindFirst(Scope.Descendants,new AndCondition(
            new PropertyCondition(A.ControlTypeProperty,C.Edit),
            new PropertyCondition(A.AutomationIdProperty,"view_1012")));
        if(address!=null && !address.Current.HasKeyboardFocus && Target(Value(address)))return doc;
        return null;
    }
    internal static string Source(IntPtr hwnd,A doc){
        var url=Value(doc);
        if(String.IsNullOrWhiteSpace(url))url=SellerUrl(A.FromHandle(hwnd),doc);
        return Target(url)?Markets.AsUrl(url):"";
    }
    internal static bool AdTabLabel(string caption){
        string token=(caption??"").Trim().Split(' ')[0];
        return Target(token);
    }
    internal static string WindowName(IntPtr hwnd) {
        string candidate=OwnedTitle(hwnd);
        if(Common.Match(candidate)!=null)return Common.Match(candidate);
        if(Common.Flat(candidate).StartsWith(Common.Flat(Common.Prefix))&&Common.IsReasonable(candidate))return candidate;
        var root=A.FromHandle(hwnd);
        if(root==null)return null;
        string label=root.Current.Name??"";
        if(Common.Match(label)!=null)return Common.Match(label);
        if(Common.Flat(label).StartsWith(Common.Flat(Common.Prefix)) && Common.IsReasonable(label))return label;
        // New staff may label their ZiNiao stores differently. Only treat a custom title as a hint.
        // A recognized seller origin and an exact ad account match are still required for export.
        if(Common.IsReasonable(label) && !Regex.IsMatch(label,@"(chromium|chrome|seller\-|\.com|seller center|商家中心|浏览器|管理中心|店铺广告|TikTok Shop$)",RegexOptions.IgnoreCase))
            return label.Trim();
        return null;
    }
    internal static List<A> BrowserTabs(A root){
        var tabs=root.FindAll(Scope.Descendants,new PropertyCondition(A.AutomationIdProperty,"view_20"));
        return tabs.Cast<A>().Where(t=>t.Current.ControlType==C.TabItem).ToList();
    }
    internal static IEnumerable<string> WindowReport(IntPtr hwnd) {
        var root=A.FromHandle(hwnd);
        if(root==null)yield break;
        var doc=root.FindFirst(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
        string url=SellerUrl(root,doc);
        if(!Target(url)&&!ListRoute(url)){
            string name=WindowName(hwnd);
            if(!Common.IsReasonable(name)||!HomeAddress(Value(doc)))yield break;
            if(!BuiltinWelcome(root,doc)){
                yield return name+"  紫鸟首页  等待核实浏览器标识";
                yield break;
            }
            var owner=Unique(doc,C.Text,name);
            var entry=Unique(doc,C.Button,"打开账号");
            A site,region;string label;
            string expected=Markets.FullLabel(name);
            if(expected==""){
                var platform=BrowserPart(root,C.Button,"view_1011");
                if(platform!=null)expected=Markets.Segment(platform.Current.Name);
            }
            var located=HomeSite(doc,owner,name,expected,out site,out region,out label);
            object start;
            string step=owner==null?"等待核对店名":!located?"等待核对站点":
                entry==null||!entry.Current.IsEnabled||!entry.TryGetCurrentPattern(InvokePattern.Pattern,out start)?"等待打开账号按钮":
                BrowserTabs(root).Count!=1?"有多个标签页":"已核对店名、站点和入口";
            yield return name+"  紫鸟首页  "+step;
            yield break;
        }
        var alias=WindowName(hwnd);
        var tabs=BrowserTabs(root);
        var ads=tabs.Count(tab=>AdTabLabel(tab.Current.Name));
        yield return (alias??"未识别账户")+"  "+(Target(url)?"广告数据面板":"商家中心列表")+"  "+(IsIconic(hwnd)?"最小化":"已展开")+"  广告标签 "+ads;
    }
    internal static string SellerUrl(A root,A doc) {
        if(root==null || doc==null)return "";
        string url=Value(doc);
        if(String.IsNullOrWhiteSpace(url)){
            var address=root.FindFirst(Scope.Descendants,new AndCondition(new PropertyCondition(A.AutomationIdProperty,"view_1012"),new PropertyCondition(A.ControlTypeProperty,C.Edit)));
            if(address==null||address.Current.HasKeyboardFocus)return "";
            url=Value(address);
        }
        return Markets.AsUrl(url);
    }
    // Recognize the sign-in route only. Never inspect or fill any login field.
    internal static bool SellerLogin(string url){
        Uri uri;
        return Markets.Seller(url,out uri)&&uri.AbsolutePath.TrimEnd('/')=="/account/login";
    }
    internal static bool AwaitingSignIn(IntPtr hwnd,string shop){
        if(!IsZiNiao(hwnd)||!IsWindowEnabled(hwnd)||!Launcher.Same(WindowName(hwnd),shop))return false;
        var root=A.FromHandle(hwnd);
        if(root==null)return false;
        var doc=root.FindFirst(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
        return doc!=null&&SellerLogin(SellerUrl(root,doc));
    }
    internal static bool ListRoute(string url){
        Uri uri;
        if(!Markets.Seller(url,out uri))return false;
        if(!new[]{"/product/manage","/homepage","/setup","/order","/compass/data-overview","/compass/product-analysis"}.Contains(uri.AbsolutePath.TrimEnd('/')))return false;
        return !Regex.IsMatch(Uri.UnescapeDataString(uri.Query+uri.Fragment),@"(redirect|edit|create|detail|dialog|draft|upload|return_url|[?&#]next=)",RegexOptions.IgnoreCase);
    }
    // Chromium exposes web dialogs as Window controls or with UIA IsDialog.
    // Older Framework builds don't expose the latter property.
    static AutomationProperty DialogFlag(){
        var field=typeof(A).GetField("IsDialogProperty");
        return field==null?null:field.GetValue(null) as AutomationProperty;
    }
    static readonly AutomationProperty dialogFlag=DialogFlag();
    static readonly System.Windows.Automation.Condition windowsOnly=
        new PropertyCondition(A.ControlTypeProperty,C.Window);
    static readonly System.Windows.Automation.Condition dialogs=dialogFlag==null?windowsOnly:
        new OrCondition(windowsOnly,new PropertyCondition(dialogFlag,true));
    internal static bool InSurface(A element,A surface){
        // A label such as "Shop Ads" inside the promotional card can never
        // become a menu target, including if the card uses a nested sidebar.
        if(element==null||surface==null)return false;
        var n=element;
        for(int depth=0;n!=null&&depth<32;depth++){
            if(Automation.Compare(n,surface))return depth>0;
            var role=n.Current.ControlType;
            if(role==C.Document||role==C.Window||
               dialogFlag!=null&&Object.Equals(n.GetCurrentPropertyValue(dialogFlag,true),true))return false;
            n=TreeWalker.RawViewWalker.GetParent(n);
        }
        return false;
    }
    internal static A Navigation(A doc){
        if(doc==null)return null;
        var panels=doc.FindAll(Scope.Descendants,new PropertyCondition(A.AutomationIdProperty,"sidebar"));
        var matches=panels.Cast<A>().Where(n=>InSurface(n,doc)).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
    }
    static A Unique(A parent,C type,string label){
        if(parent==null)return null;
        System.Windows.Automation.Condition title=new PropertyCondition(A.NameProperty,label);
        if(label=="店铺广告")title=new OrCondition(title,new PropertyCondition(A.NameProperty,"Shop Ads",PropertyConditionFlags.IgnoreCase));
        if(label=="首页")title=new OrCondition(title,new PropertyCondition(A.NameProperty,"Home",PropertyConditionFlags.IgnoreCase));
        if(label=="营销")title=new OrCondition(title,new PropertyCondition(A.NameProperty,"Marketing",PropertyConditionFlags.IgnoreCase));
        var all=parent.FindAll(Scope.Descendants,new AndCondition(new PropertyCondition(A.ControlTypeProperty,type),title));
        return all.Count==1?all[0]:null;
    }
    internal static bool Homepage(string url) {
        return ListRoute(url)&&new Uri(url).AbsolutePath.TrimEnd('/')=="/homepage";
    }
    // Inspect promotional notices only for *navigation*. Do not weaken the
    // dialog check when closing a shop or handling a report or a native window.
    internal static bool ActiveEdit(A doc,string source,out bool notice) {
        EventCode reason;
        return ActiveEdit(doc,source,out notice,out reason);
    }
    internal static bool ActiveEdit(A doc,string source,out bool notice,out EventCode reason) {
        notice=false;reason=EventCode.编辑或表单;
        if(doc==null)return true;
        var modals=doc.FindAll(Scope.Descendants,dialogs);
        if(modals.Count>0){
            if(!SidebarNotice.Supports(source)||modals.Count>6){reason=EventCode.需要人工确认;return true;}
            foreach(A popup in modals)if(!SidebarNotice.Read(popup,out reason))return true;
            reason=EventCode.编辑或表单;
            notice=true;
        }
        // Only the seller landing page may be used. No onboarding form, no
        // editor or confirmation in progress, no actions outside the sidebar.
        Uri landing;
        if(Uri.TryCreate(Value(doc),UriKind.Absolute,out landing)&&landing.AbsolutePath.TrimEnd('/')=="/setup"){
            var fields=doc.FindAll(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Edit));
            if(fields.Count>0)return true;
        }
        var focus=doc.FindFirst(Scope.Descendants,new AndCondition(new PropertyCondition(A.ControlTypeProperty,C.Edit),new PropertyCondition(A.HasKeyboardFocusProperty,true)));
        if(focus!=null){
            if(!ProductRoute.IsProduct(source)||!ProductRoute.Named(focus.Current.Name,"开始日期","结束日期","Start date","End date"))return true;
            var dates=doc.FindAll(Scope.Descendants,new PropertyCondition(A.AutomationIdProperty,"page-title-datepicker"));
            if(dates.Count!=1||!InSurface(dates[0],doc)||!InSurface(focus,dates[0]))return true;
        }
        return doc.FindFirst(Scope.Descendants,new OrCondition(new PropertyCondition(A.NameProperty,"保存更改"),new PropertyCondition(A.NameProperty,"批量编辑中"),new PropertyCondition(A.NameProperty,"未保存更改"),new PropertyCondition(A.NameProperty,"放弃修改"),new PropertyCondition(A.NameProperty,"取消编辑"),new PropertyCondition(A.NameProperty,"Unsaved changes"),new PropertyCondition(A.NameProperty,"Save changes"),new PropertyCondition(A.NameProperty,"Cancel editing"),new PropertyCondition(A.NameProperty,"Discard changes")))!=null;
    }
    // The first tab supplied by ZiNiao itself is often an account welcome page.
    // Open only its account button, never type a URL or interact with a login form.
    internal static bool WelcomeUrl(string value){
        Uri uri;
        return Uri.TryCreate(value,UriKind.Absolute,out uri)&&uri.Scheme=="chrome-extension"&&uri.UserInfo==""&&
            (uri.Host=="nhknikdpkoonnbkohmlcambipaiemnhm"||uri.Host=="oilkkecllafgkiekkoaoidkeicfbmpce")&&
            uri.IsDefaultPort&&uri.AbsolutePath=="/index.html";
    }
    // Each ZiNiao environment may have a different built-in extension ID.
    // For unlisted IDs require browser-owned chrome OUTSIDE the web document,
    // the account/home labels, the exact shop, and an unambiguous action.
    internal static bool HomeAddress(string url){
        Uri u;
        return Uri.TryCreate(url,UriKind.Absolute,out u)&&u.Scheme=="chrome-extension"&&u.UserInfo==""&&
           u.IsDefaultPort&&Regex.IsMatch(u.Host,@"^[a-p]{32}$")&&u.AbsolutePath=="/index.html"&&u.Query==""&&u.Fragment=="";
    }
    internal static bool HomeBrand(string address,string market){
        return Common.Flat(address)=="跨境电商账号安全提速系统"&&Markets.Segment(market)!="";
    }
    internal static A BrowserPart(A root,C role,string id){
        var hits=root.FindAll(Scope.Descendants,new AndCondition(new PropertyCondition(A.AutomationIdProperty,id),
            new PropertyCondition(A.ControlTypeProperty,role)));
        if(hits.Count!=1)return null;
        var current=hits[0];
        for(int i=0;i<14&&current!=null;i++){
            if(current.Current.ControlType==C.Document)return null;
            if(Automation.Compare(current,root))return hits[0];
            current=TreeWalker.RawViewWalker.GetParent(current);
        }
        return null;
    }
    static bool BuiltinWelcome(A root,A doc){
        if(root==null||doc==null||doc.Current.ControlType!=C.Document)return false;
        string origin=Value(doc);
        if(WelcomeUrl(origin))return true;
        if(!HomeAddress(origin)||doc.Current.AutomationId!="RootWebArea")return false;
        var address=BrowserPart(root,C.Edit,"view_1012");
        var platform=BrowserPart(root,C.Button,"view_1011");
        if(address==null||platform==null||address.Current.HasKeyboardFocus||
           !HomeBrand(Value(address),platform.Current.Name))return false;
        return Unique(doc,C.Text,"网络安全检测")!=null&&Unique(doc,C.Text,"环境安全检测")!=null&&
             Unique(doc,C.Text,"线路安全检测")!=null&&Value(doc)==origin;
    }
    // Read the platform immediately before the unique account name. The name
    // itself can contain a country and a shop type, as can text elsewhere on
    // the welcome page. Neither is an alternative to the platform label.
    internal static string HomeSiteLabel(string prefix,string tail,string shop,string expected){
        string a=(prefix??"").Trim(), b=(tail??"").Trim();
        if(b.Length==0||b.Length>150||String.IsNullOrWhiteSpace(shop)||Launcher.Same(b,shop))return "";
        bool split=Common.Flat(a)=="tiktokshop-";
        if(split&&(Markets.Platform(b)||b.Length>60))return "";
        string label=split?a+b:b;
        if(!Markets.Platform(label)||Launcher.Same(label,shop)||Common.Flat(label)=="tiktokshop-")return "";
        if(!String.IsNullOrWhiteSpace(expected)){
            if(!Markets.Platform(expected)||!Launcher.Same(label,expected))return "";
        }else if(split&&Markets.PlatformCode(label)=="")return "";
        return label;
    }
    static bool HomeSite(A doc,A owner,string shop,string expected,out A site,out A region,out string label){
        site=region=null;label="";
        if(owner==null||!Launcher.Same(owner.Current.Name,shop))return false;
        var texts=doc.FindAll(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Text));
        // Compare element identities, not text from the login and network sections.
        for(int i=1;i<texts.Count;i++){
            if(!Automation.Compare(texts[i],owner))continue;
            region=texts[i-1];
            var previous=i>=2?texts[i-2]:null;
            var prefix=previous==null?"":previous.Current.Name;
            site=Common.Flat(prefix)=="tiktokshop-"?previous:region;
            label=HomeSiteLabel(prefix,region.Current.Name,shop,expected);
            return label.Length>0;
        }
        return false;
    }
    internal static bool TryWelcome(IntPtr hwnd,string shop,CancellationToken stop,Action<string> phase) {
        if(!IsZiNiao(hwnd)||!IsWindowEnabled(hwnd)||!Launcher.Same(WindowName(hwnd),shop))return false;
        var root=A.FromHandle(hwnd);
        var doc=root.FindFirst(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
        if(!BuiltinWelcome(root,doc))return false;
        var owner=Unique(doc,C.Text,WindowName(hwnd));
        var enter=Unique(doc,C.Button,"打开账号");
        string expected=Markets.FullLabel(shop);
        if(expected==""){
            var platform=BrowserPart(root,C.Button,"view_1011");
            if(platform!=null)expected=Markets.Segment(platform.Current.Name);
        }
        A site,region;string label;
        if(enter==null||!HomeSite(doc,owner,shop,expected,out site,out region,out label))return false;
        Markets.Check(shop,Markets.PlatformCode(label),true);
        var tabs=BrowserTabs(root);
        var ads=tabs.Where(t=>AdTabLabel(t.Current.Name)).ToArray();
        object press;
        if(ads.Length==1&&ads[0].TryGetCurrentPattern(SelectionItemPattern.Pattern,out press)){
            stop.ThrowIfCancellationRequested();
            if(!BuiltinWelcome(root,doc)||!Launcher.Same(WindowName(hwnd),shop)||!AdTabLabel(ads[0].Current.Name))return false;
            Markets.Check(shop,Markets.Site(ads[0].Current.Name.Trim().Split(' ')[0]));
            phase("选中已有广告页");((SelectionItemPattern)press).Select();
            return true;
        }
        if(tabs.Count!=1||ads.Length!=0)throw new Issue("该店已打开多个页面。请选中商家中心或广告页，再点继续。");
        if(!enter.Current.IsEnabled || !enter.TryGetCurrentPattern(InvokePattern.Pattern,out press))return false;
        stop.ThrowIfCancellationRequested();
        if(!IsZiNiao(hwnd)||!BuiltinWelcome(root,doc)||!Launcher.Same(WindowName(hwnd),shop)||!Launcher.Same(owner.Current.Name,shop)||
            !Launcher.Same(site==region?site.Current.Name:site.Current.Name+region.Current.Name,label)||enter.Current.Name!="打开账号")return false;
        phase("打开商家中心");
        ((InvokePattern)press).Invoke();
        return true;
    }
    internal static Page Candidate(IntPtr hwnd){
        EventCode? blocked;
        return Candidate(hwnd,out blocked);
    }
    internal static Page Candidate(IntPtr hwnd,out EventCode? blocked) {
        blocked=null;
        if(!IsZiNiao(hwnd)||!IsWindowEnabled(hwnd))return null;
        string shop=WindowName(hwnd);if(shop==null)return null;
        var root=A.FromHandle(hwnd);
        var doc=root.FindFirst(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
        string url=SellerUrl(root,doc);
        if(!ListRoute(url))return null;
        var omnibox=BrowserPart(root,C.Edit,"view_1012");
        if(omnibox!=null&&omnibox.Current.HasKeyboardFocus){blocked=EventCode.编辑或表单;return null;}
        bool compass=ProductRoute.IsProduct(url);
        string site=Markets.Site(url);
        bool notice;
        EventCode reason;
        if(ActiveEdit(doc,url,out notice,out reason)){blocked=reason;return null;}
        // An existing, verified Ads tab remains usable even when the sidebar is collapsed.
        var tabs=AdTabs(root);
        if(tabs.Count==1)return new Page{Window=hwnd,Shop=shop,Site=Markets.Merge(site,Markets.Site(tabs[0].Current.Name.Trim().Split(' ')[0])),Pending=1,Notice=notice,Compass=compass};
        if(tabs.Count>1){blocked=EventCode.入口缺失或不唯一;return null;}
        var nav=Navigation(doc);
        if(nav!=null&&(AdLabelPresent(nav)||Titled(nav,"营销","Marketing").Length>0||FromList(url)&&Unique(nav,C.Hyperlink,"首页")!=null))
            return new Page{Window=hwnd,Shop=shop,Site=site,Pending=2,Notice=notice,Compass=compass};
        if(compass||ProductRoute.IsOverview(url)||nav!=null&&ProductRoute.HasLink(nav))
            return new Page{Window=hwnd,Shop=shop,Site=site,Pending=3,Notice=notice,Compass=compass};
        if(notice)blocked=EventCode.入口缺失或不唯一;
        return null;
    }
    static A VerifiedSide(IntPtr hwnd,string shop,out string url){
        url="";
        if(!IsZiNiao(hwnd)||!IsWindowEnabled(hwnd)||WindowName(hwnd)!=shop||SaveReportDialog.Find(hwnd)!=IntPtr.Zero)return null;
        var root=A.FromHandle(hwnd);
        var doc=root.FindFirst(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
        url=SellerUrl(root,doc);
        bool notice;
        if(!ListRoute(url)||ActiveEdit(doc,url,out notice))return null;
        var omnibox=BrowserPart(root,C.Edit,"view_1012");
        if(omnibox!=null&&omnibox.Current.HasKeyboardFocus)return null;
        Markets.Check(shop,Markets.Site(url));
        return Navigation(doc);
    }
    static A VerifiedSide(IntPtr hwnd,string shop){
        string url;
        return VerifiedSide(hwnd,shop,out url);
    }
    // Accept only actual Seller Center sidebar controls. Menus have different
    // accessibility shapes on compact analytics, orders and full-width pages.
    internal static bool ReadyAdLink(string target,string title,string child,bool enabled,bool invokable){
        return enabled&&invokable&&Target(target)&&Portal.Is(Common.Flat(title),"店铺广告")&&Portal.Is(Common.Flat(child),"店铺广告");
    }
    internal static bool StableAdLink(string before,string after){
        return !String.IsNullOrEmpty(after)&&before==after&&Target(after);
    }
    internal sealed class AdRoute {
        internal A Link,Action,Menu;
        internal string Url;
        internal InvokePattern Command;
        internal bool Same(AdRoute other){
            return other!=null&&Url!=""&&Url==other.Url&&Automation.Compare(Link,other.Link)&&
                Automation.Compare(Menu,other.Menu)&&Automation.Compare(Action,other.Action);
        }
    }
    internal static bool CompatibleAdTarget(string source,string target){
        return ListRoute(source)&&Target(target)&&Markets.Merge(Markets.Site(source),Markets.Site(target))!="!";
    }
    internal static bool FromList(string url){
        return ListRoute(url)&&new[]{"/compass/product-analysis","/compass/data-overview","/order","/product/manage"}
            .Contains(new Uri(url).AbsolutePath.TrimEnd('/'));
    }
    internal static bool SameHome(string source,string dest){
        Uri current,home;string country,site;
        if(!FromList(source)||!Markets.Seller(source,out current,out country)||!Markets.Seller(dest,out home,out site)||
           home.Host!=current.Host||home.AbsolutePath.TrimEnd('/')!="/homepage"||home.Fragment!=""||
           site==""||country!=site)return false;
        return home.Query==""||Regex.IsMatch(home.Query,@"^\?shop_?region=[a-z]{2}$",RegexOptions.IgnoreCase);
    }
    static bool InSide(A node,A side){
        if(node==null||side==null||!side.Current.IsEnabled||!InSurface(node,side))return false;
        for(var n=TreeWalker.RawViewWalker.GetParent(node);n!=null;n=TreeWalker.RawViewWalker.GetParent(n)){
            if(Automation.Compare(n,side))return true;
            var role=n.Current.ControlType;
            if(!n.Current.IsEnabled||role==C.Hyperlink||role==C.Button||role==C.Edit||role==C.ComboBox||
               role==C.CheckBox||role==C.RadioButton||role==C.MenuItem||role==C.DataItem||role==C.Table)return false;
        }
        return false;
    }
    static bool MatchesTitle(A node,string name){
        return Portal.Is(Common.Flat(node.Current.Name),name);
    }
    static bool PlainDecoration(A node,string label){
        var role=node.Current.ControlType;
        if(role!=C.Group&&role!=C.Pane&&role!=C.Image&&role!=C.Text&&role!=C.Custom)return false;
        if(role!=C.Image&&!String.IsNullOrWhiteSpace(node.Current.Name)&&!MatchesTitle(node,label))return false;
        object p;
        return !node.TryGetCurrentPattern(InvokePattern.Pattern,out p)&&!node.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out p)&&
               !node.TryGetCurrentPattern(TogglePattern.Pattern,out p)&&Value(node)=="";
    }
    static A[] Titled(A side,string title,string english){
        if(side==null)return new A[0];
        return side.FindAll(Scope.Descendants,new OrCondition(new PropertyCondition(A.NameProperty,title),
            new PropertyCondition(A.NameProperty,english,PropertyConditionFlags.IgnoreCase))).Cast<A>().ToArray();
    }
    static bool AdLabelPresent(A side){return Titled(side,"店铺广告","Shop Ads").Length>0;}
    static AdRoute SideLink(A side,string source,bool home){
        string title=home?"首页":"店铺广告";
        var named=Titled(side,title,home?"Home":"Shop Ads");
        var links=named.Where(t=>t.Current.ControlType==C.Hyperlink).ToArray();
        if(links.Length!=1)return null;
        var link=links[0];
        if(!link.Current.IsEnabled||!InSide(link,side)||named.Any(n=>!Automation.Compare(n,link)&&!InSurface(n,link)))return null;
        string target=Value(link);
        if(home?!SameHome(source,target):!CompatibleAdTarget(source,target))return null;
        var nodes=link.FindAll(Scope.Descendants,System.Windows.Automation.Condition.TrueCondition);
        if(nodes.Count>24)return null;
        A menu=null;
        foreach(A n in nodes){
            if(n.Current.ControlType==C.MenuItem){
                if(menu!=null||!MatchesTitle(n,title)||!n.Current.IsEnabled||!InSurface(n,link))return null;
                string url=Value(n);
                if(url!=""&&url!=target)return null;
                menu=n;
            }else if(!PlainDecoration(n,title))return null;
        }
        // Some renderers expose Invoke only on the enclosing anchor, while
        // others expose it only on the menu item. No retry after a dispatch.
        A action=menu??link;
        object command;
        if(!action.TryGetCurrentPattern(InvokePattern.Pattern,out command)){
            if(menu==null||!link.TryGetCurrentPattern(InvokePattern.Pattern,out command))return null;
            action=link;
        }
        if(!home&&!ReadyAdLink(target,link.Current.Name,(menu??link).Current.Name,action.Current.IsEnabled,true))return null;
        return new AdRoute{Link=link,Menu=menu??link,Action=action,Url=target,Command=(InvokePattern)command};
    }
    internal static AdRoute ReadAdRoute(A side,string source){return SideLink(side,source,false);}
    internal static AdRoute ReadHomeRoute(A side,string source){
        return FromList(source)&&!AdLabelPresent(side)?SideLink(side,source,true):null;
    }
    static bool MarketingRole(C role){return role==C.Group||role==C.Text||role==C.MenuItem||role==C.Button;}
    internal static Action ExpandMarketing(A n){
        if(n==null||!n.Current.IsEnabled)return null;
        object action;
        if(n.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out action)){
            var expand=(ExpandCollapsePattern)action;
            if(expand.Current.ExpandCollapseState==ExpandCollapseState.Collapsed)return expand.Expand;
            if(expand.Current.ExpandCollapseState!=ExpandCollapseState.LeafNode)return null;
        }
        if(n.TryGetCurrentPattern(InvokePattern.Pattern,out action))return ((InvokePattern)action).Invoke;
        return null;
    }
    internal static A MarketingGroup(A side){
        if(side==null||AdLabelPresent(side))return null;
        var labels=Titled(side,"营销","Marketing");
        if(labels.Length<1||labels.Length>5||labels.Any(n=>!MarketingRole(n.Current.ControlType)||!n.Current.IsEnabled||!InSurface(n,side)))return null;
        // Multiple matching labels are allowed only for a single nested header
        // (e.g. MenuItem > Text). Two independent headers are ambiguous.
        var leaf=labels.FirstOrDefault(x=>labels.All(t=>Automation.Compare(t,x)||InSurface(x,t)));
        if(leaf==null)return null;
        A choice=null,top=null;
        var branch=new List<A>();
        for(A n=leaf;n!=null&&!Automation.Compare(n,side)&&branch.Count<6;n=TreeWalker.RawViewWalker.GetParent(n)){
            var role=n.Current.ControlType;
            if(!MarketingRole(role))break;
            if(!n.Current.IsEnabled||Value(n)!=""||!String.IsNullOrWhiteSpace(n.Current.Name)&&!MatchesTitle(n,"营销"))return null;
            if((role==C.MenuItem||role==C.Button)&&!MatchesTitle(n,"营销"))return null;
            object pattern;
            if(n.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out pattern)){
                var state=((ExpandCollapsePattern)pattern).Current.ExpandCollapseState;
                if(state==ExpandCollapseState.Expanded||state==ExpandCollapseState.PartiallyExpanded)return null;
                if(state==ExpandCollapseState.Collapsed)choice=n;
            }
            if(choice==null&&ExpandMarketing(n)!=null)choice=n;
            branch.Add(n);
            top=n;
            if(choice!=null&&labels.All(t=>branch.Any(a=>Automation.Compare(a,t)))&&role!=C.Text)break;
        }
        if(choice==null||top==null||!InSide(top,side))return null;
        var parent=TreeWalker.RawViewWalker.GetParent(top);
        if(parent!=null&&!Automation.Compare(parent,side)&&parent.Current.ControlType==C.Group&&
           !String.IsNullOrWhiteSpace(parent.Current.Name)&&!MatchesTitle(parent,"营销")&&ExpandMarketing(parent)!=null)return null;
        var nodes=top.FindAll(Scope.Descendants,System.Windows.Automation.Condition.TrueCondition);
        if(nodes.Count>24)return null;
        foreach(A n in nodes)if(!branch.Any(t=>Automation.Compare(t,n))&&!PlainDecoration(n,"营销"))return null;
        return choice;
    }
    static List<A> AdTabs(A root){
        return BrowserTabs(root).Where(t=>AdTabLabel(t.Current.Name)&&InSurface(t,root)).ToList();
    }
    static void CheckNavWindow(IntPtr hwnd,string shop){
        if(!IsZiNiao(hwnd)||!IsWindowEnabled(hwnd)||WindowName(hwnd)!=shop||SaveReportDialog.Find(hwnd)!=IntPtr.Zero)
            throw new Issue("店铺窗口、账号或保存弹窗发生变化，未继续切换。");
    }
    static void SelectAds(Page first,CancellationToken stop,Action<string> phase){
        var hwnd=first.Window;
        CheckNavWindow(hwnd,first.Shop);
        var before=AdTabs(A.FromHandle(hwnd));
        if(before.Count!=1)throw new Issue("店铺广告入口不唯一，未切换标签。");
        var address=ProductRoute.Token(before[0].Current.Name);
        Markets.Check(first.Shop,Markets.Merge(first.Site,Markets.Site(address)));
        var fresh=Candidate(hwnd);
        if(fresh==null||fresh.Pending!=1||fresh.Shop!=first.Shop||fresh.Site!=first.Site)
            throw new Issue("店铺页面已变化，请检查登录或弹窗后再继续。");
        var root=A.FromHandle(hwnd);
        var tabs=AdTabs(root);
        object action;
        if(tabs.Count!=1||!Automation.Compare(tabs[0],before[0])||!tabs[0].Current.IsEnabled||
           !StableAdLink(address,ProductRoute.Token(tabs[0].Current.Name))||
           !tabs[0].TryGetCurrentPattern(SelectionItemPattern.Pattern,out action))
            throw new Issue("无法确认已有的广告页，请在紫鸟选中该标签。");
        var pattern=(SelectionItemPattern)action;
        if(pattern.Current.IsSelected)return;
        phase("选中已有广告页");
        CheckNavWindow(hwnd,first.Shop);
        stop.ThrowIfCancellationRequested();
        pattern.Select();
    }
    static string OriginPhase(string url){
        switch(new Uri(url).AbsolutePath.TrimEnd('/')){
            case "/compass/product-analysis":return "从商品分析页进入";
            case "/compass/data-overview":return "从数据概览页进入";
            case "/order":return "从订单列表进入";
            case "/product/manage":return "从商品列表进入";
            default:return "从商家中心进入";
        }
    }
    // Only follow a real, re-read home anchor from the same seller site.
    // While returning home a stale copy of the old sidebar can remain visible.
    // Do not issue another action until the new document is verified.
    static bool AdEntry(IntPtr hwnd,string shop,CancellationToken stop,Action<string> phase){
        var timer=Stopwatch.StartNew();
        string page=null,returnTo=null,prior=null;
        bool expanded=false,noted=false,foundLabel=false;
        long lastAction=0,nextTabs=0;
        while(timer.Elapsed.TotalSeconds<18){
            stop.ThrowIfCancellationRequested();
            CheckNavWindow(hwnd,shop);
            Action command=null;
            string operation=null;
            AdRoute link=null;
            try{
                string source;
                var side=VerifiedSide(hwnd,shop,out source);
                if(side!=null){
                    if(page==null){page=source;phase(OriginPhase(page));}
                    if(page!=source){
                        if(returnTo==null||!SameHome(page,source))
                            throw new Issue("店铺页面已切换，未继续操作其他页面。");
                        page=source;returnTo=null;expanded=false;noted=false;foundLabel=false;
                        prior=null;lastAction=0;nextTabs=0;timer.Restart();
                        phase("已回到本店首页");
                    }
                    if(returnTo==null){
                        var route=ReadAdRoute(side,source);
                        bool present=route!=null||AdLabelPresent(side);
                        foundLabel|=present;
                        if(route!=null){
                            Markets.Check(shop,Markets.Site(route.Url));
                            if(StableAdLink(prior,route.Url)){link=route;operation="打开店铺广告";}
                        }else if(!present){
                            var header=expanded?null:MarketingGroup(side);
                            if(header!=null){
                                string latest;
                                var live=MarketingGroup(VerifiedSide(hwnd,shop,out latest));
                                if(source==latest&&live!=null&&Automation.Compare(header,live)){
                                    command=ExpandMarketing(live);
                                    operation="展开营销菜单";
                                }
                            }else if(!foundLabel&&FromList(source)&&timer.ElapsedMilliseconds-lastAction>=2200){
                                var home=ReadHomeRoute(side,source);
                                if(home!=null){
                                    link=home;operation="从本店首页重新进入";
                                }
                            }
                        }
                        prior=route==null?null:route.Url;
                        if(link!=null){
                            string latest;
                            var live=VerifiedSide(hwnd,shop,out latest);
                            var fresh=operation=="打开店铺广告"?ReadAdRoute(live,latest):ReadHomeRoute(live,latest);
                            if(source==latest&&link.Same(fresh))command=fresh.Command.Invoke;
                        }
                    }
                }else prior=null;
            }catch(Exception ex){
                if(!MayRead(ex))throw;
                command=null;prior=null;
            }
            // Never replay a command whose outcome is unknown. Revalidate the
            // window immediately before dispatch and never navigate by pixels.
            if(command!=null||timer.ElapsedMilliseconds>=nextTabs){
                nextTabs=timer.ElapsedMilliseconds+900;
                var tabs=AdTabs(A.FromHandle(hwnd));
                if(tabs.Count!=0){
                    var candidate=Candidate(hwnd);
                    if(tabs.Count!=1||candidate==null||candidate.Shop!=shop||candidate.Pending!=1)
                        throw new Issue("广告入口不唯一或页面已变化，请确认当前店铺。");
                    SelectAds(candidate,stop,phase);return true;
                }
            }
            if(command!=null){
                phase(operation);
                CheckNavWindow(hwnd,shop);
                stop.ThrowIfCancellationRequested();
                command();
                if(operation=="打开店铺广告")return false;
                if(operation=="从本店首页重新进入")returnTo=link.Url;
                else expanded=true;
                lastAction=timer.ElapsedMilliseconds;
                prior=null;
            }
            if(!noted&&timer.ElapsedMilliseconds>=1800){
                noted=true;
                phase(foundLabel?"正在核对广告链接":expanded?"等待店铺广告入口加载":"正在核对折叠菜单");
            }
            if(stop.WaitHandle.WaitOne(400))stop.ThrowIfCancellationRequested();
        }
        phase(returnTo!=null?"本店首页未就绪":foundLabel?"广告链接不可用":expanded?"营销菜单未出现广告入口":"营销菜单不可用");
        phase("入口不可调用");
        throw new Issue("无法确认店铺广告入口。请检查这家店的登录和广告权限，打开「店铺广告」后补齐缺表。");
    }
    internal static void OpenAds(Page entry,CancellationToken stop,Action<string> phase){
        Markets.Check(entry.Shop,entry.Site,true);
        if(entry.Pending==0)return;
        IntPtr hwnd=entry.Window;
        string shop=entry.Shop;
        stop.ThrowIfCancellationRequested();
        CheckNavWindow(hwnd,shop);
        var candidate=Candidate(hwnd);
        if(candidate==null||candidate.Shop!=shop)
            throw new Issue("店铺页面已经变化。请在紫鸟打开「店铺广告」，再点检测。");
        Markets.Check(shop,Markets.Merge(entry.Site,candidate.Site),true);
        if(candidate.Notice)phase("保留首页提示，直接进入店铺广告");
        bool selected=candidate.Pending==1;
        if(selected)SelectAds(candidate,stop,phase);
        else selected=AdEntry(hwnd,shop,stop,phase);
        var timer=Stopwatch.StartNew();
        phase("加载商品广告报表");
        while(timer.Elapsed.TotalSeconds<48){
            if(stop.WaitHandle.WaitOne(950))stop.ThrowIfCancellationRequested();
            CheckNavWindow(hwnd,shop);
            try{
                Page p=Page.Read(hwnd);
                if(p!=null && p.DisabledAccount && timer.Elapsed.TotalSeconds>3)throw new ShopDisabled();
                if(p==null&&!selected&&timer.Elapsed.TotalSeconds>=1.5){
                    // Some versions open a new tab in the same window but leave
                    // the old Seller Center page selected. Select at most once.
                    var next=Candidate(hwnd);
                    if(next!=null&&next.Shop==shop&&next.Pending==1){
                        Markets.Check(shop,Markets.Merge(entry.Site,next.Site));
                        selected=true;
                        SelectAds(next,stop,phase);
                        timer.Restart();
                        continue;
                    }
                }
                if(p==null && timer.Elapsed.TotalSeconds>10 && VerifiedSide(hwnd,shop)!=null)
                    throw new Issue("广告页未打开。请在对应紫鸟窗口点「营销 → 店铺广告」，然后重试。");
                if(p==null || p.Shop==null || !p.ProductView || p.Report<0 || p.Days.Count!=2)continue;
                Markets.Check(shop,p.Site,true);
                if(p.Shop!=shop)throw new Issue("窗口名与广告账户名不同。未导出，请点「刷新店铺」，认准广告账户后再试。");
                return;
            }catch(Exception e){if(!MayRead(e))throw;}
        }
        throw new Issue("广告报表尚未就绪，请核对登录状态，或将商家中心切到简体中文后点「获取紫鸟店铺」。");
    }
    internal static bool MayRead(Exception e) {
        return e is ElementNotAvailableException||e is InvalidOperationException||e is COMException||e is TimeoutException||e is ArgumentException;
    }
    internal static List<Page> Pages(){
        var pages=new List<Page>();
        foreach(IntPtr hwnd in Windows()){
            try{
                var p=Page.Read(hwnd);
                if(p==null || p.Shop==null)p=Candidate(hwnd);
                if(p!=null && p.Shop!=null)pages.Add(p);
            }catch(Exception e){if(!MayRead(e))throw;}
        }
        return pages;
    }
}
internal sealed class Item {
    internal int Index, End;
    internal A Element;
    internal Item Parent;
    internal string Name, Text, Help;
    internal string TagId="";
    internal C Role;
    internal Rect Bounds;
    internal bool Enabled;
    internal bool IsVisible { get {return !Bounds.IsEmpty && Bounds.Width>0 && Bounds.Height>0;} }
    internal double X {get{return Bounds.X+Bounds.Width/2;}}
    internal double Y {get{return Bounds.Y+Bounds.Height/2;}}
    internal bool Is(string s) {return Portal.Is(Text,s);}
    internal bool Under(C role){
        for(var n=Parent;n!=null;n=n.Parent) if(n.Role==role)return true;
        return false;
    }
    internal IEnumerable<Item> Parents(int distance) {
        var cur=this;
        for(int i=0;i<=distance && cur!=null;i++){yield return cur;cur=cur.Parent;}
    }
    internal bool Can(AutomationPattern pattern) {
        object obj;
        if(Element==null)return false;
        try{return Element.TryGetCurrentPattern(pattern,out obj);}catch{return false;}
    }
    internal string ShortType {get{return Role==null?"?":Role.ProgrammaticName.Substring(12);} }
}
internal sealed class Page {
    internal IntPtr Window;
    internal List<Item> Nodes=new List<Item>();
    internal int Pending=0;
    internal bool Notice;
    internal bool Compass;
    internal bool ProductVerified;
    internal int ListStart=-1;
    internal string Shop;
    internal string Site="";
    internal bool NeedRegion=false;
    internal Item DateButton;
    internal List<DateTime> Days=new List<DateTime>();
    internal int Report=-1;
    internal bool DisabledAccount {
        get { return ListStart<0 && Nodes.Any(n=>n.Is("账号已停用")&&!InData(n)) &&
            Nodes.Any(n=>!InData(n)&&n.Text.Contains(Common.Flat("你的账号已被 TikTok Shop 停用"))); }
    }
    internal bool Calendar {get{return Compass?ProductCalendar.Area(this).Count>0:Find("今天")!=null && Find("昨天")!=null && (Find("确认")!=null||Find("确定")!=null);} }
    internal bool Menu {get{return Option("汇总")!=null;} }
    internal bool ProductView {
        get {
            Item kind=Find("商品 GMV Max"), a=FilterTab(0), product=Find("商品"), b=FilterTab(1);
            if(kind==null||a==null||product==null||b==null||kind.Index>=a.Index||a.Index>=product.Index||product.Index>=b.Index)return false;
            return !Nodes.Any(x=>x.Index>ListStart&&(x.Role==C.HeaderItem||x.Under(C.Header))&&
                (x.Is("直播间")||x.Is("直播间 ID")||x.Is("直播间名称")||x.Is("主播账号")||x.Is("直播时长")));
        }
    }
    internal Item Option(string label) {
        if(label!="按天" && label!="汇总")return null;
        var start=Find("数据分组方式");
        if(start==null)return null;
        var end=Find("导出历史记录");
        int limit=Math.Min(start.Index+24,end==null?Nodes.Count:end.Index);
        var actions=Nodes.Where(n=>n.Index>start.Index && n.Index<limit && n.Is(label) && !InData(n)).ToList();
        if(actions.Count==1)return actions[0];
        var leaf=actions.Where(n=>!actions.Any(b=>b.Index>n.Index&&b.Index<n.End)).ToList();
        return leaf.Count==1?leaf[0]:null;
    }
    internal string Range {get{return Days.Count==2?(Days[0]==Days[1]?Common.Show(Days[0]):Common.Show(Days[0])+" 至 "+Common.Show(Days[1])):"日期未识别";}}
    internal bool Matches(Request q){return Days.Count==2 && Days[0]==q.Start && Days[1]==q.End;}
    internal static Page Read(IntPtr hwnd){
        var doc=Desktop.Document(hwnd);
        if(doc==null)return null;
        var origin=Desktop.Source(hwnd,doc);
        if(origin=="")return null;
        var p=Snapshot(doc,hwnd,Markets.Site(origin));
        var latest=Desktop.Source(hwnd,doc);
        if(latest==""||Markets.Site(latest)!=p.Site)return null;
        if(p.Shop!=null&&p.Site==""){
            var links=p.Nodes.Where(n=>n.Role==C.Hyperlink&&(n.Is("店铺广告")||n.Is("首页"))).ToArray();
            foreach(var a in links){
                var address=a.Element.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string;
                if(Desktop.Target(address)||Desktop.Homepage(address))p.Site=Markets.Merge(p.Site,Markets.Site(address));
            }
            p.NeedRegion=p.Site=="";
        }
        return p;
    }
    internal static Page Snapshot(A doc,IntPtr hwnd,string site,bool products=false){
        var p=new Page {Window=hwnd,Site=site,Compass=products};
        var r=new CacheRequest {TreeFilter=Automation.RawViewCondition,TreeScope=Scope.Subtree};
        foreach(var prop in new[]{A.NameProperty,A.ControlTypeProperty,A.BoundingRectangleProperty,A.IsEnabledProperty,A.HelpTextProperty})
            r.Add(prop);
        if(products)r.Add(A.AutomationIdProperty);
        p.Add(doc.GetUpdatedCache(r),null,0);
        if(!products)p.Identify();
        return p;
    }
    void Add(A el, Item parent,int depth) {
        if(el==null || depth>80 || Nodes.Count>30000)return;
        var cache=el.Cached;
        string name=cache.Name??"";
        var n=new Item{ Parent=parent,Index=Nodes.Count,Element=el,Name=name,Text=Common.Flat(name),Help=cache.HelpText??"",
            Role=cache.ControlType,Bounds=cache.BoundingRectangle,Enabled=cache.IsEnabled };
        if(Compass)n.TagId=cache.AutomationId??"";
        Nodes.Add(n);
        // Only headers and report controls are needed. Never act in a data row.
        if(n.Role!=C.ListItem || LooksLikeHistory(n) || PotentialCalendar(n)) {
            var children=el.CachedChildren;
            if(children!=null)foreach(A child in children)Add(child,n,depth+1);
        }
        n.End=Nodes.Count;
    }
    static bool PotentialCalendar(Item n) {return n.Name.Length<16 && !n.Under(C.Table);}
    internal void Identify(){
        var start=Nodes.FirstOrDefault(t=>t.Is("广告计划列表"));
        if(start==null || !Nodes.Any(t=>t.Is("广告数据面板")) || !Nodes.Any(t=>t.Is("商品 GMV Max")))return;
        ListStart=start.Index;
        var initial=Nodes.Where(t=>t.Index<ListStart).ToList();
        var primary=initial.FirstOrDefault(t=>t.Is("主要账号"));
        var tabs=initial.Where(t=>t.Role==C.TabItem && Common.IsReasonable(t.Name)
            && (primary==null?t.Text.StartsWith(Common.Flat(Common.Prefix))||Common.Match(t.Name)!=null:t.Index>primary.Index)).ToList();
        string name=null;
        if(tabs.Count>1) {
            var selected=new List<string>();
            foreach(var tab in tabs){
                object pattern;
                if(tab.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern) && ((SelectionItemPattern)pattern).Current.IsSelected)selected.Add(tab.Name.Trim());
            }
            if(selected.Count!=1)return;
            name=selected[0];
        } else if(tabs.Count==1)name=tabs[0].Name.Trim();
        if(primary!=null && name==null) {
            var prior=initial.LastOrDefault(x=>x.Index<primary.Index && primary.Index-x.Index<7 && x.Role==C.Text && Common.IsReasonable(x.Name));
            if(prior!=null)name=prior.Name.Trim();
        }
        if(name==null){
            var found=initial.Where(x=>x.Text!="" && Common.Match(x.Name)!=null).Select(x=>Common.Match(x.Name)).Distinct().ToArray();
            if(found.Length==1)name=found[0];
        }
        if(!Common.IsReasonable(name))return;
        Shop=Common.Match(name)??name;
        var dates=Nodes.Where(t=>t.Index>ListStart && t.Role==C.Button && t.Name.Length<100 && Common.GetDates(t.Name).Count==2 && !InData(t)).ToList();
        if(dates.Count==1){DateButton=dates[0]; Days=Common.GetDates(DateButton.Name);}
        // Chromium exposes column headers as nested DataItems on some Windows builds.
        var head=new List<Item>();
        foreach(var table in Nodes.Where(n=>n.Index>ListStart && (n.Role==C.Table||n.Role==C.DataGrid))) {
            var part=Nodes.GetRange(table.Index,table.End-table.Index);
            var first=part.FirstOrDefault(n=>n.Role==C.DataItem && !n.Under(C.DataItem));
            if(first!=null && first.End-first.Index>3)head.AddRange(Nodes.GetRange(first.Index,first.End-first.Index));
            else head.AddRange(part.Where(n=>n.Role==C.HeaderItem||n.Under(C.Header)));
        }
        if(head.Count==0)head.AddRange(Nodes.Where(n=>n.Index>ListStart && (n.Role==C.HeaderItem || n.Under(C.Header))));
        bool post=head.Any(t=>t.Is("作品 ID")||t.Is("TikTok 账号")||t.Is("探索状态"));
        bool plan=head.Any(t=>t.Is("开/关")||t.Is("排期时间")||t.Is("当前预算")||t.Is("目标 ROI"));
        if(post!=plan)Report=post?1:0;
    }
    internal static bool InData(Item t) { return t.Under(C.DataItem)||t.Under(C.Table)||t.Under(C.DataGrid); }
    internal static bool LooksLikeHistory(Item n){
        return n.Text.Contains("productcampaigndata") || n.Text.Contains("creativedata")||
            n.Text.Contains("商品广告计划数据")||n.Text.Contains("创意素材数据");
    }
    internal Item Find(string name) {
        return Nodes.FirstOrDefault(n=>n.Index>ListStart && n.Is(name) && !InData(n));
    }
    internal Item FilterTab(int kind){
        var active=Nodes.Where(t=>t.Index>ListStart && t.Is(Common.Types[kind]) && !InData(t) &&
                t.Role!=C.HeaderItem && t.Role!=C.Header && !t.Under(C.Header)).ToList();
        return active.FirstOrDefault();
    }
    internal Item ExportButton(){
        var results=Nodes.Where(t=>t.Index>ListStart && t.Is("导出") && t.Role==C.Button && !InData(t)).ToArray();
        return results.Length==1?results[0]:null;
    }
    internal List<Item> History(int kind,Request q) {
        var hits=Nodes.Where(t=>t.Index>ListStart && !InData(t) && LooksLikeHistory(t) && q.SameRange(t.Name)
            && (kind==0?(t.Text.Contains("productcampaigndata")||t.Text.Contains("商品广告计划数据")):
                (t.Text.Contains("creativedata")||t.Text.Contains("创意素材数据")))).ToList();
        var rows=hits.Where(t=>t.Role==C.ListItem).ToList();
        return rows.Count>0?rows:hits.Where(t=>!hits.Any(u=>u.Index<t.Index && u.End>t.Index)).ToList();
    }
    // Only a status INSIDE this entry is evidence about the export. History often
    // has several rows for one day, including both failed and successful attempts.
    internal static bool FailureText(string value) {
        string flat=Common.Flat(value).Replace("’","'");
        return new[]{"无法导出","导出失败","导出不成功","生成失败","未能导出","exportfailed","failedtoexport","unabletoexport",
            "couldn'texport","cannotexport","exportunsuccessful","can'texport","exporterror"}.Any(s=>flat.Contains(s));
    }
    static bool BusyText(string flat){
        return new[]{"导出中","生成中","正在生成","处理中","准备中","排队中","exporting","generating","processing","preparing","queued"}.Any(s=>flat.Contains(s));
    }
    internal char RowState(Item row){
        if(row==null||row.Index<0||row.End<=row.Index||row.End>Nodes.Count)return '?';
        bool failure=false,processing=false;
        for(int i=row.Index;i<row.End;i++){
            var n=Nodes[i];
            if(i!=row.Index&&n.Role==C.ListItem)return '?';
            failure|=FailureText(n.Text)||FailureText(n.Help);
            processing|=BusyText(n.Text??"");
        }
        return processing?'P':failure?'F':'R';
    }
    internal bool FirstHistory(Item row){
        var heading=Find("导出历史记录");
        if(row==null||heading==null||row.Index<=heading.Index||row.Role!=C.ListItem)return false;
        var front=Nodes.FirstOrDefault(t=>t.Index>heading.Index&&t.Role==C.ListItem&&!InData(t)&&LooksLikeHistory(t));
        return front==row;
    }
    internal bool HistoryBusy() {
        return Nodes.Any(t=>t.Index>ListStart && !InData(t) && new[]{"导出中","生成中","正在生成","处理中","准备中","导出任务创建成功","exporting","preparing","generating","processing"}.Any(s=>t.Text.Contains(s))&&t.Text.Length<65);
    }
    static readonly string[] Prohibited={"修改","创建广告","加热","关闭广告","暂停投放","删除","修改推广系列","下一步","开启广告","启用","编辑","移除","确定关闭","保存"};
    internal bool SafeArea(Item h,Item source,bool calendar) {
        if(h==null || source==null || !h.Enabled || h.Element==null || h.Index<=ListStart || h.End-h.Index>28 ||
             h.Role==C.CheckBox || h.Role==C.Hyperlink || h.Role==C.Window || h.Role==C.Document || h.Role==C.DataGrid ||
             h.Role==C.Table || h.Role==C.ToolBar || h.Role==C.Slider || h.Role==C.Edit || (!calendar && InData(h)))return false;
        var entries=Nodes.GetRange(h.Index,h.End-h.Index);
        if(entries.Any(t=>Prohibited.Any(s=>t.Is(s))||t.Role==C.CheckBox))return false;
        if(source!=h){
            var others=entries.Where(t=>t!=h && t!=source && t.Text!="" && !t.Is(source.Text) && t.Role!=C.Image && t.Role!=C.ToolTip).ToList();
            if(others.Any(x=>x.Role==C.Button|| x.Role==C.Hyperlink || x.Role==C.Text && x.Text!="?" && x.Text!="i"))return false;
        }
        return true;
    }
    // A minimized window has no trustworthy hit-test coordinates. Use only
    // standard accessible actions in that path, including the final grouping.
    internal bool DirectOption(Item source){
        if(source==null||!source.Enabled||source.Element==null||source.Under(C.Window)||
            (source!=Option("按天")&&source!=Option("汇总"))||
            Common.Flat(source.Element.Current.Name)!=source.Text)return false;
        return source.Parents(3).Any(n=>SafeArea(n,source,false)&&n.Can(InvokePattern.Pattern));
    }
    internal bool Perform(Item source,bool calendar=false,bool directOnly=false,Action dispatch=null) {
        if(source==null||!source.Enabled||source.Element==null||(!calendar&&source.Under(C.Window)))return false;
        if(calendar){
            if(!Calendar||!CalendarTools.Contains(this,source))return false;
        }else{
            bool history=source.Parents(4).Any(t=>t.Role==C.ListItem&&LooksLikeHistory(t));
            if(source!=DateButton && source!=FilterTab(0) && source!=FilterTab(1) && source!=ExportButton() &&
                source!=Option("按天") && source!=Option("汇总") && !history)return false;
        }
        if(Common.Flat(source.Element.Current.Name)!=source.Text)return false;
        foreach(var n in source.Parents(3)){
            if(!SafeArea(n,source,calendar))continue;
            object action;
            if(dispatch==null&&n.Role==C.TabItem && n.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out action)){
                ((SelectionItemPattern)action).Select(); return true;
            }
            if(n.Element.TryGetCurrentPattern(InvokePattern.Pattern,out action)){
                if(dispatch!=null)dispatch();
                ((InvokePattern)action).Invoke(); return true;
            }
            if(dispatch==null&&n.Role==C.Button && n.Element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out action)){
                var p=(ExpandCollapsePattern)action;
                if(p.Current.ExpandCollapseState==ExpandCollapseState.Collapsed){p.Expand();return true;}
            }
        }
        return !directOnly && SafeArea(source,source,calendar) && Access.TryDefault(Window,source,calendar,dispatch);
    }
    // A second tab attempt may use its exact named accessibility action.
    internal bool AlternateTab(int kind){
        if((kind!=0&&kind!=1)||Report!=1-kind||!ProductView||Menu||Calendar||NeedRegion)return false;
        var tab=FilterTab(kind);
        if(tab==null||tab.Under(C.Window)||tab.Element==null||!tab.Is(Common.Types[kind])||!SafeArea(tab,tab,false))return false;
        try{
            return Desktop.IsWindowEnabled(Window)&&!Desktop.IsIconic(Window)&&Desktop.Document(Window)!=null&&
                Launcher.Same(Desktop.WindowName(Window),Shop)&&Access.TryDefault(Window,tab,false);
        }catch(Exception e){if(!Desktop.MayRead(e))throw;return false;}
    }
    internal bool DownloadRow(Item row){
        if(row==null||!LooksLikeHistory(row)||RowState(row)!='R'||!FirstHistory(row))return false;
        var children=Nodes.GetRange(row.Index,row.End-row.Index);
        foreach(var t in children.Where(t=>t.Is("下载")||t.Role==C.Button && String.IsNullOrEmpty(t.Text)&&(t.Help.Contains("下载")||Common.Flat(t.Help)=="download")))
            if(Perform(t))return true;
        var icons=children.Where(t=>t.Role==C.Image && (t.Text==""||t.Is("下载"))).ToList();
        if(icons.Count==1 && Perform(icons[0]))return true;
        return Perform(row);
    }
    internal string Capabilities(Item t) {
        if(t==null)return "未识别";
        var a=new List<string>();
        foreach(var n in t.Parents(3)){
            if(n==null)break;
            string v=n.ShortType;
            if(n.Can(InvokePattern.Pattern))v+="+Invoke";
            if(n.Can(SelectionItemPattern.Pattern))v+="+Select";
            if(n.Can(ExpandCollapsePattern.Pattern))v+="+Expand";
            if(!SafeArea(n,t,Calendar))v+="!";
            a.Add(v);
        }
        return String.Join("/",a);
    }
    internal IEnumerable<string> Describe() {
        yield return Shop+" · "+Range+" · "+(Report<0?"表格待识别":Common.Types[Report])+" · "+Nodes.Count+" 个元素";
        yield return "商品 GMV Max 列表  "+(ProductView?"已识别":"请核对页面");
        foreach(var state in Desktop.DownloadStatus(Window))yield return state;
        yield return "日期  "+Capabilities(DateButton);
        yield return "导出按钮  "+Capabilities(ExportButton());
        if(Menu)yield return "可选分组  "+(Option("按天")==null?"汇总":"按天、汇总");
        foreach(string label in new[]{"商品 GMV Max","广告计划","创意素材","导出","按天","汇总","昨天","确认","取消"}){
            var el=Find(label);
            if(el!=null)yield return label+"  "+Capabilities(el);
        }
        if(Calendar) {
            foreach(var x in CalendarTools.Debug(this))yield return x;
        }
    }
}
internal static class CalendarTools {
    static readonly string[] Months={"一","二","三","四","五","六","七","八","九","十","十一","十二"};
    internal static bool ParseMonth(string source,out DateTime date){
        date=default(DateTime);
        var m=Regex.Match(Common.Flat(source),@"^(20\d\d)年?([一二三四五六七八九十]{1,3}|[01]?\d)月$");
        if(!m.Success){
            DateTime named;
            if(!DateTime.TryParseExact(Common.Clean(source).Replace(",",""),new[]{"MMM yyyy","MMMM yyyy","yyyy MMM","yyyy MMMM"},CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out named)||named.Year<2000||named.Year>2099)return false;
            date=new DateTime(named.Year,named.Month,1);return true;
        }
        int month;
        if(!Int32.TryParse(m.Groups[2].Value,out month))month=Array.IndexOf(Months,m.Groups[2].Value)+1;
        if(month<1||month>12)return false;
        date=new DateTime(Int32.Parse(m.Groups[1].Value),month,1);return true;
    }
    static List<Item> Area(Page p) {
        if(p.Compass)return ProductCalendar.Area(p);
        var start=p.Find("今天");
        var yesterday=p.Find("昨天");
        var end=p.Find("确认")??p.Find("确定");
        if(start==null||yesterday==null||end==null)return new List<Item>();
        foreach(var node in start.Parents(15)){
            if(node.Index<=p.ListStart||node.End-node.Index>1000)break;
            if(yesterday.Index>=node.Index && yesterday.Index<node.End && end.Index>=node.Index && end.Index<node.End)
                return p.Nodes.GetRange(node.Index,node.End-node.Index);
        }
        if(end.Index>start.Index && end.Index-start.Index<950)
            return p.Nodes.GetRange(start.Index,end.Index-start.Index+1);
        return new List<Item>();
    }
    internal static bool Contains(Page p,Item target) {return Area(p).Contains(target);}
    internal static IEnumerable<string> Debug(Page p) {
        var area=Area(p);
        var titles=MonthTitles(area);
        yield return "日历月份  "+String.Join(" / ",titles.Select(t=>t.Key.ToString("yyyy-MM")));
        yield return "日历确认  "+(Confirm(p)==null?"未就绪":"可使用");
    }
    internal static List<KeyValuePair<DateTime,Item>> MonthTitles(List<Item> area) {
        var labels=area.Where(n=>n.Text!="" && n.Text.Length<=12).ToList();
        var found=new List<KeyValuePair<DateTime,Item>>();
        for(int i=0;i<labels.Count;i++){
            DateTime dt;var n=labels[i];
            bool got=ParseMonth(n.Text,out dt);
            if(!got && Regex.IsMatch(n.Text,@"^20\d\d年?$") && i+1<labels.Count)
                got=ParseMonth(n.Text+labels[i+1].Text,out dt);
            if(!got&&Regex.IsMatch(n.Text,@"^20\d\d年?$")&&i+2<labels.Count&&labels[i+1].Is("-"))
                got=ParseMonth(n.Text+labels[i+2].Text,out dt);
            if(got && !found.Any(t=>t.Key==dt))found.Add(new KeyValuePair<DateTime,Item>(dt,n));
        }
        return found;
    }
    static int Number(Item n){
        int day;return n.Text.Length<=2 && Int32.TryParse(n.Text,out day) && day>0 && day<=31?day:0;
    }
    internal static List<Item> FullMonth(List<Item> parts, DateTime target) {
        // Only accept the complete, unique day sequence. Reject faded adjacent-month dates.
        int days=DateTime.DaysInMonth(target.Year,target.Month);
        var raw=parts.Where(n=>Number(n)>0 && (n.Role==C.Text || n.Role==C.Button || n.Role==C.Custom || n.Role==C.DataItem)).ToList();
        var numbers=new List<Item>();
        foreach(var n in raw){
            if(numbers.Count>0 && Number(numbers.Last())==Number(n) && numbers.Last().End>n.Index)continue;
            numbers.Add(n);
        }
        var valid=new List<List<Item>>();
        for(int i=0;i+days<=numbers.Count;i++) {
            if(Number(numbers[i])!=1)continue;
            int j=1;
            while(j<days && Number(numbers[i+j])==j+1)j++;
            if(j==days)valid.Add(numbers.GetRange(i,days));
        }
        return valid.Count==1?valid[0]:null;
    }
    internal static Item Day(Page p,DateTime target){
        var area=Area(p);
        if(area.Count==0)return null;
        var exact=area.Where(n=>{
            if(n.Role==C.Edit || n.Role==C.HeaderItem)return false;
            var dates=Common.GetDates(n.Name);
            if(dates.Count==0 && Number(n)==target.Day)dates=Common.GetDates(n.Help);
            return dates.Count==1 && dates[0]==target && n.Enabled && n.Name.Length<=25;
        }).ToList();
        if(exact.Count==1)return exact[0];
        var titles=MonthTitles(area);
        var month=new DateTime(target.Year,target.Month,1);
        var header=titles.FirstOrDefault(t=>t.Key==month).Value;
        if(header==null)return null;
        foreach(var parent in header.Parents(12)) {
            if(parent.End-parent.Index>900||parent.Index<=p.ListStart)break;
            if(titles.Count(t=>t.Value.Index>=parent.Index && t.Value.Index<parent.End)>1)break;
            if(parent.End-parent.Index<28)continue;
            var cells=FullMonth(p.Nodes.GetRange(parent.Index,parent.End-parent.Index),target);
            if(cells!=null)return cells[target.Day-1];
        }
        if(titles.Count==2 && titles.All(t=>t.Value.IsVisible)) {
            var first=titles.OrderBy(t=>t.Value.X).First();
            var second=titles.OrderBy(t=>t.Value.X).Last();
            if(first.Key.AddMonths(1)!=second.Key || second.Value.X-first.Value.X<115)return null;
            double center=(first.Value.X+second.Value.X)/2;
            var group=area.Where(t=>t.IsVisible && t.Y>header.Y && ((t.X<center)==(month==first.Key))).ToList();
            var cells=FullMonth(group,target);
            if(cells!=null)return cells[target.Day-1];
        }
        return null;
    }
    internal static Item Move(Page p,DateTime target) {
        var area=Area(p);
        var months=MonthTitles(area);
        if(months.Count==0)return null;
        var mon=new DateTime(target.Year,target.Month,1);
        int direction=mon<months.Min(t=>t.Key)?-1:mon>months.Max(t=>t.Key)?1:0;
        if(direction==0)return null;
        string[] named=direction<0?new[]{"上个月","上一月","上月","previous month","prev month"}:new[]{"下个月","下一月","下月","next month"};
        var hits=area.Where(b=>named.Any(name=>b.Is(name)||Common.Flat(b.Help)==Common.Flat(name))).ToList();
        if(hits.Count==1)return hits[0];
        // Only use a pair of calendar header controls when their structure is unambiguous.
        if(months.Count!=2 || !months.All(m=>m.Value.IsVisible))return null;
        var left=months.OrderBy(t=>t.Value.X).First().Value;
        var right=months.OrderBy(t=>t.Value.X).Last().Value;
        if(right.X-left.X<115)return null;
        var arrows=area.Where(t=>t.Role==C.Button && t.IsVisible && t.Text=="" && t.Bounds.Width<55 && t.Bounds.Height<55 &&
            Math.Abs(t.Y-left.Y)<14 && (t.X<left.X-30 || t.X>right.X+30) && t.Can(InvokePattern.Pattern)).ToList();
        var prev=arrows.Where(t=>t.X<left.X).OrderBy(t=>t.X).ToList();
        var next=arrows.Where(t=>t.X>right.X).OrderBy(t=>t.X).ToList();
        if(prev.Count!=2||next.Count!=2)return null;
        return direction<0?prev[1]:next[0];
    }
    internal static Item Confirm(Page p){
        var area=Area(p);
        var ok=area.Where(t=>(t.Is("确认")||t.Is("确定")) && t.Role==C.Button && t.Enabled).ToList();
        if(ok.Count==1 && area.Any(t=>t.Is("取消")))return ok[0];
        return null;
    }
}
}
