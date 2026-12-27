using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;

internal static class VerifySave {
    static Stream Sample(string name) {
        var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(name+".zip");
        var copy=new MemoryStream(); input.CopyTo(copy);copy.Position=0;input.Dispose();return copy;
    }
    static void Check(bool ok,string detail){ if(!ok)throw new Exception(detail); }
    static void WriteBoth(string root){
        string zip=Path.Combine(root,"output.zip");
        using(var input=Sample("full")){
            AdvancedSave.Write(input,zip,false,x=>true);
            using(var output=File.OpenRead(zip))Check(AdvancedSave.Hash(input)==AdvancedSave.Hash(output),"ZIP mismatch");
        }
        using(var input=Sample("changes")){
            AdvancedSave.Write(input,root,true,x=>true);
            Check(File.ReadAllText(Path.Combine(root,"cameras","death.json")).Contains("minecraft:death_camera"),"JSON mismatch");
            AdvancedSave.Write(input,root,true,x=>x.Contains("覆盖 1"));
        }
    }
    static int Main(string[] args){
        try {
            string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"protected-test");
            if(args.Length==1 && args[0]=="--admin"){
                if(!Startup.IsAdmin()||!Directory.Exists(root))return 3;
                WriteBoth(root);return 0;
            }
            if(args.Length==1 && args[0]=="--denied"){
                foreach(bool changes in new[]{false,true}){
                    bool denied=false;
                    using(var input=Sample(changes?"changes":"full")){
                        try {AdvancedSave.Write(input,changes?root:Path.Combine(root,"output.zip"),changes,x=>true);}
                        catch(Exception ex){if(!(ex.GetBaseException() is UnauthorizedAccessException))throw;denied=true;}
                    }
                    Check(denied,"Access should be denied");
                }
                Console.WriteLine("PASS ordinary write denied for ZIP and changes");return 0;
            }
            string writable=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"writable-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(writable);
            WriteBoth(writable);
            using(var input=Sample("full")){
                try{AdvancedSave.Write(input,Path.Combine(writable,"cancel.zip"),false,x=>false);return 4;}
                catch(OperationCanceledException){}
                Check(!File.Exists(Path.Combine(writable,"cancel.zip")),"cancel wrote data");
            }
            Console.WriteLine("PASS normal ZIP, JSON, replace and cancel");
            if(args.Length==1 && args[0]=="--prepare"){
                Check(!Directory.Exists(root),"Use an empty test directory");
                var acl=new DirectorySecurity();
                acl.SetAccessRuleProtection(true,false);
                var inheritance=InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit;
                acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null),FileSystemRights.FullControl,inheritance,PropagationFlags.None,AccessControlType.Allow));
                acl.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,FileSystemRights.ReadAndExecute,inheritance,PropagationFlags.None,AccessControlType.Allow));
                Directory.CreateDirectory(root,acl);
                Console.WriteLine("Created isolated test folder. Admin="+Startup.IsAdmin());
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.Message);return 1;}
    }
}
