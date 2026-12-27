using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;

internal static class Startup
{
    internal const string RetryFlag = "--elevation-requested";
    internal enum Result { Continue, Exit, Denied }

    internal static bool IsAdministrator()
    {
        using (var identity = WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    // Only the actual Windows token grants access. The marker just prevents a prompt loop.
    internal static Result Check(bool administrator, bool cli, bool retry, Func<bool> confirm, Action elevate)
    {
        if (administrator) return Result.Continue;
        if (cli || retry) return Result.Denied;
        if (!confirm()) return Result.Exit;
        try { elevate(); }
        catch (Win32Exception error)
        {
            if (error.NativeErrorCode != 1223) throw; // ERROR_CANCELLED
        }
        return Result.Exit;
    }

    internal static ProcessStartInfo Request(string source)
    {
        string arguments = RetryFlag;
        if (!string.IsNullOrEmpty(source))
        {
            string path = Path.GetFullPath(source);
            int trailing = path.Length - path.TrimEnd('\\').Length;
            arguments += " \"" + path + new string('\\', trailing) + "\"";
        }
        return new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, arguments)
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = Environment.SystemDirectory,
            ErrorDialog = false
        };
    }

    internal static void Elevate(string source)
    {
        using (Process child = Process.Start(Request(source))) { }
    }
}
