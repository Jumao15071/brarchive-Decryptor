using System;
using System.Threading;

// Command-line probe for the extraction core.
internal static class VerifyWindows
{
    static int Main(string[] args)
    {
        if (args.Length != 4 && args.Length != 6) return 1;
        try
        {
            var schemas = args.Length == 6 ? Schemas.Load(args[5]) : null;
            var result = new Batch(true, args[3] != "--raw-mcb", args[3] == "--mcb-only" || args[3] == "--raw-mcb", CancellationToken.None, null, schemas, args[3] == "--json-only")
                .Run(args[1], args[2]);
            Console.WriteLine(result.Summary());
            foreach (var problem in result.Problems) Console.Error.WriteLine(problem);
            return result.McbSkipped + result.Failed == 0 ? 0 : 2;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
