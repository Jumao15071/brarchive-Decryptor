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
    internal const string Version = "1.8.0";
    internal const string Title = "brarchive解包器";

    [STAThread]
    private static int Main(string[] args)
    {
        bool cli = args.Length != 0 && args[0] == "--unpack";
        if (!cli) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
        }
        if (cli)
        {
            try
            {
                bool raw=false, only=false, jsonOnly=false, pretty=true;
                string path=null;
                for(int i=3;i<args.Length;i++) {
                    if(args[i]=="--raw") raw=true;
                    else if(args[i]=="--mcb-only") only=true;
                    else if(args[i]=="--json-only") jsonOnly=true;
                    else if(args[i]=="--json-format" && i+1<args.Length) {
                        string mode = args[++i];
                        if(mode!="pretty" && mode!="compact") throw new ArgumentException(Strings.Get("usage",Title));
                        pretty = mode=="pretty";
                    }
                    else if(args[i]=="--schema" && i+1<args.Length) path=args[++i];
                    else throw new ArgumentException(Strings.Get("usage",Title));
                }
                if(args.Length<3 || (only && jsonOnly)) throw new ArgumentException(Strings.Get("usage",Title));
                var db=path==null ? null : Schemas.Load(path);
                if(db!=null) Console.WriteLine(db.Summary);
                var result = new Batch(!raw && pretty, !raw, only, CancellationToken.None, null,db,jsonOnly).Run(args[1],args[2]);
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
        if(args.Length>0 && args[0]=="--save-result")return AdvancedSave.Run(args);
        if (args.Length > 0 && args[0]=="--one-task") {
            using(var task=new TaskWindow(args)) { Application.Run(task); return task.Code; }
        }
        WebAssets.Register();
        Application.Run(new MainForm(Startup.Input(args)));
        return 0;
    }
}

