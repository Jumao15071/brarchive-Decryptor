using System;
using System.Threading;

// Test only the extraction core without requesting interactive UAC approval on CI.
internal static class VerifyWindows
{
    static int Main(string[] args)
    {
        if (args.Length != 4 && args.Length != 6) return 1;
        try
        {
            var schemas = args.Length == 6 ? Schemas.Load(args[5]) : null;
            var result = new Batch(true, true, args[3] == "--mcb-only", CancellationToken.None, null, schemas)
                .Run(args[1], args[2]);
            Console.WriteLine(result.Summary());
            foreach (var problem in result.Problems) Console.Error.WriteLine(problem);
            return result.McbSkipped + result.Failed == 0 ? 0 : 2;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
