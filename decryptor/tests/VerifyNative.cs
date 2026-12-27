using System;
using System.IO;
using System.Reflection;
using System.IO.Compression;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
class VerifyNative {
    const BindingFlags S=BindingFlags.Static|BindingFlags.NonPublic;
    const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic;
    static Type engine,window;
    static string root;
    static int exit=1;
    [STAThread] static int Main(string[] args){
        var a=Assembly.Load(File.ReadAllBytes(args[0]));
        a.GetType("WebAssets").GetMethod("Register",S).Invoke(null,null);
        engine=a.GetType("NativeEngine");window=a.GetType("AdvancedWindow");
        root=Path.GetFullPath(args[2]);Directory.CreateDirectory(root);
        if(args.Length>3 && args[3]=="ui"){
            using(var f=(Form)Activator.CreateInstance(window,I,null,new object[0],null)){
                f.Shown+=async(s,e)=>{
                    try{
                        window.GetField("files",I).SetValue(f,new[]{args[1]});
                        var pick=(ComboBox)window.GetField("version",I).GetValue(f);
                        pick.SelectedIndex=pick.FindStringExact("1.27.0-preview");
                        await Task.Delay(300);
                        Capture(f,"native");
                        await (Task)window.GetMethod("Run",I).Invoke(f,null);
                        await Task.Delay(300);
                        Capture(f,"result");
                        string log=((TextBox)window.GetField("log",I).GetValue(f)).Text;
                        if(!log.Contains("失败 0")||!((Button)window.GetField("admin",I).GetValue(f)).Enabled)throw new IOException(log);
                        Console.WriteLine("PASS native UI");exit=0;
                    }catch(Exception err){Console.WriteLine(err.GetBaseException());}
                    f.Close();
                };
                Application.Run(f);
            }
        }else{
            var thread=new Thread(()=>{
                try{
                    object result=engine.GetMethod("Process",S).Invoke(null,new object[]{new[]{args[1]},null,
                         args.Length>3?args[3]:"1.27.0-preview",args.Length>4?args[4]:null,null,"--report --list-all --indent-size 2","coexist",""});
                    string report=(string)result.GetType().GetField("Report",I).GetValue(result);
                    Console.WriteLine(report.Substring(0,Math.Min(170,report.Length)));
                    byte[] data=(byte[])result.GetType().GetField("Zip",I).GetValue(result);
                    using(var z=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
                        using(var reader=new StreamReader(z.GetEntry("cameras/death.json").Open()))
                            if(!reader.ReadToEnd().Contains("minecraft:death_camera"))throw new IOException("death");
                        if(z.GetEntry("cameras/.brarchive-report.json")==null)throw new IOException("report");
                    }
                    var tree=Directory.CreateDirectory(Path.Combine(root,"input")).FullName;
                    File.Copy(args[1],Path.Combine(tree,"cameras.brarchive"),true);
                    var folder=engine.GetMethod("Process",S).Invoke(null,new object[]{new string[0],tree,"1.27.0-preview",null,null,"--in-place --mcb-only","coexist",""});
                    File.WriteAllBytes(Path.Combine(root,"full.zip"),(byte[])folder.GetType().GetField("Zip",I).GetValue(folder));
                    File.WriteAllBytes(Path.Combine(root,"changes.zip"),(byte[])folder.GetType().GetField("Changes",I).GetValue(folder));
                    Console.WriteLine("PASS native QuickJS, death.json, report and changes");exit=0;
                }catch(Exception e){Console.WriteLine(e.GetBaseException());}
            },8<<20);
            thread.Start();thread.Join();
        }
        return exit;
    }
    static void Capture(Form f,string name){
        using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(Path.Combine(root,name+".png"));}
    }
}
