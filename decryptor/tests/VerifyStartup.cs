using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

internal static class VerifyStartup
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Expect(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static DragDropEffects Raise(Control target, string action, string[] paths, DragDropEffects allowed)
    {
        var data = new DataObject(DataFormats.FileDrop, paths);
        var e = new DragEventArgs(data, 0, 0, 0, allowed, DragDropEffects.None);
        typeof(Control).GetMethod(action, Instance).Invoke(target, new object[]{e});
        return e.Effect;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try { Verify(args); return 0; }
        catch(Exception ex) {
            for(;ex!=null;ex=ex.InnerException) Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message);
            return 1;
        }
    }

    static void Verify(string[] args)
    {
        var assembly = Assembly.Load(File.ReadAllBytes(args[0]));
        var type = assembly.GetType("MainForm", true);
        var input = assembly.GetType("Startup").GetMethod("Input", BindingFlags.Static | BindingFlags.NonPublic);
        string folder = Path.Combine(Path.GetTempPath(), "拖放 测试 " + Guid.NewGuid().ToString("N"));
        var request=assembly.GetType("Startup").GetMethod("Request",BindingFlags.Static|BindingFlags.NonPublic);
        var info=(System.Diagnostics.ProcessStartInfo)request.Invoke(null,new object[]{folder,"","builtin:1.26.70",7});
        Expect(info.UseShellExecute && info.Verb=="runas" &&
            info.Arguments=="--one-task 7 \""+folder+"\" \"\" \"builtin:1.26.70\"","single-task admin request");
        Directory.CreateDirectory(folder);
        string zip = Path.Combine(folder, "资源 测试.ZIP");
        File.WriteAllBytes(zip, new byte[0]);
        try {
            foreach (string initial in new[]{folder,zip}) {
                object source = input.Invoke(null, new object[]{new[]{initial}});
                using (var form=(Form)Activator.CreateInstance(type,Instance,null,new[]{source},null)) {
                    var path=(TextBox)type.GetField("sourceBox",Instance).GetValue(form);
                    var status=(TextBox)type.GetField("status",Instance).GetValue(form);
                    var selection=(Label)type.GetField("selection",Instance).GetValue(form);
                    var start=(Button)type.GetField("start",Instance).GetValue(form);
                    Expect(path.Text==initial && start.Enabled,"Explorer startup argument");
                    int revision=1;
                    foreach (Control target in new Control[]{form,path.Parent,path,status,selection}) {
                        Expect(target.AllowDrop && target.Handle!=IntPtr.Zero,"drop target");
                        string next=path.Text==folder ? zip : folder;
                        foreach (var action in new[]{"OnDragEnter","OnDragDrop"})
                            Expect(Raise(target,action,new[]{next},DragDropEffects.Copy|DragDropEffects.Move)==DragDropEffects.Copy,action);
                        Expect(path.Text==next && start.Enabled,"input not updated");
                        Expect(selection.Text.Contains("#"+(++revision)) && selection.Text.Contains(Path.GetFileName(next))
                            && status.Text.Contains(next) && status.Text.Contains("#"+revision),"drop feedback");
                        if(args.Length>1 && initial==folder && revision==6){
                            if(args.Length>2)Raise(path,"OnDragDrop",new[]{args[2]},DragDropEffects.Copy);
                            form.ShowInTaskbar=false;
                            form.Opacity=0;
                            form.Show();
                            Application.DoEvents();
                            form.PerformLayout();
                            using(var image=new System.Drawing.Bitmap(form.Width,form.Height)){
                                form.DrawToBitmap(image,new System.Drawing.Rectangle(0,0,form.Width,form.Height));
                                image.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);
                            }
                        }
                    }
                    Expect(Raise(path,"OnDragEnter",new[]{folder,zip},DragDropEffects.Copy)==DragDropEffects.None,"multiple items");
                    Expect(Raise(path,"OnDragEnter",new[]{zip},DragDropEffects.Move)==DragDropEffects.None,"move only");
                    type.GetField("importing",Instance).SetValue(form,true);
                    Expect(Raise(path,"OnDragDrop",new[]{zip},DragDropEffects.Copy)==DragDropEffects.None,"busy");
                }
            }
            Console.Error.WriteLine("PASS EXE startup paths and WinForms drops on form, panel, input and status");
        } finally {
            File.Delete(zip);
            Directory.Delete(folder);
        }
    }
}
