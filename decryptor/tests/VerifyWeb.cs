using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.IO.Compression;
class VerifyWeb {
    const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic;
    const BindingFlags S=BindingFlags.Static|BindingFlags.NonPublic;
    static object Value(object o,string name){return o.GetType().GetProperty(name).GetValue(o,null);}
    static void Check(bool ok,string msg){if(!ok)throw new IOException(msg);}
    static async Task<string> Script(object core,string script){
        return await (Task<string>)core.GetType().GetMethod("ExecuteScriptAsync").Invoke(core,new object[]{script});
    }
    [STAThread] static int Main(string[] args) {
        var a=Assembly.Load(File.ReadAllBytes(args[0]));
        a.GetType("WebAssets").GetMethod("Register",S).Invoke(null,null);
        var type=a.GetType("WebWindow");
        string url="https://github.com/bedrock-apis/bds-docs/tree/stable-1.26.70";
        string destination=Path.GetFullPath(args[1]);
        if(File.Exists(destination))throw new IOException(destination);
        string root=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(destination),"test-"+Guid.NewGuid().ToString("N"))).FullName;
        var gate=type.GetMethod("AllowedRequest",S);
        Func<string,string,string,bool> allow=(uri,method,kind)=>(bool)gate.Invoke(null,new object[]{url,uri,method,kind});
        Check(allow(url,"GET","Document")&&allow("https://github.githubassets.com/assets/style.css","GET","Stylesheet"),"required requests");
        foreach(var deny in new[]{"https://example.com/","https://github.com/login","file:///test","http://github.com/","https://github.com:123/","mailto:test@example.com"})
            Check(!allow(deny,"GET","Document"),deny);
        Check(!allow(url,"POST","Document")&&!allow(url,"GET","Script")&&!allow("https://example.com/style.css","GET","Stylesheet"),"subresources");
        Console.WriteLine("PASS network policy");
        bool fallback=false;
        int code=1;
        using(var form=(Form)Activator.CreateInstance(type,I,null,new object[]{url,(Action)(()=>fallback=true)},null)){
            type.GetField("root",I).SetValue(form,root);
            type.GetField("RuleGroup",I).SetValue(form,"1.26.70");
            type.GetField("chooseZip",I).SetValue(form,(Func<string,string>)(name=>destination));
            form.ShowInTaskbar=false;form.Opacity=0;
            form.Shown+=async(s,e)=>{
                var info=(Label)type.GetField("info",I).GetValue(form);
                try {
                    object view=type.GetField("view",I).GetValue(form),core=null;
                    for(int i=0;i<140;i++){
                        await Task.Delay(200);
                        core=Value(view,"CoreWebView2");
                        if(core!=null&&(await Script(core,"document.title")).Contains("bds-docs"))break;
                    }
                    Check(core!=null&&(await Script(core,"document.title")).Contains("bds-docs"),info.Text);
                    var settings=Value(core,"Settings");
                    foreach(string property in new[]{"IsScriptEnabled","AreHostObjectsAllowed","IsWebMessageEnabled","AreDevToolsEnabled","IsPasswordAutosaveEnabled","IsGeneralAutofillEnabled","AreDefaultContextMenusEnabled"})
                        Check(!(bool)Value(settings,property),property);
                    Check(!fallback && (string)Value(core,"Source")==url,"WebView source");
                    Console.WriteLine("PASS GitHub, script off, no native bridge or external launch");
                    ((Button)type.GetField("download",I).GetValue(form)).PerformClick();
                    for(int i=0;i<300&&(bool)type.GetField("downloading",I).GetValue(form);i++)await Task.Delay(200);
                    Check(File.Exists(destination),info.Text);
                    using(var file=File.OpenRead(destination))
                    using(var zip=new ZipArchive(file,ZipArchiveMode.Read))
                        Check(zip.GetEntry("bds-docs-stable-1.26.70/exist.json")!=null,"wrong zip");
                    Console.WriteLine("PASS "+info.Text);
                    var marker=Path.Combine(root,"advanced-config.json");
                    File.WriteAllText(marker,"keep");
                    Directory.CreateDirectory(Path.Combine(root,"profile"));
                    await Script(core,"localStorage.setItem('test','kept');caches.open('cachecheck');void 0");
                    await Task.Delay(300);
                    await Script(core,"caches.has('cachecheck').then(v=>globalThis.before=v);void 0");
                    await Task.Delay(300);
                    Check(await Script(core,"globalThis.before")=="true","test cache creation");
                    await (Task)type.GetMethod("ClearCache",S).Invoke(null,new object[]{form.Handle,root});
                    await Script(core,"caches.has('cachecheck').then(v=>globalThis.after=v);void 0");
                    await Task.Delay(300);
                    Check(await Script(core,"globalThis.after")=="false","cache cleanup");
                    Check(await Script(core,"localStorage.getItem('test')")=="\"kept\""&&File.ReadAllText(marker)=="keep"&&File.Exists(destination),"retained data");
                    Console.WriteLine("PASS isolated cache removed, localStorage, config and ZIP retained");
                    code=0;
                }catch(Exception ex){Console.WriteLine("FAILED "+info.Text+" "+ex.GetBaseException());}
                finally{form.Close();}
            };
            Application.Run(form);
        }
        return code;
    }
}
