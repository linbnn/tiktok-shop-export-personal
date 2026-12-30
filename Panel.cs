using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using System.Text;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Input;
using Microsoft.Win32;

namespace MyShop {
// This private message-only window subscribes to keyboard *activity* only while
// background-first downloads are running. No key, payload, foreground app,
// cursor, text or sequence is inspected. Only the last tick lives in memory.
internal sealed class TypingSignal : IDisposable {
    const int Input=0x00FF;
    const uint InputSink=0x100, Remove=1;
    static readonly IntPtr MessageParent=new IntPtr(-3); // HWND_MESSAGE
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct Subscription {
        public ushort Page,Usage;
        public uint Flags;
        public IntPtr Target;
    }
    static readonly uint Size=(uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Subscription));
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetRegisteredRawInputDevices([System.Runtime.InteropServices.Out] Subscription[] devices,ref uint count,uint size);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool RegisterRawInputDevices(Subscription[] devices,uint count,uint size);
    internal static Subscription Keyboard(IntPtr target){
        return new Subscription{Page=1,Usage=6,Flags=target==IntPtr.Zero?Remove:InputSink,Target=target};
    }
    internal static bool MayRegister(Subscription[] entries,uint count){
        // Do not take another component's keyboard registration. Unknown
        // or page-wide registrations are also a reason to skip the guard.
        if(entries==null||count>entries.Length)return false;
        for(int i=0;i<count;i++)
            if(entries[i].Page==1&&(entries[i].Usage==0||entries[i].Usage==6))return false;
        return true;
    }
    long stamp=-1;
    System.Windows.Interop.HwndSource source;
    internal uint? Last(){
        long t=Interlocked.Read(ref stamp);
        return t<0?(uint?)null:(uint)t;
    }
    internal void Notice(int message,uint now){
        if(message==Input)Interlocked.Exchange(ref stamp,(long)now);
    }
    IntPtr OnMessage(IntPtr hwnd,int message,IntPtr unused,IntPtr ignored,ref bool handled){
        if(message==Input&&source!=null&&source.Handle==hwnd)
            Notice(message,unchecked((uint)Environment.TickCount));
        // Let Windows perform its normal input cleanup.
        return IntPtr.Zero;
    }
    internal bool TryEnable(){
        if(source!=null)return true;
        System.Windows.Interop.HwndSource pending=null;
        try{
            var devices=new Subscription[32];
            uint count=(uint)devices.Length;
            if(!MayRegister(devices,GetRegisteredRawInputDevices(devices,ref count,Size)))return false;
            var p=new System.Windows.Interop.HwndSourceParameters("ShopReportActivity",0,0);
            p.ParentWindow=MessageParent;p.WindowStyle=0;
            pending=new System.Windows.Interop.HwndSource(p);
            if(pending.Handle==IntPtr.Zero)return false;
            pending.AddHook(OnMessage);
            if(!RegisterRawInputDevices(new[]{Keyboard(pending.Handle)},1,Size))return false;
            source=pending;pending=null;return true;
        }catch{return false;}
        finally{if(pending!=null){try{pending.Dispose();}catch{}}}
    }
    public void Dispose(){
        var old=source;source=null;
        Interlocked.Exchange(ref stamp,-1L);
        if(old==null)return;
        try{
            var devices=new Subscription[32];
            uint count=(uint)devices.Length;
            uint found=GetRegisteredRawInputDevices(devices,ref count,Size);
            if(found<=devices.Length&&devices.Take((int)found).Any(d=>d.Page==1&&d.Usage==6&&d.Target==old.Handle))
                RegisterRawInputDevices(new[]{Keyboard(IntPtr.Zero)},1,Size);
        }catch{}
        try{old.RemoveHook(OnMessage);}catch{}
        try{old.Dispose();}catch{}
    }
}

