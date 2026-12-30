// These checks create their own isolated files. They never invoke the native
// recycle operation, display a window, or read a user's download history.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace MyShop {
internal static class ResultFilesChecks {
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern bool CreateHardLinkW(string link,string existing,IntPtr security);
    static void Verify(bool ok,string reason){
        if(!ok)throw new Exception("File management check failed: "+reason);
    }
    static Batch Make(string folder,bool plain,int kind){
        DateTime when=Common.Today.AddDays(-1);
        var q=new Request(new[]{Common.Shops.First()},when,when,folder,folder,kind){PlainFolder=plain};
        var b=new Batch(q,null,null);
        foreach(var k in q.Kinds){
            var bytes=Encoding.UTF8.GetBytes("Test workbook "+k);
            var f=new Original{Shop=q.Shops[0],Name=ShopMap.ReportName(q.Shops[0],k,q.Period),
                Kind=k,Bytes=bytes,Hash=Common.Digest(bytes),Count=1,CompleteNumbers=false};
            b.Items.Add(f.Key,f);
        }
        b.Save();
        return b;
    }
    static void Render(Window window,string path,int width,int height){
        var content=(DockPanel)window.Content;
        var size=new Size(width,height);
        var outer=new Border{Width=width,Height=height,Background=window.Background,Child=null};
        window.Content=null;
        outer.Child=content;
        TextElementSetup(outer,window);
        outer.Measure(size);outer.Arrange(new Rect(size));outer.UpdateLayout();
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bmp.Render(outer);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Create(path))png.Save(stream);
        outer.Child=null;window.Content=content;
    }
    static void TextElementSetup(Border b, Window w){
        b.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,w.FontFamily);
        b.SetValue(System.Windows.Documents.TextElement.FontSizeProperty,w.FontSize);
        b.SetValue(System.Windows.Documents.TextElement.ForegroundProperty,w.Foreground);
    }
    static void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static void Retention(string folder,Window host){
        string root=Path.Combine(Path.GetFullPath(folder),"mock-retention");
        string output=Path.Combine(root,"out");
        Directory.CreateDirectory(output);
        var prefs=new Prefs{TargetFile=Path.Combine(root,"test.xml"),Output=output,Downloads=output};
        var reload=new Prefs{TargetFile=prefs.TargetFile,Output=output,Downloads=output};
        Verify(!ResultFiles.AutoEnabled(prefs),"fresh automatic cleanup defaults off");
        var first=Make(output,true,3);
        Verify(ResultFiles.Remember(prefs,first),"first managed pair");
        var start=ResultFiles.Read(prefs).Single().When.ToUniversalTime();
        var after=start.AddDays(7);
        var calls=new System.Collections.Generic.List<string>();
        // The double only records requested moves and leaves both originals
        // in place. This also mimics a restore of the same file identity.
        Func<ResultFiles.Receipt,bool,bool> fake=(r,f)=>{calls.Add(r.PathFor(f));return true;};
        Func<bool> run=()=>false;
        Verify(ResultFiles.Sweep(prefs,after,fake,run).Moved==0&&calls.Count==0,"disabled");
        Verify(ResultFiles.SetAuto(prefs,true)&&ResultFiles.AutoEnabled(reload),"confirmation persisted independently");
        Verify(ResultFiles.Sweep(reload,after.AddTicks(-1),fake,run).Moved==0&&calls.Count==0,"168 hours minus a tick");
        Verify(ResultFiles.Sweep(prefs,after,fake,()=>true).Moved==0&&calls.Count==0,"stop before moving");
        var next=Make(output,true,1);
        var later=Make(output,false,4);
        Verify(ResultFiles.Remember(prefs,next)&&ResultFiles.Remember(prefs,later),"independent types");
        string manual=Path.Combine(output,"3.05广告.zip");
        File.WriteAllText(manual,"manual");
        var m=new ResultFiles.Manager(host,reload,delegate{});
        Verify(m.auto.IsChecked==true&&m.boxes.Count==5&&m.groups.Count==3&&!m.old.IsEnabled,"no old files option");
        Click(m.all);Verify(m.boxes.All(x=>x.IsChecked==true)&&m.groups.Keys.All(x=>x.IsChecked==true),"all");
        Click(m.excel);Verify(m.boxes.Count(x=>x.IsChecked==true)==2&&m.groups.Keys.Count(x=>x.IsChecked==null)==2,"folders");
        Click(m.zips);Verify(m.boxes.Count(x=>x.IsChecked==true)==3&&m.groups.Keys.Count(x=>x.IsChecked==null)==2,"archives");
        var group=m.groups.First(x=>x.Value.Length==2);
        group.Key.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verify(group.Value.All(b=>b.IsChecked==true)&&group.Key.IsChecked==true,"pair from partial");
        group.Key.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verify(group.Value.All(b=>b.IsChecked==false)&&group.Key.IsChecked==false,"deselect pair");
        Click(m.clear);Verify(m.boxes.All(x=>x.IsChecked==false),"clear");
        foreach(var b in group.Value)((Tuple<ResultFiles.Receipt,bool>)b.Tag).Item1.When=DateTime.Now.AddDays(-8);
        m.old.IsEnabled=true;Click(m.old);
        Verify(m.boxes.Count(x=>x.IsChecked==true)==2&&group.Value.All(x=>x.IsChecked==true),"age shortcut");
        // Only the sample window receives display labels. Do not publish the local test path.
        foreach(var row in m.groups){
            var lines=((StackPanel)row.Key.Content).Children;
            ((TextBlock)lines[2]).Text=@"D:\报表\示例";
            if(row.Key==group.Key){
                ((TextBlock)lines[0]).Text=DateTime.Now.AddDays(-9).ToString("M.dd")+"广告";
                ((TextBlock)lines[1]).Text=DateTime.Now.AddDays(-8).ToString("yyyy-MM-dd  HH:mm")+"   ·   1 份   ·   满 7 天";
                ((TextBlock)lines[1]).Foreground=Brushes.RoyalBlue;
            }
        }
        m.old.Content="选满 7 天（2 项）";
        Render(m.Window,Path.Combine(folder,"file-manager.png"),786,610);
        Render(m.Window,Path.Combine(folder,"file-manager-small.png"),610,416);
        var done=ResultFiles.Sweep(reload,after,fake,run);
        Verify(!done.Failed&&done.Moved==2&&calls.Contains(first.ResultPath)&&calls.Contains(first.FolderPath)&&
               calls.Count==2&&ResultFiles.Read(prefs).Count==2,"exact expiry, no newer or manual files");
        Verify(ResultFiles.Sweep(reload,after,fake,run).Moved==0&&calls.Count==2,"no repeated move after restore");
        var extra=Path.Combine(next.FolderPath,"manual.txt");
        File.WriteAllText(extra,"keep");
        var older=after.AddDays(1);
        Verify(ResultFiles.SetAuto(prefs,false)&&!ResultFiles.AutoEnabled(reload)&&
            ResultFiles.Sweep(reload,older,fake,run).Moved==0,"switch off");
        Verify(ResultFiles.SetAuto(reload,true),"re-enable");
        using(var hold=File.Open(next.ResultPath,FileMode.Open,FileAccess.Read,FileShare.None)){
            var partial=ResultFiles.Sweep(reload,older,fake,run);
            Verify(partial.Moved==1&&partial.Skipped==2&&calls.Last()==later.ResultPath,"locked, changed and zip only");
        }
        var bad=ResultFiles.Sweep(prefs,older,(r,d)=>false,run);
        Verify(bad.Moved==0&&bad.Skipped==2&&ResultFiles.Read(prefs).First().Present(false),"failed transfer retained");
        var retry=ResultFiles.Sweep(prefs,older,fake,run);
        Verify(retry.Moved==1&&retry.Skipped==1&&calls.Last()==next.ResultPath&&File.Exists(extra)&&
            File.ReadAllText(manual)=="manual"&&ResultFiles.Read(prefs).First().Present(true)&&
            !ResultFiles.Read(prefs).First().Present(false),"retry and preserve modified directory");
        string policy=ResultFiles.History(prefs)+".auto7";
        var data=File.ReadAllBytes(policy);data[0]^=1;File.WriteAllBytes(policy,data);
        Verify(!ResultFiles.AutoEnabled(reload),"damaged policy cannot opt in");
        Console.WriteLine("PASS auto cleanup 168h boundary / local opt-in / disabled / retry / restore / protected manual / bulk UI");
    }
    internal static void Run(string folder,Window host){
        Retention(folder,host);
        string home=Path.Combine(Path.GetFullPath(folder),"recent-"+Guid.NewGuid().ToString("N").Substring(0,6));
        string output=Path.Combine(home,"out");
        Directory.CreateDirectory(output);
        var prefs=new Prefs{TargetFile=Path.Combine(home,"test.xml"),Output=output,Downloads=output};
        string other=Path.Combine(output,"1.02广告.zip");
        File.WriteAllText(other,"manual");
        Verify(ResultFiles.Read(prefs).Count==0,"no filename-based discovery");
        var initial=Make(output,true,7);
        Verify(ResultFiles.Remember(prefs,initial),"remember multi-type result");
        var restored=new Prefs{TargetFile=prefs.TargetFile};
        var record=ResultFiles.Read(restored).Single();
        Verify(record.Zip==initial.ResultPath&&record.Count==3&&record.FolderSeal.Length==64,"persisted");
        Verify(ResultFiles.Matches(record,false)&&ResultFiles.Matches(record,true),"valid pair");
        var second=Make(output,true,7);
        Verify(ResultFiles.Remember(prefs,second)&&ResultFiles.Remember(prefs,second),"duplicate name and registration");
        var list=ResultFiles.Read(restored);
        Verify(list.Count==2&&list.First().Zip==second.ResultPath&&second.ResultPath.EndsWith(" (2).zip"),"most recent first");
        var next=list.First();
        string extra=Path.Combine(initial.FolderPath,"自己保存的文件.xlsx");
        File.WriteAllText(extra,"manual");
        Verify(!ResultFiles.Matches(record,true)&&ResultFiles.Matches(record,false),"protect added sheet independently");
        string manual=Path.Combine(home,"manual.xlsx");
        File.Move(extra,manual);
        Verify(ResultFiles.Matches(record,true),"original after temporary file is gone");
        string added=Path.Combine(initial.FolderPath,"新文件夹");
        Directory.CreateDirectory(added);
        Verify(!ResultFiles.Matches(record,true),"protect added empty directory");
        Directory.Move(added,Path.Combine(home,"extra"));
        string first=Directory.EnumerateFiles(initial.FolderPath,"*.xlsx",SearchOption.AllDirectories).First();
        string original=Path.Combine(home,"saved.xlsx");
        var time=File.GetLastWriteTimeUtc(first);var created=File.GetCreationTimeUtc(first);
        File.Move(first,original);
        Verify(!ResultFiles.Matches(record,true),"missing workbook blocked");
        File.Copy(original,first);
        File.SetCreationTimeUtc(first,created);File.SetLastWriteTimeUtc(first,time);
        Verify(!ResultFiles.Matches(record,true),"replaced workbook with same contents and times blocked");
        using(var held=File.Open(next.Zip,FileMode.Open,FileAccess.Read,FileShare.None)){
            Verify(!ResultFiles.Matches(next,false),"locked ZIP blocked");
        }
        Verify(ResultFiles.Matches(next,false)&&ResultFiles.Matches(next,true),"unrelated verified output untouched");
        string xlsx=Directory.EnumerateFiles(second.FolderPath,"*.xlsx",SearchOption.AllDirectories).First();
        time=File.GetLastWriteTimeUtc(xlsx);
        byte[] bytes=File.ReadAllBytes(xlsx);bytes[0]^=1;
        File.WriteAllBytes(xlsx,bytes);File.SetLastWriteTimeUtc(xlsx,time);
        Verify(!ResultFiles.Matches(next,true),"edited workbook with same length and date blocked");
        time=File.GetLastWriteTimeUtc(next.Zip);
        bytes=File.ReadAllBytes(next.Zip);bytes[2]^=1;
        File.WriteAllBytes(next.Zip,bytes);File.SetLastWriteTimeUtc(next.Zip,time);
        Verify(!ResultFiles.Matches(next,false),"edited archive blocked");
        var single=Make(output,false,4);
        Verify(ResultFiles.Remember(prefs,single),"ZIP without plain directory");
        var zip=ResultFiles.Read(prefs).First();
        Verify(ResultFiles.Matches(zip,false)&&!ResultFiles.Matches(zip,true),"no unowned plain directory");
        Directory.CreateDirectory(zip.PathFor(true));
        Verify(!ResultFiles.Matches(zip,true),"later folder sharing the stem excluded");
        string alias=Path.Combine(home,"same.zip");
        if(CreateHardLinkW(alias,zip.Zip,IntPtr.Zero))
            Verify(!ResultFiles.Matches(zip,false),"linked output protected");
        Verify(!ResultFiles.Regular(FileAttributes.Directory|FileAttributes.ReparsePoint,true)&&
            !ResultFiles.Regular(FileAttributes.ReparsePoint,false),"reparse points rejected");
        var plain=Make(output,true,1);
        Verify(ResultFiles.Remember(prefs,plain)&&ResultFiles.Matches(ResultFiles.Read(prefs).First(),true),"plain single report");
        string files=ResultFiles.History(prefs);
        bytes=File.ReadAllBytes(files);bytes[bytes.Length/2]^=1;File.WriteAllBytes(files,bytes);
        bool denied=false;
        try{ResultFiles.Read(restored);}catch{denied=true;}
        Verify(denied&&!ResultFiles.Remember(prefs,plain),"corrupt history fails closed");
        Verify(File.ReadAllText(other)=="manual"&&File.ReadAllText(manual)=="manual","unrelated files untouched");
        Console.WriteLine("PASS personal history, ZIP/folder selection and modified / locked / replaced / untracked file protections");
    }
}
}
