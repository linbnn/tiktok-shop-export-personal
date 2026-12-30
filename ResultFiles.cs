// The history consists exclusively of receipts from completed saves. A name
// match or the mere presence of a ZIP or directory does not grant ownership.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32.SafeHandles;

namespace MyShop {
internal static class ResultFiles {
    internal sealed class Receipt {
        internal string Zip,ZipSeal,FolderSeal;
        internal DateTime When;
        internal int Count;
        internal string PathFor(bool folder){return folder?Path.ChangeExtension(Zip,null):Zip;}
        internal bool Present(bool folder){
            try{
                if(String.IsNullOrEmpty(folder?FolderSeal:ZipSeal)||(!folder&&ZipSeal==Retired))return false;
                string path=PathFor(folder);
                RequireLocal(path);
                return Regular(File.GetAttributes(path),folder);
            }catch{return false;}
        }
    }
    const int Limit=200;
    internal static string History(Prefs prefs){
        return Path.Combine(Path.GetDirectoryName(prefs.TargetFile),"report-history.v1");
    }
    static void Check(bool yes){if(!yes)throw new InvalidDataException("无法核对文件。");}
    static bool ZipName(string value){
        return Regex.IsMatch(Path.GetFileName(value),@"^(?:[0-9]{4}\.)?[0-9]{1,2}\.[0-9]{2}(?:-(?:[0-9]{4}\.)?[0-9]{1,2}\.[0-9]{2})?(?:广告| ?视频|商品|广告视频|广告商品|视频商品|广告视频商品)(?: \([0-9]{1,4}\))?\.zip\z");
    }
    // Receipt details contain paths and aggregate checksums, never raw sheets,
    // credentials or campaign IDs. A separate per-profile integrity key keeps
    // an edited or copied history file from being treated as a trusted receipt.
    static byte[] Sign(string path,byte[] data,bool creating){
        string keyPath=path+".key";
        if(creating&&!File.Exists(path)&&!File.Exists(keyPath)){
            byte[] key=new byte[32];
            using(var random=RandomNumberGenerator.Create())random.GetBytes(key);
            using(var file=new FileStream(keyPath,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                file.Write(key,0,key.Length);file.Flush(true);
            }
        }
        var info=new FileInfo(keyPath);
        Check((info.Attributes&FileAttributes.ReparsePoint)==0&&info.Length==32);
        using(var mac=new HMACSHA256(File.ReadAllBytes(keyPath)))return mac.ComputeHash(data);
    }
    // A damaged index never gets reconstructed by scanning a downloads folder.
    internal static List<Receipt> Read(Prefs prefs){
        string path=History(prefs);
        var all=new List<Receipt>();
        if(!File.Exists(path))return all;
        var info=new FileInfo(path);
        Check((info.Attributes&FileAttributes.ReparsePoint)==0&&info.Length>32&&info.Length<2000000);
        var encoded=File.ReadAllBytes(path);
        var bytes=encoded.Skip(32).ToArray();
        Check(Sign(path,bytes,false).SequenceEqual(encoded.Take(32)));
        using(var reader=new BinaryReader(new MemoryStream(bytes),Encoding.UTF8)){
            int count=reader.ReadInt32();
            Check(count>=0&&count<=Limit);
            for(int i=0;i<count;i++){
                var r=new Receipt{Zip=reader.ReadString(),ZipSeal=reader.ReadString(),FolderSeal=reader.ReadString(),
                    When=DateTime.FromBinary(reader.ReadInt64()),Count=reader.ReadInt32()};
                Check(ZipName(r.Zip)&&r.ZipSeal.Length==64&&(r.FolderSeal==""||r.FolderSeal.Length==64)&&r.Count>0);
                all.Add(r);
            }
            Check(reader.BaseStream.Position==reader.BaseStream.Length);
        }
        return all;
    }
    static void Write(string path,List<Receipt> all){
        byte[] bytes;
        using(var buf=new MemoryStream())
        using(var writer=new BinaryWriter(buf,Encoding.UTF8)){
            writer.Write(all.Count);
            foreach(var r in all){
                writer.Write(r.Zip);writer.Write(r.ZipSeal);writer.Write(r.FolderSeal);
                writer.Write(r.When.ToBinary());writer.Write(r.Count);
            }
            writer.Flush();
            bytes=buf.ToArray();
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        byte[] signature=Sign(path,bytes,true);
        SaveBytes(path,signature,bytes);
    }
    static void SaveBytes(string path,byte[] signature,byte[] bytes){
        string temp=path+"."+Guid.NewGuid().ToString("N")+".new";
        using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            f.Write(signature,0,signature.Length);
            f.Write(bytes,0,bytes.Length);f.Flush(true);
        }
        if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    }
    internal static bool Remember(Prefs prefs,Batch batch){
        try{
            string file=batch.ResultPath;
            Check(batch.Items.Count>0&&batch.Missing.Length==0&&ZipName(file));
            Check(String.Equals(Path.GetDirectoryName(file).TrimEnd('\\'),batch.Query.Output.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase));
            Check(Regex.IsMatch(Path.GetFileName(file),"^"+Regex.Escape(batch.Query.OutputStem(batch.Query.Reports))+@"(?: \([0-9]{1,4}\))?\.zip\z"));
            var r=new Receipt{Zip=file,When=DateTime.Now,Count=batch.Items.Count,FolderSeal=""};
            r.ZipSeal=Seal(r,false,batch);
            if(batch.FolderPath!=null){
                Check(r.PathFor(true)==batch.FolderPath&&batch.OutputsConfirmed);
                r.FolderSeal=Seal(r,true,batch);
            }
            return WithHistory(delegate{
                var all=Read(prefs);
                all.RemoveAll(prev=>String.Equals(prev.Zip,file,StringComparison.OrdinalIgnoreCase));
                all.Insert(0,r);
                Write(History(prefs),all.Take(Limit).ToList());
                return true;
            });
        }catch{return false;}
    }

    // Keep the consent independent of profile imports and other running windows
    // saving their own copy of the shop list. No consent means no automatic move.
    const string Retired="----------------------------------------------------------------";
    static bool WithHistory(Func<bool> work){
        using(var m=new Mutex(false,@"Local\MYShopOriginals_ReportHistory_v1")){
            try{if(!m.WaitOne(4500))return false;}catch(AbandonedMutexException){}
            try{return work();}finally{m.ReleaseMutex();}
        }
    }
    static byte[] Policy(bool enabled){
        return Encoding.UTF8.GetBytes(enabled?"myshop:recycle-pairs:168h:v1":"myshop:off:v1");
    }
    internal static bool AutoEnabled(Prefs prefs){
        try{
            string file=History(prefs)+".auto7";
            var info=new FileInfo(file);
            var data=Policy(true);
            if(!info.Exists||info.Length!=32+data.Length||(info.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            var saved=File.ReadAllBytes(file);
            return saved.Skip(32).SequenceEqual(data)&&Sign(History(prefs),data,false).SequenceEqual(saved.Take(32));
        }catch{return false;}
    }
    internal static bool SetAuto(Prefs prefs,bool enabled){
        try{
            return WithHistory(delegate{
                string path=History(prefs);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if(enabled)Read(prefs);
                var data=Policy(enabled);
                SaveBytes(path+".auto7",enabled?Sign(path,data,true):new byte[32],data);
                return AutoEnabled(prefs)==enabled;
            });
        }catch{return false;}
    }
    internal static bool Due(Receipt r,DateTime utc){
        return r.When.Kind!=DateTimeKind.Unspecified&&utc.Kind==DateTimeKind.Utc&&
               utc-r.When.ToUniversalTime()>=TimeSpan.FromDays(7);
    }
    internal sealed class Cleanup {
        internal int Moved,Skipped;
        internal bool Failed;
        internal string Summary(){
            return Failed?"自动清理未完成，请检查文件管理记录。":
                "自动清理已将 "+Moved+" 项移到回收站。"+(Skipped==0?"":"另有 "+Skipped+" 项未通过核对，已跳过。");
        }
    }
    // Re-check the exact signed receipt after taking the lock. Retire only
    // the selected half before calling the shell, so restored items are safe.
    static bool MoveOne(Prefs prefs,Receipt pick,bool folder,bool automatic,DateTime utc,Func<Receipt,bool,bool> move){
        return WithHistory(delegate{
            if(automatic&&!AutoEnabled(prefs))return false;
            var all=Read(prefs);
            var r=all.SingleOrDefault(x=>x.Zip==pick.Zip&&x.When==pick.When);
            if(r==null||(folder?r.FolderSeal!=pick.FolderSeal:r.ZipSeal!=pick.ZipSeal)||
               (automatic&&!Due(r,utc))||!Matches(r,folder))return false;
            string path=History(prefs);
            var old=new Receipt{Zip=r.Zip,When=r.When,Count=r.Count,ZipSeal=r.ZipSeal,FolderSeal=r.FolderSeal};
            if(folder)r.FolderSeal="";else r.ZipSeal=Retired;
            Write(path,all.Where(x=>x.ZipSeal!=Retired||x.FolderSeal!="").ToList());
            try{if(move(old,folder))return true;}catch{}
            // Failed move. If the original is still here, keep it available for retry.
            if(old.Present(folder)){
                r.ZipSeal=old.ZipSeal;r.FolderSeal=old.FolderSeal;
                Write(path,all);
            }
            return false;
        });
    }
    internal static Cleanup Sweep(Prefs prefs,DateTime utc,Func<Receipt,bool,bool> move,Func<bool> stop){
        var result=new Cleanup();
        try{
            if(!AutoEnabled(prefs))return result;
            foreach(var r in Read(prefs).Where(x=>Due(x,utc))){
                foreach(bool folder in new[]{true,false}){
                    if(stop()||!AutoEnabled(prefs))return result;
                    if(!r.Present(folder))continue;
                    if(MoveOne(prefs,r,folder,true,utc,move))result.Moved++;else result.Skipped++;
                }
            }
        }catch{result.Failed=true;}
        return result;
    }
    internal static Cleanup CleanupOld(Prefs prefs,Func<bool> stop){
        return Sweep(prefs,DateTime.UtcNow,Recycle,stop);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Identity {
        internal uint Attributes,CreatedLow,CreatedHigh,ReadLow,ReadHigh,WrittenLow,WrittenHigh;
        internal uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
        internal void Print(BinaryWriter w,bool folder){
            Check(Regular((FileAttributes)Attributes,folder)&&(IndexHigh|IndexLow)!=0&&(folder||Links==1));
            w.Write(Volume);w.Write(IndexHigh);w.Write(IndexLow);
            w.Write(CreatedHigh);w.Write(CreatedLow);
            // A temporary Excel lock file may touch its parent directory.
            if(!folder){w.Write(WrittenHigh);w.Write(WrittenLow);w.Write(SizeHigh);w.Write(SizeLow);}
        }
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr sec,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out Identity state);
    internal static bool Regular(FileAttributes attrs,bool folder){
        return (attrs&(FileAttributes.ReparsePoint|FileAttributes.ReadOnly|FileAttributes.Offline|FileAttributes.System|FileAttributes.Hidden))==0
            && ((attrs&FileAttributes.Directory)!=0)==folder;
    }
    static void RequireLocal(string path){
        Check(path!=null&&path.Length>3&&path[1]==':'&&path[2]=='\\'&&path.IndexOf(':',2)<0
           &&Path.GetFullPath(path)==path&&new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Fixed);
        for(var p=Directory.GetParent(path);p!=null;p=p.Parent)
            Check(p.Exists&&(p.Attributes&FileAttributes.ReparsePoint)==0);
    }
    const uint OpenReparse=0x00200000,BackupSemantics=0x02000000;
    static void Stamp(string path,BinaryWriter w,bool folder,Action<SafeFileHandle> inspect){
        using(var h=CreateFileW(path,folder?0u:0x80000000u,folder?3u:1u,IntPtr.Zero,3,
                                     OpenReparse|(folder?BackupSemantics:0u),IntPtr.Zero)){
            Check(!h.IsInvalid);
            Identity first;
            Check(GetFileInformationByHandle(h,out first));
            first.Print(w,folder);
            inspect(h);
            if(folder){
                Identity after;
                Check(GetFileInformationByHandle(h,out after)&&after.WrittenLow==first.WrittenLow&&after.WrittenHigh==first.WrittenHigh);
            }
        }
    }
    static string Seal(Receipt r,bool folder,Batch fresh){
        string path=r.PathFor(folder);
        RequireLocal(path);
        using(var buf=new MemoryStream())
        using(var w=new BinaryWriter(buf,Encoding.UTF8)){
            w.Write(path);
            if(folder){
                int n=0;
                var expected=fresh==null?null:fresh.Items.Values.ToDictionary(f=>fresh.ArchiveEntry(f),f=>f.Hash,StringComparer.Ordinal);
                Stamp(path,w,true,delegate{
                    foreach(string item in Directory.EnumerateFileSystemEntries(path).Take(r.Count+4).OrderBy(x=>x,StringComparer.Ordinal)){
                        if((File.GetAttributes(item)&FileAttributes.Directory)==0){
                            Check(++n<=r.Count);
                            AddSheet(item,Path.GetFileName(item),w,expected);
                        }else{
                            string relative=Path.GetFileName(item);
                            w.Write(relative);
                            int before=n;
                            Stamp(item,w,true,delegate{
                                foreach(string file in Directory.EnumerateFileSystemEntries(item).Take(r.Count+1).OrderBy(x=>x,StringComparer.Ordinal)){
                                    Check(++n<=r.Count);
                                    AddSheet(file,relative+"/"+Path.GetFileName(file),w,expected);
                                }
                            });
                            Check(n>before);
                        }
                    }
                });
                Check(n==r.Count&&(expected==null||expected.Count==0));
            }else{
                Stamp(path,w,false,delegate(SafeFileHandle h){
                    using(var stream=new FileStream(h,FileAccess.Read)){
                        if(fresh!=null){
                            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read,true,Encoding.UTF8))fresh.VerifyArchive(zip);
                            stream.Position=0;
                        }
                        w.Write(TemporaryDownload.Hash(stream));
                    }
                });
            }
            w.Flush();return Common.Digest(buf.ToArray());
        }
    }
    static void AddSheet(string file,string relative,BinaryWriter w,Dictionary<string,string> expected){
        Check(file.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase)&&(expected==null||expected.ContainsKey(relative)));
        w.Write(relative);
        Stamp(file,w,false,delegate(SafeFileHandle h){
            using(var stream=new FileStream(h,FileAccess.Read)){
                string hash=TemporaryDownload.Hash(stream);
                if(expected!=null){Check(expected[relative]==hash);expected.Remove(relative);}
                w.Write(hash);
            }
        });
    }
    internal static bool Matches(Receipt r,bool folder){
        try{
            return r.Present(folder)&&Seal(r,folder,null)==(folder?r.FolderSeal:r.ZipSeal);
        }catch{return false;}
    }

    // Ask the parent folder's Shell transfer handler to recycle directly to
    // FOLDERID_RecycleBinFolder. The COM surface ends at RecycleItem. No
    // RemoveItem, generic delete, or destructive fallback is exposed.
    [ComImport,Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem {
        void BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out ITransferSource value);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint type,[MarshalAs(UnmanagedType.LPWStr)] out string name);
    }
    [ComImport,Guid("00adb003-bde9-45c6-8e29-d09f9353e108"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITransferSource {
        void Advise(IntPtr sink,out uint cookie);
        void Unadvise(uint cookie);
        void SetProperties(IntPtr properties);
        void OpenItem(IShellItem source,uint flags,ref Guid iid,out IntPtr item);
        void MoveItem(IShellItem source,IShellItem dest,IntPtr name,uint flags,out IShellItem item);
        [PreserveSig] int RecycleItem(IShellItem source,IShellItem bin,uint flags,out IShellItem recycled);
    }
    [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IShellItem value);
    [DllImport("shell32.dll",ExactSpelling=true,PreserveSig=false)]
    static extern void SHGetKnownFolderItem(ref Guid folder,uint flags,IntPtr token,ref Guid iid,out IShellItem value);
    static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
    static bool Recycle(Receipt r,bool folder){
        IShellItem src=null,parent=null,bin=null,recycled=null;
        ITransferSource transfer=null;
        try{
            string path=r.PathFor(folder);
            if(!r.Present(folder))return false;
            Guid iid=typeof(IShellItem).GUID,tid=typeof(ITransferSource).GUID;
            Guid target=new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
            Guid handler=new Guid("d5e346a1-f753-4932-b403-4574800e2498");
            SHGetKnownFolderItem(ref target,0,IntPtr.Zero,ref iid,out bin);
            SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out src);
            src.GetParent(out parent);
            parent.BindToHandler(IntPtr.Zero,ref handler,ref tid,out transfer);
            string actual;
            src.GetDisplayName(0x80058000,out actual); // SIGDN_FILESYSPATH
            if(bin==null||!String.Equals(path,actual,StringComparison.OrdinalIgnoreCase)||!Matches(r,folder))return false;
            int hr=transfer.RecycleItem(src,bin,0x80,out recycled);
            return hr>=0&&recycled!=null&&!File.Exists(path)&&!Directory.Exists(path);
        }catch{return false;}
        finally{Release(recycled);Release(transfer);Release(parent);Release(src);Release(bin);}
    }

    internal static bool Show(Window owner,Prefs prefs){
        bool changed=false;
        var dialog=new Manager(owner,prefs,delegate{changed=true;});
        dialog.Window.ShowDialog();
        return changed;
    }
    internal sealed class Manager {
        internal readonly Window Window;
        readonly Window owner;
        readonly Prefs prefs;
        readonly Action changed;
        readonly StackPanel rows=new StackPanel();
        internal readonly List<CheckBox> boxes=new List<CheckBox>();
        internal readonly Dictionary<CheckBox,CheckBox[]> groups=new Dictionary<CheckBox,CheckBox[]>();
        internal readonly CheckBox auto;
        internal readonly Button all,old,excel,zips,clear;
        bool choosing;
        readonly TextBlock selected,notice;
        readonly Button remove,close;
        readonly DockPanel content;
        bool busy;
        static readonly Brush muted=new SolidColorBrush(Color.FromRgb(98,99,110));
        static readonly Brush red=new SolidColorBrush(Color.FromRgb(187,50,41));
        static readonly Brush blue=new SolidColorBrush(Color.FromRgb(0,101,209));
        static readonly Brush edge=new SolidColorBrush(Color.FromRgb(225,226,232));
        static readonly Brush bg=new SolidColorBrush(Color.FromRgb(247,248,251));
        static void Add(DockPanel box,UIElement child,Dock side){DockPanel.SetDock(child,side);box.Children.Add(child);}
        static TextBlock Label(string text,double size,Brush brush,bool bold=false){
            return new TextBlock{Text=text,FontSize=size,Foreground=brush,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        }
        Button ButtonFor(string title,string id,bool link=false){
            var b=new Button{Content=title,Style=(Style)(link?owner.FindResource("Link"):owner.FindResource(typeof(Button)))};
            AutomationProperties.SetAutomationId(b,id);
            return b;
        }
        static void Reveal(Window window,string path){
            try{
                if(path!="shell:RecycleBinFolder"){
                    RequireLocal(path);
                    if(!Directory.Exists(path)&&!File.Exists(path))throw new FileNotFoundException();
                }
                Process.Start(new ProcessStartInfo("explorer.exe","\""+path+"\""){UseShellExecute=true});
            }catch{MessageBox.Show(window,"当前位置不可用。请检查文件是否已移动。","打开位置");}
        }
        internal Manager(Window host,Prefs settings,Action onChange){
            owner=host;prefs=settings;changed=onChange;
            Window=new Window{Title="管理文件",Width=Math.Min(810,SystemParameters.WorkArea.Width-12),Height=Math.Min(670,SystemParameters.WorkArea.Height-12),
                MinWidth=630,MinHeight=455,Background=bg,Foreground=host.Foreground,FontFamily=host.FontFamily,FontSize=14,ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,UseLayoutRounding=true};
            if(host.IsVisible)Window.Owner=host;
            Window.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(busy)e.Cancel=true;};
            content=new DockPanel{Margin=new Thickness(22,18,22,18)};
            Window.Content=content;
            var title=new DockPanel();
            var open=ButtonFor("打开保存位置","OpenOutput",true);
            open.Click+=delegate{Reveal(Window,prefs.Output);};
            Add(title,open,Dock.Right);
            title.Children.Add(Label("最近的报表",21,host.Foreground,true));
            Add(content,title,Dock.Top);
            var description=new StackPanel();
            description.Children.Add(Label("自动清理满 7 天的报表",15,host.Foreground,true));
            var help=Label("按保存时间计算。仅将助手记录且未改动的 Excel 文件夹和 ZIP 移到回收站。",12.5,muted);
            help.Margin=new Thickness(0,4,0,0);
            description.Children.Add(help);
            auto=new CheckBox{Template=(ControlTemplate)host.FindResource("PreferenceSwitch"),Content=description,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,Cursor=System.Windows.Input.Cursors.Hand,
                IsChecked=AutoEnabled(prefs),ToolTip="关闭此窗口、打开助手、下载完成和助手运行期间每小时检查。不会清理手动下载的文件。"};
            AutomationProperties.SetAutomationId(auto,"AutoRecycle7");
            AutomationProperties.SetName(auto,"自动清理满 7 天的报表");
            auto.Click+=delegate{
                bool enable=auto.IsChecked==true;
                if(enable&&MessageBox.Show(Window,
                    "关闭「管理文件」后，助手会将所有保存位置中有本机记录、保存满 7 天的 Excel 文件夹和 ZIP 移到回收站。以后打开助手、完成下载和运行期间每小时都会检查。\n\n会跳过手动下载、已修改或无法核对的项目。可以随时关闭此开关。",
                    "开启自动清理？",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){
                    auto.IsChecked=false;return;
                }
                if(!SetAuto(prefs,enable)){
                    auto.IsChecked=AutoEnabled(prefs);
                    MessageBox.Show(Window,"设置未保存，请检查文件管理记录和写入权限。","管理文件");return;
                }
                notice.Foreground=blue;
                notice.Text=enable?"已开启。关闭此窗口后首次检查，之后每次打开助手、下载完成和每小时检查。":"已关闭自动清理。";
            };
            Add(content,new Border{Child=auto,Background=Brushes.White,Padding=new Thickness(14,8,6,8),
                BorderBrush=edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Margin=new Thickness(0,12,0,10)},Dock.Top);
            var tools=new WrapPanel{Margin=new Thickness(0,0,0,8)};
            all=Choice(tools,"全选","SelectAllFiles",0);
            old=Choice(tools,"选满 7 天","SelectExpired",1);
            excel=Choice(tools,"只选 Excel","SelectExcel",2);
            zips=Choice(tools,"只选 ZIP","SelectZip",3);
            clear=Choice(tools,"取消选择","ClearFiles",4);
            Add(content,tools,Dock.Top);
            var foot=new DockPanel{Margin=new Thickness(0,12,0,0)};
            close=ButtonFor("完成","Done");close.IsCancel=true;close.Width=86;close.Height=37;
            remove=ButtonFor("移到回收站","RecycleSelected");remove.Foreground=red;remove.Height=37;
            remove.Margin=new Thickness(0,0,9,0);remove.FontWeight=FontWeights.SemiBold;
            remove.Click+=delegate{Confirm();};
            Add(foot,close,Dock.Right);Add(foot,remove,Dock.Right);
            selected=Label("",13.5,host.Foreground,true);
            Add(foot,selected,Dock.Left);
            var bin=ButtonFor("打开回收站","OpenRecycleBin",true);
            bin.Click+=delegate{Reveal(Window,"shell:RecycleBinFolder");};
            bin.Margin=new Thickness(10,0,0,0);
            bin.HorizontalAlignment=HorizontalAlignment.Left;foot.Children.Add(bin);
            Add(content,foot,Dock.Bottom);
            notice=Label("",13,muted);
            notice.Margin=new Thickness(0,10,0,0);Add(content,notice,Dock.Bottom);
            content.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            Populate();
        }
        Button Choice(WrapPanel bar,string title,string id,int mode){
            var b=ButtonFor(title,id,mode==4);
            b.Margin=new Thickness(0,0,7,3);b.FontSize=13;b.Height=32;b.Padding=new Thickness(12,4,12,4);
            b.Click+=delegate{
                var now=DateTime.UtcNow;
                Select(boxes,delegate(CheckBox box){
                    var item=(Tuple<Receipt,bool>)box.Tag;
                    return mode==0||mode==1&&Due(item.Item1,now)||mode==2&&item.Item2||mode==3&&!item.Item2;
                });
            };
            bar.Children.Add(b);return b;
        }
        void Select(IEnumerable<CheckBox> items,Func<CheckBox,bool> test){
            choosing=true;
            try{foreach(var box in items)box.IsChecked=test(box);}
            finally{choosing=false;Count();}
        }
        void Populate(){
            boxes.Clear();groups.Clear();rows.Children.Clear();
            var now=DateTime.UtcNow;int expired=0;
            notice.Text="点报表名称可整组选中。已修改、添加过内容或无法核对的项目会保留。";
            notice.Foreground=muted;
            try{
                foreach(var record in Read(prefs)){
                    bool dir=record.Present(true),zip=record.Present(false);
                    if(!dir&&!zip)continue;
                    var line=new DockPanel{Margin=new Thickness(15,10,12,10)};
                    int begin=boxes.Count;
                    Add(line,Option(record,false,zip),Dock.Right);
                    Add(line,Option(record,true,dir),Dock.Right);
                    var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center,ToolTip=record.Zip};
                    var name=Label(Path.GetFileNameWithoutExtension(record.Zip),14,owner.Foreground,true);
                    name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
                    info.Children.Add(name);
                    var detail=Label(record.When.ToString("yyyy-MM-dd  HH:mm",CultureInfo.InvariantCulture)+"   ·   "+record.Count+" 份",12.5,muted);
                    detail.Margin=new Thickness(0,3,0,0);info.Children.Add(detail);
                    var path=Label(Path.GetDirectoryName(record.Zip),12,muted);
                    path.Margin=new Thickness(0,2,0,0);path.TextWrapping=TextWrapping.NoWrap;path.TextTrimming=TextTrimming.CharacterEllipsis;
                    info.Children.Add(path);
                    var pair=boxes.Skip(begin).ToArray();
                    if(Due(record,now)){expired+=pair.Length;detail.Text+="   ·   满 7 天";detail.Foreground=blue;}
                    var group=new CheckBox{Content=info,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                        VerticalContentAlignment=VerticalAlignment.Center,Cursor=System.Windows.Input.Cursors.Hand,
                        Padding=new Thickness(9,1,8,1),ToolTip="选择这组报表"+Environment.NewLine+record.Zip};
                    AutomationProperties.SetName(group,"整组选择 "+name.Text);
                    group.Click+=delegate{bool pick=pair.Any(b=>b.IsChecked!=true);Select(pair,b=>pick);};
                    groups.Add(group,pair);
                    line.Children.Add(group);
                    rows.Children.Add(new Border{Background=Brushes.White,CornerRadius=new CornerRadius(13),BorderBrush=edge,BorderThickness=new Thickness(1),
                        Margin=new Thickness(0,0,5,8),Child=line});
                }
                if(rows.Children.Count==0) {
                    var empty=Label("还没有可管理的报表\n下载完成后，最近的结果会显示在这里。",14,muted);
                    empty.TextAlignment=TextAlignment.Center;empty.Margin=new Thickness(0,65,0,0);empty.LineHeight=26;
                    rows.Children.Add(empty);
                }
            }catch{notice.Text="未能读取本机记录。你仍可以打开保存位置查看报表。";notice.Foreground=red;}
            old.Content="选满 7 天（"+expired+" 项）";
            old.IsEnabled=expired>0;all.IsEnabled=boxes.Count!=0;
            excel.IsEnabled=boxes.Any(b=>((Tuple<Receipt,bool>)b.Tag).Item2);
            zips.IsEnabled=boxes.Any(b=>!((Tuple<Receipt,bool>)b.Tag).Item2);
            Count();
        }
        FrameworkElement Option(Receipt r,bool folder,bool enabled){
            string label=folder?"Excel 文件夹":"压缩包";
            string path=r.PathFor(folder);
            var group=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Width=folder?166:129};
            if(!enabled){
                group.Children.Add(Label("无 "+label,12.5,muted));return group;
            }
            var box=new CheckBox{Content=label,Padding=new Thickness(6,0,3,0),FontSize=13.5,VerticalAlignment=VerticalAlignment.Center,
                VerticalContentAlignment=VerticalAlignment.Center,MinHeight=34,Cursor=System.Windows.Input.Cursors.Hand,
                ToolTip=path,Tag=Tuple.Create(r,folder),IsChecked=false};
            AutomationProperties.SetName(box,"选择"+label+" "+Path.GetFileName(path));
            box.Checked+=delegate{Count();};box.Unchecked+=delegate{Count();};
            boxes.Add(box);group.Children.Add(box);
            var open=ButtonFor("打开",folder?"OpenFolder":"OpenZip",true);
            AutomationProperties.SetName(open,"打开"+label+" "+Path.GetFileName(path));
            open.Click+=delegate{if(r.Present(folder))Reveal(Window,path);else Populate();};
            group.Children.Add(open);
            return group;
        }
        void Count(){
            if(choosing)return;
            foreach(var g in groups){
                int n=g.Value.Count(b=>b.IsChecked==true);
                g.Key.IsChecked=n==0?(bool?)false:n==g.Value.Length?(bool?)true:null;
            }
            int count=boxes.Count(b=>b.IsChecked==true);
            clear.IsEnabled=count>0;
            selected.Text=count>0?"已选 "+count+" 项":"请选择要回收的文件";
            remove.IsEnabled=count>0;
        }
        void Confirm(){
            if(busy)return;
            var picks=boxes.Where(b=>b.IsChecked==true).Select(b=>(Tuple<Receipt,bool>)b.Tag).ToArray();
            if(picks.Length==0)return;
            var modal=new Window{Title="确认回收",Owner=Window,Width=Math.Min(610,Window.ActualWidth-18),Height=Math.Min(410,Window.ActualHeight-14),
                FontFamily=owner.FontFamily,FontSize=14,Background=bg,Foreground=owner.Foreground,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                ShowInTaskbar=false,UseLayoutRounding=true};
            var panel=new DockPanel{Margin=new Thickness(22)};modal.Content=panel;
            Add(panel,Label("将这 "+picks.Length+" 项移到 Windows 回收站？",18,owner.Foreground,true),Dock.Top);
            var note=Label("请核对完整路径。勾选文件夹会一起移走其中的 Excel。需要时可从回收站还原。",13,muted);
            note.Margin=new Thickness(0,8,0,14);Add(panel,note,Dock.Top);
            var foot=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,15,0,0)};
            var no=ButtonFor("取消","CancelRecycle");no.IsCancel=true;no.IsDefault=true;no.MinWidth=88;no.Height=37;
            var yes=ButtonFor("确认移到回收站","ConfirmRecycle");yes.Margin=new Thickness(9,0,0,0);
            yes.Background=yes.BorderBrush=red;yes.Foreground=Brushes.White;yes.Height=37;
            yes.Click+=delegate{modal.DialogResult=true;};
            modal.ContentRendered+=delegate{no.Focus();};
            foot.Children.Add(no);foot.Children.Add(yes);Add(panel,foot,Dock.Bottom);
            var list=new StackPanel();
            foreach(var pick in picks){
                string path=pick.Item1.PathFor(pick.Item2);
                var line=Label((pick.Item2?"Excel 文件夹　":"ZIP 压缩包　")+path,13.5,owner.Foreground);
                line.Margin=new Thickness(10,7,10,7);
                list.Children.Add(line);
            }
            panel.Children.Add(new Border{Child=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},
                 Background=Brushes.White,CornerRadius=new CornerRadius(10),Padding=new Thickness(3)});
            if(modal.ShowDialog()!=true)return;
            busy=true;content.IsEnabled=false;
            notice.Text="正在核对所选文件，未通过核对的项目会保留。";
            var thread=new Thread(new ThreadStart(delegate{
                int success=0;
                var blocked=new List<string>();
                foreach(var pick in picks){
                    try{
                        if(MoveOne(prefs,pick.Item1,pick.Item2,false,DateTime.UtcNow,Recycle)){success++;continue;}
                    }catch{}
                    blocked.Add(Path.GetFileName(pick.Item1.PathFor(pick.Item2)));
                }
                Window.Dispatcher.BeginInvoke(new Action(delegate{
                    busy=false;content.IsEnabled=true;
                    if(success>0)changed();
                    Populate();
                    notice.Text="已移到回收站 "+success+" 项。";
                    if(blocked.Count>0){
                        notice.Text+="另有 "+blocked.Count+" 项未能确认回收，请检查内容、文件占用或回收站状态。";
                        notice.Foreground=red;
                        MessageBox.Show(Window,notice.Text+"\n\n"+String.Join("\n",blocked.Take(8))+(blocked.Count>8?"\n…":""),"请核对文件");
                    }else notice.Foreground=blue;
                }));
            }));
            thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
        }
    }
}
}
