using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("brarchive解包器")]
[assembly: AssemblyProduct("brarchive解包器")]
[assembly: AssemblyVersion(Program.Version)]
[assembly: AssemblyFileVersion(Program.Version)]
[assembly: AssemblyInformationalVersion("v" + Program.Version)]

internal static class Program
{
    internal const string Version = "1.5.3";
    internal const string Title = "brarchive解包器";

    [STAThread]
    private static int Main(string[] args)
    {
        bool cli = args.Length != 0 && args[0] == "--unpack";
        bool retry = args.Length != 0 && args[0] == Startup.RetryFlag;
        if (!cli) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
        }
        try {
            var decision = Startup.Check(Startup.IsAdministrator(), cli, retry, () =>
                MessageBox.Show(Strings.Get("admin_reason") + "\r\n\r\n" + Strings.Get("admin_action"),
                    Title + " · " + Strings.Get("admin_title"), MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Information) == DialogResult.OK,
                () => Startup.Elevate(args.Length == 1 ? args[0] : null));
            if (decision == Startup.Result.Exit) return 0;
            if (decision == Startup.Result.Denied) {
                if (cli) Console.Error.WriteLine(Strings.Get("admin_required"));
                else MessageBox.Show(Strings.Get("admin_required"), Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }
        catch (Exception ex) {
            if (cli) Console.Error.WriteLine(ex.Message);
            else MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        if (cli)
        {
            try
            {
                bool raw=false, only=false;
                string path=null;
                for(int i=3;i<args.Length;i++) {
                    if(args[i]=="--raw") raw=true;
                    else if(args[i]=="--mcb-only") only=true;
                    else if(args[i]=="--schema" && i+1<args.Length) path=args[++i];
                    else throw new ArgumentException(Strings.Get("usage",Title));
                }
                if(args.Length<3) throw new ArgumentException(Strings.Get("usage",Title));
                var db=path==null ? null : Schemas.Load(path);
                if(db!=null) Console.WriteLine(db.Summary);
                var result = new Batch(!raw, !raw, only, CancellationToken.None, null,db).Run(args[1],args[2]);
                Console.WriteLine(result.Summary());
                foreach (string problem in result.Problems) Console.Error.WriteLine(problem);
                return result.Failed + result.McbSkipped == 0 ? 0 : 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
        string initial = retry ? (args.Length == 2 ? args[1] : null) : (args.Length == 1 ? args[0] : null);
        Application.Run(new MainForm(initial));
        return 0;
    }
}

internal sealed class MainForm : Form
{
    private readonly TextBox sourceBox = new TextBox { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly TextBox status = new TextBox
    {
        ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill
    };
    private readonly CheckBox restore = new CheckBox { Text = Strings.Get("restore_mcb"), Checked = true, AutoSize = true };
    private readonly CheckBox only = new CheckBox { Text = Strings.Get("only_mcb"), AutoSize = true };
    private readonly CheckBox pretty = new CheckBox { Text = Strings.Get("format_json"), Checked = true, AutoSize = true };
    private readonly Button folder = new Button { Text = Strings.Get("choose_folder") };
    private readonly Button zip = new Button { Text = Strings.Get("choose_zip") };
    private readonly Button start = new Button { Text = Strings.Get("start_unpack"), Enabled = false };
    private readonly Button cancel = new Button { Text = Strings.Get("cancel"), Enabled = false };
    private readonly Button open = new Button { Text = Strings.Get("open_output_folder"), Enabled = false };
    private readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Fill, Maximum = 1000 };
    private CancellationTokenSource cancellation;
    private bool closeAfterWork;
    private string output;
    private Schemas database;
    private bool importing;
    private readonly Button schema = new Button { Text = Strings.Get("schema") };
    private readonly Label schemaHint = new Label { AutoSize=true, Dock=DockStyle.Fill, ForeColor=Color.FromArgb(42,70,83), Margin=new Padding(3,5,3,2) };
    private readonly Label schemaInfo = new Label { Text = Strings.Get("builtin"), AutoEllipsis = true, Dock = DockStyle.Fill, Height = 26 };
    private readonly System.Collections.Generic.Dictionary<string,string> history = new System.Collections.Generic.Dictionary<string,string>();

    internal MainForm(string initialSource)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = Strings.Get("app_title") + " · " + Strings.Get("admin_mode");
        Font = new Font("Microsoft YaHei UI", 10F);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(780, 610);
        MinimumSize = new Size(700, 550);
        AllowDrop = true;
        DragEnter += (sender, args) =>
        {
            var paths = args.Data.GetData(DataFormats.FileDrop) as string[];
            if (!importing && cancellation == null && paths != null && paths.Length == 1 && IsSource(paths[0]))
                args.Effect = DragDropEffects.Copy;
        };
        DragDrop += (sender, args) =>
        {
            var paths = args.Data.GetData(DataFormats.FileDrop) as string[];
            if (!importing && cancellation == null && paths != null && paths.Length == 1) SetSource(paths[0]);
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 8 };
        for (int row = 0; row < 8; row++)
            layout.RowStyles.Add(row == 6 ? new RowStyle(SizeType.Percent, 100F) : new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        var heading = new Label
        {
            Text = Strings.Get("app_title"), AutoSize = true, Font = new Font(Font.FontFamily, 19F, FontStyle.Bold),
            Margin = new Padding(3, 0, 3, 12)
        };
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(Bar(folder, zip), 0, 1);
        sourceBox.AccessibleName = Strings.Get("input_path");
        var sourcePanel = new TableLayoutPanel { ColumnCount=1, RowCount=2, Dock=DockStyle.Fill, AutoSize=true };
        sourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        sourcePanel.Controls.Add(sourceBox,0,0);
        var rules = new TableLayoutPanel {
            ColumnCount=2, RowCount=3, Dock=DockStyle.Fill, AutoSize=true,
            BackColor=Color.FromArgb(230,244,249), Padding=new Padding(10,8,10,8),
            Margin=new Padding(0,9,0,0)
        };
        rules.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        rules.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var title = new Label {
            Text=Strings.Get("schema_title"), AutoSize=true, ForeColor=Color.FromArgb(15,76,98),
            Font=new Font(Font,FontStyle.Bold), Margin=new Padding(3,2,3,3)
        };
        var guide=Link(Strings.Get("manual"),"");
        guide.LinkClicked += (sender,args)=>ShowDocument(Strings.Get("manual"),null);
        schemaInfo.TextAlign=ContentAlignment.MiddleLeft;
        schemaInfo.UseMnemonic=false;
        rules.Controls.Add(title,0,0);
        rules.Controls.Add(schemaInfo,0,1);
        schema.AutoSize=true;
        schema.Padding=new Padding(8,3,8,3);
        schema.Anchor=AnchorStyles.Right;
        schema.BackColor=Color.White;
        rules.Controls.Add(schema,1,0);
        rules.SetRowSpan(schema,2);
        rules.Controls.Add(schemaHint,0,2);
        rules.Controls.Add(guide,1,2);
        guide.Anchor=AnchorStyles.Right;
        rules.Resize += (sender,args) => schemaHint.MaximumSize=new Size(Math.Max(200,rules.ClientSize.Width-schema.Width-50),0);
        sourcePanel.Controls.Add(rules,0,1);
        layout.Controls.Add(sourcePanel,0,2);
        restore.CheckedChanged += (sender,args)=>UpdateSchema();
        UpdateSchema();
        schema.Click += (sender,args) => ManageSchemas();
        pretty.Margin = new Padding(3, 9, 3, 5);
        restore.Margin = pretty.Margin;
        only.Margin = pretty.Margin;
        only.CheckedChanged += (sender, args) => pretty.Enabled = !only.Checked;
        var options = Bar(restore, pretty, only);
        options.WrapContents = true;
        layout.Controls.Add(options, 0, 3);
        layout.Controls.Add(Bar(start, cancel, open), 0, 4);
        progress.Margin = new Padding(3, 6, 3, 6);
        progress.Height = 12;
        layout.Controls.Add(progress, 0, 5);
        status.AccessibleName = Strings.Get("processing_status");
        status.Text = Strings.Get("windows_intro");
        layout.Controls.Add(status, 0, 6);

        var version = new Label { Text = "Windows v" + Program.Version, AutoSize = true, Margin = new Padding(3, 4, 12, 0) };
        var upstream = Link(Strings.Get("upstream", Archive.UpstreamVersion),
            Archive.UpstreamUrl + "/tree/" + Archive.UpstreamVersion);
        var refs = new LinkLabel { Text = Strings.Get("references"), AutoSize = true, Margin = version.Margin };
        refs.LinkClicked += (sender, args) => ShowReferences();
        layout.Controls.Add(Bar(version, upstream, refs), 0, 7);

        folder.Click += (sender, args) =>
        {
            using (var dialog = new FolderBrowserDialog { Description = Strings.Get("folder_description"), ShowNewFolderButton = false })
                if (dialog.ShowDialog(this) == DialogResult.OK) SetSource(dialog.SelectedPath);
        };
        zip.Click += (sender, args) =>
        {
            using (var dialog = new OpenFileDialog { Filter = Strings.Get("input_files") + "|*.zip;*.mcpack;*.mcb;*.brarchive;*.json", CheckFileExists = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) SetSource(dialog.FileName);
        };
        start.Click += async (sender, args) => await Run();
        cancel.Click += (sender, args) => RequestCancel();
        open.Click += (sender, args) => Launch(Path.GetDirectoryName(output));
        if (initialSource != null) SetSource(initialSource);
    }

    private static FlowLayoutPanel Bar(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        foreach (Control control in controls)
        {
            var button = control as Button;
            if (button != null)
            {
                button.AutoSize = true;
                button.Padding = new Padding(8, 3, 8, 3);
            }
            panel.Controls.Add(control);
        }
        return panel;
    }

    private async void ImportSchemas(string path)
    {
        if (importing || cancellation!=null) return;
        importing=true;
        schema.Enabled=folder.Enabled=zip.Enabled=start.Enabled=false;
        schemaInfo.Text=Strings.Get("schema_busy");
        try {
            var next=await Task.Run(()=>Schemas.Load(path));
            if (IsDisposed) return;
            database=next;
            history[path]=next.Summary;
            status.Text=next.Summary+"\r\n"+path+"\r\n"+Strings.Get("schema_note");
        } catch(Exception e) {
            if(!IsDisposed) MessageBox.Show(this,e.Message,Strings.Get("failed"));
        } finally {
            importing=false;
            if(!IsDisposed) {
                UpdateSchema();
                schema.Enabled=folder.Enabled=zip.Enabled=true;
                start.Enabled=sourceBox.Text.Length>0;
            }
        }
    }

    private void ManageSchemas()
    {
        var menu=new ContextMenuStrip();
        menu.Items.Add(Strings.Get("schema_zip"),null,(sender,args)=>{
            using(var picker=new OpenFileDialog { Filter="Schema ZIP|*.zip", CheckFileExists=true })
                if(picker.ShowDialog(this)==DialogResult.OK) ImportSchemas(picker.FileName);
        });
        menu.Items.Add(Strings.Get("schema_dir"),null,(sender,args)=>{
            using(var picker=new FolderBrowserDialog { Description=Strings.Get("schema_dir"), ShowNewFolderButton=false })
                if(picker.ShowDialog(this)==DialogResult.OK) ImportSchemas(picker.SelectedPath);
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Strings.Get("builtin"),null,(sender,args)=>{
            database=null;
            UpdateSchema();
            status.Text=Strings.Get("windows_intro");
        });
        foreach(var pair in history) {
            string file=pair.Key;
            menu.Items.Add(pair.Value,null,(sender,args)=>ImportSchemas(file));
        }
        menu.Closed += (sender,args)=>BeginInvoke(new Action(menu.Dispose));
        menu.Show(schema,0,schema.Height);
    }

    private void UpdateSchema()
    {
        schemaInfo.Text=importing ? Strings.Get("schema_busy") : database==null ? Strings.Get("builtin")
            : Strings.Get("active_schema",database.version,database.count,Path.GetFileName(database.Source));
        schemaHint.Text=Strings.Get(!restore.Checked ? "schema_off" : database==null ? "schema_hint" : "schema_note");
    }

    private void ShowDocument(string title,string asset)
    {
        using(var dialog=new Form { Text=title, Font=Font, ClientSize=new Size(620,480),
            StartPosition=FormStartPosition.CenterParent, MinimizeBox=false, Padding=new Padding(14) })
        {
            var text=new RichTextBox { Dock=DockStyle.Fill, BackColor=Color.White, BorderStyle=BorderStyle.None,
                ReadOnly=true, DetectUrls=asset==null, Font=Font, WordWrap=true };
            dialog.Controls.Add(text);
            if(asset!=null) {
                using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(asset)))
                    text.Text=reader.ReadToEnd();
            } else {
                using(var bold=new Font(Font.FontFamily,12F,FontStyle.Bold)) {
                    for(int i=1;i<=4;i++) {
                        text.SelectionFont=bold;
                        text.SelectionColor=Color.FromArgb(15,76,98);
                        text.AppendText(i+"   "+Strings.Get("guide"+i)+"\n");
                        text.SelectionFont=Font;
                        text.SelectionColor=Color.FromArgb(30,46,54);
                        text.AppendText(Strings.Get("guide"+i+"_text")+"\n");
                        if(i==3) text.AppendText("https://github.com/bedrock-apis/bds-docs\n");
                        text.AppendText("\n");
                    }
                }
                text.LinkClicked+=(sender,e)=>Launch("https://github.com/bedrock-apis/bds-docs");
            }
            text.Select(0,0);
            text.ScrollToCaret();
            dialog.ShowDialog(this);
        }
    }

    private void ShowReferences()
    {
        using (var dialog = new Form { Text=Strings.Get("references"), AutoSize=true,
            AutoSizeMode=AutoSizeMode.GrowAndShrink, StartPosition=FormStartPosition.CenterParent,
            Font=Font, MinimizeBox=false, MaximizeBox=false, FormBorderStyle=FormBorderStyle.FixedDialog })
        {
            var list=new TableLayoutPanel { AutoSize=true, ColumnCount=3, RowCount=3, Padding=new Padding(16) };
            string[][] projects={
                new[]{"bedrock-crustaceans/brarchive",Archive.UpstreamVersion,"Apache-2.0","brarchive-Apache.txt"},
                new[]{"LPaicen/brarchive-extractor","v0.2.5","MIT","brarchive-extractor-MIT.txt"},
                new[]{"wisebreeze/brarchive-flutter","v2.1.0+12","Apache-2.0","flutter-Apache.txt"}
            };
            for(int i=0;i<projects.Length;i++) {
                string[] p=projects[i];
                var home=Link(p[0],"https://github.com/"+p[0]);
                var license=Link(p[2],"");
                license.LinkClicked+=(sender,args)=>ShowDocument(p[0]+" · "+p[2],p[3]);
                home.Margin=license.Margin=new Padding(6,10,12,10);
                list.Controls.Add(home,0,i);
                list.Controls.Add(new Label { Text=p[1], AutoSize=true, ForeColor=Color.DimGray, Margin=home.Margin },1,i);
                list.Controls.Add(license,2,i);
            }
            dialog.Controls.Add(list);
            dialog.ShowDialog(this);
        }
    }

    private LinkLabel Link(string label, string url)
    {
        var link = new LinkLabel { Text = label, AutoSize = true, Margin = new Padding(3, 4, 12, 0) };
        if (!string.IsNullOrEmpty(url)) link.LinkClicked += (sender, args) => Launch(url);
        return link;
    }

    private void Launch(string path)
    {
        try
        {
            // Use the registered handler. Do not execute a URL through a command interpreter.
            using (Process child = Process.Start(new ProcessStartInfo(path) {
                UseShellExecute = true, Verb = "open", WorkingDirectory = Environment.SystemDirectory,
                ErrorDialog = false
            })) { }
        }
        catch (Exception ex)
        {
            var win32 = ex as System.ComponentModel.Win32Exception;
            string reason = ex.Message + (win32 == null ? "" : " (Win32 " + win32.NativeErrorCode + ")");
            using (var dialog = new Form { Text = Strings.Get("failed"), Font = Font,
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false,
                MaximizeBox = false, ClientSize = new Size(540, 170), Padding = new Padding(12) })
            {
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var address = new TextBox { ReadOnly = true, Text = path, Dock = DockStyle.Fill };
                var copy = new Button { AutoSize = true, Text = Strings.Get("copy_target") };
                copy.Click += (sender,args) => {
                    try { Clipboard.SetText(path); dialog.Close(); }
                    catch (System.Runtime.InteropServices.ExternalException) { address.Focus(); address.SelectAll(); }
                };
                layout.Controls.Add(new TextBox { BorderStyle=BorderStyle.None, ReadOnly=true, Multiline=true,
                    Dock=DockStyle.Fill, ScrollBars=ScrollBars.Vertical, Text=reason },0,0);
                layout.Controls.Add(address,0,1);
                layout.Controls.Add(copy,0,2);
                dialog.Controls.Add(layout);
                dialog.ShowDialog(Form.ActiveForm ?? this);
            }
        }
    }

    private static bool IsSource(string path)
    {
        return Directory.Exists(path) || ((Batch.IsContainer(path) || Batch.IsSingle(path)) && File.Exists(path));
    }

    private void SetSource(string path)
    {
        if (!IsSource(path)) return;
        sourceBox.Text = Path.GetFullPath(path);
        start.Enabled = true;
        start.Focus();
    }

    private async Task Run()
    {
        string source = sourceBox.Text.TrimEnd(Path.DirectorySeparatorChar);
        if (source.Length == 2 && source[1] == ':') source += Path.DirectorySeparatorChar;
        bool isFolder = Directory.Exists(source);
        string parent = Path.GetDirectoryName(source) ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string stem = isFolder ? Path.GetFileName(source) : Path.GetFileNameWithoutExtension(source);
        if (string.IsNullOrEmpty(stem)) stem = "data";
        string suggested = stem + "-unpacked";
        for (int suffix = 2; File.Exists(Path.Combine(parent, suggested + ".zip")); suffix++)
            suggested = stem + "-unpacked-" + suffix;
        string destination;
        using (var dialog = new SaveFileDialog
        {
            Title = Strings.Get("save_zip"), Filter = Strings.Get("zip_files") + "|*.zip", DefaultExt = "zip",
            AddExtension = true, FileName = suggested + ".zip", InitialDirectory = parent
        })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            destination = dialog.FileName;
        }

        output = null;
        progress.Value = 0;
        status.Text = Strings.Get("scan_input");
        bool format = pretty.Checked, decode = restore.Checked, filter = only.Checked;
        using (var current = new CancellationTokenSource())
        {
            cancellation = current;
            SetBusy(true);
            var updates = new Progress<Tuple<int, int, string>>(update =>
            {
                if (cancellation != current || current.IsCancellationRequested) return;
                progress.Value = (int)(1000L * update.Item1 / update.Item2);
                status.Text = string.Format("{0} {1:N0} / {2:N0}\r\n{3}", Strings.Get("processing"), update.Item1, update.Item2, update.Item3);
            });
            try
            {
                var result = await Task.Run(() => new Batch(format, decode, filter, current.Token,
                    (done, total, path) => ((IProgress<Tuple<int, int, string>>)updates).Report(Tuple.Create(done, total, path)), database)
                    .Run(source, destination));
                output = destination;
                progress.Value = 1000;
                string heading = result.Failed + result.McbSkipped == 0 ? Strings.Get("done") : Strings.Get("partial");
                status.Text = heading + "\r\n" + result.Summary().Replace("\n", "\r\n") + "\r\n" + output;
                foreach (string problem in result.Problems) status.AppendText("\r\n" + problem);
            }
            catch (OperationCanceledException) { status.Text = Strings.Get("cancelled"); }
            catch (Exception ex) { status.Text = Strings.Get("failed") + "\r\n" + ex.Message.Replace("\n", "\r\n"); }
            finally
            {
                cancellation = null;
                SetBusy(false);
            }
        }
        if (closeAfterWork) Close();
    }

    private void SetBusy(bool busy)
    {
        schema.Enabled = folder.Enabled = zip.Enabled = start.Enabled = only.Enabled = restore.Enabled = !busy;
        pretty.Enabled = !busy && !only.Checked;
        cancel.Enabled = busy;
        open.Enabled = !busy && output != null;
    }

    private void RequestCancel()
    {
        if (cancellation == null) return;
        cancellation.Cancel();
        cancel.Enabled = false;
        status.Text = Strings.Get("cancelling");
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (cancellation != null)
        {
            e.Cancel = true;
            closeAfterWork = true;
            RequestCancel();
        }
        base.OnFormClosing(e);
    }
}
