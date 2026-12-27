using System;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Linq;
using System.Web.Script.Serialization;

internal sealed class NativeEngine : IDisposable {
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string path,IntPtr file,int flags);
    [DllImport("kernel32",ExactSpelling=true,CharSet=CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr lib,string name);
    [DllImport("kernel32")] static extern bool FreeLibrary(IntPtr lib);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Create();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Put(IntPtr engine,int index,byte[] buf,int length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Run(IntPtr engine,byte[] script,int size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Read(IntPtr engine,int index,out int size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Error(IntPtr engine);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Release(IntPtr engine);
    private IntPtr lib,engine;
    private readonly Put put;
    private readonly Read read;
    private readonly Release release;
    private T Fn<T>(string name) where T:class {
        return (T)(object)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib,"engine_"+name),typeof(T));
    }
    internal static byte[] Resource(string name){
        using(var s=typeof(NativeEngine).Assembly.GetManifestResourceStream(name))
        using(var bytes=new MemoryStream()){
            if(s==null)throw new IOException(name);
            s.CopyTo(bytes);
            return bytes.ToArray();
        }
    }
    internal NativeEngine(){
        string arch=IntPtr.Size==4?"x86":RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        string dir=Directory.CreateDirectory(Path.Combine(WebAssets.Storage(),"engine")).FullName;
        using(var zip=new GZipStream(new MemoryStream(Resource("brax-"+arch+".gz")),CompressionMode.Decompress))
        using(var data=new MemoryStream()){
            zip.CopyTo(data);
            string path=Path.Combine(dir,"brax-"+arch+"-"+AdvancedSave.Hash(data).Substring(0,20)+".dll");
            if(!File.Exists(path)){
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))data.WriteTo(output);
            }
            using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(!File.ReadAllBytes(path).SequenceEqual(data.ToArray()))throw new IOException("计算组件校验失败");
                lib=LoadLibraryEx(path,IntPtr.Zero,0x800);
                if(lib==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
        }
        try{
            put=Fn<Put>("put"); read=Fn<Read>("read");release=Fn<Release>("free");
            engine=Fn<Create>("create")();
            if(engine==IntPtr.Zero)throw new OutOfMemoryException();
        }catch{Dispose();throw;}
    }
    public void Dispose(){
        if(engine!=IntPtr.Zero){release(engine);engine=IntPtr.Zero;}
        if(lib!=IntPtr.Zero){FreeLibrary(lib);lib=IntPtr.Zero;}
    }
    private void Check(int result){
        if(result!=0)return;
        throw new IOException(Marshal.PtrToStringAnsi(Fn<Error>("error")(engine))??"计算失败");
    }
    internal void Add(int index,byte[] data){ Check(put(engine,index,data,data.Length)); }
    internal byte[] Part(int index){
        int n;
        var ptr=read(engine,index,out n);
        if(n==0||ptr==IntPtr.Zero)return null;
        var b=new byte[n];
        Marshal.Copy(ptr,b,0,n);
        return b;
    }
    internal void Execute(object meta){
        Add(0,Encoding.UTF8.GetBytes(new JavaScriptSerializer{MaxJsonLength=8000000}.Serialize(meta)));
        var script=Resource("brax.js");
        int length=script.Length;
        Array.Resize(ref script,length+1);
        Check(Fn<Run>("run")(engine,script,length));
    }

    internal static string[] Keys(){
        return Schemas.Versions.Concat(OnlineRules.Cached().Select(f=>"online:"+Path.GetFileNameWithoutExtension(f))).ToArray();
    }
    internal sealed class Result {internal string Report;internal byte[] Zip,Changes;}
    private static IEnumerable<string> Walk(string dir){
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException(dir);
        foreach(var f in Directory.EnumerateFiles(dir)){
            if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)throw new IOException(f);
            yield return f;
        }
        foreach(var child in Directory.EnumerateDirectories(dir))
            foreach(var file in Walk(child))yield return file;
    }
    private static byte[] Limited(string path,long limit){
        using(var s=File.OpenRead(path)){
            if(s.Length>limit)throw new IOException("文件过大，请使用主界面");
            using(var reader=new BinaryReader(s))return reader.ReadBytes((int)s.Length);
        }
    }
    internal static Result Process(string[] files,string tree,string key,string schema,string previous,string flags,string conflict,string custom){
        using(var js=new NativeEngine()){
            if(schema!=null)js.Add(1,Limited(schema,64<<20));
            if(previous!=null)js.Add(2,Limited(previous,160<<20));
            var names=new List<string>();
            long budget=160<<20;
            foreach(string path in tree==null?(IEnumerable<string>)files:Walk(tree)){
                if(names.Count>=40000)throw new IOException("文件过多");
                var data=Limited(path,budget);
                budget-=data.Length;
                js.Add(3+names.Count,data);
                names.Add(tree==null?Path.GetFileName(path):path.Substring(tree.TrimEnd('\\').Length+1).Replace('\\','/'));
            }
            var versions=Keys();
            long remaining=64<<20;
            for(int i=0;i<versions.Length;i++){
                string k=versions[i];
                if(schema!=null || (key!="auto" && k!=key))continue;
                byte[] b=k.StartsWith("online:")?Limited(OnlineRules.Find(k.Substring(7)),remaining):Resource("rules."+k);
                remaining-=b.Length;
                js.Add(3+names.Count+i,b);
            }
            js.Execute(new {names,folder=tree!=null,key,flags,conflict,custom,versions});
            var report=js.Part(0);
            if(report==null)throw new IOException("未收到计算结果");
            return new Result{Report=Encoding.UTF8.GetString(report),Zip=js.Part(1),Changes=js.Part(2)};
        }
    }
}
