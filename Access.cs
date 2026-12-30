using System;
using Accessibility;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MyShop {
// Accept only a standard, owned Excel Save As prompt for the verified account and reporting range.

internal static class SaveReportDialog {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr win,System.Text.StringBuilder name,int length);
    static bool IsPicker(IntPtr handle) {
        var cls=new System.Text.StringBuilder(120);GetClassName(handle,cls,cls.Capacity);
        string title=Desktop.OwnedTitle(handle);
        return cls.ToString()=="#32770" && (title=="另存为"||title=="保存为"||title=="Save As");
    }
    internal static IntPtr Find(IntPtr window) {
        if(Desktop.IsWindowEnabled(window)||!Desktop.IsZiNiao(window))return IntPtr.Zero;
        var all=Desktop.Owned(window).Where(IsPicker).ToList();
        if(all.Count>1)throw new Issue("窗口出现多个另存为提示，请在紫鸟里单独保存。");
        return all.Count==1?all[0]:IntPtr.Zero;
    }
    static string GetValue(AutomationElement item) {
        if(item==null)return "";
        return (item.GetCurrentPropertyValue(ValuePattern.ValueProperty,true) as string??"").Trim();
    }
    internal static string VisibleFolder(AutomationElement modal) {
        foreach(AutomationElement bar in modal.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ToolBar))){
            var m=Regex.Match(bar.Current.Name??"", @"^(?:地址|Address)\s*[:：]\s*([a-zA-Z]:\\.*)$",RegexOptions.IgnoreCase);
            if(m.Success){
                string path=Common.Local(m.Groups[1].Value);
                if(System.IO.Directory.Exists(path))return path;
            }
        }
        return null;
    }
    internal static string FileType(AutomationElement combo) {
        if(combo==null)return "";
        var values=new System.Collections.Generic.List<string>{GetValue(combo)};
        object pat;
        if(combo.TryGetCurrentPattern(SelectionPattern.Pattern,out pat)){
            foreach(var x in ((SelectionPattern)pat).Current.GetSelection())values.Add(x.Current.Name??"");
        }
        foreach(AutomationElement x in combo.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text)))
            values.Add(x.Current.Name??"");
        return String.Join(" ",values.Where(v=>!String.IsNullOrWhiteSpace(v)&&v.Length<120).Distinct());
    }
    static readonly Condition FieldIds=new OrCondition(new[]{"1001","1","FileTypeControlHost","1147"}
        .Select(id=>(Condition)new PropertyCondition(AutomationElement.AutomationIdProperty,id)).ToArray());
    internal sealed class Fields {
        internal AutomationElement Input,Button,Type;
        internal ValuePattern Box;
        internal InvokePattern Action;
        internal static Fields Read(AutomationElement dialog){
            // Filter first, in the correct dialog. Only request the names and
            // identities of the allowed controls, not every item in a folder.
            var cache=new CacheRequest{TreeScope=TreeScope.Element};
            foreach(var property in new[]{AutomationElement.ControlTypeProperty,AutomationElement.AutomationIdProperty,
                AutomationElement.NameProperty,AutomationElement.IsEnabledProperty})cache.Add(property);
            AutomationElementCollection list;
            using(cache.Activate())list=dialog.FindAll(TreeScope.Descendants,FieldIds);
            var f=new Fields();
            foreach(AutomationElement el in list){
                var c=el.Cached;string id=c.AutomationId;
                if(id=="1001"&&c.ControlType==ControlType.Edit){
                    if(f.Input!=null)throw new Issue("另存为中存在多个文件名输入框，已保留窗口。");
                    f.Input=el;
                }else if(id=="1"&&c.ControlType==ControlType.Button){
                    if(f.Button!=null)throw new Issue("另存为中存在多个保存按钮，已保留窗口。");
                    f.Button=el;
                }else if((id=="FileTypeControlHost"||id=="1147")&&c.ControlType==ControlType.ComboBox){
                    if(f.Type!=null&&id==f.Type.Cached.AutomationId)throw new Issue("另存为中的文件类型不唯一，已保留窗口。");
                    if(f.Type==null||id=="FileTypeControlHost")f.Type=el;
                }
            }
            if(f.Input==null||f.Button==null||!f.Input.Cached.IsEnabled||!f.Button.Cached.IsEnabled)return null;
            if(!StandardLabels(f.Input.Cached.Name,f.Button.Cached.Name))return null;
            object box,action;
            if(!f.Input.TryGetCurrentPattern(ValuePattern.Pattern,out box)||
               !f.Button.TryGetCurrentPattern(InvokePattern.Pattern,out action))return null;
            f.Box=(ValuePattern)box;f.Action=(InvokePattern)action;
            if(f.Box.Current.IsReadOnly||String.IsNullOrWhiteSpace(f.Box.Current.Value))return null;
            return f;
        }
        internal bool Unchanged(){
            return Input.Current.IsEnabled&&Button.Current.IsEnabled&&!Box.Current.IsReadOnly&&
                StandardLabels(Input.Current.Name,Button.Current.Name);
        }
    }
    internal static bool StandardLabels(string label,string button){
        return !String.IsNullOrEmpty(label)&&(label.Contains("文件名")||label.StartsWith("File name",StringComparison.OrdinalIgnoreCase))&&
            Regex.IsMatch(button??"", @"^(保存(\(&?S\))?|Save(\(&?S\))?)$",RegexOptions.IgnoreCase);
    }
    // Wait only for the common dialog to finish creating its controls.
    // No value change or save operation is retried by this loop.
    internal static T WaitReady<T>(Func<T> read,Func<bool> same,System.Threading.CancellationToken stop,
                                   Action<int> pause) where T:class{
        var now=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<20;i++){
            stop.ThrowIfCancellationRequested();
            if(!same())return null;
            try{
                var result=read();
                if(result!=null)return result;
            }catch(Exception e){if(!Desktop.MayRead(e))throw;}
            if(now.ElapsedMilliseconds>=1800||i==19)break;
            pause(75);
        }
        return null;
    }
    internal static bool NativeName(string val,Request query,int kind) {
        if(String.IsNullOrWhiteSpace(val)||val.Length>175||val.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0)return false;
        if(kind==ProductFile.Kind)return query.Wants(kind)&&ProductFile.ForStart(val,query.Start);
        if(Common.RawKind(val)!=kind || !query.SameRange(val))return false;
        var dates=Common.Dates.Matches(val);if(dates.Count!=2)return false;
        int left=dates[0].Index+dates[0].Length;
        string between=val.Substring(left,dates[1].Index-left);
        if(!Regex.IsMatch(between,@"^\s*[-~至–—]\s*$"))return false;
        var suffix=val.Substring(dates[1].Index+dates[1].Length);
        return Regex.IsMatch(suffix,@"^\s*\)?\s*(?:\(\d{1,4}\))?\s*(?:\.xlsx)?$",RegexOptions.IgnoreCase);
    }
    internal static bool ExcelType(string type,string name){
        string label=type??"";
        bool explicitExcel=Regex.IsMatch(label,@"\bxlsx\b",RegexOptions.IgnoreCase);
        // Reject conflicting named formats, even when the leaf was typed
        // with .xlsx. A standard all-files filter needs the explicit suffix.
        if(!explicitExcel&&Regex.IsMatch(label,@"\*\.[a-z0-9]+|\b(?:xlsm?|csv|pdf|zip|exe|html?)\b",RegexOptions.IgnoreCase))return false;
        return explicitExcel||Regex.IsMatch(label,@"Excel|工作表|工作簿|电子表格",RegexOptions.IgnoreCase)||
            (name??"").EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase);
    }
    internal static bool Free(string path){
        return !System.IO.File.Exists(path)&&!System.IO.Directory.Exists(path)&&!System.IO.File.Exists(path+".crdownload")&&!System.IO.Directory.Exists(path+".crdownload");
    }
    internal static string Destination(string folder,string original) {
        if(String.IsNullOrWhiteSpace(original)||original.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0)
            throw new Issue("另存为文件名无效。");
        string stem=Regex.Replace(original,@"\.xlsx$","",RegexOptions.IgnoreCase).Trim();
        string bare=Regex.Replace(stem,@"(?:\s*\(\d{1,4}\))+$","").TrimEnd();
        if(bare.Length==0||bare=="."||bare=="..")throw new Issue("另存为文件名无效。");
        for(int i=0;i<10000;i++){
            // Keep the browser's original suffix if free. If it is occupied,
            // choose one unused integer rather than appending another "(1)".
            string leaf=i==0?stem:bare+" ("+i.ToString(CultureInfo.InvariantCulture)+")";
            string candidate=System.IO.Path.Combine(folder,leaf+".xlsx");
            if(candidate.Length>=245)throw new Issue("下载目录路径太长，请换一个较短的文件夹。");
            if(Free(candidate))return candidate;
        }
        throw new Issue("同名下载文件过多，请更换下载目录。");
    }
    internal static bool MatchesTyped(Func<string> get,string wanted,string before,System.Threading.CancellationToken stop,Action<int> pause){
        for(int i=0;i<9;i++){
            stop.ThrowIfCancellationRequested();
            var current=(get()??"").Trim();
            if(String.Equals(current,wanted,StringComparison.OrdinalIgnoreCase))return true;
            if(current!=""&&!String.Equals(current,before,StringComparison.OrdinalIgnoreCase))return false;
            if(i<8)pause(40);
        }
        return false;
    }
    internal static string Save(IntPtr owner,IntPtr handle,Request query,string shop,int kind,Action verify,System.Threading.CancellationToken stop,
        DateTime submittedUtc,out TemporaryDownload temporary) {
        temporary=null;
        if(handle==IntPtr.Zero||Find(owner)!=handle)throw new Issue("没有找到所属店铺的另存为提示。");
        Action<int> pause=delegate(int ms){if(stop.WaitHandle.WaitOne(ms))stop.ThrowIfCancellationRequested();};
        Func<bool> owned=delegate{return Find(owner)==handle;};
        Func<bool> same=delegate{return owned()&&Desktop.IsWindowEnabled(handle);};
        AutomationElement dialog=null;
        var fields=WaitReady(delegate{
            if(!Desktop.IsWindowEnabled(handle))return null;
            dialog=AutomationElement.FromHandle(handle);
            return Fields.Read(dialog);
        },owned,stop,pause);
        if(fields==null)throw new Issue("另存为窗口未提供唯一、可用的保存控件，请自行核对保存。");
        var box=fields.Box;
        var name=box.Current.Value.Trim();
        if(box.Current.IsReadOnly||!NativeName(name,query,kind))
            throw new Issue("另存为中的文件名、日期或报表类型未匹配，已保留原窗口。");
        var type=FileType(fields.Type);
        if(!ExcelType(type,name))
            throw new Issue("另存为提示中的文件类型不是 Excel，已停止。");
        var folder=query.Root(shop);
        if(!System.IO.Directory.Exists(folder))throw new Issue("未找到设置的下载位置。请选一个已存在的本机文件夹。");
        string visible=VisibleFolder(dialog);
        bool useVisible=visible!=null;
        string dest=Destination(visible??folder,name);
        string leaf=System.IO.Path.GetFileName(dest);
        if(!NativeName(leaf,query,kind))throw new Issue("拟保存的文件名与报表不符，未自动保存。");
        string typed=!useVisible?dest:
            String.Equals(leaf,System.Text.RegularExpressions.Regex.Replace(name,@"\.xlsx$","",RegexOptions.IgnoreCase).Trim()+".xlsx",
                StringComparison.OrdinalIgnoreCase)?name:leaf;
        var ticket=TemporaryDownload.Native(query,shop,kind,dest,submittedUtc);
        stop.ThrowIfCancellationRequested();
        verify();
        if(!same()||box.Current.Value.Trim()!=name||!fields.Unchanged()||!Free(dest))
            throw new Issue("另存为窗口有变化或目标已存在，未执行保存。");
        if(typed!=name) {
            stop.ThrowIfCancellationRequested();
            box.SetValue(typed);
            if(!MatchesTyped(delegate{return box.Current.Value;},typed,name,stop,pause))
                throw new Issue("另存为未能确认新文件名，已保留窗口。");
        }
        if(!same()||!fields.Unchanged()||!String.Equals(box.Current.Value.Trim(),typed,StringComparison.OrdinalIgnoreCase)||
            (useVisible&&!String.Equals(VisibleFolder(dialog),visible,StringComparison.OrdinalIgnoreCase))||
            (fields.Type!=null&&!String.Equals(type,FileType(fields.Type),StringComparison.OrdinalIgnoreCase))||!Free(dest))
            throw new Issue("下载路径无法确认或已存在同名文件，未自动保存。");
        stop.ThrowIfCancellationRequested();
        fields.Action.Invoke();
        temporary=ticket;
        return dest;
    }
}
// Some Chromium labels expose only Microsoft Active Accessibility. A point identifies a
// named accessible in the same window. No cursor movement, keyboard input or focus changes.
internal static class Access {
    [DllImport("oleacc.dll")]
    static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iface,
         [MarshalAs(UnmanagedType.Interface)] out IAccessible obj);
    static bool Allowed(Item target,bool calendar){
        if(!target.Enabled||!target.IsVisible||target.Text==""||target.Text.Length>84)return false;
        if(calendar)return target.Is("昨天")||target.Is("今天")||target.Is("确定")||target.Is("确认")||
                              Regex.IsMatch(target.Text,@"^(0?[1-9]|[12]\d|3[01])$") || Common.GetDates(target.Name).Count==1;
        return target.Is("广告计划") || target.Is("创意素材")||target.Is("导出")||target.Is("按天")||target.Is("汇总")||
             target.Is("下载")||Page.LooksLikeHistory(target)||
             (target.Role==ControlType.Button&&Common.GetDates(target.Name).Count==2);
    }
    static IAccessible Locate(IntPtr hwnd,Item target,bool calendar,bool product=false) {
        if(!(product?ProductRoute.Accessible(target,calendar):Allowed(target,calendar))||!Desktop.IsZiNiao(hwnd)||Desktop.IsIconic(hwnd))return null;
        int x=(int)Math.Round(target.X),y=(int)Math.Round(target.Y);
        IAccessible node;
        Guid acc=new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
        if(AccessibleObjectFromWindow(hwnd,0xFFFFFFFC,ref acc,out node)!=0 || node==null)return null;
        for(int i=0;i<16;i++){
            var hit=node.accHitTest(x,y);
            if(hit==null)break;
            var next=hit as IAccessible;
            if(next==null || Object.ReferenceEquals(node,next))break;
            node=next;
        }
        for(int i=0;i<4 && node!=null;i++){
            string label=Common.Flat(node.get_accName(0));
            if(label==target.Text) {
                int role=Convert.ToInt32(node.get_accRole(0),CultureInfo.InvariantCulture);
                if(!(product&&(role==42||role==45||role==60||role==12))&&role!=41 && role!=43 && role!=20 && role!=37 && role!=34 && role!=36 && role!=40 && role!=28 && role!=29)return null;
                int l,t,w,h;
                node.accLocation(out l,out t,out w,out h,0);
                if(w<1||h<1||x<l-2||x>l+w+2||y<t-2||y>t+h+2)return null;
                if(Math.Abs(l+w/2-x)>25||Math.Abs(t+h/2-y)>18)return null;
                if(Common.Flat(target.Element.Current.Name)!=target.Text)return null;
                return node;
            }
            node=node.accParent as IAccessible;
        }
        return null;
    }
    internal static bool ProductAction(IntPtr hwnd,Item target,bool calendar,Action verify) {
        var el=Locate(hwnd,target,calendar,true);
        if(el==null)return false;
        verify();el.accDoDefaultAction(0);return true;
    }
    internal static bool TryDefault(IntPtr hwnd,Item target,bool calendar,Action dispatch=null) {
        try{
            IAccessible el=Locate(hwnd,target,calendar);
            if(el==null)return false;
            if(dispatch!=null)dispatch();
            el.accDoDefaultAction(0);return true;
        }catch(OperationCanceledException){throw;}
        catch(Issue){throw;}
        catch{return false;}
    }
}
}
