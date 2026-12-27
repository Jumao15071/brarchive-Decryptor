using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Linq;

internal static class WebAssets
{
    internal static void Register()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender,args) => {
            var name=new AssemblyName(args.Name).Name;
            if(name!="Microsoft.Web.WebView2.Core" && name!="Microsoft.Web.WebView2.WinForms") return null;
            return Assembly.Load(Read(name));
        };
    }

    private static byte[] Read(string name)
    {
        using(var raw=typeof(WebAssets).Assembly.GetManifestResourceStream(name+".gz"))
        using(var gz=new GZipStream(raw,CompressionMode.Decompress))
        using(var data=new MemoryStream()) { gz.CopyTo(data); return data.ToArray(); }
    }

    internal static string Storage()
    {
        var errors=new System.Collections.Generic.List<string>();
        string low=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData","LocalLow");
        foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            low,Environment.GetEnvironmentVariable("TEMP"),Environment.GetEnvironmentVariable("TMP"),
            AppDomain.CurrentDomain.BaseDirectory}) {
            if(string.IsNullOrEmpty(root) || !Path.IsPathRooted(root)) continue;
            try {
                string dir=Directory.CreateDirectory(Path.Combine(root,"brarchive","WebView")).FullName;
                using(var probe=new FileStream(Path.Combine(dir,Path.GetRandomFileName()),FileMode.CreateNew,
                    FileAccess.Write,FileShare.None,4096,FileOptions.DeleteOnClose)) {}
                return dir;
            } catch(UnauthorizedAccessException ex){errors.Add(ex.Message);} catch(IOException ex){errors.Add(ex.Message);}
        }
        throw new IOException("WebView2: "+string.Join("\r\n",errors));
    }

    internal static string Loader(string root)
    {
        string arch=!Environment.Is64BitProcess?"x86":
            Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")=="ARM64"?"arm64":"x64";
        var data=Read("loader."+arch);
        string folder=Directory.CreateDirectory(Path.Combine(root,"1.0.2903.40-"+arch)).FullName;
        string file=Path.Combine(folder,"WebView2Loader.dll");
        if(!File.Exists(file)){
            using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                output.Write(data,0,data.Length);
        }
        if(!File.ReadAllBytes(file).SequenceEqual(data)) throw new InvalidDataException(file);
        return folder;
    }
}
