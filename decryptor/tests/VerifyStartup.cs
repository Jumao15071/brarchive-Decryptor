using System;
using System.ComponentModel;

internal static class VerifyStartup
{
    static void Expect(bool condition)
    {
        if (!condition) throw new Exception("Startup policy regression");
    }

    static void Main()
    {
        int prompts=0, requests=0;
        Func<bool> accept=()=>{ prompts++; return true; };
        Action request=()=>{ requests++; };
        Expect(Startup.Check(false,false,false,()=>false,request)==Startup.Result.Exit);
        Expect(requests==0);
        Expect(Startup.Check(false,false,false,accept,request)==Startup.Result.Exit);
        Expect(Startup.Check(true,false,true,accept,request)==Startup.Result.Continue);
        Expect(Startup.Check(true,false,false,accept,request)==Startup.Result.Continue);
        Expect(Startup.Check(false,false,true,accept,request)==Startup.Result.Denied);
        Expect(Startup.Check(false,true,false,accept,request)==Startup.Result.Denied);
        Expect(Startup.Check(true,true,false,accept,request)==Startup.Result.Continue);
        Expect(prompts==1 && requests==1);
        Expect(Startup.Check(false,false,false,accept,()=>{throw new Win32Exception(1223);})==Startup.Result.Exit);
        bool surfaced=false;
        try { Startup.Check(false,false,false,accept,()=>{throw new Win32Exception(5);}); }
        catch(Win32Exception ex) { surfaced=ex.NativeErrorCode==5; }
        Expect(surfaced);
        var info=Startup.Request(@"C:\游戏 目录\");
        Expect(info.UseShellExecute && info.Verb=="runas");
        Expect(info.Arguments==Startup.RetryFlag+" \"C:\\游戏 目录\\\\\"");
        Expect(Startup.Request(null).Arguments==Startup.RetryFlag);
        Console.Error.WriteLine("PASS startup confirmation, elevation request, cancellation, retry guard and CLI");
    }
}
