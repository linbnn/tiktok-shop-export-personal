using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyShop {
// Single-period tasks keep using the configured location directly. Multi-period
// folders are scoped to one click, including any retries of its missing outputs.
internal sealed class PeriodFolder {
    readonly string root,title;
    internal string Location {get;private set;}
    internal static string Title(ReportPeriod[] choices,int reports){
        var first=choices.Min(p=>p.First);var last=choices.Max(p=>p.Last);
        string dates=Request.Label(first,last);
        string kinds=Request.Stem(first,last,reports).Substring(dates.Length).Trim();
        if(first.Year==last.Year)dates=first.Year+"."+dates;
        return dates+" "+kinds+"（"+choices.Length+"段）";
    }
    internal PeriodFolder(string home,ReportPeriod[] choices,int reports){
        root=Common.Local(home);title=Title(choices,reports);
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern bool CreateDirectoryW(string path,IntPtr attributes);
    internal string Reserve(){
        if(Location!=null){
            if(!Directory.Exists(Location)||(File.GetAttributes(Location)&FileAttributes.ReparsePoint)!=0)
                throw new Issue("本批文件夹已移动或不可用，请恢复后重试。");
            return Location;
        }
        Directory.CreateDirectory(root);
        for(int i=1;i<=9999;i++){
            var path=Path.Combine(root,title+(i==1?"":" ("+i+")"));
            // Never merge with a pre-existing folder, even if it is empty.
            if(CreateDirectoryW(path,IntPtr.Zero)){Location=path;return path;}
            int error=System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            if(error==183||error==80)continue;
            throw new Issue("无法建立本批文件夹，请检查保存位置和写入权限。");
        }
        throw new Issue("同名文件夹太多，请更换保存位置。");
    }
}
internal sealed partial class PanelController {
    PeriodFolder periodFolder;
    internal string CurrentOutputFolder(){return periodFolder==null?null:periodFolder.Location;}
    void UsePeriodFolder(){
        periodFolder=new PeriodFolder(prefs.Output,selectedPeriods,Reports);
        foreach(var job in periodJobs){
            job.Query.Output=prefs.Output;
            job.OutputOnSave=periodFolder.Reserve;
        }
    }
    List<Batch> periodJobs;
    readonly Dictionary<Batch,string> periodErrors=new Dictionary<Batch,string>();
    void RecordOutputs(Batch b){
        bool recorded=false;
        try{recorded=ResultFiles.Remember(prefs,b);}catch{}
        if(!recorded)b.Warn("报表已保存，未能记录到文件管理。可前往保存目录查看。");
    }
    bool managingFiles,cleaning;
    volatile bool stopCleanup;
    System.Windows.Threading.DispatcherTimer cleanupTimer;
    internal void EnableCleanupChecks(){
        cleanupTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromHours(1)};
        cleanupTimer.Tick+=delegate{CheckOldFiles();};
        Ui.Closed+=delegate{stopCleanup=true;cleanupTimer.Stop();};
        cleanupTimer.Start();
    }
    // Execute on a separate STA for the Windows recycle service. The UI remains
    // responsive, and an incoming export cancels the sweep between items.
    void CheckOldFiles(){
        if(cleanupTimer==null||busy||cleaning||managingFiles||AnyEditor||!Ui.IsLoaded||
           !Ui.IsEnabled||periodJobs!=null&&!finished||!ResultFiles.AutoEnabled(prefs))return;
        cleaning=true;stopCleanup=false;B("Files").IsEnabled=false;
        var thread=new Thread(new ThreadStart(delegate{
            var result=ResultFiles.CleanupOld(prefs,delegate{return stopCleanup;});
            if(Ui.Dispatcher.HasShutdownStarted)return;
            Ui.Dispatcher.BeginInvoke(new Action(delegate{
                cleaning=false;
                if(!Ui.IsLoaded)return;
                B("Files").IsEnabled=!cleaning&&!busy&&(periodJobs==null||finished);
                if(result.Failed||result.Moved+result.Skipped>0){
                    Write(result.Summary());
                    if(!busy&&finished&&result.Moved>0)RefreshRemovedOutputs();
                    if(!busy)B("Files").ToolTip=result.Summary();
                }
            }));
        }));
        thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
    }
    void ManageOutputs(){
        if(busy||AnyEditor||managingFiles||periodJobs!=null&&!finished)return;
        if(cleaning){T("Hint").Text="正在核对旧报表，稍后可管理文件。";return;}
        managingFiles=true;
        try{if(ResultFiles.Show(Ui,prefs))RefreshRemovedOutputs();}
        finally{managingFiles=false;}
        CheckOldFiles();
    }
    void RefreshRemovedOutputs(){
        if(finished){
            bool absent=Many?periodJobs.Any(b=>!File.Exists(b.ResultPath)||b.FolderPath!=null&&!Directory.Exists(b.FolderPath)):
                !File.Exists(saved)||working!=null&&working.FolderPath!=null&&!Directory.Exists(working.FolderPath);
            if(absent){ClearBatch();Update();T("Hint").Text="文件列表已更新。可在「管理文件」查看保留的结果。";}
        }
    }
    void OpenOutputRoot(){
        string root=CurrentOutputFolder();
        if(!Directory.Exists(root)||(File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new Issue("保存目录已移动，请核对保存位置。");
        Process.Start(new ProcessStartInfo("explorer.exe","\""+root+"\""){UseShellExecute=true});
    }
    string CurrentPeriodPrefix(){
        if(periodJobs==null||working==null)return "";
        int i=periodJobs.IndexOf(working);
        return (i+1)+"/"+periodJobs.Count+" · "+Request.Label(working.Query.Start,working.Query.End)+"  ·  ";
    }
    void UpdatePeriods(int shops,int each,int hidden){
        int n=selectedPeriods.Length,all=shops*n*each;
        bool ok=selectedPeriods.All(p=>p.Valid(Common.Today));
        B("EditPeriods").Content="编辑时间段";
        B("Files").IsEnabled=!cleaning&&!busy&&(finished||periodJobs==null);
        B("Files").ToolTip=periodJobs!=null&&!finished?"请先补齐报表或点「重新开始」，再管理文件。":"打开下载结果，按需回收文件";
        B("Import").IsEnabled=false;
        B("Import").ToolTip="整理已有原表时，请先切回单段。";
        T("PeriodHint").Text="共 "+n+" 段日期";
        T("PackHint").Text="同一文件夹 · "+n+" 个 ZIP 和 "+n+" 个 Excel 文件夹";
        var holder=Get<StackPanel>("PeriodRows");
        holder.Children.Clear();
        foreach(var p in selectedPeriods){
            var row=new DockPanel{Height=29,LastChildFill=true,Margin=new Thickness(1,0,3,0),ToolTip=p.Text};
            var state=new TextBlock{FontSize=12,Foreground=slate,Margin=new Thickness(6,0,0,0),Text=(p.Last-p.First).Days+1+" 天"};
            DockPanel.SetDock(state,Dock.Right);row.Children.Add(state);
            var title=new TextBlock{FontSize=13,Width=115,Text=p.Name,FontWeight=FontWeights.SemiBold};
            row.Children.Add(title);
            row.Children.Add(new TextBlock{Text=p.Text,Foreground=slate,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis});
            holder.Children.Add(row);
        }
        T("Summary").Text=shops+" 家店 · "+n+" 段 · "+all+" 份 Excel";
        T("Summary").ToolTip=shops+" 家店 × "+n+" 段日期 × "+each+" 类报表";
        string home=CurrentOutputFolder();
        string group=each==0?null:home==null?PeriodFolder.Title(selectedPeriods,Reports):Path.GetFileName(home);
        T("Filename").Text=each==0?"请勾选要下载的报表":group;
        T("Filename").ToolTip=each==0?null:(home??Path.Combine(prefs.Output,group)+"（重名自动加序号）")+"\n"+
            String.Join("\n",selectedPeriods.Select(p=>Request.Stem(p.First,p.Last,Reports)+".zip"));
        B("Start").ToolTip=finished?home:null;
        var progress=Get<ProgressBar>("Progress");
        progress.Maximum=Math.Max(1,all);
        progress.Visibility=periodJobs!=null||busy?Visibility.Visible:Visibility.Collapsed;
        RefreshPeriodProgress();
        if(busy)return;
        B("Start").IsEnabled=ok&&shops>0&&each>0;
        B("Start").Content=finished?"打开本批文件夹":periodJobs==null?"开始下载":periodJobs.Any(b=>b.Missing.Length>0)?"补齐缺失表格":"继续打包";
        if(periodJobs==null&&ok&&each>0&&shops>0&&hidden==0){
            T("Hint").Text="点一次「开始下载」，逐段保存原表。某段缺表时，其他时间段会继续。";
        }
    }
    void RefreshPeriodProgress(){
        if(periodJobs==null)return;
        int count=periodJobs.Sum(b=>b.Items.Count);
        var track=Get<ProgressBar>("Progress");
        track.Value=count;
        if(busy&&!scanning)T("Status").Text="已校验 "+count+" / "+(int)track.Maximum+" 份原件 · 已保存 "+periodJobs.Count(b=>b.ResultPath!=null)+" 个 ZIP";
        var holder=Get<StackPanel>("PeriodRows");
        for(int i=0;i<periodJobs.Count&&i<holder.Children.Count;i++){
            var b=periodJobs[i];var line=(DockPanel)holder.Children[i];
            var state=(TextBlock)line.Children[0];
            bool current=busy&&working==b&&!scanning&&b.ResultPath==null;
            bool failed=periodErrors.ContainsKey(b);
            state.Text=b.ResultPath!=null?(b.OutputsConfirmed?"已打包":"请核对 ZIP"):current?b.Items.Count+" / "+b.Query.Keys.Length+" 份":
                failed?(b.Missing.Length==0?"待打包":"缺 "+b.Missing.Length+" 份"):b.Items.Count==0?"排队中":"待继续";
            state.Foreground=b.OutputsConfirmed?Colour("#087E43"):current?teal:failed||b.ResultPath!=null?amber:slate;
            line.ToolTip=b.ResultPath??(failed?periodErrors[b]:b.Query.Period);
        }
        foreach(var shop in periodJobs[0].Query.Shops){
            if(!counts.ContainsKey(shop))continue;
            foreach(int k in periodJobs[0].Query.Kinds){
                int done=periodJobs.Count(b=>b.Has(shop,k));
                var t=counts[shop][k];
                t.Text=Common.ShortTypes[k]+" "+done+"/"+periodJobs.Count;
                t.Visibility=Visibility.Visible;
                t.Foreground=done==periodJobs.Count?teal:slate;
                t.ToolTip="已核验 "+done+" 个时间段";
            }
        }
    }
    void BeginPeriods(){
        var shops=Marked();
        var periods=selectedPeriods;
        if(!Many||busy||periods.Any(p=>!p.Valid(Common.Today)))throw new Issue("请先确认所选时间段。");
        bool resume=periodJobs!=null;
        if(!resume){
            var list=new List<Batch>();
            foreach(var p in periods){
                var q=new Request(shops,p.First,p.Last,prefs.Downloads,prefs.Output,Reports){Assisted=true,PlainFolder=true};
                var b=new Batch(q,delegate(string s){Invoke(delegate{Write(s);});},delegate(Original f){
                    Invoke(delegate{
                        trace.Add(f.Kind==0?EventCode.广告原件已校验:f.Kind==1?EventCode.视频原件已校验:EventCode.商品原件已校验,f.Shop);
                        Mark(f);
                    });
                });
                list.Add(b);
            }
            periodJobs=list;
            UsePeriodFolder();
            detail.Clear();
        }else{
            if(periodJobs.Count!=periods.Length||periodJobs.Where((b,i)=>b.Query.Start!=periods[i].First||b.Query.End!=periods[i].Last||
                b.Query.Reports!=Reports||!new HashSet<string>(b.Query.Shops).SetEquals(shops)).Any())
                throw new Issue("店铺、报表或日期已变化，请点「重新开始」。");
        }
        var jobs=periodJobs;
        working=jobs.FirstOrDefault(b=>b.ResultPath==null);
        if(working==null){ShowPeriodsOutcome(false,null);return;}
        prefs.PreferredReports=Reports;Remember();
        bool close=Get<CheckBox>("CloseOpened").IsChecked==true;
        HideRecovery();issues.Clear();
        Get<Border>("LogSaved").Visibility=Visibility.Collapsed;
        B("Folder").Visibility=Visibility.Collapsed;
        finished=false;saved=null;cancel=new CancellationTokenSource();
        var token=cancel.Token;
        returnPending=true;
        Busy(true,false);
        var activity=typing=jobs.Any(b=>b.Missing.Length>0)?new TypingSignal():null;
        UpdateTyping();
        T("Hint").Text="各时间段依次下载。请勿同时手动导出同类报表。";
        Write((resume?"继续下载":"开始下载")+"　"+jobs.Count+" 个时间段，"+shops.Length+" 家店");
        RefreshPeriodProgress();Scroll();
        Background(delegate{
            int started=0;
            Flow.ExportPeriods(jobs,token,close,delegate(Batch b){
                Invoke(delegate{
                    working=b;periodErrors.Remove(b);issues.Clear();
                    trace.Start(b.Query,false,resume,close,started++>0);
                    Write("第 "+(jobs.IndexOf(b)+1)+" / "+jobs.Count+" 段　"+b.Query.Period);
                    T("Hint").Text=CurrentPeriodPrefix()+"核对店铺和报表";
                    foreach(var shop in b.Query.Shops)SetState(shop,b.Query.Kinds.All(k=>b.Has(shop,k))?"本段已校验":"排队中");
                    RefreshPeriodProgress();
                });
                return ConfiguredFlow(b,activity);
            },delegate(Batch b,Exception problem){
                if(b.ResultPath!=null)RecordOutputs(b);
                Invoke(delegate{
                    if(problem!=null){
                        trace.Fault(problem);
                        var missing=b.Query.Shops.Where(s=>b.Query.Kinds.Any(k=>!b.Has(s,k))).ToArray();
                        var why=missing.Where(issues.ContainsKey).Select(s=>Advice(issues[s])).Distinct().ToArray();
                        periodErrors[b]=why.Length==0?Common.Nice(problem):String.Join(" ",why);
                        Write("本段待补　"+Common.Nice(problem));
                    }else{
                        ShopMap.Learn(b);Remember();
                        Write("已保存　"+b.ResultPath);
                    }
                    if(b.ResultPath!=null&&jobs.Count(t=>t.ResultPath!=null)==1)Write("本批文件夹　"+CurrentOutputFolder());
                    trace.End(b,problem!=null?EventCode.尚未完成:b.OutputsConfirmed?EventCode.校验通过并打包:EventCode.保存结果待核对);
                    RefreshPeriodProgress();
                });
            });
            Invoke(delegate{ShowPeriodsOutcome(token.IsCancellationRequested,null);});
        });
    }
    void ShowPeriodsOutcome(bool stopped,string message){
        var jobs=periodJobs;
        if(jobs==null)return;
        var available=jobs.Where(b=>b.ResultPath!=null).ToList();
        var remaining=jobs.Except(available).ToList();
        finished=remaining.Count==0;
        int missing=jobs.Sum(b=>b.Missing.Length),count=jobs.Sum(b=>b.Items.Count);
        saved=available.Select(b=>b.ResultPath).FirstOrDefault();
        if(working!=null)working=remaining.FirstOrDefault()??working;
        if(finished)Get<CheckBox>("CloseOpened").IsChecked=false;
        Busy(false,false);
        B("Folder").Visibility=finished?Visibility.Visible:Visibility.Collapsed;
        B("Folder").Content="管理文件";B("Reset").Visibility=Visibility.Visible;
        HideRecovery();
        var list=Get<StackPanel>("RecoveryRows");
        foreach(var b in jobs){
            if(b.OutputsConfirmed)continue;
            string reason;
            if(b.ResultPath!=null)reason="ZIP 已保存，请检查 Excel 文件夹。";
            else if(!periodErrors.TryGetValue(b,out reason))reason=b.Items.Count==0?"尚未下载。":"尚未完成。";
            var panel=new StackPanel{Margin=new Thickness(0,0,4,9)};
            string shortfall=String.Join("，",b.Query.Shops.Select(s=>{
                var labels=b.Query.Kinds.Where(k=>!b.Has(s,k)).Select(k=>Common.ShortTypes[k]).ToArray();
                return labels.Length>0?Common.Alias(s)+"（"+String.Join("、",labels)+"）":null;
            }).Where(s=>s!=null));
            panel.Children.Add(new TextBlock{Text=b.Query.Period+(shortfall==""?"":"　"+shortfall),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Foreground=Colour("#553807")});
            panel.Children.Add(new TextBlock{Text=reason,TextWrapping=TextWrapping.Wrap,FontSize=12.5,Foreground=Colour("#67440F")});
            list.Children.Add(panel);
        }
        if(list.Children.Count!=0){Get<Border>("Recovery").Visibility=Visibility.Visible;Get<ScrollViewer>("RecoveryScroll").ScrollToHome();}
        foreach(string shop in jobs[0].Query.Shops){
            if(readiness.ContainsKey(shop)&&readiness[shop].Text.Contains("已关闭"))continue;
            int lack=jobs.Sum(b=>b.Query.Kinds.Count(k=>!b.Has(shop,k)));
            SetState(shop,lack==0?"已校验":lack+" 份待补");
        }
        bool all=finished&&jobs.All(b=>b.OutputsConfirmed);
        T("Status").Foreground=all?teal:amber;
        T("Status").Text=(all?"已完成":finished?"请核对结果":stopped?"已停止":"尚未完成")+"　"+available.Count+" / "+jobs.Count+" 段已打包 · "+count+" 份原件";
        string closeNote=jobs.Select(b=>b.CloseSummary).LastOrDefault(x=>!String.IsNullOrEmpty(x))??"";
        T("Hint").Text=finished?closeNote+(jobs.Any(b=>b.Warnings.Count>0)?"有提示，点「查看过程」核对。":"")+"点「打开本批文件夹」查看所有时间段。":
            (message??"")+(missing==0?"剩余报表仅需打包。":"还缺 "+missing+" 份。点「补齐缺失表格」继续，已校验的表不会重下。");
        if(!String.IsNullOrEmpty(message))Write(message);
        if(!finished)T("Filename").Text=available.Count+" 个 ZIP 已保存，剩余 "+remaining.Count+" 段";
        Scroll();
    }
}
}