internal sealed partial class PanelController {
    internal readonly Window Ui;
    readonly Prefs prefs;
    readonly SupportLog trace;
    TypingSignal typing;
    void UpdateTyping(){
        if(typing==null)return;
        if(!prefs.BackgroundFirst){typing.Dispose();return;}
        if(!typing.TryEnable()){
            trace.Add(EventCode.键盘等待不可用);
            Write("当前环境无法判断是否正在打字，已跳过键盘等待。鼠标操作不会影响下载。");
        }
    }
    void EndTyping(){
        if(typing==null)return;
        typing.Dispose();typing=null;
    }
    readonly Dictionary<string,EventCode> issues=new Dictionary<string,EventCode>();
    string logPath;
    readonly Dictionary<string,CheckBox> picked=new Dictionary<string,CheckBox>();
    readonly Dictionary<string,TextBlock> readiness=new Dictionary<string,TextBlock>();
    readonly Dictionary<string,TextBlock[]> counts=new Dictionary<string,TextBlock[]>();
    readonly Dictionary<string,string> seen=new Dictionary<string,string>();
    readonly Brush teal=Colour("#0068D6"), ink=Colour("#1C1C20"), slate=Colour("#62626D"), amber=Colour("#9A5000");
    bool busy,changing,finished,scanning;
    string saved;
    CancellationTokenSource cancel;
    Batch working;
    readonly ManualResetEventSlim answer=new ManualResetEventSlim(false);
    volatile bool proceed;
    TextBox detail;
    static Brush Colour(string hex){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);b.Freeze();return b;}
    T Get<T>(string name) where T:class { return (T)Ui.FindName(name); }
    Button B(string name){return Get<Button>(name);}
    TextBlock T(string name){return Get<TextBlock>(name);}
    DatePicker D(string name){return Get<DatePicker>(name);}
    void ActionFor(string name,Action f) {
        B(name).Click+=delegate{
            try{f();}catch(Exception e){Error(Common.Nice(e));}
        };
    }
    void Invoke(Action action) {
        if(Ui.Dispatcher.HasShutdownStarted)return;
        if(Ui.Dispatcher.CheckAccess())action();
        else Ui.Dispatcher.Invoke(action);
    }
    void Background(Action action){
        var t=new Thread(new ThreadStart(delegate{
            try{action();}
            catch(OperationCanceledException){Invoke(delegate{End("已停止。已下载的文件还在原处。",true);});}
            catch(Exception e){
                string message=Common.Nice(e);
                Invoke(delegate{if(!scanning&&working!=null)trace.Fault(e);End(message,false);});
            }
        }));
        t.IsBackground=true;t.SetApartmentState(ApartmentState.MTA);t.Start();
    }
    internal PanelController(Prefs options){
        prefs=options;
        trace=new SupportLog(prefs.TargetFile);
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))Ui=(Window)XamlReader.Load(s);
        Ui.Language=XmlLanguage.GetLanguage("zh-CN");
        Rect work=SystemParameters.WorkArea;
        Ui.MaxHeight=Math.Max(505,work.Height-16);
        Ui.MaxWidth=Math.Max(755,work.Width-12);
        Ui.MinWidth=Math.Min(Ui.MaxWidth,Ui.MinWidth);
        Ui.MinHeight=Math.Min(Ui.MaxHeight,Ui.MinHeight);
        Ui.Height=Math.Min(Ui.MaxHeight,Ui.Height);
        Ui.Width=Math.Min(Ui.MaxWidth,Ui.Width);
        detail=Get<TextBox>("Details");
        var show=Get<CheckBox>("ShowOnFinish");
        show.IsChecked=prefs.ShowOnFinish;
        show.Click+=delegate{
            prefs.ShowOnFinish=show.IsChecked==true;
            try{prefs.Save();}catch{Error("本机无法保存此设置，本次仍可使用。");}
        };
        Ui.StateChanged+=delegate{if(Ui.WindowState!=WindowState.Minimized)beforeMinimize=Ui.WindowState;};
        var quiet=Get<CheckBox>("BackgroundFirst");
        quiet.IsChecked=prefs.BackgroundFirst;
        quiet.Click+=delegate{
            prefs.BackgroundFirst=quiet.IsChecked==true;
            UpdateTyping();
            bool remembered=true;
            try{prefs.Save();}catch{remembered=false;}
            if(busy&&!scanning&&working!=null)
                trace.Add(prefs.BackgroundFirst?EventCode.后台优先已开启:EventCode.后台优先已关闭);
            string note=prefs.BackgroundFirst?
                "优先保持最小化。只在打字时暂缓开店和导出。鼠标操作不影响下载，保存框仍可能短暂出现。":
                "已关闭后台优先。助手会直接展开需要的店铺，遇到登录等提示会等你处理。";
            if(prefs.BackgroundFirst&&Get<Border>("Assistance").Visibility==Visibility.Visible){
                // Leaving an interactive prompt must never count as consent.
                proceed=false;answer.Set();
                note="正在保留当前提示，先处理其他店铺。";
            }
            if(!remembered)note+=" 设置仅本次有效。";
            if(!busy&&working==null)T("Hint").Text=note;
            else Write(note);
        };
        foreach(string n in new[]{"FromDay","ToDay"}){
            D(n).DisplayDateEnd=Common.Today;D(n).DisplayDateStart=new DateTime(2020,1,1);
            D(n).SelectedDateChanged+=delegate{if(!changing&&!busy){SingleLayout();ClearBatch();Update();}};
        }
        BindDateChooser();
        ActionFor("Yesterday",delegate{SetDays(Common.Today.AddDays(-1),Common.Today.AddDays(-1));});
        ActionFor("Today",delegate{SetDays(Common.Today,Common.Today);});
        ActionFor("Week",delegate{SetDays(Common.Today.AddDays(-7),Common.Today.AddDays(-1));});
        ActionFor("WeekToday",delegate{SetDays(Common.Today.AddDays(-6),Common.Today);});
        Get<TextBox>("Filter").TextChanged+=delegate{FilterShops();};
        ActionFor("ClearSearch",delegate{Get<TextBox>("Filter").Clear();Get<TextBox>("Filter").Focus();});
        var optionsList=new[]{"PlanReport","VideoReport","ProductReport"};
        for(int i=0;i<optionsList.Length;i++)Get<CheckBox>(optionsList[i]).IsChecked=(prefs.PreferredReports&(1<<i))!=0;
        foreach(string id in optionsList){
            var item=Get<CheckBox>(id);
            RoutedEventHandler changed=delegate{if(!changing&&!busy){ClearBatch();Update();}};
            item.Checked+=changed;item.Unchecked+=changed;
        }
        ActionFor("ClearShops",delegate{
            changing=true;
            bool scope=B("ClearShops").Content.ToString()=="只选结果";
            var current=scope?new HashSet<string>(VisibleNames()):new HashSet<string>();
            foreach(var pair in picked)pair.Value.IsChecked=current.Contains(pair.Key);
            changing=false;ClearBatch();Update();Remember();
        });
        ActionFor("SelectAll",delegate{
            var visibleShops=VisibleNames();
            bool choose=!visibleShops.All(s=>picked[s].IsChecked==true);changing=true;
            foreach(var s in visibleShops)picked[s].IsChecked=choose;
            changing=false;ClearBatch();Update();Remember();
        });
        ActionFor("Guide",Guide);
        ActionFor("Manage",Manage);
        ActionFor("PickOutput",delegate{Browse(false);});
        ActionFor("Advanced",delegate{
            var paths=Get<StackPanel>("AdvancedPaths");
            paths.Visibility=paths.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            B("Advanced").Content=paths.Visibility==Visibility.Visible?"收起设置":"更多设置";
            if(paths.Visibility==Visibility.Visible)Scroll();
        });
        ActionFor("PickDownloads",delegate{Browse(true);});
        ActionFor("Reset",delegate{ClearBatch();detail.Clear();Update();});
        ActionFor("Scan",Scan);
        ActionFor("Start",delegate{
            if(busy){if(cancel!=null)cancel.Cancel();EndTyping(); B("Start").Content="正在停止…";B("Start").IsEnabled=false;answer.Set();return;}
            if(finished && saved!=null){if(Many)OpenOutputRoot();else OpenSaved(true);return;}
            Begin(null);
        });
        ActionFor("Import",Import);
        ActionFor("Files",ManageOutputs);
        Ui.AllowDrop=true;
        Ui.PreviewDragOver+=delegate(object sender,DragEventArgs e){
            e.Effects=!busy&&!AnyEditor&&!Many && e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        };
        Ui.PreviewDrop+=delegate(object sender,DragEventArgs e){
            e.Handled=true;
            if(busy||AnyEditor||Many||!e.Data.GetDataPresent(DataFormats.FileDrop))return;
            var set=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(set==null||set.Length==0)return;
            try{ImportSet(set);}catch(Exception ex){Error(Common.Nice(ex));}
        };
        ActionFor("Folder",delegate{if(Many)ManageOutputs();else OpenSaved(false);});
        ActionFor("ExportLog",ExportLog);
        ActionFor("RevealLog",RevealLog);
        ActionFor("ShowDetails",delegate{
            detail.Visibility=detail.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            B("ShowDetails").Content=detail.Visibility==Visibility.Visible?"收起过程":"查看过程";
            if(detail.Visibility==Visibility.Visible){detail.ScrollToEnd();Scroll();}
        });
        ActionFor("Continue",delegate{proceed=true;answer.Set();});
        ActionFor("Skip",delegate{proceed=false;answer.Set();});
        Ui.Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){
            if(busy&&!scanning && MessageBox.Show(Ui,"现在关闭会停止后续导出，已经下载的原件会保留。是否关闭？","任务还在进行",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){e.Cancel=true;return;}
            if(cancel!=null)cancel.Cancel();EndTyping();answer.Set();
        };
        DrawPaths();RenderRows(prefs.Selection??Common.Shops);SetDays(Common.Today.AddDays(-1),Common.Today.AddDays(-1));
        Ui.ContentRendered+=delegate{if(!busy && !initialScan){initialScan=true;Scan();}};
        // A user who opens the assistant before signing into ZiNiao should be
        // able to return directly to a populated list, with no manual entries.
        Ui.Activated+=delegate{
            if(initialScan && !busy && !AnyEditor && working==null && !editingNames &&
               waitForList && Get<TextBox>("Filter").Text.Length==0 && (DateTime.UtcNow-lastDiscovery).TotalSeconds>2.5)Scan();
        };
    }
    bool initialScan,waitForList,editingNames;
    DateTime lastDiscovery=DateTime.MinValue;
    string listHelp="";
    readonly HashSet<string> available=new HashSet<string>();
    void DrawPaths(){
        string note=Common.Locations.Count>0?"　另有 "+Common.Locations.Count+" 家单独设置":"";
        T("Downloads").Text=prefs.Downloads+note;T("Downloads").ToolTip=prefs.Downloads+"\n各店位置不同时，可在「设置店名」里单独选择。";
        T("Output").Text=prefs.Output;T("Output").ToolTip=prefs.Output;
    }
    void Remember(){
        prefs.Selection=Marked();
        try{prefs.Save();}catch{Write("本机无法记住设置，本次仍可使用。");}
    }
    void Browse(bool downloads){
        using(var dlg=new System.Windows.Forms.FolderBrowserDialog()){
            dlg.Description=downloads?"选紫鸟下载 Excel 时实际使用的文件夹":"选一个保存压缩包的文件夹";
            dlg.ShowNewFolderButton=true;
            string prev=downloads?prefs.Downloads:prefs.Output;
            dlg.SelectedPath=Directory.Exists(prev)?prev:prefs.Downloads;
            var owner=new WindowHandle(new System.Windows.Interop.WindowInteropHelper(Ui).Handle);
            if(dlg.ShowDialog(owner)!=System.Windows.Forms.DialogResult.OK)return;
            bool pinned=periodJobs!=null&&!finished&&periodJobs.Any(j=>j.ResultPath!=null);
            if(!downloads&&pinned&&MessageBox.Show(Ui,"本批已有报表，补齐时仍会放回本批文件夹。将新位置用于下一批下载吗？",
                "更改保存位置",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(downloads)prefs.Downloads=Common.Local(dlg.SelectedPath);
            else prefs.Output=Common.Local(dlg.SelectedPath);
            DrawPaths();
            if(finished)ClearBatch();
            if(periodJobs!=null){
                if(!downloads&&!pinned)UsePeriodFolder();
                foreach(var job in periodJobs.Where(j=>j.ResultPath==null))job.Query.Downloads=prefs.Downloads;
            }else if(working!=null){working.Query.Output=prefs.Output;working.Query.Downloads=prefs.Downloads;}
            Remember();Update();
        }
    }
    sealed class WindowHandle:System.Windows.Forms.IWin32Window {
        public IntPtr Handle{get;private set;}
        public WindowHandle(IntPtr value){Handle=value;}
    }
    internal string WriteLog(string folder,DateTime now,bool desktop){
        if(String.IsNullOrEmpty(folder)||!Directory.Exists(folder))throw new DirectoryNotFoundException();
        var path=trace.Export(folder,now);
        logPath=path;
        T("LogTip").Text=(desktop?"已保存到桌面　":"已保存到所选文件夹　")+Path.GetFileName(path);
        Get<Border>("LogSaved").Visibility=Visibility.Visible;
        return path;
    }
    void ExportLog(){
        try{
            WriteLog(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),DateTime.Now,true);
        }catch(Exception){
            using(var pick=new System.Windows.Forms.FolderBrowserDialog()){
                pick.Description="桌面暂时无法保存。请选择保存诊断日志的文件夹";
                var owner=new WindowHandle(new System.Windows.Interop.WindowInteropHelper(Ui).Handle);
                if(pick.ShowDialog(owner)!=System.Windows.Forms.DialogResult.OK)return;
                try{WriteLog(pick.SelectedPath,DateTime.Now,false);}
                catch(Exception){
                    MessageBox.Show(Ui,"日志未保存，请选择有写入权限的文件夹。下载任务不受影响。","导出日志",MessageBoxButton.OK,MessageBoxImage.Information);
                }
            }
        }
    }
    void RevealLog(){
        if(String.IsNullOrEmpty(logPath)||!File.Exists(logPath)){
            T("LogTip").Text="找不到刚才的日志，可以重新导出。";
            return;
        }
        Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+logPath+"\""){UseShellExecute=true});
    }
    void Guide(){
        MessageBox.Show(Ui,
            "每天下载\n打开紫鸟，登录后停在「账号」列表，再打开下载助手。\n\n"+
            "① 店铺会自动列出，无需输入。勾选要下载的店铺。列表不全时，请清除紫鸟里的搜索、分组或「已启动」筛选，再点「获取紫鸟店铺」。\n② 默认昨天。开始、结束可单独调整。「多段下载」可勾选多段日期，也可多次添加自选日期。多段会放入同一个文件夹，每段各存一份 ZIP。\n③ 勾选广告计划、视频素材或商品数据分析，可多选。商品表使用「按商品 → 全部」。选「7天含今天」可匹配商品页的最近 7 天。点一次「开始下载」。\n\n"+
            "助手依次打开所选店铺，按所选报表日期命名文件夹和 ZIP。登录验证需在紫鸟完成。请暂时不要切换正在下载的店铺或手工下载同类文件。\n\n"+
            "「后台优先」默认开启。开店和导出前会等你暂停打字约 1.4 秒，鼠标操作不影响下载。店铺尽量保持最小化，保存框仍可能短暂出现。整批结束后自动显示助手，可在「更多设置」里关闭。\n"+
            "遇到登录、验证或未保存的编辑，后台优先会先处理其他店。点「查看过程」查原因，处理后再补表。\n"+
            "切换广告报表或后台显示导出失败时，助手会先核对，最多自动重试两次。商品表只提交一次。仍有缺表时，稍后点「补齐缺失表格」。\n\n"+
            "「管理文件」可整组或批量勾选，也可开启自动清理。保存满 7 天的 Excel 文件夹和 ZIP 会移到回收站。遇到问题，点左下角「导出日志」。桌面会生成一份隐藏店名的 TXT，点「查看位置」可以找到它。日志不会自动发送。\n\n"+
            "在「设置店名」里，右侧灰字表示沿用原名，直接输入即可改名。点「保存店名」后会保存在本机。无需 API 密钥或插件。",
            "使用说明",MessageBoxButton.OK,MessageBoxImage.Information);
    }
    void Manage(){
        editingNames=true;
        try{EditNames();}finally{editingNames=false;}
    }
    // Only text the operator explicitly pastes into the optional dialog is
    // parsed. We never request or read the Windows clipboard proactively.
    internal static string[] ParseNames(string value,IEnumerable<string> existing){
        var keys=new HashSet<string>(existing.Select(Common.AccountKey),StringComparer.Ordinal);
        var accepted=new List<string>();
        if((value??"").Length>72000)throw new Issue("请分批粘贴，每批最多 500 家店。");
        var lines=(value??"").Replace("\r\n","\n").Replace('\r','\n').Split('\n');
        bool first=true;
        int n=0;
        foreach(string input in lines){
            n++;
            if(String.IsNullOrWhiteSpace(input))continue;
            if(input.Contains("\t"))throw new Issue("请只复制店名这一列。第 "+n+" 行包含多列。");
            string name=input.Trim().Trim('\ufeff').Trim();
            if(name.Length>=2&&name[0]=='"'&&name[name.Length-1]=='"')name=name.Substring(1,name.Length-2).Replace("\"\"","\"").Trim();
            if(first&&new[]{"账号名称","店铺名称","完整广告账户名","店铺名","广告账户名"}.Contains(name)){first=false;continue;}
            first=false;
            if(name.Length>120||!Common.IsReasonable(name)||name.Any(c=>Char.IsControl(c))||String.IsNullOrWhiteSpace(Common.AccountKey(name)))
                throw new Issue("第 "+n+" 行格式不对。请只粘贴完整店名，每行一家。");
            if(!keys.Add(Common.AccountKey(name)))continue;
            if(accepted.Count>=500)throw new Issue("每次最多添加 500 家，请分批粘贴。");
            accepted.Add(name);
        }
        return accepted.ToArray();
    }
    string[] AskForNames(Window owner,IEnumerable<string> existing){
        var snapshot=existing.ToArray();
        var dialog=new Window{Title="批量粘贴店名",Owner=owner,Width=Math.Min(540,SystemParameters.WorkArea.Width-18),
            Height=Math.Min(405,SystemParameters.WorkArea.Height-20),MinWidth=392,MinHeight=310,
            FontFamily=Ui.FontFamily,FontSize=14,Background=Brushes.White,Foreground=ink,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        var root=new DockPanel{Margin=new Thickness(22,18,22,18)};
        var prompt=new TextBlock{Text="把整列店铺名粘贴到这里",FontSize=19,FontWeight=FontWeights.SemiBold};
        var help=new TextBlock{Text="从紫鸟或 Excel 只复制完整店名这一列，每行一家。重复店名会自动跳过。不要粘贴密码或登录资料。",
            TextWrapping=TextWrapping.Wrap,Foreground=slate,Margin=new Thickness(0,7,0,14)};
        DockPanel.SetDock(prompt,Dock.Top);DockPanel.SetDock(help,Dock.Top);
        root.Children.Add(prompt);root.Children.Add(help);
        var footer=new DockPanel{Margin=new Thickness(0,14,0,0)};
        var yes=new Button{Content="加入名单",Style=(Style)Ui.FindResource("Main"),Height=38,MinWidth=100,IsEnabled=false};
        var no=new Button{Content="取消",Style=(Style)Ui.FindResource(typeof(Button)),Height=38,Margin=new Thickness(8,0,8,0),IsCancel=true};
        var note=new TextBlock{Text="等待粘贴",TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,FontSize=13,Foreground=slate};
        DockPanel.SetDock(footer,Dock.Bottom);DockPanel.SetDock(yes,Dock.Right);DockPanel.SetDock(no,Dock.Right);
        footer.Children.Add(yes);footer.Children.Add(no);footer.Children.Add(note);root.Children.Add(footer);
        var input=new TextBox{AcceptsReturn=true,AcceptsTab=false,Padding=new Thickness(10),TextWrapping=TextWrapping.NoWrap,
            Background=Colour("#F6F8FB"),BorderBrush=Colour("#C7D7EA"),BorderThickness=new Thickness(1),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        System.Windows.Automation.AutomationProperties.SetName(input,"店铺名称，每行一家");
        root.Children.Add(input);dialog.Content=root;
        string[] result=new string[0];
        input.TextChanged+=delegate{
            try{
                result=ParseNames(input.Text,snapshot);
                yes.IsEnabled=result.Length>0;
                note.Foreground=slate;
                note.Text=result.Length>0?"可添加 "+result.Length+" 家店":String.IsNullOrWhiteSpace(input.Text)?"等待粘贴":"没有新的店铺";
            }catch(Issue ex){note.Text=ex.Message;note.Foreground=amber;yes.IsEnabled=false;result=new string[0];}
        };
        yes.Click+=delegate{if(result.Length>0)dialog.DialogResult=true;};
        dialog.Loaded+=delegate{input.Focus();};
        return dialog.ShowDialog()==true?result:new string[0];
    }
    // The auto-filled text is a real visible filename, even in an older
    // settings file which collapsed an explicitly repeated shop name to "".
    // Track the difference between default and typed text without comparing values.
    internal static TextBox NameEntry(TextBox raw,string stored,Brush primary,Brush muted){
        bool auto=String.IsNullOrEmpty(stored),sync=false;
        var label=new TextBox{
            Text=auto?Common.DefaultTitle(raw.Text):stored,Tag=auto,Foreground=auto?muted:primary,
            ToolTip="灰字使用左侧店名。直接输入可自定义，清空后保存会恢复默认。日期和扩展名自动添加。",
            Padding=new Thickness(8,7,8,7),MaxLength=128,VerticalContentAlignment=VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(label,"保存时用的店名 "+raw.Text);
        label.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            if((bool)label.Tag&&!label.IsKeyboardFocusWithin){
                label.Focus();label.SelectAll();e.Handled=true;
            }
        };
        label.GotKeyboardFocus+=delegate{if((bool)label.Tag)label.SelectAll();};
        label.TextChanged+=delegate{
            if(sync)return;
            label.Tag=false;label.Foreground=primary;
        };
        raw.TextChanged+=delegate{
            System.Windows.Automation.AutomationProperties.SetName(label,"保存时用的店名 "+raw.Text);
            if(!(bool)label.Tag)return;
            sync=true;
            try{label.Text=Common.DefaultTitle(raw.Text);}
            finally{sync=false;}
        };
        return label;
    }
    internal static string EnteredName(TextBox label){
        return label.Tag is bool && (bool)label.Tag?"":label.Text.Trim();
    }
    internal void SaveNameRows(IEnumerable<TextBox[]> fields){
        var draft=new Dictionary<string,string>(StringComparer.Ordinal);
        var locations=new Dictionary<string,string>(StringComparer.Ordinal);
        var outputNames=new HashSet<string>();
        foreach(var pair in fields){
            string name=pair[0].Text.Trim(),alias=EnteredName(pair[1]);
            if(alias==""&&name=="")continue;
            if(!Common.IsReasonable(name)||draft.Keys.Any(s=>Common.Flat(s)==Common.Flat(name)))
                throw new Issue("请检查左侧广告账户名，不能为空或重复。");
            string effective=alias==""?Common.DefaultTitle(name):alias;
            if(!Common.IsReasonable(effective)||effective.IndexOfAny(Path.GetInvalidFileNameChars())>=0||effective.EndsWith(".")||effective.Length>128)
                throw new Issue("请检查「"+name+"」的保存名称。不能使用文件名禁用符号或以句点结尾。");
            if(!outputNames.Add(Common.Flat(effective)))throw new Issue("店铺的保存名称不能相同。请区分不同店铺。");
            // Keep a matching explicit name: it is the user's input, not a missing entry.
            draft.Add(name,alias);
            if(pair[0].Tag is string)locations[name]=(string)pair[0].Tag;
        }
        foreach(var kv in draft){
            if(kv.Value!=""&&draft.Keys.Any(s=>s!=kv.Key&&Common.Flat(s)==Common.Flat(kv.Value)))
                throw new Issue("保存名称与另一家店的广告账户名相同，请换一个名称。");
        }
        var selected=Marked().Where(draft.ContainsKey).ToArray();
        try{prefs.WriteSettings(draft,locations,selected);}
        catch(Exception e){throw new Issue("未能把店名保存到这台电脑。输入已保留，请检查文件夹权限、剩余空间或文件占用后重试。\n"+e.GetBaseException().Message);}
        prefs.Selection=selected;
        Common.Names.Clear();foreach(var kv in draft)Common.AddShop(kv.Key,kv.Value);
        ShopMap.ForgetMissing();
        Common.Locations.Clear();foreach(var kv in locations)Common.Locations[kv.Key]=kv.Value;
        DrawPaths();Get<TextBox>("Filter").Clear();ClearBatch();RenderRows(selected);Update();
        T("Status").Foreground=Colour("#087E43");
        T("Status").Text="店名已保存";
        T("Hint").Text="已保存在这台电脑，重新打开或刷新名单后继续使用。";
        Write("店名已保存到本机，共 "+draft.Count+" 家店铺。");
    }
    void EditNames(){
        var w=new Window{Title="设置店名",Owner=Ui,Width=Math.Min(840,SystemParameters.WorkArea.Width-12),Height=Math.Min(554,SystemParameters.WorkArea.Height-10),MinWidth=600,MinHeight=350,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=Ui.FontFamily,FontSize=14,Background=Brushes.White,Foreground=ink};
        var box=new DockPanel{Margin=new Thickness(22)};
        var info=new TextBlock {Text="右侧是 Excel 文件名中的店名。灰字跟随左侧，点击即可改名，清空后保存会恢复默认。\n这里只更改本机的文件名，紫鸟里的店名保持不变。",TextWrapping=TextWrapping.Wrap,Foreground=slate,Margin=new Thickness(0,0,0,14)};
        DockPanel.SetDock(info,Dock.Top);box.Children.Add(info);
        var head=new Grid{Margin=new Thickness(0,0,0,7)};
        head.ColumnDefinitions.Add(new ColumnDefinition());head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(88)});
        head.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(67)});
        var left=new TextBlock {Text="店铺或广告账户全名",FontWeight=FontWeights.SemiBold};
        var right=new TextBlock {Text="保存时用的店名",FontWeight=FontWeights.SemiBold};
        Grid.SetColumn(right,1);head.Children.Add(left);head.Children.Add(right);
        var folderHeader=new TextBlock{Text="下载位置",HorizontalAlignment=HorizontalAlignment.Center,FontWeight=FontWeights.SemiBold};
        Grid.SetColumn(folderHeader,2);head.Children.Add(folderHeader);
        DockPanel.SetDock(head,Dock.Top);box.Children.Add(head);
        var foot=new DockPanel{Margin=new Thickness(0,16,0,0)};
        var add=new Button{Content="单独添加",HorizontalAlignment=HorizontalAlignment.Left,Style=(Style)Ui.FindResource(typeof(Button))};
        var paste=new Button{Content="批量粘贴店名",Style=(Style)Ui.FindResource(typeof(Button)),Margin=new Thickness(0,0,8,0)};
        DockPanel.SetDock(paste,Dock.Left);
        var no=new Button{Content="取消",Width=80,IsCancel=true,Margin=new Thickness(0,0,10,0),Style=(Style)Ui.FindResource(typeof(Button))};
        var yes=new Button{Content="保存店名",MinWidth=128,Style=(Style)Ui.FindResource("Main"),Height=39};
        DockPanel.SetDock(yes,Dock.Right);DockPanel.SetDock(no,Dock.Right);
        foot.Children.Add(yes);foot.Children.Add(no);foot.Children.Add(paste);foot.Children.Add(add);
        DockPanel.SetDock(foot,Dock.Bottom);box.Children.Add(foot);
        var rows=new StackPanel();
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=rows};
        box.Children.Add(scroll);w.Content=box;
        var fields=new List<TextBox[]>();
        Action<string,string> make=delegate(string name,string alias){
            var row=new Grid{Margin=new Thickness(0,4,0,6)};
            row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(88)});
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(55)});
            var raw=new TextBox{Text=name,ToolTip="完整复制广告页面「主要账号」上方的名称",Padding=new Thickness(6,7,6,7),Margin=new Thickness(0,0,10,0),MaxLength=128};
            var label=NameEntry(raw,alias,ink,Colour("#687487"));
            if(name.Length>0 && available.Contains(name)){raw.IsReadOnly=true;raw.Background=Colour("#F3F6F7");}
            var del=new Button{Content="移除",Style=(Style)Ui.FindResource("Link"),ToolTip="只从这份本机名单移除，不会改动店铺"};
            string location;
            Common.Locations.TryGetValue(name,out location);
            raw.Tag=location;
            var folder=new Button{Content=location==null?"共用":"单独设置",ToolTip=location??prefs.Downloads,Style=(Style)Ui.FindResource("Link")};
            folder.Click+=delegate{
                try {
                    string existing=raw.Tag as string;
                    if(existing!=null) {
                        var decide=MessageBox.Show(w,"当前下载位置\n"+existing+"\n\n点「是」更改文件夹，点「否」恢复为共用下载位置。","单店下载位置",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                        if(decide==MessageBoxResult.Cancel)return;
                        if(decide==MessageBoxResult.No){raw.Tag=null;folder.Content="共用";folder.ToolTip=prefs.Downloads;return;}
                    }
                    using(var dlg=new System.Windows.Forms.FolderBrowserDialog()){
                        dlg.Description="选择紫鸟保存这家店 Excel 的文件夹";
                        dlg.ShowNewFolderButton=false;dlg.SelectedPath=existing??prefs.Downloads;
                        var owner=new WindowHandle(new System.Windows.Interop.WindowInteropHelper(w).Handle);
                        if(dlg.ShowDialog(owner)!=System.Windows.Forms.DialogResult.OK)return;
                        raw.Tag=Common.Local(dlg.SelectedPath);folder.ToolTip=raw.Tag;folder.Content="单独设置";
                    }
                }catch(Exception ex){MessageBox.Show(w,Common.Nice(ex),"下载位置");}
            };
            Grid.SetColumn(label,1);Grid.SetColumn(folder,2);Grid.SetColumn(del,3);
            row.Children.Add(raw);row.Children.Add(label);row.Children.Add(folder);row.Children.Add(del);
            var pair=new[]{raw,label};fields.Add(pair);rows.Children.Add(row);
            del.Click+=delegate{fields.Remove(pair);rows.Children.Remove(row);};
        };
        foreach(string s in Common.Shops)make(s,Common.Names[s]);
        if(fields.Count==0){
            rows.Children.Add(new TextBlock{Text="还没有店铺。回主页点「获取紫鸟店铺」，或在下方批量粘贴。",Foreground=slate,Margin=new Thickness(0,22,0,10),TextWrapping=TextWrapping.Wrap});
        }
        Action removePrompt=delegate{if(fields.Count==0&&rows.Children.Count>0&&rows.Children[0] is TextBlock)rows.Children.Clear();};
        paste.Click+=delegate{
            var incoming=AskForNames(w,fields.Select(t=>t[0].Text.Trim()));
            if(incoming.Length==0)return;
            removePrompt();
            foreach(string s in incoming)make(s,"");
            scroll.ScrollToEnd();
        };
        add.Click+=delegate{removePrompt();make("","");scroll.ScrollToEnd();fields.Last()[0].Focus();};
        System.Windows.Automation.AutomationProperties.SetAutomationId(yes,"SaveShopNames");
        yes.Click+=delegate{
            try{SaveNameRows(fields);w.DialogResult=true;}
            catch(Exception e){MessageBox.Show(w,e.Message,"店名未保存",MessageBoxButton.OK,MessageBoxImage.Warning);}
        };
        w.ShowDialog();
    }
    void SetDays(DateTime start,DateTime end) {
        SingleLayout();NewDay(Common.Today);
        changing=true;
        try{D("FromDay").SelectedDate=start;D("ToDay").SelectedDate=end;}
        finally{changing=false;}
        ClearBatch();Update();
    }
    int Reports {get{return (Get<CheckBox>("PlanReport").IsChecked==true?1:0)|(Get<CheckBox>("VideoReport").IsChecked==true?2:0)|(Get<CheckBox>("ProductReport").IsChecked==true?4:0);}}
    string[] Marked() {return picked.Where(k=>k.Value.IsChecked==true).Select(k=>k.Key).ToArray();}
    string[] VisibleNames(){
        var query=Common.Flat(Get<TextBox>("Filter").Text);
        return picked.Keys.Where(s=>Markets.Search(s,query)||Common.Flat(Common.Alias(s)).Contains(query)||Common.Flat(s).Contains(query)||Common.Flat(Common.FileTitle(s)).Contains(query)).ToArray();
    }
    void FilterShops(){
        if(changing)return;
        var names=new HashSet<string>(VisibleNames());
        foreach(var pair in picked)pair.Value.Visibility=names.Contains(pair.Key)?Visibility.Visible:Visibility.Collapsed;
        T("NoShops").Visibility=names.Count>0?Visibility.Collapsed:Visibility.Visible;
        T("NoShops").Text=picked.Count==0?
            (String.IsNullOrEmpty(listHelp)?"打开紫鸟主程序，登录后点「账号」。":listHelp)+"\n\n回到这里，点「获取紫鸟店铺」。\n不用逐个填写店名。":"找不到匹配的店铺。请换个关键词。";
        B("ClearSearch").Visibility=Get<TextBox>("Filter").Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        T("SearchHint").Visibility=B("ClearSearch").Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
        Update();
    }
    void RenderRows(string[] selected){
        changing=true;
        var holder=Get<StackPanel>("StoreRows");holder.Children.Clear();picked.Clear();readiness.Clear();counts.Clear();
        string[] fg={"#175DBC","#7352BD","#007972","#BB5527","#3253B1","#AC3F74"};
        string[] bg={"#DCEAFE","#EBE5FD","#D6F4ED","#FDE6D9","#E0E6FB","#FBE3F0"};
        int i=0;
        foreach(string name in Common.Shops.OrderBy(x=>selected.Contains(x)?0:1)){
            string s=name;
            var display=Common.Alias(s);
            var row=new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(46)});
            row.ColumnDefinitions.Add(new ColumnDefinition());
            int colour=i++%fg.Length;
            string letter=StringInfo.GetNextTextElement(display.Trim()).ToUpperInvariant();
            var icon=new Border{Width=36,Height=36,Background=Colour(bg[colour]),CornerRadius=new CornerRadius(11),
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,
                Child=new TextBlock{Text=letter,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                    FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=Colour(fg[colour])}};
            row.Children.Add(icon);
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(stack,1);row.Children.Add(stack);
            var label=new TextBlock{Text=display,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=14.5,FontWeight=FontWeights.SemiBold,Foreground=ink};
            stack.Children.Add(label);
            var state=new TextBlock{Text=(Markets.Caption(s)==""?"":Markets.Caption(s)+"  ·  ")+"等待识别",Foreground=slate,FontSize=12,Margin=new Thickness(0,2,0,0),TextTrimming=TextTrimming.CharacterEllipsis};
            stack.Children.Add(state);readiness[s]=state;
            if(seen.ContainsKey(s))SetState(s,seen[s]);
            var files=new WrapPanel();
            counts[s]=new TextBlock[Common.Types.Length];
            for(int k=0;k<Common.Types.Length;k++){
                var t=new TextBlock{Text="",Visibility=Visibility.Collapsed,FontSize=11.5,Margin=new Thickness(0,1,9,0),Foreground=slate};
                counts[s][k]=t;files.Children.Add(t);
            }
            stack.Children.Add(files);
            var check=new CheckBox{Content=row,Style=(Style)Ui.FindResource("ShopRow"),ToolTip="紫鸟账号　"+s+(Markets.FullLabel(s)==""?"":"\n所属站点　"+Markets.FullLabel(s))+"\n保存店名　"+Common.FileTitle(s),IsChecked=selected.Contains(s),Margin=new Thickness(0,1,0,1)};
            System.Windows.Automation.AutomationProperties.SetName(check,display);
            check.Click+=delegate{if(!changing&&!busy){ClearBatch();Update();Remember();}};
            holder.Children.Add(check);picked[s]=check;
        }
        if(working!=null)foreach(var v in working.Items.Values)Mark(v);
        changing=false;FilterShops();
    }
    void SetState(string s,string message){
        TextBlock label;
        if(!readiness.TryGetValue(s,out label))return;
        bool ready=message.StartsWith("广告计划 ")||message.StartsWith("创意素材 ")||message=="已识别";
        bool done=message.StartsWith("三份")||message.StartsWith("两份")||message=="已校验";
        bool closed=message=="已完成 · 已关闭";
        if(closed)seen[s]="可自动启动";
        label.Text=done?"已完成":ready?"广告页已打开":message=="可选中广告页"||message=="可打开广告页"?"商家中心已打开":
            message=="未找到广告页"?"已保存，待连接":message;
        string country=Markets.Caption(s);
        if(country!=""&&country!="同名"&&country!="站点变更")label.Text=country+"  ·  "+label.Text;
        label.ToolTip=message;
        label.Foreground=done||closed?Colour("#087E43"):message.Contains("保留")||message.Contains("停用")||message.Contains("未")||message.Contains("需")||message.Contains("多个")||message.Contains("待补")||message.Contains("同名")?amber:slate;
    }
    void Write(string s){detail.AppendText(DateTime.Now.ToString("HH:mm:ss")+"　"+s+Environment.NewLine);detail.ScrollToEnd();}
    void ClearBatch(){
        working=null;finished=false;saved=null;issues.Clear();HideRecovery();
        periodJobs=null;periodFolder=null;periodErrors.Clear();B("Start").ToolTip=null;
        B("Folder").Visibility=Visibility.Collapsed;B("Reset").Visibility=Visibility.Collapsed;
        foreach(var pair in counts){
            foreach(var t in pair.Value){t.Text="";t.Visibility=Visibility.Collapsed;t.Foreground=slate;t.ToolTip=null;}
            SetState(pair.Key,seen.ContainsKey(pair.Key)?seen[pair.Key]:"待检测");
        }
        Get<ProgressBar>("Progress").Value=0;
    }
    void Update(){
        var chosen=Marked();
        int n=chosen.Length,reports=Reports,each=Enumerable.Range(0,Common.Types.Length).Count(k=>(reports&(1<<k))!=0);
        var start=D("FromDay").SelectedDate;var end=D("ToDay").SelectedDate;
        var today=Common.Today;
        bool good=start.HasValue&&end.HasValue&&start<=end&&end<=today;
        var choices=new[]{B("Yesterday"),B("Today"),B("Week"),B("WeekToday"),B("CustomDates")};
        bool[] isOn={start==today.AddDays(-1)&&start==end,start==today&&start==end,start==today.AddDays(-7)&&end==today.AddDays(-1),start==today.AddDays(-6)&&end==today,false};
        isOn[4]=good&&!isOn.Take(4).Any(v=>v);
        for(int i=0;i<choices.Length;i++){
            choices[i].Background=isOn[i]?Brushes.White:Brushes.Transparent;
            choices[i].BorderBrush=isOn[i]?Colour("#D9D9DF"):Brushes.Transparent;
            choices[i].Foreground=isOn[i]?ink:Colour("#51515B");
            choices[i].FontWeight=isOn[i]?FontWeights.SemiBold:FontWeights.Normal;
        }
        var visible=VisibleNames();
        bool all=visible.Length>0&&visible.All(s=>picked[s].IsChecked==true);
        B("SelectAll").Content=visible.Length==picked.Count?(all?"取消全选":"全选"):(all?"取消选中结果":"全选搜索结果");
        B("SelectAll").IsEnabled=visible.Length>0;
        var shown=new HashSet<string>(visible);
        int hidden=chosen.Count(x=>!shown.Contains(x));
        bool filter=visible.Length!=picked.Count;
        bool only=filter&&visible.Length>0&&hidden>0;
        B("ClearShops").Content=only?"只选结果":"清空";
        B("ClearShops").ToolTip=only?"只勾选当前搜索结果，取消其他店铺的勾选":"取消所有店铺的勾选";
        B("ClearShops").Visibility=only||(!filter&&n>0&&n<picked.Count)?Visibility.Visible:Visibility.Collapsed;
        T("ShopCount").Text=filter?"找到 "+visible.Length+" 家":"已选 "+n+" / "+picked.Count+" 家";
        if(filter)B("SelectAll").Content=all?"取消勾选":"全选结果";
        T("Summary").ToolTip=null;
        T("Summary").Text=!busy&&!finished&&working!=null&&working.Items.Count>0&&working.Missing.Length>0?
            "只补缺少的 "+working.Missing.Length+" 份 Excel":"已选 "+n+" 家店，"+n*each+" 份 Excel";
        T("PeriodHint").Text=!good?"请核对起止日期":start==end?Common.Show(start.Value):Common.Show(start.Value)+" 至 "+Common.Show(end.Value)+"  ·  "+((end.Value-start.Value).Days+1)+" 天";
        T("PeriodHint").Foreground=good?slate:amber;
        T("PeriodHint").ToolTip="快捷日期按北京时间计算。所有店铺都按上面显示的日期导出，统计时区以各报表页面为准。";
        if(good&&chosen.Any(x=>Markets.Expected(x)!=""&&Markets.Expected(x)!="MY")&&isOn.Take(4).Any(t=>t))
            T("PeriodHint").Text="北京时间  ·  "+T("PeriodHint").Text;
        T("Filename").Text=finished&&saved!=null?Path.GetFileName(saved):reports==0?"请勾选要下载的报表":
            !good?"请核对报表日期":Request.Stem(start.Value,end.Value,reports)+".zip";
        T("Filename").ToolTip=finished?saved:n>0&&good&&reports!=0?"按所选报表日期保存，重名会自动加序号。\nExcel 示例　"+Common.FileTitle(chosen[0])+" "+Common.Show(start.Value)+" - "+Common.Show(end.Value)+".xlsx":null;
        var progress=Get<ProgressBar>("Progress");progress.Maximum=Math.Max(1,n*each);
        progress.Value=working==null?0:working.Items.Count;
        progress.Visibility=working!=null||busy?Visibility.Visible:Visibility.Collapsed;
        if(!busy) {
            B("Start").IsEnabled=good&&n>0&&reports>0;
            B("Import").IsEnabled=reports>0;
            B("Start").Content=finished?"打开压缩包":working!=null?
                (working.Missing.Length==0?"重新打包":"补齐缺失表格"):"开始下载";
            if(working==null) {
                int pending=chosen.Count(x=>seen.ContainsKey(x)&&seen[x]=="可自动启动");
                int missing=chosen.Count(x=>!seen.ContainsKey(x)||seen[x]=="未找到广告页"||seen[x].Contains("同名")||seen[x].Contains("多个")||seen[x].Contains("核对")||seen[x].Contains("请在后台"));
                T("Status").Foreground=!good||reports==0||hidden>0?amber:ink;
                T("Status").Text=!good?"请核对日期":reports==0?"请选择报表":n==0?"请先选择店铺":missing>0?missing+" 家店等待确认":pending>0?"将自动启动 "+pending+" 家店":"准备就绪";
                if(hidden>0&&good&&reports!=0)T("Status").Text="已选 "+n+" 家，搜索结果外还有 "+hidden+" 家";
                T("Hint").Text=!good?"开始日期不能晚于结束日期，结束日期不能晚于今天。":
                    reports==0?"广告、视频、商品可以单独下载，也可以一起下载。":
                    n==0&&picked.Count==0?"登录紫鸟并打开「账号」列表，回到助手获取店铺。":
                    n==0?"直接勾选左侧店铺，支持多选。文件名会自动使用店铺名。":
                    hidden>0?(only?"只下载搜索到的店，点左侧「只选结果」。直接开始会下载全部已选店铺。":"清除搜索后可查看全部已选店铺。"):
                    missing>0?"请检查紫鸟账号列表和店名，再点「获取紫鸟店铺」。":
                    pending>0?"保持紫鸟打开，助手会依次进入选中的店铺。":
                    reports==7?"每家店下载 3 份原表，广告、视频、商品分文件夹保存。":
                    reports==4?"只下载「商品数据分析 → 按商品 → 全部」，每家店一份。":
                    (reports&4)!=0?"每家店下载 2 份原表，商品数据和"+(reports==5?"广告计划":"视频素材")+"分开保存。":
                    reports==3?"每家店下载两份原表，按广告和视频分文件夹保存。":
                    reports==1?"每家店只下载一份按天统计的广告计划表。":"每家店只下载一份所选日期内的视频素材汇总表。";
            }
        }
        if(Many)UpdatePeriods(n,each,hidden);
    }
    void Mark(Original f) {
        if(!counts.ContainsKey(f.Shop))return;
        if(periodJobs!=null){RefreshPeriodProgress();return;}
        var label=counts[f.Shop][f.Kind];
        label.Visibility=Visibility.Visible;
        label.Text=Common.ShortTypes[f.Kind]+" "+f.Count+(f.Kind==2?" 款":" 行");
        label.ToolTip=f.Name+"\n"+f.Columns+(f.Kind==2?" 列，按商品 · 全部渠道":" 列，"+f.Zeros+" 行零消耗");
        label.Foreground=teal;
        if(working!=null && working.Query.Kinds.All(k=>working.Has(f.Shop,k)))SetState(f.Shop,"已校验");
        Get<ProgressBar>("Progress").Value=working==null?0:working.Items.Count;
        if(busy&&working!=null)T("Status").Text="已校验 "+working.Items.Count+" / "+working.Query.Keys.Length+" 份原件";
    }
    bool returnPending;
    WindowState beforeMinimize=WindowState.Normal;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
    // Return our own WPF results window once. Do not force topmost, attach to
    // another app's input queue, simulate a keystroke or change another window.
    internal static bool ShouldReturn(bool pending,bool wasBusy,bool scanning,bool enabled,bool stopped){
        return pending&&wasBusy&&!scanning&&enabled&&!stopped;
    }
    void ReturnResults(){
        if(Ui.Visibility!=Visibility.Visible||!Ui.IsLoaded||Ui.Dispatcher.HasShutdownStarted)return;
        Ui.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
            if(busy||Ui.Visibility!=Visibility.Visible||!Ui.IsLoaded||!Ui.IsEnabled||AnyEditor||!prefs.ShowOnFinish)return;
            try{
                var h=new System.Windows.Interop.WindowInteropHelper(Ui).Handle;
                if(h==IntPtr.Zero)return;
                if(Ui.WindowState==WindowState.Minimized)Ui.WindowState=beforeMinimize;
                if(Ui.IsActive)return;
                // HWND_TOP, no move/resize, no owner reorder, no input stealing.
                SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x0001|0x0002|0x0010|0x0200);
                // A single normal activation when the foreground is a store.
                // During work in other programs keep their keyboard focus.
                if(Desktop.StoreInFront())Ui.Activate();
            }catch{Write("下载已结束，可从任务栏打开助手查看结果。");}
        }));
    }
    void Busy(bool on,bool scan){
        bool show=!on&&ShouldReturn(returnPending,busy,scanning,prefs.ShowOnFinish,cancel!=null&&cancel.IsCancellationRequested);
        if(!on||scan)returnPending=false;
        if(!on||scan)EndTyping();
        if(on)stopCleanup=true;
        bool checkFiles=!on&&busy&&(scanning||finished);
        busy=on;scanning=on&&scan;
        Get<StackPanel>("ShopControls").IsEnabled=Get<Grid>("ShopArea").IsEnabled=B("Manage").IsEnabled=!on;
        Get<Grid>("Choices").IsEnabled=!on;Get<Grid>("Directories").IsEnabled=!on;
        B("Files").IsEnabled=!on&&!cleaning;B("Import").IsEnabled=!on&&!Many;B("Scan").IsEnabled=!on;B("Reset").IsEnabled=!on;
        B("Start").IsEnabled=!scanning;
        Get<CheckBox>("BackgroundFirst").IsEnabled=!scanning;
        B("Guide").IsEnabled=!on;
        if(on){
            Get<ProgressBar>("Progress").Visibility=Visibility.Visible;
            Get<ProgressBar>("Progress").IsIndeterminate=scan;
            B("Start").Content=scan?"获取店铺中…":"停止下载";
            B("Start").Background=scan?teal:Colour("#8D3F29");
            B("Start").BorderBrush=B("Start").Background;
            T("Status").Foreground=ink;
        }else{
            Get<ProgressBar>("Progress").IsIndeterminate=false;
            B("Start").Background=teal;B("Start").BorderBrush=teal;
            Get<Border>("Assistance").Visibility=Visibility.Collapsed;
            Update();
            if(show)ReturnResults();
            if(checkFiles)Ui.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(CheckOldFiles));
        }
    }
    void Error(string s) {
        T("Hint").Text=s;T("Status").Text="还差一步";T("Status").Foreground=amber;
        Write(s);Scroll();
    }
    void Scan() {
        if(busy)return;
        lastDiscovery=DateTime.UtcNow;
        if(Get<TextBox>("Filter").Text.Length>0)Get<TextBox>("Filter").Clear();
        var prev=Marked();var known=Common.Shops;
        cancel=new CancellationTokenSource();
        Busy(true,true);
        T("Status").Text="正在获取店铺";
        T("Hint").Text="只查看紫鸟账号列表和已打开的店铺，不会启动任何店。";
        T("ShopTip").Text="正在从紫鸟获取店铺…";
        Background(delegate{
            string message;
            var roster=Launcher.Accounts(cancel.Token,out message);
            var pages=Desktop.Pages();
            Invoke(delegate{ShowScan(pages,prev,known,roster,message);});
        });
    }
    internal void ShowScan(List<Page> pages,string[] prev,string[] known,string[] roster=null,string guidance=null){
        roster=roster??new string[0];
        trace.Scan(roster.Length,pages.Count);
        waitForList=roster.Length==0;
        listHelp=waitForList?(guidance??"请在紫鸟主程序打开「账号」列表。"):"";
        available.Clear();
        foreach(var p in pages){
            p.Shop=Common.AddShop(p.Shop);
            if(p.Site!=""&&p.Site!="!"&&Markets.Problem(p.Shop,p.Site)=="")Markets.Load(p.Shop,p.Site);
        }
        foreach(string account in roster)Common.AddShop(account);
        foreach(var s in Common.Shops){
            string state=Flow.State(pages,s);
            int found=roster.Count(r=>Launcher.Same(s,r));
            if(found>0||state!="未找到广告页")available.Add(s);
            if(state=="未找到广告页"&&found>0)state=found==1?"可自动启动":"同名需核对";
            if(found==1&&state=="可自动启动"&&Markets.ButtonState(s)=="切换")state="启动时核对窗口";
            if(found==1&&state=="可自动启动"&&Markets.ButtonState(s)=="启动中")state="正在启动";
            if(found>1)state="同名需核对";
            else if(Markets.Problem(s,"")!=""||pages.Any(p=>p.Shop==s&&Markets.Problem(s,p.Site)!=""))state="站点需核对";
            else if(pages.Any(p=>p.Shop==s&&p.NeedRegion))state="请在后台选择站点";
            seen[s]=state;
        }
        // Discovered accounts never expand an existing selection. Start with the
        // operator's prior choice, or just the already-open stores on first use.
        var keep=prev;
        if(!rememberedSelection&&known.Length==0&&working==null&&prefs.Selection==null)
            keep=pages.Select(p=>p.Shop).Distinct().ToArray();
        rememberedSelection=true;
        RenderRows(keep);
        if(pages.Count>0||roster.Length>0)Remember();
        int places=roster.Select(Markets.Expected).Where(c=>c!="").Distinct().Count();
        string summary=roster.Length>0?"紫鸟已连接  ·  "+roster.Length+" 家店铺"+(places>1?"  ·  "+places+" 个站点":""):
            pages.Count>0?"仅找到 "+pages.Count+" 个已开窗口。"+listHelp:
            picked.Count>0?"当前显示已保存的店铺。"+listHelp:"等待连接紫鸟账号列表";
        T("ShopTip").Text=summary;
        T("ShopTip").ToolTip=roster.Length>0?"来自紫鸟当前账号列表。店铺不全时，请清除紫鸟的分组、搜索或「已启动」筛选后刷新。":listHelp;
        Write(summary);
        if(waitForList)Write(listHelp);
        foreach(var p in pages)Write(p.Shop+"　"+Flow.Describe(p));
        Busy(false,false);
        if(periodJobs!=null){ShowPeriodsOutcome(false,null);return;}
        if(working!=null){
            T("Status").Text=finished?"已完成　"+working.Items.Count+" 份原件已打包":"已校验 "+working.Items.Count+" 份，还缺 "+working.Missing.Length+" 份";
            T("Hint").Text=finished?"点「打开压缩包」查看，或点「重新开始」再下载一次。":"点「补齐缺失表格」继续，也可以把原件拖进来。";
        }
    }
    internal bool IsWorking {get{return busy;}}
    bool rememberedSelection;
    void Scroll(){Ui.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{Get<ScrollViewer>("Body").ScrollToEnd();}));}
    bool WaitUser(string message) {
        answer.Reset();proceed=false;
        Invoke(delegate{
            if(prefs.BackgroundFirst){answer.Set();return;}
            Get<Border>("Assistance").Visibility=Visibility.Visible;
            T("Step").Text=message;T("Status").Text="需要你处理一步";T("Status").Foreground=amber;
            T("Hint").Text="处理后继续，也可以先跳过这家。需要排查时点左下角「导出日志」。";Write(message);Scroll();
        });
        answer.Wait(cancel.Token);
        Invoke(delegate{Get<Border>("Assistance").Visibility=Visibility.Collapsed;T("Status").Foreground=ink;});
        return proceed;
    }
    void Import(){
        var dlg=new OpenFileDialog{Title="选择已下载的 Excel 原件或整个压缩包",Filter="原始报表 (*.xlsx, *.zip)|*.xlsx;*.zip",Multiselect=true,CheckFileExists=true};
        if(Directory.Exists(prefs.Downloads))dlg.InitialDirectory=prefs.Downloads;
        if(dlg.ShowDialog(Ui)!=true)return;
        ImportSet(dlg.FileNames);
    }
    internal void ImportSet(string[] files) {
        if(Many)throw new Issue("整理已有文件时，请先切回单段。");
        if(files.Length>400 || files.Any(path=>!path.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase)&&!path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)))
            throw new Issue("请拖入 Excel 原件或 ZIP 文件。文件夹可以先压缩成 ZIP。");
        if(Reports==0)throw new Issue("请先勾选报表类型。");
        var names=Reader.Filenames(files,Reports).Where(n=>Common.RawKind(n)<0||(Reports & (1<<Common.RawKind(n)))!=0).ToList();
        if(names.Count==0)throw new Issue("没有找到带起止日期的原始报表，请选后台下载的 Excel 或压缩包。");
        var dates=Common.FileDates(names[0]);
        bool several=names.Any(n=>!Common.FileDates(n).SequenceEqual(dates));
        if(several){
            var left=D("FromDay").SelectedDate;var right=D("ToDay").SelectedDate;
            var chosen=names.Where(s=>{var d=Common.FileDates(s);return d[0]==left&&d[1]==right;}).ToList();
            if(chosen.Count==0)throw new Issue("选中的文件日期不同。请先在界面上选定要整理的起止日期。");
            if(MessageBox.Show(Ui,"文件里包含不止一个时间段。仅整理当前选择的日期吗？","选择报表日期",
                MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
            names=chosen;dates=Common.FileDates(names[0]);
        }
        if(dates[1]<dates[0] || dates[1]>Common.Today || dates[0].Year<2020)throw new Issue("文件名中的日期不正确，请检查。");
        string[] shops=names.Select(Common.FileShop).Where(x=>x!=null).Distinct().ToArray();
        var selected=Marked();
        string assigned=null;
        string[] unique=names.Where(n=>Common.RawKind(n)>=0).ToArray();
        bool multiple=unique.GroupBy(n=>Common.RawKind(n)).Any(g=>g.Count()>1);
        if(multiple){
            if(unique.Any(n=>Common.RawKind(n)==ProductFile.Kind))throw new Issue("商品表里没有店名。请一次只拖入一家店的未改名原件，或拖入助手生成的带店名压缩包。");
            if(!ShopMap.Has)throw new Issue("这台电脑还没有认店记录。首次使用请一次选择同一家店的原表，或先整理一份带店名的旧压缩包。");
            if(selected.Length==0)throw new Issue("请先勾选需要整理的店铺。");
            shops=selected;
            if(MessageBox.Show(Ui,"检测到多份未改名的报表。将按本机记录的广告计划编号核对你所勾选的 "+shops.Length+" 家店，无法确认的文件会暂停处理。继续吗？","按计划编号认店",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        }else if(unique.Length>0){
            var candidates=working==null?selected:selected.Where(s=>unique.All(n=>!working.Has(s,Common.RawKind(n)))).ToArray();
            var ask=new Window{Owner=Ui,Title="确认原件属于哪家店",Width=520,Height=253,ResizeMode=ResizeMode.NoResize,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=Ui.FontFamily,FontSize=14,Background=Brushes.White};
            var col=new StackPanel{Margin=new Thickness(22)};
            col.Children.Add(new TextBlock{Text="后台文件没有店名。请选对应的紫鸟店铺，或输入要加在文件名前的店名。一次只整理一家店的未改名原件。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,14)});
            var selector=new ComboBox{IsEditable=true,ItemsSource=Common.Shops,Height=35,Padding=new Thickness(6)};
            if(candidates.Length==1)selector.Text=candidates[0];
            col.Children.Add(selector);
            var ok=new Button{Content="确认店铺",Style=(Style)Ui.FindResource("Main"),Height=39,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,17,0,0)};
            ok.Click+=delegate{if(Common.IsReasonable(selector.Text))ask.DialogResult=true;else MessageBox.Show(ask,"请填写店名。");};
            col.Children.Add(ok);ask.Content=col;
            if(ask.ShowDialog()!=true)return;
            assigned=Common.AddShop(selector.Text.Trim());
            shops=shops.Concat(new[]{assigned}).Distinct().ToArray();
            if(shops.Length!=1)throw new Issue("有未改名的文件时，请一次只选一家店的报表。");
        }
        bool samePeriod=dates[0]==D("FromDay").SelectedDate&&dates[1]==D("ToDay").SelectedDate;
        bool add=working!=null&&!finished&&working.Items.Count>0&&samePeriod&&shops.Any(s=>selected.Contains(s));
        if(!add){
            bool matched=shops.Any(s=>selected.Contains(s));
            var selection=matched&&samePeriod?selected.Where(s=>shops.Contains(s)).ToArray():shops;
            if((!samePeriod||!new HashSet<string>(selected).SetEquals(shops)) && selected.Length>0) {
                string ask="文件里有 "+shops.Length+" 家店，日期为 "+Common.Show(dates[0])+" 至 "+Common.Show(dates[1])+"。\n\n";
                if(matched&&samePeriod){
                    var result=MessageBox.Show(Ui,ask+"选「是」只整理勾选的店，选「否」整理文件里的全部店。","核对店铺",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                    if(result==MessageBoxResult.Cancel)return;
                    selection=result==MessageBoxResult.Yes?selected:shops;
                }else{
                    if(MessageBox.Show(Ui,ask+"改用文件里的店铺和日期进行整理吗？","核对店铺和日期",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
                    selection=shops;
                }
            }
            if(selection.Length==0)return;
            SetDays(dates[0],dates[1]);
            var active=selection.Select(n=>Common.AddShop(n)).Distinct().ToArray();
            RenderRows(active);Update();
        }
        Begin(files,assigned);
    }
    void Begin(string[] input,string assigned=null) {
        if(busy)return;
        if(AnyEditor)return;
        Ui.Focus();
        if(Many){BeginPeriods();return;}
        if(!D("FromDay").SelectedDate.HasValue||!D("ToDay").SelectedDate.HasValue)throw new Issue("请选择起止日期。");
        var req=new Request(Marked(),D("FromDay").SelectedDate.Value,D("ToDay").SelectedDate.Value,prefs.Downloads,prefs.Output,Reports){Assisted=true};
        if(input==null){prefs.PreferredReports=Reports;Remember();}
        req.PlainFolder=true;
        bool resuming=working!=null&&!finished;
        if(!resuming){
            detail.Clear();
            working=new Batch(req,delegate(string m){Invoke(delegate{Write(m);});},delegate(Original f){Invoke(delegate{trace.Add(f.Kind==0?EventCode.广告原件已校验:f.Kind==1?EventCode.视频原件已校验:EventCode.商品原件已校验,f.Shop);Mark(f);});});
        }else{
            if(!req.Keys.SequenceEqual(working.Query.Keys) || req.Start!=working.Query.Start || req.End!=working.Query.End)
                throw new Issue("所选店铺、日期或报表已变化，请点「重新开始」。");
        }
        var batch=working;
        bool closeNew=input==null&&Get<CheckBox>("CloseOpened").IsChecked==true;
        issues.Clear();HideRecovery();
        trace.Start(req,input!=null,resuming,closeNew);
        Get<Border>("LogSaved").Visibility=Visibility.Collapsed;
        saved=null;finished=false;cancel=new CancellationTokenSource();
        returnPending=input==null;
        Busy(true,false);B("Folder").Visibility=Visibility.Collapsed;
        var activity=typing=input==null&&batch.Missing.Length>0?new TypingSignal():null;
        UpdateTyping();
        if(input==null){
            foreach(var shop in req.Shops)
                if(req.Kinds.Any(kind=>!batch.Has(shop,kind)))SetState(shop,"排队中，待核对窗口");
        }
        T("Status").Text=input==null?"准备下载原表…":"正在检查已有原件…";
        T("Hint").Text=input==null?(prefs.BackgroundFirst?"优先后台下载。保存框可能短暂出现，请勿同时手动下载同类表格。":"最小化的店铺会临时展开。请保持紫鸟登录，勿同时手工下载同类表格。"):"正在核对店名、表格类型和报表日期。源文件不会改变。";
        Write((input==null?"开始下载　":"检查文件　")+req.Period+"　"+req.Shops.Length+" 家店");
        Scroll();
        Background(delegate{
            if(input==null){
                var f=ConfiguredFlow(batch,activity);
                f.CloseNewStores=closeNew;
                f.ExportAndSave();
            }else{
                batch.ProtectImports(input);
                var candidates=Reader.Open(input,req,batch.Log,assigned).ToList();
                if(candidates.GroupBy(v=>v.Key).Any(g=>g.Select(o=>o.Hash).Distinct().Count()>1) ||
                   candidates.Any(o=>batch.Items.ContainsKey(o.Key)&&batch.Items[o.Key].Hash!=o.Hash))
                    throw new Issue("同一家店有两份内容不同的同类报表。请点「重新开始」，每类只选一份。");
                foreach(var orig in candidates){cancel.Token.ThrowIfCancellationRequested();batch.Add(orig);}
            }
            if(input!=null)cancel.Token.ThrowIfCancellationRequested();
            if(input!=null&&batch.Missing.Length>0){
                Invoke(delegate{
                    Busy(false,false);
                    B("Reset").Visibility=Visibility.Visible;
                    trace.End(batch,EventCode.部分文件已收到);
                    T("Status").Text="已收到 "+batch.Items.Count+" 份，还差 "+batch.Missing.Length+" 份原表";
                    T("Status").Foreground=amber;
                    T("Hint").Text="可以继续把剩余原表拖进窗口，也可以保持紫鸟登录，点「补齐缺失表格」。点「查看过程」查看缺哪几份。";
                    Write("待补　"+String.Join("，",batch.Missing));Scroll();
                });
                return;
            }
            if(input!=null)Invoke(delegate{trace.Add(EventCode.正在打包);});
            string path=input==null?batch.ResultPath:batch.Save(cancel.Token);
            RecordOutputs(batch);
            Invoke(delegate{
                trace.End(batch,batch.OutputsConfirmed?EventCode.校验通过并打包:EventCode.保存结果待核对);
                saved=path;finished=true;
                Get<CheckBox>("CloseOpened").IsChecked=false;
                ShopMap.Learn(batch);Remember();Busy(false,false);
                B("Reset").Visibility=Visibility.Visible;B("Folder").Visibility=Visibility.Visible;
                T("Status").Text="已完成　"+batch.Items.Count+" 份 Excel 原件已打包";
                B("Folder").Content=batch.FolderPath==null?"打开文件夹":"查看 Excel";
                T("Status").Foreground=teal;
                string clean=batch.RemovedTemporary==0?"":"已清理 "+batch.RemovedTemporary+" 份临时表。";
                string note=batch.Warnings.Count==0?"":"有 "+batch.Warnings.Count+" 项提示，点「查看过程」了解详情。";
                T("Hint").Text=(closeNew?batch.CloseSummary:clean)+(note.Length>0?note:
                    (clean.Length==0&&!closeNew?"每份文件均已核对。":"")+"点「查看 Excel」看表，或打开 ZIP。");
                if(!batch.OutputsConfirmed){
                    T("Status").Text="请检查保存结果";
                    T("Status").Foreground=amber;
                    T("Hint").Text="未完整核对 Excel 文件夹和 ZIP，临时表已保留。点「查看过程」了解详情。";
                }
                T("Filename").ToolTip=saved;Write("已保存　"+path);Scroll();
            });
        });
    }
    Flow ConfiguredFlow(Batch batch,TypingSignal activity){
        var req=batch.Query;
        var f=new Flow(batch,cancel.Token,delegate(string shop,string phase){
            Invoke(delegate{
                trace.Phase(shop,phase);
                SetState(shop,phase);
                T("Hint").Text=CurrentPeriodPrefix()+Common.Alias(shop)+"  ·  "+(phase=="等键盘空闲后继续"?
                    "停下打字约 1.4 秒后自动继续，鼠标可以照常使用。":phase);
                if(Many)RefreshPeriodProgress();else T("Status").Text="已校验 "+batch.Items.Count+" / "+req.Keys.Length+" 份原件";
            });
        },WaitUser);
        f.Quiet=new QuietMode(delegate{return prefs.BackgroundFirst;},
            delegate{return activity==null?(uint?)null:activity.Last();});
        f.SaveTiming=delegate(string account,int ms){Invoke(delegate{trace.Add(EventCode.已确认保存,account,ms);});};
        f.Record=delegate(string account,EventCode step){Invoke(delegate{trace.Add(step,account);});};
        f.OnFault=delegate(string account,Exception issue){Invoke(delegate{
            trace.Fault(issue,account);
            if(account!=null&&batch.Query.Shops.Contains(account))issues[account]=SupportLog.Failure(issue);
        });};
        return f;
    }
    static string Advice(EventCode why){
        switch(why){
            case EventCode.登录或验证:return "在紫鸟完成本店登录或验证。";
            case EventCode.账号已停用:return "先在商家中心核对账号是否已停用。";
            case EventCode.协议或授权:case EventCode.编辑或表单:return "先到本店核对页面提示或未保存的内容。";
            case EventCode.同名店铺:case EventCode.广告账户不符:case EventCode.站点不一致:return "核对店铺、站点和广告账号，只保留匹配的窗口。";
            case EventCode.另存为待处理:return "先核对已有的保存窗口。文件已保存时可直接拖入助手。";
            case EventCode.正在生成相同报表:return "同一报表正在生成。等它完成后检查下载目录，已有文件可拖入助手。";
            case EventCode.后台无法导出:return "平台未能生成这份表，等一会儿再补。";
            case EventCode.紫鸟启动超时:case EventCode.未找到账号列表:case EventCode.紫鸟列表未更新:
                return "在紫鸟「账号」页刷新列表，检查本店能否正常启动。";
            case EventCode.下载目录不可用:case EventCode.无写入权限:return "检查「更多设置」里的下载位置和文件夹权限。";
            case EventCode.日期未确认:return "核对报表页面上显示的起止日期，确认日期选择框已收起。";
            case EventCode.商品入口未就绪:return "打开「数据分析 → 商品数据分析 → 详细信息」，选择「按商品 → 全部」，清除搜索和筛选。";
            case EventCode.商品日期未确认:return "在商品数据分析页选好上方所示日期，收起日历后点「补齐缺失表格」。";
            case EventCode.商品原件待核对:return "请核对 product_list 原件第一行日期及「按商品 → 全部」。可把正确的 Excel 拖进助手。";
            case EventCode.文件校验失败:case EventCode.未收到文件:case EventCode.未确认提交:
                return "先检查导出历史和下载目录。已有原表可直接拖入助手。";
            case EventCode.广告入口不可用:case EventCode.广告页面未就绪:case EventCode.菜单未就绪:
            case EventCode.报表切换失败:case EventCode.表头或报表不符:
                return "打开本店「营销 → 店铺广告」，等商品 GMV Max 列表加载完成。";
            default:return "点「查看过程」检查本店提示。";
        }
    }
    void HideRecovery(){
        Get<Border>("Recovery").Visibility=Visibility.Collapsed;
        Get<StackPanel>("RecoveryRows").Children.Clear();
    }
    internal void ShowRecovery(Batch batch,IDictionary<string,EventCode> reasons){
        HideRecovery();
        if(batch==null||reasons.Count==0||batch.Missing.Length==0)return;
        var list=Get<StackPanel>("RecoveryRows");
        foreach(var store in batch.Query.Shops){
            var missing=batch.Query.Kinds.Where(k=>!batch.Has(store,k)).Select(k=>Common.DisplayTypes[k]).ToArray();
            if(missing.Length==0)continue;
            EventCode reason;
            if(!reasons.TryGetValue(store,out reason))reason=EventCode.其他错误;
            string resume=reason==EventCode.登录或验证?"需登录或验证":
                reason==EventCode.另存为待处理?"需核对保存窗口":
                reason==EventCode.账号已停用?"账号已停用":
                missing.Length==3?"三份待补":missing.Length==2?"两份待补":missing[0]+"待补";
            SetState(store,resume);
            var name=Common.Alias(store);
            var text=new TextBlock{Text=name+"  ·  "+String.Join("、",missing),ToolTip=store,
                FontSize=13.5,FontWeight=FontWeights.SemiBold,Foreground=Colour("#553807"),TextWrapping=TextWrapping.Wrap};
            var entry=new StackPanel{Margin=new Thickness(0,list.Children.Count==0?0:9,8,0)};
            entry.Children.Add(text);
            entry.Children.Add(new TextBlock{Text=Advice(reason),FontSize=12.5,Margin=new Thickness(0,2,0,0),
                TextWrapping=TextWrapping.Wrap,Foreground=Colour("#67440F")});
            list.Children.Add(entry);
        }
        if(list.Children.Count==0)return;
        Get<Border>("Recovery").Visibility=Visibility.Visible;
        Get<ScrollViewer>("RecoveryScroll").ScrollToHome();
        T("Hint").Text="处理好下面 "+list.Children.Count+" 家店后，点「补齐缺失表格」。"+
            (batch.Items.Count>0?"已校验的表无需重下。":"");
    }
    void End(string message,bool stopped) {
        if(!scanning&&periodJobs!=null){
            if(working!=null&&working.ResultPath==null)trace.End(working,stopped?EventCode.已停止:EventCode.尚未完成);
            ShowPeriodsOutcome(stopped,message);
            return;
        }
        if(scanning)trace.Scan(0,0,true);
        else trace.End(working,stopped?EventCode.已停止:EventCode.尚未完成);
        Busy(false,false);
        string note=working==null?"":working.Missing.Length>0?("已收 "+working.Items.Count+" 份，还缺 "+working.Missing.Length+" 份"):"已校验原件";
        if(working!=null) B("Reset").Visibility=Visibility.Visible;
        T("Status").Text=(stopped?"已停止":"尚未完成")+(note==""?"":"  ·  "+note);
        T("Status").Foreground=amber;
        if(working!=null&&working.Missing.Length>0){
            var missing=working.Missing;
            Write("待补　"+String.Join("，",missing));
        }
        T("Hint").Text=message.Length>135?message.Substring(0,130)+"…  请点「查看过程」。":message;
        if(!stopped&&working!=null&&working.Missing.Length>0)ShowRecovery(working,issues);
        Write(message);Scroll();
    }
    void OpenSaved(bool archive) {
        if(String.IsNullOrEmpty(saved)||!File.Exists(saved))throw new Issue("压缩包已被移动。请到保存目录检查。");
        string folder=working!=null && working.FolderPath!=null && Directory.Exists(working.FolderPath)?working.FolderPath:Path.GetDirectoryName(saved);
        Process.Start(new ProcessStartInfo("explorer.exe","\""+(archive?saved:folder)+"\""){UseShellExecute=true});
    }
}
}
