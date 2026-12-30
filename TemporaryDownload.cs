// A ticket exists only in memory during one confirmed, fresh Save As.
// A raw name, a timestamp or a directory observation alone never authorize deletion.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MyShop {
internal sealed class TemporaryDownload {
    internal readonly string Target;
    readonly Request request;
    readonly string shop;
    readonly int kind;
    readonly FileState browserFile;
    FileState captured;
    string expectedHash;
    bool bound;

    TemporaryDownload(Request q,string account,int report,string path,FileState pending) {
        request=q; shop=account; kind=report; Target=path; browserFile=pending;
    }
    // Some ZiNiao versions ignore Save As filename changes. Leave their dialog alone.
    // Before invoking Save, remember only the filesystem identity of the in-flight
    // GUID.tmp. The native destination must be absent. Only a rename of the identical
    // file to this exact Excel name can subsequently pass Bind. Never touch the tmp.
    internal static TemporaryDownload Native(Request q,string account,int report,string path,DateTime submittedUtc) {
        if(submittedUtc==DateTime.MinValue||q.ResumeSave||!q.PlainFolder||!q.Wants(report)||
            !q.Shops.Contains(account)||!SaveReportDialog.NativeName(Path.GetFileName(path),q,report)||
            !path.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase))return null;
        try{
            string folder=Path.GetDirectoryName(path);
            if(!LocalTree(folder))return null;
            FileState? candidate=null;
            foreach(var item in new DirectoryInfo(folder).EnumerateFiles("*.tmp",SearchOption.TopDirectoryOnly)){
                Guid id;
                if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(item.Name),"D",out id)||
                    item.CreationTimeUtc<submittedUtc || (item.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                using(var h=CreateFileW(item.FullName,0,7,IntPtr.Zero,OpenExisting,OpenReparsePoint,IntPtr.Zero)){
                    FileState state;
                    if(h.IsInvalid||!GetFileInformationByHandle(h,out state)||!state.Plain||candidate.HasValue)return null;
                    candidate=state;
                }
            }
            if(!candidate.HasValue)return null;
            var ticket=new TemporaryDownload(q,account,report,path,candidate.Value);
            return ticket.Available()?ticket:null;
        }catch(Exception){return null;}
    }
    internal bool Available(){
        return !File.Exists(Target)&&!Directory.Exists(Target)&&!File.Exists(Target+".crdownload");
    }
    static bool LocalTree(string directory){
        try{
            if(String.IsNullOrWhiteSpace(directory)||directory.StartsWith(@"\\")||!Path.IsPathRooted(directory))return false;
            var drive=new DriveInfo(Path.GetPathRoot(directory));
            if(drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable)return false;
            for(var d=new DirectoryInfo(directory);d!=null;d=d.Parent)
                if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            return true;
        }catch(Exception){return false;}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct FileState {
        internal uint Attributes,CreatedLow,CreatedHigh,ReadLow,ReadHigh,WrittenLow,WrittenHigh;
        internal uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
        internal bool Plain {
            get{return Links==1 && (IndexHigh|IndexLow)!=0 && (Attributes&(uint)(FileAttributes.Directory|
                FileAttributes.ReparsePoint|FileAttributes.ReadOnly|FileAttributes.Offline))==0;}
        }
        internal bool SameFile(FileState other){
            return other.Plain && Volume==other.Volume && IndexHigh==other.IndexHigh && IndexLow==other.IndexLow;
        }
        internal bool Same(FileState other){
            return SameFile(other) &&
                CreatedLow==other.CreatedLow && CreatedHigh==other.CreatedHigh && SizeHigh==other.SizeHigh &&
                SizeLow==other.SizeLow && WrittenLow==other.WrittenLow && WrittenHigh==other.WrittenHigh;
        }
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr sec,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file,out FileState state);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle file,int infoClass,ref uint info,uint size);
    const uint ReadAccess=0x80000000, DeleteAccess=0x00010000, OpenExisting=3, OpenReparsePoint=0x00200000;
    const int FileDispositionInfo=4;

    internal static string Hash(Stream stream){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    // Validate and, if requested, dispose of the very same open file. Never delete by path
    // after closing a checked handle. A busy, changed, linked or replaced file stays intact.
    bool Check(Original f,bool remove,CancellationToken stop){
        if(stop.IsCancellationRequested||f.Shop!=shop||f.Kind!=kind||f.DownloadName!=Path.GetFileName(Target)||
            !LocalTree(Path.GetDirectoryName(Target)) || File.Exists(Target+".crdownload"))return false;
        using(var handle=CreateFileW(Target,ReadAccess|(remove?DeleteAccess:0u),remove?0u:1u,
                                            IntPtr.Zero,OpenExisting,OpenReparsePoint,IntPtr.Zero)){
            FileState info;
            if(handle.IsInvalid || !GetFileInformationByHandle(handle,out info)||!info.Plain ||
               !browserFile.SameFile(info) ||
               (remove && (!bound || expectedHash!=f.Hash || !captured.Same(info))))return false;
            using(var stream=new FileStream(handle,FileAccess.Read)){
                if(stream.Length!=f.Bytes.LongLength||Hash(stream)!=f.Hash)return false;
                FileState now;
                if(!GetFileInformationByHandle(handle,out now)||!info.Same(now))return false;
                if(!remove){captured=info;expectedHash=f.Hash;bound=true;return true;}
                if(stop.IsCancellationRequested)return false;
                uint yes=1;
                return SetFileInformationByHandle(handle,FileDispositionInfo,ref yes,4);
            }
        }
    }
    internal bool Bind(Original f){
        try{
            if(bound||f.Temporary!=null||!Check(f,false,CancellationToken.None))return false;
            f.Temporary=this;
            return true;
        }catch(Exception){return false;}
    }
    internal static void Release(Batch batch,CancellationToken stop) {
        var q=batch.Query;
        if(!batch.OutputsConfirmed||!q.PlainFolder||q.ResumeSave||stop.IsCancellationRequested||batch.Missing.Length!=0||
           batch.ResultPath==null||batch.FolderPath==null||batch.Items.Count!=q.Keys.Length)return;
        var managed=batch.Items.Values.Where(f=>f.Temporary!=null && Object.ReferenceEquals(f.Temporary.request,q)).ToArray();
        if(managed.Length==0)return;
        // Keep both outputs open, read-only and protected from replacement for the entire
        // cleanup. Recheck every report in the final ZIP and the final folder first.
        var open=new List<FileStream>();
        try{
            if(!LocalTree(batch.FolderPath)||
                !String.Equals(batch.FolderPath,Path.ChangeExtension(batch.ResultPath,null),StringComparison.OrdinalIgnoreCase)||
                (File.GetAttributes(batch.ResultPath)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            using(var source=File.Open(batch.ResultPath,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var archive=new ZipArchive(source,ZipArchiveMode.Read,false,System.Text.Encoding.UTF8)){
                batch.VerifyArchive(archive);
                foreach(var f in batch.Items.Values){
                    if(stop.IsCancellationRequested)return;
                    var path=Path.GetFullPath(Path.Combine(batch.FolderPath,batch.ArchiveEntry(f)));
                    if(!path.StartsWith(batch.FolderPath+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
                        !LocalTree(Path.GetDirectoryName(path))||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                    var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                    open.Add(file);
                    if(file.Length!=f.Bytes.LongLength||Hash(file)!=f.Hash)throw new IOException();
                }
                foreach(var f in managed){
                    if(stop.IsCancellationRequested)break;
                    var item=f.Temporary;
                    bool removed;
                    try{removed=item.Check(f,true,stop);}catch(Exception){removed=false;}
                    if(removed){f.Temporary=null;batch.RemovedTemporary++;}
                    else batch.Warn(f.Key+" 临时表已变化或被占用，已保留在 "+item.Target);
                }
            }
        }catch(Exception){
            batch.OutputsConfirmed=false;
            batch.Warn("未能再次核对整批 Excel 和 ZIP。请先检查保存位置，剩余临时表已保留。");
        }finally{
            foreach(var file in open)file.Dispose();
        }
        if(batch.RemovedTemporary>0)batch.Log("Excel 和 ZIP 已核对，已清理本次临时表 "+batch.RemovedTemporary+" 份。");
    }
}
}
