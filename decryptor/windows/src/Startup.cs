using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;

internal static class Startup
{
    internal static string Input(string[] args)
    {
        return args.Length == 1 ? args[0] : null;
    }

    internal static bool IsAdmin()
    {
        using (var user = WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
    }

    // One task only. No shell command, script, configuration file or user-supplied executable.
    internal static ProcessStartInfo Request(string input, string output, string schema, int flags)
    {
        string arguments = "--one-task " + flags + " " + Quote(input) + " " + Quote(output) + " " + Quote(schema);
        return new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, arguments) {
            Verb = "runas", UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory
        };
    }

    internal static ProcessStartInfo SaveRequest(string file,string hash,bool changes)
    {
        return new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
            "--save-result "+(changes?"changes ":"zip ")+Quote(file)+" "+Quote(hash)) {
            Verb="runas",UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory
        };
    }

    private static string Quote(string value)
    {
        if (value.IndexOf('"') >= 0) throw new ArgumentException("Invalid path");
        int trailing = value.Length - value.TrimEnd('\\').Length;
        return "\"" + value + new string('\\', trailing) + "\"";
    }
}
