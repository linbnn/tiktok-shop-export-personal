// Only the visible Account page of the local ZiNiao client is in scope.
// Never open profiles, read browser storage, or interact with authentication controls.
using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows;
using A=System.Windows.Automation.AutomationElement;
using C=System.Windows.Automation.ControlType;
using Scope=System.Windows.Automation.TreeScope;
namespace MyShop {
// A failed startup should leave the shop available for 补齐缺失表格
// without blocking the other selected shops at a confirmation dialog.
internal sealed class ShopLaunchTimeout : Exception {
    internal readonly bool Stale;
    internal readonly int Line;
    internal ShopLaunchTimeout(string reason,bool stale=false,[System.Runtime.CompilerServices.CallerLineNumber] int line=0):base(reason+"。请检查紫鸟，稍后点「补齐缺失表格」。"){Stale=stale;Line=line;}
}
internal sealed class ZiRow {
    internal string Name, Action;
    internal Item Label, Platform, Button;
}
internal sealed partial class Launcher {
    internal IntPtr Window;
    internal readonly List<Item> Nodes=new List<Item>();
    internal readonly List<ZiRow> Rows=new List<ZiRow>();
    private delegate bool Each(IntPtr hwnd,IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each fn,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint id);
    [StructLayout(LayoutKind.Sequential)] struct Region {internal int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Region area);
    internal static bool Client(IntPtr hwnd) {
        if(!IsWindowVisible(hwnd) || !Desktop.IsWindowEnabled(hwnd))return false;
        uint pid;GetWindowThreadProcessId(hwnd,out pid);
        if(pid==0)return false;
        try{using(var p=Process.GetProcessById((int)pid))return String.Equals(p.ProcessName,"ziniao",StringComparison.OrdinalIgnoreCase);}catch{return false;}
    }
    internal static List<IntPtr> Clients(){
        var all=new List<IntPtr>();
        EnumWindows(delegate(IntPtr hwnd,IntPtr data){if(Client(hwnd))all.Add(hwnd);return true;},IntPtr.Zero);
        return all;
    }
    // A minimized window reports a tiny title-bar rectangle on Windows. Its
    // accessibility document can still have all currently loaded accounts.
    internal static bool AccountDimensions(bool minimized,int width,int height){
        return minimized||(width>=290&&height>=350);
    }
    static bool Workbench(IntPtr h){
        Region b;
        return Client(h)&&GetWindowRect(h,out b)&&AccountDimensions(Desktop.IsIconic(h),b.Right-b.Left,b.Bottom-b.Top);
    }
    internal static bool Route(string raw) {
        Uri u;
        if(!Uri.TryCreate(raw,UriKind.Absolute,out u)||!u.IsFile||u.IsUnc)return false;
        var fragment=u.Fragment.Split('?')[0].TrimEnd('/');
        return u.AbsolutePath.EndsWith("/renderer/workbench/index.html",StringComparison.OrdinalIgnoreCase) && fragment=="#/workbench/account";
    }
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    // Re-read occluded workbenches in place. A successful alternative read
    // does not require the launcher to move above the operator's application.
    static bool CanReadInPlace(IntPtr hwnd){
        return Workbench(hwnd)&&!Desktop.IsIconic(hwnd)&&Desktop.OwnedTitle(hwnd)=="紫鸟浏览器";
    }
    // Keep one restored account list for the whole batch. A passive scan must
    // never change window state. Do not minimize a list the operator has used.
    internal sealed class AccountSession : IDisposable {
        internal readonly QuietMode Quiet;
        internal Action<string> Phase;
        internal AccountSession(QuietMode quiet=null){Quiet=quiet??QuietMode.Off;Phase=delegate{};}
        IntPtr window;
        uint pid,thread;
        uint? stamp;
        bool SameClient(){
            uint id;
            return window!=IntPtr.Zero&&thread!=0&&pid!=0&&
                GetWindowThreadProcessId(window,out id)==thread&&id==pid&&
                Client(window)&&Desktop.OwnedTitle(window)=="紫鸟浏览器";
        }
        internal bool Present(IntPtr hwnd,CancellationToken stop){
            stop.ThrowIfCancellationRequested();
            if(!Workbench(hwnd)||Desktop.OwnedTitle(hwnd)!="紫鸟浏览器")return false;
            if(!Desktop.IsIconic(hwnd))return CanReadInPlace(hwnd);
            if(Quiet.Wait(stop,Phase,delegate{return !Desktop.IsIconic(hwnd)||!Desktop.IsWindowEnabled(hwnd);})){
                bool matched;
                if(!Desktop.IsIconic(hwnd))return CanReadInPlace(hwnd);
                var current=Attempt(hwnd,stop,3000,out matched,true);
                if(!matched||current==null||!Workbench(hwnd)||Desktop.OwnedTitle(hwnd)!="紫鸟浏览器")return false;
            }
            // Only a verified local account document is allowed here.
            if(window!=IntPtr.Zero)return false;
            thread=GetWindowThreadProcessId(hwnd,out pid);
            stamp=Desktop.ReportWindow.LastActivity();
            window=hwnd;
            if(Quiet.Enabled)Phase("后台展开账号列表");
            stop.ThrowIfCancellationRequested();
            if(!SameClient()||!Desktop.IsIconic(hwnd)||!ShowWindowAsync(hwnd,4)){
                window=IntPtr.Zero;return false;
            }
            for(int i=0;i<16&&Desktop.IsIconic(hwnd);i++)
                if(stop.WaitHandle.WaitOne(120))stop.ThrowIfCancellationRequested();
            if(!SameClient()||Desktop.IsIconic(hwnd))return false;
            if(Quiet.Enabled)Desktop.KeepBehind(hwnd,true,stamp,SameClient);
            return true;
        }
        internal static bool CanReturn(bool same,bool loaded,bool otherWindow,uint? before,uint? now){
            return same&&loaded&&!otherWindow&&before.HasValue&&now.HasValue&&before==now;
        }
        public void Dispose(){
            if(window==IntPtr.Zero)return;
            try{
                if(!SameClient()||Desktop.IsIconic(window)||!stamp.HasValue||stamp!=Desktop.ReportWindow.LastActivity())return;
                bool identified;
                var live=Attempt(window,CancellationToken.None,1800,out identified,true);
                if(CanReturn(SameClient(),live!=null&&identified,Desktop.Owned(window).Any(h=>Desktop.OwnedTitle(h)!=""),
                    stamp,Desktop.ReportWindow.LastActivity())&&!Desktop.IsIconic(window))ShowWindowAsync(window,7);
            }catch(Exception){ /* Never mask the result of a download. */ }
            finally{window=IntPtr.Zero;}
        }
    }
    internal static Launcher Read(IntPtr hwnd,Action identified,Func<bool> expired) {
        if(!Client(hwnd))return null;
        if(!Workbench(hwnd))return null;
        var root=A.FromHandle(hwnd);
        if(root==null)return null;
        var doc=root.FindFirst(Scope.Descendants,new PropertyCondition(A.ControlTypeProperty,C.Document));
        if(doc==null||!Route(doc.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string))return null;
        identified();if(expired())return null;
        var r=new CacheRequest {TreeFilter=Automation.RawViewCondition,TreeScope=Scope.Element|Scope.Children};
        foreach(var prop in new[]{A.NameProperty,A.ControlTypeProperty,A.IsEnabledProperty})r.Add(prop);
        var list=new Launcher{Window=hwnd,Expired=expired};
        list.Cache=r;
        list.Add(doc.GetUpdatedCache(r),null,0);
        // A staff account may not have the optional bulk-actions control.
        list.Collect();
        if(!list.HasAccountView())return null;
        return list;
    }
    CacheRequest Cache;
    Func<bool> Expired;
    readonly Stopwatch CaptureTime=Stopwatch.StartNew();
    void Add(A el,Item parent,int depth){
        if(el==null)return;
        if(Expired()||Nodes.Count>8500||CaptureTime.Elapsed.TotalSeconds>15)throw new TimeoutException();
        var c=el.Cached;
        if(c.ControlType==C.Edit)return;
        string name=c.Name??"";
        var n=new Item{Parent=parent,Index=Nodes.Count,Element=el,Name=name.Trim(),Text=Common.Flat(name),Role=c.ControlType,Enabled=c.IsEnabled};
        Nodes.Add(n);
        if(depth>=16||new[]{C.Text,C.Image,C.Button,C.Edit,C.ComboBox,C.CheckBox}.Contains(n.Role)){n.End=Nodes.Count;return;}
        // Ignore the network/location details below a platform label.
        if(n.Role==C.Custom&&parent!=null&&Nodes.Skip(parent.Index+1).Take(n.Index-parent.Index-1).Where(t=>t.Parent==parent&&t.Role==C.Text).Skip(1).Any(t=>Markets.Platform(t.Name))){n.End=Nodes.Count;return;}
        if(depth>0)el=el.GetUpdatedCache(Cache);
        var kids=el.CachedChildren;
        if(kids!=null)foreach(A child in kids)Add(child,n,depth+1);
        n.End=Nodes.Count;
    }
    internal bool HasAccountView(){
        // Route() and process identity have already been checked. Require
        // same-row evidence for any usable entry, even without bulk permissions.
        return Rows.Count>0||(Nodes.Any(n=>n.Is("账号"))&&Nodes.Any(n=>n.Is("批量操作")));
    }
    internal static bool StartLabel(string label){return label=="启动"||label=="打开";}
    internal static bool RowButton(Item n){return n.Role==C.Button&&(StartLabel(n.Name)||n.Name=="切换"||n.Name=="启动中");}
    internal void Collect(){
        foreach(var marker in Nodes.Where(n=>n.Role==C.Text&&Markets.Platform(n.Name))){
            var title=Nodes.Take(marker.Index).LastOrDefault(n=>n.Role==C.Text||n.Role==C.Button);
            if(title==null||title.Role!=C.Text||!Common.IsReasonable(title.Name))continue;
            var button=Nodes.Skip(marker.Index+1).FirstOrDefault(n=>n.Role==C.Button||Markets.Platform(n.Name));
            if(button==null||!RowButton(button)||button.Index-marker.Index>40)continue;
            // Title, site and action must belong to the exact same row, even when it is off-screen.
            var parent=marker.Parents(7).FirstOrDefault(p=>title.Index>=p.Index&&button.Index<p.End);
            if(parent==null||parent.Role==C.Document||parent.End-parent.Index>55)continue;
            if(marker.Parent==null||title.Parent!=marker.Parent||(parent!=marker.Parent&&parent!=marker.Parent.Parent))continue;
            var unit=Nodes.GetRange(parent.Index,parent.End-parent.Index);
            if(unit.Count(t=>t!=title&&t.Role==C.Text&&Markets.Platform(t.Name))!=1||unit.Count(RowButton)!=1)continue;
            Rows.Add(new ZiRow{Name=title.Name,Action=button.Name,Label=title,Platform=marker,Button=button});
        }
    }
    internal static bool Same(string a,string b){return Common.AccountKey(a)==Common.AccountKey(b);}
    // A supervised read may time out, but it cannot dispatch an action after a timeout.
    // UI Automation in an occluded Electron rendering surface may need a fresh anchor.
    static Launcher Attempt(IntPtr h,CancellationToken stop,int milliseconds,out bool verified,bool nativeMode=false) {
        int identified=0,expired=0;
        Launcher found=null;
        var worker=new Thread(new ThreadStart(delegate{
            try{
                Action seen=delegate{Interlocked.Exchange(ref identified,1);};
                Func<bool> late=delegate{return stop.IsCancellationRequested||Interlocked.CompareExchange(ref expired,0,0)!=0;};
                found=nativeMode?Fast(h,seen,late):Read(h,seen,late);
            }catch(Exception){found=null;}
        }));
        worker.IsBackground=true;worker.SetApartmentState(ApartmentState.MTA);worker.Start();
        var watch=Stopwatch.StartNew();
        while(!worker.Join(100)){
            if(stop.IsCancellationRequested||watch.ElapsedMilliseconds>=milliseconds){
                Interlocked.Exchange(ref expired,1);
                stop.ThrowIfCancellationRequested();
                verified=Interlocked.CompareExchange(ref identified,0,0)==1;
                return null;
            }
        }
        stop.ThrowIfCancellationRequested();
        verified=Interlocked.CompareExchange(ref identified,0,0)==1;
        return found;
    }
    static Launcher BoundedList(IntPtr h,CancellationToken stop,bool allowReveal,AccountSession session){
        bool verified;
        var item=Attempt(h,stop,4600,out verified,true);
        if(item!=null&&item.Rows.Count>0)return item;
        var native=item;
        bool primaryIdentified=verified;
        item=Attempt(h,stop,5400,out verified);
        if(item!=null||(!verified&&!primaryIdentified)||!allowReveal)return item??native;
        if(native!=null)return native;
        stop.ThrowIfCancellationRequested();
        if(!(session!=null?session.Present(h,stop):CanReadInPlace(h)))return null;
        if(stop.WaitHandle.WaitOne(850))stop.ThrowIfCancellationRequested();
        return Attempt(h,stop,5000,out verified,true)??Attempt(h,stop,12500,out verified);
    }
    internal static List<Launcher> Lists(CancellationToken stop,bool allowReveal=false,AccountSession session=null) {
        var lists=new List<Launcher>();
        foreach(var h in Clients()){
            stop.ThrowIfCancellationRequested();
            var list=BoundedList(h,stop,allowReveal,session);
            if(list!=null)lists.Add(list);
        }
        return lists;
    }
    internal static string NextStep(int clients,int lists,int stores){
        return stores>0?"":clients==0?"未检测到紫鸟主窗口。请打开紫鸟并登录。":
            lists==0?"还没读到账号列表。请在紫鸟主程序点「账号」，等列表加载完成。":
            "账号列表里没有可识别的 TikTok Shop 店铺。请清除搜索、分组和「已启动」筛选。";
    }
    internal static string[] Accounts(CancellationToken stop){
        string ignored;
        return Accounts(stop,out ignored);
    }
    internal static string[] Accounts(CancellationToken stop,out string nextStep) {
        var all=Lists(stop);
        var rows=all.SelectMany(l=>l.Rows).ToArray();
        Markets.Roster(rows);
        var names=rows.Select(r=>r.Name).ToArray();
        nextStep=NextStep(Clients().Count(Workbench),all.Count,names.Length);
        return names;
    }
    internal static ZiRow Exact(IEnumerable<ZiRow> source,string name){
        var hits=source.Where(r=>Same(r.Name,name)).ToArray();
        if(hits.Length>1)throw new Issue("紫鸟里有同名店铺，请在紫鸟区分名称后再刷新。");
        return hits.SingleOrDefault();
    }
    static bool CurrentRow(ZiRow row){
        if(row==null||!StartLabel(row.Action)||!row.Button.Enabled||row.Label.Element==null||row.Platform.Element==null||row.Button.Element==null)return false;
        return row.Button.Element.Current.ControlType==C.Button && row.Button.Element.Current.Name==row.Action && row.Button.Element.Current.IsEnabled &&
            row.Label.Element.Current.ControlType==C.Text && Same(row.Label.Element.Current.Name,row.Name) &&
            row.Platform.Element.Current.ControlType==C.Text && Markets.Platform(row.Platform.Element.Current.Name) && Same(row.Platform.Element.Current.Name,row.Platform.Name);
    }
    internal static List<IntPtr> StoreWindows(string shop) {
        var windows=new List<IntPtr>();
        foreach(var hwnd in Desktop.Windows()){
            try{
                var title=Desktop.OwnedTitle(hwnd);
                if(Same(title,shop))windows.Add(hwnd);
                else if(Same(Desktop.WindowName(hwnd),shop))windows.Add(hwnd);
            }catch(Exception ex){if(!Desktop.MayRead(ex))throw;}
        }
        return windows;
    }
    // 切换 is a status hint, not permission to operate another session.
    // A successful read can be stale while Electron is minimized or occluded.
    internal enum Recovery { None, Present, Sync, Wait }
    internal static Recovery Recover(int windows,string action,bool minimized,bool presented,bool synced,int reads){
        if(windows!=0||String.IsNullOrEmpty(action))return Recovery.None;
        if(minimized)return presented?Recovery.Wait:Recovery.Present;
        if(!presented)return action=="切换"?Recovery.Present:Recovery.None;
        if(!synced&&reads>=2&&(action=="切换"||StartLabel(action)))return Recovery.Sync;
        return Recovery.None;
    }
    // Only the single named sync image in the account toolbar (before all
    // shop rows). Never click by position or use an unnamed adjacent icon.
    internal Item SyncImage(){
        if(Rows.Count==0)return null;
        int first=Rows.Min(r=>r.Label.Index);
        var icons=Nodes.Take(first).Where(n=>n.Role==C.Image&&n.Name=="sync").ToList();
        if(icons.Count!=1)return null;
        var icon=icons[0];
        if(!Nodes.Take(icon.Index).Any(n=>n.Role==C.Text&&(n.Name=="已启动"||n.Name=="批量操作")))return null;
        if(icon.Parents(12).Any(n=>n.Role==C.Button||n.Role==C.CheckBox||n.Role==C.ComboBox))return null;
        return icon;
    }
    internal static bool Matches(Launcher fresh,ZiRow expected){
        if(fresh==null||expected==null||(!StartLabel(expected.Action)&&expected.Action!="切换"))return false;
        var actual=Exact(fresh.Rows,expected.Name);
        return actual!=null&&actual.Action==expected.Action&&Same(actual.Platform.Name,expected.Platform.Name);
    }
    static bool RefreshRoster(Launcher list,ZiRow row,CancellationToken stop){
        if((row.Action!="切换"&&!StartLabel(row.Action))||Desktop.IsIconic(list.Window))return false;
        bool identified;
        foreach(bool native in new[]{true,false}){
            stop.ThrowIfCancellationRequested();
            var fresh=Attempt(list.Window,stop,3800,out identified,native);
            if(fresh==null)continue;
            if(!Matches(fresh,row))return false;
            var refresh=fresh.SyncAction();
            if(refresh==null)continue;
            if(!Client(list.Window)||Desktop.IsIconic(list.Window)||StoreWindows(row.Name).Count>0)return false;
            stop.ThrowIfCancellationRequested();
            return refresh();
        }
        return false;
    }
    // A recently closed store can still show 切换/启动中 for a short time.
    // Re-read its live row without invoking either of those buttons. There is
    // one possible invocation per Ensure, even if opening a window takes time.
    internal enum LaunchStep { Found, Start, Refresh, Stop }
    internal static LaunchStep NextLaunch(int windows,string action,bool enabled,bool requested,int reads,double seconds,int consecutiveMissing=-1){
        if(windows>1)throw new Issue("检测到多个同名店铺窗口，请只保留一个再试。");
        if(windows==1||requested)return LaunchStep.Found;
        if(enabled&&StartLabel(action))return LaunchStep.Start;
        if(action!=""&&!StartLabel(action)&&action!="切换"&&action!="启动中")
            throw new Issue("这家店暂时不能启动，请检查紫鸟里的状态。");
        if((action==""&&(consecutiveMissing<0?reads:consecutiveMissing)>=3)||reads>=9||seconds>=26)return LaunchStep.Stop;
        return LaunchStep.Refresh;
    }
    static Action VerifiedStart(Launcher list,ZiRow row,CancellationToken stop){
        // No stale action is reused when the row, button or site has changed.
        if(list.controls.Count>0){
            bool identified;
            var confirmation=Attempt(list.Window,stop,3800,out identified);
            if(confirmation!=null){
                var matched=Exact(confirmation.Rows,row.Name);
                if(matched==null||matched.Action!=row.Action||!Same(matched.Platform.Name,row.Platform.Name))
                    return null;
                var start=confirmation.StartAction(matched);
                if(start!=null)return start;
            }
        }
        return list.StartAction(row);
    }
    internal static Page Ensure(string shop,CancellationToken stop,Action<string> phase,Action<IntPtr> onStarted=null) {
        using(var session=new AccountSession())return Ensure(shop,stop,phase,onStarted,session,false);
    }
    internal static Page Ensure(string shop,CancellationToken stop,Action<string> phase,Action<IntPtr> onStarted,AccountSession session,bool lastCheck){
        session.Phase=phase;
        return EnsureAttempt(shop,stop,phase,onStarted,true,session,lastCheck);
    }
    static Page EnsureAttempt(string shop,CancellationToken stop,Action<string> phase,Action<IntPtr> onStarted,bool canRecheck,AccountSession session,bool lastCheck) {
        stop.ThrowIfCancellationRequested();
        HashSet<IntPtr> beforeLaunch=null;
        bool requested=false;
        Markets.Check(shop,"");
        var own=StoreWindows(shop);
        if(own.Count>1)throw new Issue("检测到多个同名店铺窗口，请只保留一个再试。");
        var sync=Stopwatch.StartNew();
        int reads=0,missing=0;
        string previous=null,platform=null;
        bool presented=false,synced=false;
        IntPtr priorClient=IntPtr.Zero;
        while(own.Count==0&&!requested){
            stop.ThrowIfCancellationRequested();
            if(reads==0)phase(lastCheck?"重新检查店铺窗口":"在紫鸟中查找店铺");
            var lists=Lists(stop,true,session);
            reads++;
            var row=Exact(lists.SelectMany(l=>l.Rows),shop);
            missing=row==null?missing+1:0;
            if(row!=null){
                if(platform!=null&&!Same(platform,row.Platform.Name))throw new Issue("这家店的站点信息发生变化，未启动。请重新获取店铺。");
                platform=row.Platform.Name;
                Markets.Check(shop,Markets.PlatformCode(row.Platform.Name),true);
            }
            string action=row==null?"":row.Action;
            own=StoreWindows(shop);
            var list=row==null?null:lists.Single(l=>l.Rows.Contains(row));
            if(list!=null){
                if(priorClient!=IntPtr.Zero&&priorClient!=list.Window)throw new Issue("紫鸟账号页已变化，请重新获取店铺。");
                priorClient=list.Window;
            }
            bool minimized=list!=null&&Desktop.IsIconic(list.Window);
            var next=NextLaunch(own.Count,action,row!=null&&row.Button.Enabled&&!minimized,requested,reads,sync.Elapsed.TotalSeconds,missing);
            if(next==LaunchStep.Found)break;
            var recover=Recover(own.Count,action,minimized,presented,synced,reads);
            if(next!=LaunchStep.Stop&&recover==Recovery.Present){
                presented=true;
                if(!minimized||!session.Quiet.Enabled)phase(minimized?"正在展开紫鸟账号页":"正在核对紫鸟窗口状态");
                // Discard the row even when restoring the list is asynchronous.
                session.Present(list.Window,stop);
                if(stop.WaitHandle.WaitOne(950))stop.ThrowIfCancellationRequested();
                own=StoreWindows(shop);
                if(own.Count>1)throw new Issue("检测到多个同名店铺窗口，请只保留一个再试。");
                continue;
            }
            if(next!=LaunchStep.Stop&&recover==Recovery.Sync){
                synced=true;
                bool refreshed=false;
                try{refreshed=RefreshRoster(list,row,stop);}
                catch(Exception ex){if(!Desktop.MayRead(ex))throw;}
                phase(refreshed?"正在刷新紫鸟账号列表":"重新读取紫鸟账号列表");
                // Even an inconclusive refresh invalidates all old controls.
                if(stop.WaitHandle.WaitOne(refreshed?1400:450))stop.ThrowIfCancellationRequested();
                own=StoreWindows(shop);
                if(own.Count>1)throw new Issue("检测到多个同名店铺窗口，请只保留一个再试。");
                continue;
            }
            if(action=="切换"&&reads>=(lastCheck?4:6))next=LaunchStep.Stop;
            if(next==LaunchStep.Start){
                Action start=null;
                try{start=VerifiedStart(list,row,stop);}
                catch(Exception ex){if(!Desktop.MayRead(ex))throw;}
                if(start!=null&&!Desktop.IsIconic(list.Window)){
                    stop.ThrowIfCancellationRequested();
                    // An input pause can outlive the launcher's row or the
                    // shop itself. Always discard this action after waiting.
                    if(session.Quiet.Enabled){
                        sync.Stop();
                        bool waited=session.Quiet.Wait(stop,phase,delegate{return Desktop.IsIconic(list.Window)||!Desktop.IsWindowEnabled(list.Window);});
                        sync.Start();
                        if(waited){
                            own=StoreWindows(shop);
                            if(own.Count>1)throw new Issue("检测到多个同名店铺窗口，请只保留一个再试。");
                            reads=Math.Max(0,reads-1);
                            continue;
                        }
                    }
                    if(onStarted!=null)beforeLaunch=Desktop.AllWindowHandles();
                    own=StoreWindows(shop);
                    if(NextLaunch(own.Count,action,true,requested,reads,sync.Elapsed.TotalSeconds)==LaunchStep.Found)break;
                    if(Desktop.IsIconic(list.Window)||!Client(list.Window))
                        throw new ShopLaunchTimeout("紫鸟账号页已变化，未启动店铺");
                    phase(reads==1?"启动店铺":"已重新核对，启动店铺");
                    stop.ThrowIfCancellationRequested();
                    start();
                    requested=true;
                    break;
                }
                next=NextLaunch(0,action,false,requested,reads,sync.Elapsed.TotalSeconds);
            }
            if(next==LaunchStep.Stop){
                if(row==null&&synced)throw new ShopLaunchTimeout("刷新后未找到这家店，请确认紫鸟当前分组和筛选条件");
                if(row==null)throw new Issue(lists.Count==0?"请打开紫鸟主程序的「账号」列表，然后点继续。":"账号列表未找到这家店，请在紫鸟取消搜索或分组筛选，再点继续。");
                if(StartLabel(action))throw new ShopLaunchTimeout("紫鸟暂时无法启动这家店");
                // A slow startup can still produce its window. Keep watching it.
                if(action=="启动中")break;
                throw new ShopLaunchTimeout("紫鸟仍显示「切换」，请在紫鸟账号列表点右上角刷新，等该店显示「启动」",true);
            }
            if(previous!=action){
                phase(action=="切换"?"等待紫鸟更新启动按钮":
                    action=="启动中"?"紫鸟正在启动，等待店铺窗口":"正在重新核对店铺和启动按钮");
                previous=action;
            }
            // Poll the actual window while waiting to re-read the account list.
            int pulses=reads==1?3:reads==2?5:9;
            for(int i=0;i<pulses;i++){
                if(stop.WaitHandle.WaitOne(350))stop.ThrowIfCancellationRequested();
                own=StoreWindows(shop);
                if(own.Count>1)throw new Issue("检测到多个同名店铺窗口，请只保留一个再试。");
                if(own.Count!=0)break;
            }
        }
        bool hadWindow=own.Count==1;
        phase("等待商家中心");
        var timer=Stopwatch.StartNew();
        bool opened=false,entered=false;
        double loginSince=-1,blockedSince=-1;
        EventCode? previousBlock=null;
        while(timer.Elapsed.TotalSeconds<80) {
            if(stop.WaitHandle.WaitOne(800))stop.ThrowIfCancellationRequested();
            try{
                own=StoreWindows(shop);
                if(own.Count>1)throw new Issue("检测到多个同名窗口，已暂停该店。");
                if(own.Count==0){
                    // The old window may finish closing between the two snapshots.
                    // Only re-enter discovery if we never requested or operated it.
                    if(canRecheck&&hadWindow&&!opened&&!entered&&!requested){
                        phase("原窗口刚刚关闭，重新检查启动状态");
                        return EnsureAttempt(shop,stop,phase,onStarted,false,session,lastCheck);
                    }
                    continue;
                }
                var window=own[0];
                if(!opened){
                    opened=true;
                    if(onStarted!=null && NewWindow(requested,beforeLaunch,window))onStarted(window);
                    phase("已找到店铺窗口");
                }
                if(!entered && timer.Elapsed.TotalSeconds>2.5 && Desktop.TryWelcome(window,shop,stop,phase)){entered=true;continue;}
                if(Desktop.AwaitingSignIn(window,shop)){
                    if(loginSince<0){loginSince=timer.Elapsed.TotalSeconds;phase("等待商家中心登录");}
                    if(timer.Elapsed.TotalSeconds-loginSince>10)
                        throw new Issue("这家店停在 TikTok 登录页。请在紫鸟内选择「使用邮箱登录」并完成登录或验证，看到商家中心后点「已处理，继续」。助手会接着打开店铺广告。");
                    continue;
                }
                loginSince=-1;
                var page=Page.Read(window);
                if(page!=null && page.DisabledAccount && timer.Elapsed.TotalSeconds>3)throw new ShopDisabled();
                if(page!=null&&page.Shop!=null){
                    if(!Same(page.Shop,shop))throw new Issue("广告账户与所选店名不符，未申请导出。请打开这家店的正确广告页，再刷新店铺。");
                    Markets.Check(shop,page.Site,true);
                    if(page.ProductView&&page.Report>=0&&page.Days.Count==2)return page;
                }
                EventCode? blocked;
                var candidate=Desktop.Candidate(window,out blocked);
                if(candidate!=null&&Same(candidate.Shop,shop))return candidate;
                if(!blocked.HasValue){previousBlock=null;blockedSince=-1;continue;}
                if(blockedSince<0||previousBlock!=blocked){
                    previousBlock=blocked;blockedSince=timer.Elapsed.TotalSeconds;
                    phase(blocked.Value.ToString());
                }
                if(blocked==EventCode.入口缺失或不唯一){
                    if(timer.Elapsed.TotalSeconds-blockedSince>18)
                        throw new Issue("无法确认店铺广告入口。请在这家店选中唯一的「店铺广告」页面后点「已处理，继续」。");
                    continue;
                }
                if(timer.Elapsed.TotalSeconds-blockedSince>6)
                    throw new Issue("商家中心有需要你处理的提示（"+blocked.Value+"）。请核对页面，处理后点「已处理，继续」。");
            }catch(Exception ex){if(!Desktop.MayRead(ex))throw;}
        }
        if(!opened)throw new ShopLaunchTimeout("未等到这家店的窗口");
        throw new Issue("店铺已打开，商家中心还未就绪。请确认已登录，将商家中心切到简体中文，打开「营销 → 店铺广告」后继续。");
    }
    internal static bool NewWindow(bool requested,HashSet<IntPtr> before,IntPtr found) {
        return requested && before!=null && before.Count>0 && found!=IntPtr.Zero && !before.Contains(found);
    }
    internal static void Diagnose(Action<string> log){
        var clients=Clients().Where(Workbench).ToList();
        log("紫鸟主程序候选窗口 "+clients.Count+" 个，其中最小化 "+clients.Count(h=>Desktop.IsIconic(h))+" 个。");
        var lists=Lists(CancellationToken.None);
        log("紫鸟账号页 "+lists.Count+" 个，TikTok Shop 店铺 "+lists.Sum(l=>l.Rows.Count)+" 家");
        foreach(var list in lists){
            if(!Desktop.IsIconic(list.Window))try{log("账号列表刷新控件  "+(list.SyncAction()!=null?"可用":list.SyncImage()!=null?"只读":"未识别"));}catch(Exception e){if(!Desktop.MayRead(e))throw;}
            foreach(var row in list.Rows)
                log(row.Name+"　"+row.Platform.Name+"　"+(row.Action=="切换"?(StoreWindows(row.Name).Count==1?"已启动":"显示切换，需核对窗口"):StartLabel(row.Action)?(list.StartAction(row)!=null?"可启动":"暂不可启动"):row.Action));
        }
        var instruction=NextStep(clients.Count,lists.Count,lists.Sum(l=>l.Rows.Count));
        if(instruction!="")log("获取建议　"+instruction);
    }
}
}
