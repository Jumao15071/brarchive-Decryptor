using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;
internal static class VerifyRules {
    const BindingFlags Methods=BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    [STAThread] static int Main(string[] args) {
        try {
            var a=Assembly.Load(File.ReadAllBytes(args[0]));
            var rules=a.GetType("BdsRules");
            var schema=a.GetType("Schemas");
            var list=(Array)rules.GetMethod("Read",Methods).Invoke(null,null);
            if(list.Length!=10)throw new Exception("incomplete");
            var dir=Directory.CreateDirectory(args[1]).FullName;
            foreach(var item in list) {
                var key=(string)rules.GetField("Key",Methods).GetValue(item);
                var build=(string)rules.GetField("Build",Methods).GetValue(item);
                var url=(string)rules.GetField("Url",Methods).GetValue(item);
                if(url==null)throw new Exception(key);
                bool network=args.Length>2&&args[2]=="online";
                string path=Path.Combine(dir,(string)rules.GetMethod("FileName",Methods).Invoke(item,new object[]{network}));
                var task=(System.Threading.Tasks.Task)rules.GetMethod("Save",Methods).Invoke(item,new object[]{path,network});
                task.GetAwaiter().GetResult();
                var db=schema.GetMethod("Load",Methods).Invoke(null,new object[]{path});
                var builtin=schema.GetMethod("Builtin",Methods).Invoke(null,new object[]{key});
                var count=schema.GetField("count",Methods);
                if(!network && !count.GetValue(db).Equals(count.GetValue(builtin)))throw new Exception(key);
                Console.WriteLine("PASS "+key+" "+build+" "+count.GetValue(db));
            }
            if(args.Length>2&&args[2]=="preview"){
                var type=a.GetType("MainForm");
                using(var window=(Form)Activator.CreateInstance(type,Methods,null,new object[]{null},null)){
                    ((TextBox)type.GetField("sourceBox",Methods).GetValue(window)).Text="bedrock-server-1.26.70.3.zip";
                    var timer=new System.Windows.Forms.Timer(){Interval=500};
                    bool ok=false;
                    timer.Tick+=(s,e)=>{
                        timer.Stop();
                        var form=Application.OpenForms.Cast<Form>().First(f=>f!=window);
                        var body=form.Controls[0].Controls[0];
                        var combo=body.Controls.OfType<FlowLayoutPanel>().SelectMany(p=>p.Controls.OfType<ComboBox>()).Single();
                        ok=combo.Text.Contains("1.26.70.3");
                        using(var image=new Bitmap(form.Width,form.Height)){
                            form.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));
                            image.Save(Path.Combine(dir,"guide.png"));
                        }
                        form.Close();
                    };
                    timer.Start();
                    type.GetMethod("ShowGuide",Methods).Invoke(window,null);
                    if(!ok)throw new Exception("filename detection");
                    var check=new System.Windows.Forms.Timer(){Interval=500};
                    check.Tick+=(s,e)=>{
                        check.Stop();
                        var form=Application.OpenForms.Cast<Form>().First(f=>f!=window);
                        var version=form.Controls.OfType<TextBox>().Single();
                        ok=version.Text=="1.27.10" && !form.Controls.OfType<CheckBox>().Single().Checked;
                        using(var image=new Bitmap(form.Width,form.Height)){
                            form.DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));
                            image.Save(Path.Combine(dir,"online.png"));
                        }
                        form.Close();
                    };
                    check.Start();
                    type.GetMethod("Online",Methods).Invoke(window,new object[]{"1.27.10",null});
                    if(!ok)throw new Exception("online input");
                }
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.GetBaseException().Message);return 1;}
    }
}
