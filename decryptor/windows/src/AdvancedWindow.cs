using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Linq;

internal sealed class AdvancedWindow:Form {
    readonly ComboBox version=List(),filter=List(),conflict=List();
    readonly TextBox config=Box(190),extra=Box(54),log=Box(292);
    readonly NumericUpDown width=new NumericUpDown{Minimum=0,Maximum=10,Value=2};
    readonly CheckedListBox flags=new CheckedListBox{Width=640,Height=240,CheckOnClick=true,MultiColumn=true,ColumnWidth=300};
    readonly TabControl tabs=new TabControl{Dock=DockStyle.Fill};
    readonly Button go=Btn("开始解包"),save=Btn("保存 ZIP"),apply=Btn("写回更改"),admin=Btn("管理员保存 ZIP"),elevated=Btn("管理员写回更改");
    readonly Label state=Note("请选择输入文件或文件夹。");
    readonly string[] keys=NativeEngine.Keys();
    readonly string[] switches;
    string[] files=new string[0];
    string tree,schema,previous;
    NativeEngine.Result result;
    bool busy;
    static ComboBox List(){return new ComboBox{Width=625,DropDownStyle=ComboBoxStyle.DropDownList};}
    static TextBox Box(int h){return new TextBox{Width=625,Height=h,Multiline=true,ScrollBars=ScrollBars.Vertical,MaxLength=4000000};}
    static Label Note(string text){return new Label{Text=text,AutoSize=true,MaximumSize=new Size(628,0),Margin=new Padding(5,9,5,4),UseMnemonic=false};}
    static Button Btn(string name){return new Button{Text=name,AutoSize=true,Padding=new Padding(6,4,6,4)};}
    static FlowLayoutPanel Row(params Control[] controls){
        var p=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=Padding.Empty};
        p.Controls.AddRange(controls);return p;
    }
    void Page(string title,params Control[] controls){
        var tab=new TabPage(title){BackColor=Color.White};
        var p=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(12),FlowDirection=FlowDirection.TopDown,WrapContents=false};
        p.Controls.AddRange(controls);tab.Controls.Add(p);tabs.TabPages.Add(tab);
    }
    static string Asset(string name){return Encoding.UTF8.GetString(NativeEngine.Resource(name));}
    static void Choose(Form owner,string type,Action<string> callback){
        using(var picker=new OpenFileDialog{Filter=type,CheckFileExists=true})
            if(picker.ShowDialog(owner)==DialogResult.OK)callback(picker.FileName);
    }
    static string Preferences {get{return Path.Combine(WebAssets.Storage(),"advanced-config.json");}}
    internal AdvancedWindow(){
        Text=Strings.Get("advanced")+" · "+Program.Title;
        StartPosition=FormStartPosition.CenterParent;
        Font=new Font("Microsoft YaHei UI",10);
        ClientSize=new Size(710,595);MinimumSize=new Size(540,480);
        var select=Btn("选择文件（可多选）");var folder=Btn("选择文件夹");
        var input=Note("ZIP、MCPACK、BRARCHIVE 或散装文件，合计不超过 160 MiB。");
        var external=Btn("选择外部规则 ZIP");var clear=Btn("取消外部规则");
        var prior=Btn("合并已有输出 ZIP");var reset=Btn("取消合并");
        var schemaPath=Note("使用上方规则");var priorPath=Note("新建输出");
        version.Items.Add("自动识别游戏版本");
        foreach(string key in keys)version.Items.Add(key.Replace("online:","已下载 · "));
        version.Items.Add("仅展开，不还原 MCB");version.SelectedIndex=0;
        filter.Items.AddRange(new[]{"全部资源","仅 MCB","MCB 和 JSON"});filter.SelectedIndex=0;
        conflict.Items.AddRange(new[]{"重名时保留两个文件","保留已有文件","使用新文件"});conflict.SelectedIndex=0;
        select.Click+=(s,e)=>{
            using(var p=new OpenFileDialog{Multiselect=true,CheckFileExists=true}){
                if(p.ShowDialog(this)!=DialogResult.OK)return;
                files=p.FileNames;tree=null;input.Text=files.Length+" 个文件 · "+files[0];Reset();
            }
        };
        folder.Click+=(s,e)=>{
            using(var p=new FolderBrowserDialog{ShowNewFolderButton=false}){
                if(p.ShowDialog(this)!=DialogResult.OK)return;
                tree=p.SelectedPath;files=new string[0];input.Text=tree;Reset();
            }
        };
        external.Click+=(s,e)=>Choose(this,"ZIP|*.zip",f=>{schemaPath.Text=schema=f;version.Enabled=false;Reset();});
        clear.Click+=(s,e)=>{schema=null;version.Enabled=true;schemaPath.Text="使用上方规则";Reset();};
        prior.Click+=(s,e)=>Choose(this,"ZIP|*.zip",f=>{priorPath.Text=previous=f;Reset();});
        reset.Click+=(s,e)=>{previous=null;priorPath.Text="新建输出";Reset();};
        Page("输入与规则",Row(select,folder),input,Note("游戏版本"),version,Row(external,clear),schemaPath,Row(prior,reset),priorPath,
            Note("默认另存为 ZIP。选择文件夹并启用「在输入副本内展开」后，可确认写回。写回前请备份。"));
        string[] lines=Asset("options.tsv").Trim().Split('\n');
        switches=lines.Select(x=>x.Split('\t')[0]).ToArray();
        foreach(var line in lines)flags.Items.Add(line.Split('\t')[1].Trim());
        Page("输出选项",filter,conflict,flags,Row(Note("缩进宽度"),width),Note("附加参数（例如 --list-all --no-verbose）"),extra);
        var load=Btn("导入配置");var template=Btn("载入默认模板");var defaults=Btn("恢复默认");
        load.Click+=(s,e)=>Choose(this,"JSON|*.json|All|*.*",f=>{try{if(new FileInfo(f).Length>4000000)throw new IOException("配置过大");config.Text=File.ReadAllText(f);}catch(Exception ex){state.Text=ex.Message;}});
        template.Click+=(s,e)=>config.Text=Asset("schema-config.json").Replace("\n","\r\n");
        defaults.Click+=(s,e)=>{config.Clear();try{File.Delete(Preferences);}catch(Exception ex){state.Text=ex.Message;}};
        try{if(File.Exists(Preferences))config.Text=File.ReadAllText(Preferences);}catch(IOException){}
        config.Height=320;
        Page("自定义配置",Note("schema-config.json · 支持 JSONPath 和旧版配置迁移，留空使用默认配置。"),Row(load,template,defaults),config);
        log.ReadOnly=true;
        Page("结果与保存",Row(save,admin),Row(apply,elevated),log);
        var license=Box(390);license.ReadOnly=true;license.Text=(Asset("brax-LICENSE.txt")+"\n"+Asset("QuickJS-LICENSE.txt")).Replace("\n","\r\n");
        Page("开源许可",license);
        var bottom=new Panel{Dock=DockStyle.Bottom,Height=58,Padding=new Padding(10)};
        state.AutoSize=false;state.Dock=DockStyle.Fill;state.AutoEllipsis=true;state.TextAlign=ContentAlignment.MiddleLeft;
        go.Dock=DockStyle.Right;bottom.Controls.Add(state);bottom.Controls.Add(go);
        Controls.Add(tabs);Controls.Add(bottom);
        go.Click+=async(s,e)=>await Run();
        save.Click+=async(s,e)=>await Save(false,false);
        admin.Click+=async(s,e)=>await Save(true,false);
        apply.Click+=async(s,e)=>await Save(false,true);
        elevated.Click+=async(s,e)=>await Save(true,true);
        FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
        Reset();
    }
    void Lock(bool value){
        busy=value;go.Enabled=tabs.Enabled=!value;
        save.Enabled=admin.Enabled=result!=null&&result.Zip!=null;
        apply.Enabled=elevated.Enabled=result!=null&&result.Changes!=null&&tree!=null;
    }
    void Reset(){result=null;log.Clear();Lock(false);state.Text=tree??(files.Length==0?"请选择输入文件或文件夹。":"已选择 "+files.Length+" 个文件");}
    async Task Run(){
        string key=version.SelectedIndex==0?"auto":version.SelectedIndex>keys.Length?"":keys[version.SelectedIndex-1];
        string options=new[]{"","--mcb-only","--json-only"}[filter.SelectedIndex]+" --indent-size "+width.Value+" "+
            String.Join(" ",flags.CheckedIndices.Cast<int>().Select(i=>switches[i]))+" "+extra.Text;
        string policy=new[]{"coexist","keep","overwrite"}[conflict.SelectedIndex],custom=config.Text;
        Reset();Lock(true);state.Text="正在解包…";
        try{
            var task=new TaskCompletionSource<NativeEngine.Result>();
            new Thread(()=>{try{task.SetResult(NativeEngine.Process(files,tree,key,schema,previous,options,policy,custom));}
                catch(Exception e){task.SetException(e);}},8<<20){IsBackground=true}.Start();
            result=await task.Task;
            log.Text=result.Report.Replace("\n","\r\n");
            state.Text=result.Zip==null?"解包失败，请查看结果。":"已处理，保存前请检查结果。";
            if(result.Zip!=null && (custom.Length>0 || File.Exists(Preferences)))File.WriteAllText(Preferences,custom);
        }catch(Exception e){state.Text=e.Message;log.Text=e.Message;}
        finally{Lock(false);tabs.SelectedIndex=3;}
    }
    async Task Save(bool elevate,bool changes){
        byte[] bytes=changes?result.Changes:result.Zip;
        string temp=null;
        Lock(true);
        try{
            if(elevate){
                temp=Path.Combine(WebAssets.Storage(),"result-"+Guid.NewGuid().ToString("N")+".zip");
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))output.Write(bytes,0,bytes.Length);
                using(var locked=File.OpenRead(temp))
                using(var child=System.Diagnostics.Process.Start(Startup.SaveRequest(temp,AdvancedSave.Hash(locked),changes))){
                    await Task.Run(()=>child.WaitForExit());
                    state.Text=child.ExitCode==0?"保存成功":child.ExitCode==2?"已取消保存":"保存失败";
                }
            }else if(changes){
                using(var stream=new MemoryStream(bytes,false))
                    AdvancedSave.Write(stream,tree,true,msg=>MessageBox.Show(this,msg,"请确认已备份",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.OK);
                state.Text="已写回 "+tree;
            }else using(var p=new SaveFileDialog{Filter="ZIP|*.zip",DefaultExt="zip",FileName="brax-output.zip"}){
                if(p.ShowDialog(this)!=DialogResult.OK)return;
                if(files.Contains(p.FileName,StringComparer.OrdinalIgnoreCase)||String.Equals(p.FileName,previous,StringComparison.OrdinalIgnoreCase)||String.Equals(p.FileName,schema,StringComparison.OrdinalIgnoreCase))throw new IOException("请选择其他输出文件");
                string selected=p.FileName;
                await Task.Run(()=>AdvancedSave.SaveZip(bytes,selected));
                state.Text="已保存 "+p.FileName;
            }
        }catch(OperationCanceledException){state.Text="已取消保存";}
        catch(Exception ex){state.Text=ex.Message;}
        finally{if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){} Lock(false);}
    }
}
