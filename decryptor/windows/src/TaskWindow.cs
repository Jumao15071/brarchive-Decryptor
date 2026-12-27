using System;
using System.IO;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// The main window keeps Explorer's integrity level. This window accepts no new tasks.
internal sealed class TaskWindow : Form
{
    private readonly CancellationTokenSource stop = new CancellationTokenSource();
    private readonly Label status = new Label { Dock=DockStyle.Fill, AutoEllipsis=true, UseMnemonic=false };
    private readonly Button cancel = new Button { Dock=DockStyle.Bottom, Height=36, Text=Strings.Get("cancel") };
    private bool finished;
    internal int Code = 1;

    internal TaskWindow(string[] args)
    {
        Text = Strings.Get("app_title")+" · "+Strings.Get("admin_task");
        ClientSize = new Size(600,180);
        Padding = new Padding(16);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(status);
        Controls.Add(cancel);
        cancel.Click += (s,e)=>Stop();
        FormClosing += (s,e)=>{ if(!finished){ e.Cancel=true; Stop(); } };
        Shown += async (s,e)=> {
            try { await Run(args); }
            catch(OperationCanceledException) { }
            catch(Exception error) { MessageBox.Show(this,error.Message,Strings.Get("failed"),MessageBoxButtons.OK,MessageBoxIcon.Error); }
            finally { finished=true; Close(); stop.Dispose(); }
        };
    }

    private void Stop()
    {
        cancel.Enabled=false;
        stop.Cancel();
        status.Text=Strings.Get("cancelling");
    }

    private async Task Run(string[] args)
    {
        int flags;
        if(args.Length!=5 || !int.TryParse(args[1],out flags) || flags<0 || flags>15 || (flags&12)==12)
            throw new ArgumentException(Strings.Get("invalid_source"));
        string source=Path.GetFullPath(args[2]), destination=args[3], schema=args[4];
        if(destination.Length==0) {
            string stem=Path.GetFileNameWithoutExtension(source.TrimEnd(Path.DirectorySeparatorChar));
            using(var picker=new SaveFileDialog { Title=Strings.Get("save_zip"), Filter=Strings.Get("zip_files")+"|*.zip",
                FileName=stem+"-unpacked.zip", DefaultExt="zip", AddExtension=true }) {
                if(picker.ShowDialog(this)!=DialogResult.OK) return;
                destination=picker.FileName;
            }
        }
        destination=Path.GetFullPath(destination);
        string details=source+"\r\n→ "+destination+(schema.Length==0?"":"\r\nSchema "+schema);
        if(MessageBox.Show(this,Strings.Get("admin_confirm")+"\r\n\r\n"+details,Text,
                MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK) return;
        status.Text=Strings.Get("scan_input");
        IProgress<string> progress=new Progress<string>(text=>{if(!finished && !stop.IsCancellationRequested)status.Text=text;});
        var result=await Task.Run(()=>{
            var db=schema.Length==0?null:Schemas.Load(schema);
            var batch=new Batch((flags&1)!=0,(flags&2)!=0,(flags&4)!=0,stop.Token,
                (n,total,path)=>progress.Report(n+" / "+total+"\r\n"+path),db,(flags&8)!=0);
            batch.ChooseVersion=()=>MainForm.ChooseVersionFor(this,stop.Token);
            return batch.Run(source,destination);
        });
        Code=result.Failed+result.McbSkipped==0?0:2;
        cancel.Enabled=false;
        MessageBox.Show(this,result.Summary()+"\r\n"+destination+"\r\n"+string.Join("\r\n",result.Problems),
            Strings.Get(Code==0?"done":"partial"));
    }
}
