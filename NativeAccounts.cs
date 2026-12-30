// Microsoft Active Accessibility for the built-in ZiNiao account workbench.
// Only the document origin, static labels and standard launch buttons are used.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Accessibility;
using C=System.Windows.Automation.ControlType;
namespace MyShop {
internal sealed partial class Launcher {
    const int RoleDocument=15,RoleStaticText=41,RolePushButton=43,StateUnavailable=1;
    [DllImport("oleacc.dll")]
    static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IAccessible result);
    [DllImport("oleacc.dll")]
    static extern int AccessibleChildren([MarshalAs(UnmanagedType.Interface)] IAccessible parent,int start,int count,
        [Out,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=2)] object[] children,out int obtained);
    static IEnumerable<IAccessible> Children(IAccessible parent){
        int count=parent.accChildCount;
        if(count<=0||count>4000)yield break;
        object[] children=new object[count];int read;
        if(AccessibleChildren(parent,0,count,children,out read)<0)yield break;
        for(int i=0;i<read;i++){
            var item=children[i] as IAccessible;
            if(item!=null)yield return item;
        }
    }
    int walked;
    IAccessible Account(IAccessible node,int depth){
        if(Expired()||depth>12||walked++>90||CaptureTime.Elapsed.TotalSeconds>6)return null;
        var role=Convert.ToInt32(node.get_accRole(0));
        if(role==RoleDocument)return Route(node.get_accValue(0))?node:null;
        if(role!=10&&role!=9&&role!=16&&role!=20&&role!=22&&role!=12&&role!=0)return null;
        foreach(var child in Children(node)){
            var doc=Account(child,depth+1);
            if(doc!=null)return doc;
        }
        return null;
    }
    readonly Dictionary<Item,IAccessible> controls=new Dictionary<Item,IAccessible>();
    void Visit(IAccessible el,Item parent,int depth){
        if(Expired()||depth>35||Nodes.Count>12000||CaptureTime.Elapsed.TotalSeconds>10)throw new TimeoutException();
        var role=Convert.ToInt32(el.get_accRole(0));
        if(role==42||role==46||role==44)return;
        // Read just the named toolbar refresh image. Do not collect arbitrary image labels.
        if(role==40&&(Nodes.Any(t=>t.Role==C.Text&&Markets.Platform(t.Name))||el.get_accName(0)!="sync"))return;
        string name=role==40?"sync":role==RolePushButton||role==RoleStaticText?(el.get_accName(0)??"").Trim():"";
        var n=new Item{Index=Nodes.Count,Parent=parent,Enabled=role!=RolePushButton||(Convert.ToInt32(el.get_accState(0))&StateUnavailable)==0,Name=name,Text=Common.Flat(name),
            Role=role==40?C.Image:role==RolePushButton?C.Button:role==RoleStaticText?C.Text:role==RoleDocument?C.Document:C.Custom};
        Nodes.Add(n);controls[n]=el;
        bool hasName=false;
        if(n.Role!=C.Button&&n.Role!=C.Text&&n.Role!=C.Image)
            foreach(var child in Children(el)){
                Visit(child,n,depth+1);
                // Do not traverse the location details following the platform name.
                if(Nodes.Count>0 && Nodes.Last().Parent==n && Nodes.Last().Role==C.Text){
                    if(hasName&&Markets.Platform(Nodes.Last().Name))break;
                    hasName=true;
                }
            }
        n.End=Nodes.Count;
    }
    static Launcher Fast(IntPtr h,Action identified,Func<bool> expired){
        if(!Workbench(h))return null;
        var list=new Launcher{Window=h,Expired=expired};
        IAccessible root;
        var guid=typeof(IAccessible).GUID;
        if(AccessibleObjectFromWindow(h,0xFFFFFFFC,ref guid,out root)!=0||root==null)return null;
        var doc=list.Account(root,0);if(doc==null)return null;
        identified();if(expired())return null;
        list.Visit(doc,null,0);
        // A staff account may not have the optional bulk-actions control.
        list.Collect();
        if(!list.HasAccountView())return null;
        return list;
    }
    bool VerifiedNative(ZiRow row){
        if(row==null||!StartLabel(row.Action)||!row.Button.Enabled||!Client(Window))return false;
        var doc=controls[Nodes[0]];var label=controls[row.Label];var site=controls[row.Platform];var action=controls[row.Button];
        return Convert.ToInt32(doc.get_accRole(0))==RoleDocument&&Route(doc.get_accValue(0))&&
            Convert.ToInt32(label.get_accRole(0))==RoleStaticText&&Same(label.get_accName(0),row.Name)&&
            Convert.ToInt32(site.get_accRole(0))==RoleStaticText&&Markets.Platform(site.get_accName(0))&&Same(site.get_accName(0),row.Platform.Name)&&
            Convert.ToInt32(action.get_accRole(0))==RolePushButton&&action.get_accName(0)==row.Action&&
            (Convert.ToInt32(action.get_accState(0))&StateUnavailable)==0&&!String.IsNullOrEmpty(action.get_accDefaultAction(0));
    }
    // Native close dialogs in some builds expose MSAA but no UIA Invoke/Toggle patterns.
    // Examine one modal only. An extra field, another message or any ambiguity rejects it.
    internal static Action NativeCloseConfirmation(IntPtr popup){
        var guid=typeof(IAccessible).GUID;
        IAccessible root;
        if(AccessibleObjectFromWindow(popup,0xFFFFFFFC,ref guid,out root)!=0||root==null)return null;
        var todo=new Queue<IAccessible>();todo.Enqueue(root);
        var all=new List<IAccessible>();var labels=new List<string>();
        var buttons=new List<string>();var checks=new List<string>();var caption=false;
        IAccessible ok=null,reminder=null,question=null;
        while(todo.Count>0){
            var item=todo.Dequeue();
            if(all.Count>=52)return null;
            all.Add(item);
            int role=Convert.ToInt32(item.get_accRole(0));
            if(role==RoleDocument||role==0x2a||role==0x2d||role==0x2e||role==0x1e)return null;
            string name=Common.Clean(item.get_accName(0));
            if(role==RolePushButton){
                buttons.Add(name);
                if(name=="确定")ok=item;
            }else if(role==44){
                checks.Add(name);reminder=item;
            }else if(name=="提示")caption=true;
            else if(role==RoleStaticText){
                if(name=="是否确认关闭当前窗口?")question=item;
                labels.Add(name);
            }else if(name.Length>0&&name!="不再提醒"&&name!="是否确认关闭当前窗口?")return null;
            int count=item.accChildCount;
            if(count>52||count<0)return null;
            if(count>0){
                var children=Children(item).ToList();
                if(children.Count!=count)return null;
                foreach(var child in children)todo.Enqueue(child);
            }
        }
        if(question==null||ok==null||reminder==null||!caption||String.IsNullOrEmpty(ok.get_accDefaultAction(0)))return null;
        // STATE_SYSTEM_UNAVAILABLE, CHECKED, MIXED, INVISIBLE, OFFSCREEN.
        const int badCheck=1|16|32|32768|65536;
        if(!Desktop.OpenedStore.PlainClose("提示",labels.ToArray(),buttons.ToArray(),checks.ToArray(),
            (Convert.ToInt32(reminder.get_accState(0))&badCheck)==0))return null;
        return delegate{
            if(ok.get_accName(0)!="确定"||Convert.ToInt32(ok.get_accRole(0))!=RolePushButton||
                (Convert.ToInt32(ok.get_accState(0))&(1|32768|65536))!=0||
                reminder.get_accName(0)!="不再提醒"||(Convert.ToInt32(reminder.get_accState(0))&badCheck)!=0||
                Common.Clean(question.get_accName(0))!="是否确认关闭当前窗口?")return;
            ok.accDoDefaultAction(0);
        };
    }
    // The account-list toolbar uses an image called "sync". Some releases
    // expose the action on the single image's immediate container instead.
    internal Func<bool> SyncAction(){
        var icon=SyncImage();
        if(icon==null||!Client(Window))return null;
        var targets=new List<Item>{icon};
        var parent=icon.Parent;
        if(parent!=null&&(parent.Role==C.Group||parent.Role==C.Custom)&&
            parent.Name==""&&parent.End==icon.End&&icon.Index==parent.Index+1)targets.Add(parent);
        foreach(var target in targets){
            if(controls.Count!=0){
                var doc=controls[Nodes[0]];
                var image=controls[icon];var button=controls[target];
                Func<bool> valid=delegate{
                    if(!Client(Window)||Desktop.IsIconic(Window)||!Route(doc.get_accValue(0))||
                        Convert.ToInt32(image.get_accRole(0))!=40||image.get_accName(0)!="sync"||
                        (Convert.ToInt32(button.get_accState(0))&(1|32768|65536))!=0||
                        String.IsNullOrEmpty(button.get_accDefaultAction(0)))return false;
                    if(target==icon)return true;
                    if(button.accChildCount!=1||!String.IsNullOrEmpty(button.get_accName(0)))return false;
                    var child=Children(button).SingleOrDefault();
                    return child!=null&&Convert.ToInt32(child.get_accRole(0))==40&&child.get_accName(0)=="sync";
                };
                if(valid())return delegate{if(!valid())return false;button.accDoDefaultAction(0);return true;};
            }else{
                var doc=Nodes[0].Element;
                var image=icon.Element;var button=target.Element;
                Func<bool> valid=delegate{
                    if(!Client(Window)||Desktop.IsIconic(Window)||
                        !Route(doc.GetCurrentPropertyValue(System.Windows.Automation.ValuePattern.ValueProperty,true) as string)||
                        image.Current.ControlType!=C.Image||image.Current.Name!="sync"||!button.Current.IsEnabled||button.Current.IsOffscreen)return false;
                    if(target==icon)return true;
                    if(button.Current.ControlType!=target.Role||!String.IsNullOrEmpty(button.Current.Name))return false;
                    var kids=button.FindAll(System.Windows.Automation.TreeScope.Children,System.Windows.Automation.Condition.TrueCondition);
                    return kids.Count==1&&System.Windows.Automation.Automation.Compare(kids[0],image);
                };
                object press;
                if(valid()&&button.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern,out press))
                    return delegate{if(!valid())return false;((System.Windows.Automation.InvokePattern)press).Invoke();return true;};
            }
        }
        return null;
    }
    internal Action StartAction(ZiRow row) {
        if(controls.Count!=0){
            if(!VerifiedNative(row))return null;
            return delegate{
                if(Desktop.IsIconic(Window)||!VerifiedNative(row))throw new Issue("紫鸟列表刚刚发生变化，请刷新店铺。");
                controls[row.Button].accDoDefaultAction(0);
            };
        }
        var doc=Nodes[0].Element;
        object press;
        if(!Client(Window)||!Route(doc.GetCurrentPropertyValue(System.Windows.Automation.ValuePattern.ValueProperty,true) as string)||
            !CurrentRow(row)||!row.Button.Element.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern,out press))return null;
        return delegate{
            if(!Client(Window)||Desktop.IsIconic(Window)||!Route(doc.GetCurrentPropertyValue(System.Windows.Automation.ValuePattern.ValueProperty,true) as string)||!CurrentRow(row))
                throw new Issue("紫鸟账号列表已变化，请刷新店铺。");
            ((System.Windows.Automation.InvokePattern)press).Invoke();
        };
    }
}
}