internal sealed class MainForm : Form
{
    private readonly Label selection = new Label { Dock=DockStyle.Fill, Height=37, AutoEllipsis=true,
        TextAlign=ContentAlignment.MiddleLeft, Padding=new Padding(10,0,10,0), UseMnemonic=false,
        BackColor=Color.FromArgb(229,241,248), ForeColor=Color.FromArgb(21,75,107), Text=Strings.Get("drop_here") };
    private int inputNumber;
    private readonly TextBox sourceBox = new TextBox { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly TextBox status = new TextBox
    {
        ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill
    };
    private readonly CheckBox restore = new CheckBox { Text = Strings.Get("restore_mcb"), Checked = true, AutoSize = true };
    private readonly CheckBox only = new CheckBox { Text = Strings.Get("only_mcb"), AutoSize = true };
    private readonly CheckBox jsonOnly = new CheckBox { Text = Strings.Get("json_only"), AutoSize = true };
    private readonly CheckBox pretty = new CheckBox { Text = Strings.Get("format_json"), Checked = true, AutoSize = true };
    private readonly Button folder = new Button { Text = Strings.Get("choose_folder") };
    private readonly Button zip = new Button { Text = Strings.Get("choose_zip") };
    private readonly Button admin = new Button { Text=Strings.Get("admin_task"), Enabled=false, Visible=!Startup.IsAdmin() };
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
        Text = Strings.Get("app_title");
        Font = new Font("Microsoft YaHei UI", 10F);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(830, 675);
        MinimumSize = new Size(740, 610);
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
        var advanced = new Button { Text = Strings.Get("advanced") };
        advanced.Click += (sender,args) => {using(var dialog=new AdvancedWindow())dialog.ShowDialog(this);};
        var inputs = Bar(folder, zip, advanced);
        inputs.WrapContents=true;
        layout.Controls.Add(inputs, 0, 1);
        sourceBox.AccessibleName = Strings.Get("input_path");
        selection.Font=new Font(Font,FontStyle.Bold);
        var sourcePanel = new TableLayoutPanel { ColumnCount=1, RowCount=3, Dock=DockStyle.Fill, AutoSize=true };
        sourcePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        sourcePanel.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        sourcePanel.Controls.Add(selection,0,0);
        sourcePanel.Controls.Add(sourceBox,0,1);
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
        sourcePanel.Controls.Add(rules,0,2);
        layout.Controls.Add(sourcePanel,0,2);
        restore.CheckedChanged += (sender,args)=>UpdateSchema();
        UpdateSchema();
        schema.Click += (sender,args) => ManageSchemas();
        pretty.Margin = new Padding(3, 9, 3, 5);
        restore.Margin = pretty.Margin;
        only.Margin = pretty.Margin;
        jsonOnly.Margin = pretty.Margin;
        only.CheckedChanged += (sender,args) => { if (only.Checked) jsonOnly.Checked = false; };
        jsonOnly.CheckedChanged += (sender,args) => { if (jsonOnly.Checked) only.Checked = false; };
        var options = Bar(restore, pretty, only, jsonOnly);
        options.WrapContents = true;
        layout.Controls.Add(options, 0, 3);
        var actions=Bar(start, admin, cancel, open);
        actions.WrapContents=true;
        layout.Controls.Add(actions, 0, 4);
        admin.Click+=(sender,args)=>StartTask("",null);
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
        var cache=Link(Strings.Get("clear_web_cache"),"");
        cache.LinkClicked+=async(s,e)=>{
            if(MessageBox.Show(this,Strings.Get("cache_confirm"),cache.Text,MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            cache.Enabled=false;
            try {
                await WebWindow.ClearCache(Handle,WebAssets.Storage());
                if(!IsDisposed)MessageBox.Show(this,Strings.Get("cache_done"),cache.Text);
            }catch(Exception ex){if(!IsDisposed)MessageBox.Show(this,ex.GetBaseException().Message,cache.Text);}
            finally{if(!IsDisposed)cache.Enabled=true;}
        };
        var footer=Bar(version, upstream, refs, cache);
        footer.WrapContents=true;
        layout.Controls.Add(footer, 0, 7);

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
        open.Click += (sender, args) => OpenFolder(Path.GetDirectoryName(output));
        EnableFileDrop(this);
        if (initialSource != null) SetSource(initialSource,true);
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

    private async void ImportSchemas(string path,string onlineKey=null)
    {
        if (importing || cancellation!=null) return;
        importing=true;
        schema.Enabled=folder.Enabled=zip.Enabled=admin.Enabled=start.Enabled=false;
        schemaInfo.Text=Strings.Get("schema_busy");
        try {
            var next=await Task.Run(()=>onlineKey==null?Schemas.Load(path):OnlineRules.Install(path,OnlineRules.Root,onlineKey));
            if (IsDisposed) return;
            database=next;
            if(onlineKey!=null)restore.Checked=true;
            if (onlineKey==null && !next.Bundled && !Array.Exists(OnlineRules.Cached(),p=>p==path)) history[path]=next.Summary;
            status.Text=next.Summary+"\r\n"+path+"\r\n"+Strings.Get(next.Bundled ? "schema_hint" : "schema_note");
        } catch(Exception e) {
            if(!IsDisposed) MessageBox.Show(this,e.Message,Strings.Get("failed"));
        } finally {
            importing=false;
            if(!IsDisposed) {
                UpdateSchema();
                schema.Enabled=folder.Enabled=zip.Enabled=true;
                admin.Enabled=start.Enabled=sourceBox.Text.Length>0;
            }
        }
    }

    internal static string ChooseVersionFor(Form owner, CancellationToken token)
    {
        return (string)owner.Invoke(new Func<string>(() => {
            if (token.IsCancellationRequested) return null;
            using (var dialog=new Form { Text=Strings.Get("schema_title"), ClientSize=new Size(440,160),
                StartPosition=FormStartPosition.CenterParent, FormBorderStyle=FormBorderStyle.FixedDialog,
                MinimizeBox=false, MaximizeBox=false, AutoScaleMode=AutoScaleMode.Font }) {
                var list=new ComboBox { Left=16,Top=72,Width=408,DropDownStyle=ComboBoxStyle.DropDownList };
                list.Items.AddRange(Schemas.Versions);
                var ok=new Button { Left=324,Top=112,Width=100,Height=32,Text="OK",Enabled=false,DialogResult=DialogResult.OK };
                list.SelectedIndexChanged+=(s,e)=>ok.Enabled=list.SelectedIndex>=0;
                dialog.Controls.Add(new Label {Left=16,Top=12,Width=408,Height=58,Text=Strings.Get("choose_version")});
                dialog.Controls.Add(list);
                dialog.Controls.Add(ok);
                dialog.AcceptButton=ok;
                return dialog.ShowDialog(owner)==DialogResult.OK ? (string)list.SelectedItem : null;
            }
        }));
    }

    private void Online(string suggested,Form guide)
    {
        if(importing || cancellation!=null)return;
        using(var dialog=new Form{ Text=Strings.Get("online"),ClientSize=new Size(520,320),Font=Font,
            FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,MaximizeBox=false,MinimizeBox=false }){
            var input=new TextBox{Left=18,Top=63,Width=235,MaxLength=30,Text=(suggested??"").Replace("-preview","")};
            var preview=new CheckBox{Left=270,Top=60,Width=238,Height=32,Text=Strings.Get("online_preview"),
                Checked=suggested!=null && suggested.EndsWith("-preview")};
            var note=new Label{Left=18,Top=235,Width=486,Height=85,UseMnemonic=false,ForeColor=Color.FromArgb(21,83,103)};
            var go=new Button{Left=18,Top=101,Width=480,Height=36,Text=Strings.Get("win_open")};
            var help=new Label{Left=18,Top=144,Width=484,Height=46,Text=Strings.Get("win_steps")};
            var pick=new Button{Left=18,Top=192,Width=480,Height=36,Text=Strings.Get("online_import")};
            dialog.Controls.Add(new Label{Left=18,Top=14,Width=490,Height=46,Text=Strings.Get("online_prompt")+Environment.NewLine+Strings.Get("online_examples")});
            dialog.Controls.AddRange(new Control[]{input,preview,go,help,pick,note});
            dialog.AcceptButton=go;
            dialog.FormClosing+=(s,e)=>{if(!go.Enabled)e.Cancel=true;};
            pick.Click+=(s,e)=>{
                string group=Schemas.Group(input.Text);
                if(group==null){note.Text=Strings.Get("online_bad");input.Focus();return;}
                using(var picker=new OpenFileDialog{Filter="BDS ZIP|*.zip",CheckFileExists=true}){
                    if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
                    string key=group+(preview.Checked?"-preview":"");
                    dialog.Close();
                    if(guide!=null)guide.Close();
                    ImportSchemas(picker.FileName,key);
                }
            };
            go.Click+=async(s,e)=>{
                string version=input.Text;
                bool test=preview.Checked;
                if(Schemas.Group(version)==null){note.Text=Strings.Get("online_bad");input.Focus();input.SelectAll();return;}
                go.Enabled=input.Enabled=preview.Enabled=pick.Enabled=false;
                note.Text=Strings.Get("online_busy");
                try{
                    string page=await Task.Run(()=>OnlineRules.Page(version,test));
                    note.Text=page;
                    ShowPage(page,()=>CopyLink(page),Schemas.Group(version));
                }catch(Exception error){note.Text=error.GetBaseException().Message;}
                finally{go.Enabled=input.Enabled=preview.Enabled=pick.Enabled=true;}
            };
            dialog.ShowDialog(guide??this);
        }
    }

    private string SuggestedVersion()
    {
        return Schemas.Detect(Path.GetFileName(sourceBox.Text.TrimEnd(Path.DirectorySeparatorChar)),new string[0],true);
    }

    private void ManageSchemas()
    {
        var menu=new ContextMenuStrip();
        menu.Items.Add(Strings.Get("online")+"…",null,(sender,args)=>Online(SuggestedVersion(),null));
        foreach(string saved in OnlineRules.Cached()){
            string file=saved;
            menu.Items.Add(Strings.Get("online_saved")+" · "+Path.GetFileNameWithoutExtension(saved),null,(sender,args)=>ImportSchemas(file));
        }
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
        for(int i=0;i<Schemas.Versions.Length;i++) {
            string name=Schemas.Versions[i];
            menu.Items.Add(name,null,(sender,args)=>ImportSchemas("builtin:"+name));
        }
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
        schemaHint.Text=Strings.Get(!restore.Checked ? "schema_off" : database==null ? "auto_hint" : database.Bundled ? "schema_hint" : "schema_note");
    }

    private void ShowGuide()
    {
        using(var dialog=new Form { Text=Strings.Get("manual"),Font=Font,ClientSize=new Size(680,600),
            StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,Padding=new Padding(14) }){
            var scroll=new Panel { Dock=DockStyle.Fill,AutoScroll=true,BackColor=Color.White };
            var body=new TableLayoutPanel { Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,Padding=new Padding(14) };
            scroll.Controls.Add(body);
            dialog.Controls.Add(scroll);
            Action<Label> add=label=>{
                label.AutoSize=true;
                label.Margin=new Padding(4,5,4,5);
                label.MaximumSize=new Size(570,0);
                body.Controls.Add(label);
                scroll.Resize+=(s,e)=>label.MaximumSize=new Size(Math.Max(200,scroll.ClientSize.Width-56),0);
            };
            var versions=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=270 };
            var use=new Button { Text=Strings.Get("rules_use"),Enabled=false,BackColor=Color.FromArgb(204,244,225) };
            var save=new Button { Text=Strings.Get("rules_save"),Enabled=false };
            var download=new Button { Text=Strings.Get("rules_download"),Enabled=false };
            var hint=new Label { ForeColor=Color.FromArgb(21,83,103),UseMnemonic=false };
            var detect=new Button{Text=Strings.Get("rules_detect"),AutoSize=true};
            var online=new Button{Text=Strings.Get("online")+"…",AutoSize=true,BackColor=Color.FromArgb(204,244,225)};
            var choices=BdsRules.Read();
            versions.Items.Add(Strings.Get("rules_pick"));
            versions.Items.AddRange(choices);
            bool busy=false;
            dialog.FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
            Action refresh=()=>{
                var item=versions.SelectedItem as BdsRules;
                use.Enabled=item!=null && cancellation==null && !importing && !busy;
                save.Enabled=item!=null && !busy;
                download.Enabled=item!=null && item.Url!=null && !busy;
                download.Visible=item==null || item.Url!=null;
                online.Enabled=!busy && !importing && cancellation==null;
                detect.Enabled=versions.Enabled=!busy;
                hint.Text=item==null?"":item.FileName(true);
            };
            versions.SelectedIndexChanged+=(s,e)=>refresh();
            string key=SuggestedVersion();
            online.Click+=(s,e)=>Online(versions.SelectedItem is BdsRules ? ((BdsRules)versions.SelectedItem).Key : key,dialog);
            versions.SelectedIndex=1+Array.FindIndex(choices,r=>key!=null ? r.Key==key : sourceBox.Text.Length==0 && database!=null && database.version==r.Build);
            detect.Click+=(s,e)=>{
                using(var picker=new OpenFileDialog{CheckFileExists=true}){
                    if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
                    string guess=Schemas.Detect(picker.SafeFileName,new string[0],true);
                    key=guess;
                    versions.SelectedIndex=1+Array.FindIndex(choices,r=>r.Key==guess);
                    refresh();
                    hint.Text=picker.SafeFileName+"  ·  "+(guess==null?Strings.Get("choose_version"):guess);
                }
            };
            use.Click+=(s,e)=>{
                var selected=(BdsRules)versions.SelectedItem;
                dialog.Close();
                restore.Checked=true;
                ImportSchemas("builtin:"+selected.Key);
            };
            EventHandler export=async (sender,e)=>{
                var item=(BdsRules)versions.SelectedItem;
                bool raw=sender==download;
                using(var picker=new SaveFileDialog { Filter="ZIP|*.zip",FileName=item.FileName(raw),DefaultExt="zip",AddExtension=true }){
                    if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
                    busy=true;refresh();hint.Text=Strings.Get("schema_busy");
                    string result;
                    try{
                        await item.Save(picker.FileName,raw);
                        result=Strings.Get("saved",picker.FileName);
                    }catch(Exception ex){result=ex.GetBaseException().Message+"  "+Strings.Get("rules_save");}
                    finally{busy=false;refresh();}
                    hint.Text=result;
                }
            };
            save.Click+=export;download.Click+=export;
            for(int i=1;i<=4;i++){
                add(new Label{Text=i+"   "+Strings.Get("guide"+i),Font=new Font(Font,FontStyle.Bold),ForeColor=Color.FromArgb(15,76,98)});
                add(new Label{Text=Strings.Get("guide"+i+"_text")});
                if(i==3){
                    body.Controls.Add(Bar(versions,detect));
                    body.Controls.Add(Bar(online));
                    var buttons=Bar(use,save,download);
                    buttons.WrapContents=true;
                    buttons.MaximumSize=new Size(580,0);
                    body.Controls.Add(buttons);
                    add(hint);
                }
            }
            dialog.ShowDialog(this);
        }
    }

    private void ShowDocument(string title,string asset)
    {
        if(asset==null){ ShowGuide(); return; }
        using(var dialog=new Form { Text=title, Font=Font, ClientSize=new Size(620,480),
            StartPosition=FormStartPosition.CenterParent, MinimizeBox=false, Padding=new Padding(14) })
        {
            var text=new RichTextBox { Dock=DockStyle.Fill, BackColor=Color.White, BorderStyle=BorderStyle.None,
                ReadOnly=true, DetectUrls=asset==null, Font=Font, WordWrap=true };
            dialog.Controls.Add(text);
            if(asset!=null) {
                using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(asset)))
                    text.Text=reader.ReadToEnd();
                if(asset=="WebView2-LICENSE.txt")
                    using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("WebView2-NOTICE.txt")))
                        text.AppendText("\r\n"+reader.ReadToEnd());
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
            var list=new TableLayoutPanel { AutoSize=true, ColumnCount=3, RowCount=4, Padding=new Padding(16) };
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
            var notice=Link("WebView2 · LICENSE / NOTICE","");
            notice.LinkClicked+=(s,e)=>ShowDocument("WebView2","WebView2-LICENSE.txt");
            list.Controls.Add(notice,0,3);
            dialog.Controls.Add(list);
            dialog.ShowDialog(this);
        }
    }

    private LinkLabel Link(string label, string url)
    {
        var link = new LinkLabel { Text = label, AutoSize = true, Margin = new Padding(3, 4, 12, 0) };
        if (!string.IsNullOrEmpty(url)) link.LinkClicked += (sender, args) => OpenLink(url);
        return link;
    }

    private void OpenLink(string url)
    {
        using(var dialog=new Form{Text=Strings.Get("project"),Font=Font,ClientSize=new Size(550,99),StartPosition=FormStartPosition.CenterParent}){
            var field=new TextBox{ReadOnly=true,Text=url,Left=14,Top=12,Width=520};
            var copy=new Button{Text=Strings.Get("copy_target"),Top=50,Left=14,AutoSize=true};
            copy.Click+=(s,e)=>CopyLink(url);
            dialog.Controls.AddRange(new Control[]{field,copy});
            dialog.ShowDialog(Form.ActiveForm??this);
        }
    }

    private void CopyLink(string url){
        try{Clipboard.SetText(url);}
        catch(System.Runtime.InteropServices.ExternalException){MessageBox.Show(Form.ActiveForm??this,url,Strings.Get("copy_target"));}
    }

    private void ShowPage(string url, Action alternative,string ruleGroup=null)
    {
        try {
            using(var page=new WebWindow(url,alternative){RuleGroup=ruleGroup}) page.ShowDialog(Form.ActiveForm ?? this);
        } catch(Exception ex) {
            status.Text=ex.GetBaseException().Message;
            if(MessageBox.Show(Form.ActiveForm??this,status.Text+"\r\n"+Strings.Get("copy_target")+"?",Text,MessageBoxButtons.YesNo)==DialogResult.Yes)
                alternative();
        }
    }

    private void OpenFolder(string path)
    {
        try
        {
            if(!Directory.Exists(path))throw new DirectoryNotFoundException(path);
            Process.Start(new ProcessStartInfo(path) {
                UseShellExecute = true, Verb = "open", WorkingDirectory = Environment.SystemDirectory,
                ErrorDialog = false
            });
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

    // Child windows (notably the read-only text boxes) also need a drop target.
    private void EnableFileDrop(Control target)
    {
        target.AllowDrop = true;
        target.DragEnter += (sender, e) => CheckDrop(e);
        target.DragDrop += (sender, e) => {
            var path = CheckDrop(e);
            if (path != null) SetSource(path,true);
        };
        foreach (Control child in target.Controls) EnableFileDrop(child);
    }

    private string CheckDrop(DragEventArgs e)
    {
        e.Effect = DragDropEffects.None;
        if (importing || cancellation != null || e.Data == null ||
            !e.Data.GetDataPresent(DataFormats.FileDrop, false)) return null;
        var files = e.Data.GetData(DataFormats.FileDrop, false) as string[];
        if (files == null || files.Length != 1 || !IsSource(files[0])) return null;
        // Never tell Explorer to move or remove the original.
        if ((e.AllowedEffect & DragDropEffects.Copy) != 0) e.Effect = DragDropEffects.Copy;
        else if ((e.AllowedEffect & DragDropEffects.Link) != 0) e.Effect = DragDropEffects.Link;
        return e.Effect == DragDropEffects.None ? null : files[0];
    }

    private static bool IsSource(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try {
            return (File.GetAttributes(path) & FileAttributes.Directory) != 0 ||
                Batch.IsContainer(path) || Batch.IsSingle(path);
        }
        catch (UnauthorizedAccessException) { return true; } // allow an explicit admin task
        catch (IOException) { return false; }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
    }

    private void SetSource(string path,bool dropped=false)
    {
        if (!IsSource(path)) { status.Text = Strings.Get("invalid_source"); return; }
        sourceBox.Text = Path.GetFullPath(path);
        string name=Path.GetFileName(sourceBox.Text.TrimEnd(Path.DirectorySeparatorChar));
        if(string.IsNullOrEmpty(name))name=sourceBox.Text;
        string message=Strings.Get(dropped?"input_dropped":"input_selected",++inputNumber,name);
        selection.Text="✓  "+message;
        selection.BackColor=Color.FromArgb(205,244,225);
        selection.ForeColor=Color.FromArgb(10,91,62);
        status.Text=DateTime.Now.ToString("HH:mm:ss")+"   "+message+"\r\n"+sourceBox.Text+
            "\r\n\r\n"+Strings.Get("input_ready");
        status.SelectionStart=0;
        status.ScrollToCaret();
        progress.Value=0;
        output=null;
        open.Enabled=false;
        admin.Enabled = start.Enabled = true;
        start.Focus();
    }

    private void StartTask(string destination,string selected)
    {
        string rule=database==null ? (selected==null ? "" : "builtin:"+selected)
            : (database.Bundled ? "builtin:" : "") + database.Source;
        int flags=(pretty.Checked?1:0)|(restore.Checked?2:0)|(only.Checked?4:0)|(jsonOnly.Checked?8:0);
        try {
            using(var child=Process.Start(Startup.Request(sourceBox.Text,destination,rule,flags))) {
                status.Text=Strings.Get("admin_started");
            }
        }
        catch(System.ComponentModel.Win32Exception ex) {
            status.Text=ex.NativeErrorCode==1223 ? Strings.Get("cancelled") : ex.Message;
        }
        catch(Exception ex) { status.Text=ex.Message; }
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
        bool format = pretty.Checked, decode = restore.Checked, filter = only.Checked, documents = jsonOnly.Checked;
        using (var current = new CancellationTokenSource())
        {
            cancellation = current;
            SetBusy(true);
            string selected=null;
            var updates = new Progress<Tuple<int, int, string>>(update =>
            {
                if (cancellation != current || current.IsCancellationRequested) return;
                progress.Value = (int)(1000L * update.Item1 / update.Item2);
                status.Text = string.Format("{0} {1:N0} / {2:N0}\r\n{3}", Strings.Get("processing"), update.Item1, update.Item2, update.Item3);
            });
            try
            {
                var result = await Task.Run(() => new Batch(format, decode, filter, current.Token,
                    (done, total, path) => ((IProgress<Tuple<int, int, string>>)updates).Report(Tuple.Create(done, total, path)), database, documents) { ChooseVersion = () => selected=ChooseVersionFor(this,current.Token) }
                    .Run(source, destination));
                output = destination;
                progress.Value = 1000;
                string heading = result.Failed + result.McbSkipped == 0 ? Strings.Get("done") : Strings.Get("partial");
                status.Text = heading + "\r\n" + result.Summary().Replace("\n", "\r\n") + "\r\n" + output;
                foreach (string problem in result.Problems) status.AppendText("\r\n" + problem);
            }
            catch (OperationCanceledException) { status.Text = Strings.Get("cancelled"); }
            catch (UnauthorizedAccessException ex) {
                status.Text=ex.Message;
                if(!Startup.IsAdmin() && !current.IsCancellationRequested &&
                    MessageBox.Show(this,ex.Message+"\r\n\r\n"+Strings.Get("admin_retry"),Text,
                        MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                    StartTask(destination,selected);
            }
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
        schema.Enabled = folder.Enabled = zip.Enabled = admin.Enabled = start.Enabled = only.Enabled = jsonOnly.Enabled = restore.Enabled = !busy;
        pretty.Enabled = !busy;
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
