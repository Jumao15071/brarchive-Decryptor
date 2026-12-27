using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
class VerifyOnline {
 static int Main(string[] args){
    var a=Assembly.Load(File.ReadAllBytes(args[0]));
    var download=a.GetType("OnlineRules").GetMethod("Page",BindingFlags.Static|BindingFlags.NonPublic);
    foreach(var v in new[]{"26.51","1.26.70","1.27.0-preview","1.27.10","1.27.20","1.27.0"}){
        bool preview=v.EndsWith("-preview");
        try {
            string url=(string)download.Invoke(null,new object[]{v.Replace("-preview",""),preview});
            if(!url.StartsWith("https://github.com/bedrock-apis/bds-docs/tree/") || preview!=url.EndsWith("/preview"))throw new Exception(url);
            Console.WriteLine("PASS "+v+" => "+url);
        }catch(TargetInvocationException ex){
            var e=ex.InnerException;
            if(!(e is InvalidDataException))throw;
            if(!v.StartsWith("1.27.")||preview)throw;
            Console.WriteLine("PASS unavailable "+e.Message);
        }catch(Exception e){Console.WriteLine(e.GetBaseException().Message);return 1;}
    }
    return 0;
 }
}
