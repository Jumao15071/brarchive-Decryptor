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
    internal const string Version = "1.2.0";
    internal const string Title = "brarchive解包器";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0 && args[0] == "--unpack")
        {
            if (args.Length < 3 || args.Length > 4 || (args.Length == 4 && args[3] != "--raw"))
            {
                Console.Error.WriteLine(Strings.Get("usage", Title + "-v" + Version + ".exe"));
                return 1;
            }
            try
            {
                var result = new Batch(args.Length == 3, CancellationToken.None, null).Run(args[1], args[2]);
                Console.WriteLine(result.Summary());
                foreach (string problem in result.Problems) Console.Error.WriteLine(problem);
                return result.Failed == 0 ? 0 : 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm(args.Length == 1 ? args[0] : null));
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

    internal MainForm(string initialSource)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = Strings.Get("app_title");
        Font = new Font("Microsoft YaHei UI", 10F);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(680, 420);
        MinimumSize = new Size(650, 400);
        AllowDrop = true;
        DragEnter += (sender, args) =>
        {
            var paths = args.Data.GetData(DataFormats.FileDrop) as string[];
            if (cancellation == null && paths != null && paths.Length == 1 && IsSource(paths[0]))
                args.Effect = DragDropEffects.Copy;
        };
        DragDrop += (sender, args) =>
        {
            var paths = args.Data.GetData(DataFormats.FileDrop) as string[];
            if (cancellation == null && paths != null && paths.Length == 1) SetSource(paths[0]);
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
        layout.Controls.Add(sourceBox, 0, 2);
        pretty.Margin = new Padding(3, 9, 3, 5);
        layout.Controls.Add(pretty, 0, 3);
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
        layout.Controls.Add(Bar(version, upstream, Link(Strings.Get("project"), Archive.UpstreamUrl)), 0, 7);

        folder.Click += (sender, args) =>
        {
            using (var dialog = new FolderBrowserDialog { Description = Strings.Get("folder_description"), ShowNewFolderButton = false })
                if (dialog.ShowDialog(this) == DialogResult.OK) SetSource(dialog.SelectedPath);
        };
        zip.Click += (sender, args) =>
        {
            using (var dialog = new OpenFileDialog { Filter = Strings.Get("zip_files") + "|*.zip", CheckFileExists = true })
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

    private LinkLabel Link(string label, string url)
    {
        var link = new LinkLabel { Text = label, AutoSize = true, Margin = new Padding(3, 4, 12, 0) };
        link.LinkClicked += (sender, args) => Launch(url);
        return link;
    }

    private void Launch(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Strings.Get("app_title")); }
    }

    private static bool IsSource(string path)
    {
        return Directory.Exists(path) || (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && File.Exists(path));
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
        bool format = pretty.Checked;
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
                var result = await Task.Run(() => new Batch(format, current.Token,
                    (done, total, path) => ((IProgress<Tuple<int, int, string>>)updates).Report(Tuple.Create(done, total, path)))
                    .Run(source, destination));
                output = destination;
                progress.Value = 1000;
                string heading = result.Failed == 0 ? Strings.Get("done") : Strings.Get("partial");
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
        folder.Enabled = zip.Enabled = start.Enabled = pretty.Enabled = !busy;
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
