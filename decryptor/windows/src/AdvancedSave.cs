using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Windows.Forms;

// The offline engine supplies data only. Destination selection and confirmation belong to the native task.
internal static class AdvancedSave
{
    internal static string Hash(Stream input)
    {
        input.Position=0;
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
    }

    internal static int Run(string[] args)
    {
        if(args.Length!=4 || (args[1]!="zip" && args[1]!="changes") || !Startup.IsAdmin())return 1;
        try {
            using(var input=File.OpenRead(args[2])){
                if(Hash(input)!=args[3])throw new InvalidDataException("ZIP 内容已变化，已取消保存。");
                bool changes=args[1]=="changes";
                string target;
                if(changes){
                    using(var picker=new FolderBrowserDialog { Description="请选择要写入更改的资源目录，请核对原目录路径" }){
                        if(picker.ShowDialog()!=DialogResult.OK)return 2;
                        target=picker.SelectedPath;
                    }
                } else {
                    using(var picker=new SaveFileDialog { Filter="ZIP|*.zip", FileName="brax-output.zip", DefaultExt="zip", Title="管理员保存 · 请选择新的 ZIP 文件名" }){
                        if(picker.ShowDialog()!=DialogResult.OK)return 2;
                        target=picker.FileName;
                    }
                }
                Write(input,target,changes,details=>MessageBox.Show(details,"高级解包 · 管理员保存",
                    MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.OK);
                MessageBox.Show(target,Strings.Get("done"));
                return 0;
            }
        } catch(OperationCanceledException){return 2;}
        catch(Exception ex){MessageBox.Show(ex.Message,Strings.Get("failed"));return 1;}
    }

    private static void CheckPath(string path)
    {
        for(string p=path;!string.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){
            try{
                if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException("请选择实际目录，不支持链接或重解析点。\r\n"+p);
            }catch(FileNotFoundException){} catch(DirectoryNotFoundException){}
        }
    }

    private static void WriteOne(Stream input,string target,bool replace)
    {
        CheckPath(target);
        string dir=Directory.CreateDirectory(Path.GetDirectoryName(target)).FullName;
        string temp=Path.Combine(dir,".brax-"+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;input.CopyTo(output);
            }
            CheckPath(target);
            if(replace)File.Replace(temp,target,null);
            else File.Move(temp,target);
            created=false;
        } finally { if(created)File.Delete(temp); }
    }

    internal static void SaveZip(byte[] data,string target){
        using(var input=new MemoryStream(data,false)){
            using(var zip=new ZipArchive(input,ZipArchiveMode.Read,true)){int count=zip.Entries.Count;}
            input.Position=0;
            WriteOne(input,target,File.Exists(target));
        }
    }

    internal static void Write(Stream input,string destination,bool changes,Func<string,bool> confirm)
    {
        string target=Path.GetFullPath(destination);
        CheckPath(target);
        input.Position=0;
        if(!changes){
            if(!target.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||File.Exists(target))
                throw new IOException("请使用新的 ZIP 文件名。");
            using(var zip=new ZipArchive(input,ZipArchiveMode.Read,true)){int count=zip.Entries.Count;}
            if(!confirm("将保存 ZIP\r\n"+target))throw new OperationCanceledException();
            input.Position=0;
            WriteOne(input,target,false);
            return;
        }
        if(!Directory.Exists(target) || Directory.GetParent(target)==null)throw new IOException("请选择资源子目录。");
        string prefix=target.TrimEnd('\\')+"\\";
        using(var zip=new ZipArchive(input,ZipArchiveMode.Read,true)){
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var replacements=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files=new List<KeyValuePair<string,ZipArchiveEntry>>();
            long total=0;
            foreach(var entry in zip.Entries){
                string name=Paths.Validate(entry.FullName);
                string path=Path.GetFullPath(Path.Combine(prefix,name));
                if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||!seen.Add(path)||
                    files.Count>=40000 || entry.Length>268435456-total)throw new InvalidDataException(name);
                total+=entry.Length;
                CheckPath(path);
                if(Directory.Exists(path))throw new IOException(path);
                if(File.Exists(path))replacements.Add(path);
                files.Add(new KeyValuePair<string,ZipArchiveEntry>(path,entry));
            }
            if(files.Count==0)throw new InvalidDataException("没有需要写入的文件。");
            string message=String.Format("将写入 {0} 个文件，其中覆盖 {1} 个。请确认目录正确、来源可信且已备份。\r\n{2}\r\n",
                files.Count,replacements.Count,target);
            for(int i=0;i<Math.Min(6,files.Count);i++)message+="\r\n"+files[i].Value.FullName;
            if(files.Count>6)message+="\r\n…";
            if(!confirm(message))throw new OperationCanceledException();
            int done=0;
            try {
                foreach(var file in files){
                    using(var stream=file.Value.Open()) WriteOne(stream,file.Key,replacements.Contains(file.Key));
                    done++;
                }
            } catch(Exception ex){throw new IOException("已写入 "+done+"/"+files.Count+"，其余未完成。\r\n"+ex.Message,ex);}
        }
    }
}
