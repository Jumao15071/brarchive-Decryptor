using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed class WebWindow : Form
{
    private static bool configured;
    private readonly WebView2 view = new WebView2 { Dock=DockStyle.Fill };
    private readonly Label info = new Label { Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleLeft, AutoEllipsis=true, UseMnemonic=false };
    private readonly string address;
    private readonly string root=WebAssets.Storage();
    private bool downloading;
    internal string RuleGroup;
    private BdsRules rules;
    private async void SaveRules(){
        if(downloading || rules==null)return;
        downloading=true;
        download.Enabled=false;
        try{
            string path=chooseZip(rules.FileName(true));
            if(String.IsNullOrEmpty(path))return;
            info.Text=Strings.Get("rules_download")+" · "+path;
            await rules.Save(path,true);
            info.Text=Strings.Get("saved",path);
        }catch(Exception ex){info.Text=ex.GetBaseException().Message;}
        finally{downloading=false;download.Enabled=true;}
    }
    private readonly Button download=new Button { AutoSize=true, Dock=DockStyle.Right, Enabled=false, Text=Strings.Get("rules_download") };
    private Func<string,string> chooseZip;
    private string ChooseZip(string suggested){
        using(var picker=new SaveFileDialog { Filter="ZIP|*.zip",DefaultExt="zip",FileName=suggested })
            return picker.ShowDialog(this)==DialogResult.OK?picker.FileName:null;
    }
    internal WebWindow(string url, Action alternative)
    {
        address=url;
        chooseZip=ChooseZip;
        FormClosing+=(s,e)=>{if(downloading)e.Cancel=true;};
        if(url==null || !url.StartsWith("https://github.com/bedrock-apis/bds-docs/tree/",StringComparison.Ordinal))throw new ArgumentException("BDS URL");
        Text="GitHub · "+Strings.Get("app_title");
        StartPosition=FormStartPosition.CenterParent;
        ClientSize=new Size(980,720);
        MinimumSize=new Size(500,350);
        var bar=new Panel { Dock=DockStyle.Top,Height=42,Padding=new Padding(8,5,8,5) };
        var browser=new Button {AutoSize=true,Dock=DockStyle.Right,Text=Strings.Get("copy_target")};
        browser.Click+=(s,e)=>alternative();
        info.Text=url;
        bar.Controls.Add(info);
        bar.Controls.Add(browser);
        download.Click+=(s,e)=>SaveRules();
        bar.Controls.Add(download);
        Controls.Add(view);
        Controls.Add(bar);
        Shown+=async (s,e)=>{
            if(RuleGroup!=null){
                rules=new BdsRules(new Uri(address).Segments[4],RuleGroup);
                download.Enabled=true;
            }
            try { await Initialize(); }
            catch(Exception ex) {
                if(IsDisposed)return;
                info.Text="WebView2 · "+ex.GetBaseException().Message;
                if(view.Parent!=null) view.Visible=false;
                Controls.Add(new TextBox { Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,
                    Text=info.Text+"\r\n\r\n"+address });
            }
        };
    }

    private static string Profile(string root,bool offline){
        // The legacy profile is only opened for explicit cache cleanup.
        return Path.Combine(root,offline?"profile":"github");
    }

    private static async Task<CoreWebView2Environment> EnvironmentFor(string root,bool offline){
        string path=Profile(root,offline);
        foreach(string name in new[]{"WEBVIEW2_USER_DATA_FOLDER","WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS","WEBVIEW2_BROWSER_EXECUTABLE_FOLDER","WEBVIEW2_RELEASE_CHANNEL_PREFERENCE","WEBVIEW2_PIPE_FOR_SCRIPT_DEBUGGER"}){
            if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)))
                throw new InvalidOperationException("WebView2 · "+name);
        }
        foreach(string dir in new[]{Path.GetDirectoryName(root),root,path,Path.Combine(path,"EBWebView")}){
            if(Directory.Exists(dir) && (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("WebView2 · "+dir);
        }
        if(!configured){
            CoreWebView2Environment.SetLoaderDllFolderPath(WebAssets.Loader(root));
            configured=true;
        }
        var env=await CoreWebView2Environment.CreateAsync(null,path,
            new CoreWebView2EnvironmentOptions { AllowSingleSignOnUsingOSPrimaryAccount=false, AreBrowserExtensionsEnabled=false });
        if(!String.Equals(Path.GetFullPath(env.UserDataFolder).TrimEnd('\\'),Path.GetFullPath(path).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
            throw new IOException("WebView2 · "+path);
        return env;
    }

    internal static async Task ClearCache(IntPtr owner,string root){
        // Never enumerate or delete browser directories. Only clear app WebView caches.
        foreach(bool offline in new[]{true,false}){
            if(!Directory.Exists(Profile(root,offline)))continue;
            var env=await EnvironmentFor(root,offline);
            var controller=await env.CreateCoreWebView2ControllerAsync(owner);
            try{
                controller.IsVisible=false;
                await controller.CoreWebView2.Profile.ClearBrowsingDataAsync(
                    CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
            }finally{controller.Close();}
        }
    }

    private async Task Initialize()
    {
        var env=await EnvironmentFor(root,false);
        if(IsDisposed)return;
        await view.EnsureCoreWebView2Async(env);
        if(IsDisposed)return;
        var core=view.CoreWebView2;
        core.LaunchingExternalUriScheme+=(s,e)=>e.Cancel=true;
        core.Settings.AreHostObjectsAllowed=false;
        core.Settings.IsWebMessageEnabled=false;
        core.Settings.IsPasswordAutosaveEnabled=false;
        core.Settings.IsGeneralAutofillEnabled=false;
        core.Settings.IsScriptEnabled=false;
        core.Settings.AreDevToolsEnabled=false;
        core.Settings.AreBrowserAcceleratorKeysEnabled=false;
        core.Settings.AreDefaultContextMenusEnabled=false;
        core.Settings.AreDefaultScriptDialogsEnabled=false;
        core.PermissionRequested+=(s,e)=>{
            e.State=CoreWebView2PermissionState.Deny;
            e.SavesInProfile=false;
            e.Handled=true;
        };
        core.FrameNavigationStarting+=(s,e)=>e.Cancel=true;
        core.ClientCertificateRequested+=(s,e)=>{e.Cancel=true;e.Handled=true;};
        core.BasicAuthenticationRequested+=(s,e)=>e.Cancel=true;
        core.NewWindowRequested+=(s,e)=>e.Handled=true;
        core.NavigationStarting+=(s,e)=>{
            e.Cancel=!AllowedPage(address,e.Uri);
        };
        core.NavigationCompleted+=(s,e)=>{
            if(downloading || e.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled)return;
            info.Text=e.IsSuccess ? core.Source :
                Strings.Get("failed")+" · "+e.WebErrorStatus;
        };
        {
            core.Settings.IsStatusBarEnabled=false;
            core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested+=(s,e)=>{
                if(!AllowedRequest(address,e.Request.Uri,e.Request.Method,e.ResourceContext.ToString()))
                    e.Response=env.CreateWebResourceResponse(null,403,"Blocked","Cache-Control: no-store");
            };
            core.DownloadStarting+=(s,e)=>{
                e.Cancel=true;
                // Online downloads require the native toolbar and a chosen destination.
            };
        }
        core.Navigate(address);
    }

    private static bool AllowedPage(string home,string target){
        Uri uri;
        if(!Uri.TryCreate(target,UriKind.Absolute,out uri) || uri.Scheme!="https" ||
            uri.Host!="github.com" || !uri.IsDefaultPort || uri.UserInfo.Length!=0)return false;
        // Keep navigation on the selected version branch.
        string path=uri.AbsolutePath.TrimEnd('/');
        string root=new Uri(home).AbsolutePath.TrimEnd('/');
        return path==root && uri.Query.Length==0;
    }

    private static bool AllowedRequest(string home,string target,string method,string context){
        if(method!="GET")return false;
        if(context=="Document")return AllowedPage(home,target);
        Uri uri;
        return context=="Stylesheet" && Uri.TryCreate(target,UriKind.Absolute,out uri) &&
            uri.Scheme=="https" && uri.Host=="github.githubassets.com" && uri.IsDefaultPort &&
            uri.UserInfo.Length==0 && uri.AbsolutePath.StartsWith("/assets/",StringComparison.Ordinal) &&
            uri.AbsolutePath.EndsWith(".css",StringComparison.OrdinalIgnoreCase);
    }
}
