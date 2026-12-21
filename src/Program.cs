using System.Diagnostics;
using System.Globalization;
using NtfsHardLink;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length is not (1 or 2) || args[0].StartsWith("--") ||
    (args.Length == 2 && args[1] != "--benchmark"))
{
    Console.WriteLine("Usage: NtfsHardLink <directory> [--benchmark]");
    return args is ["--help"] ? 0 : 2;
}

try
{
    var root = new DirectoryInfo(args[0]);
    if (!OperatingSystem.IsWindows() || !root.Exists ||
        root.FullName.StartsWith(@"\\") || root.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
        new DriveInfo(root.Root.FullName).DriveFormat != "NTFS")
    {
        Console.Error.WriteLine("Choose an existing directory on a local NTFS drive.");
        return 2;
    }

    var conventional = Storage.Conventional(root);
    var result = Storage.ByIdentity(root);
    if (conventional != (result.Paths, result.LogicalPerPath))
        throw new IOException("The scans disagree. Stop any concurrent changes and retry.");

    Console.WriteLine($"Directory entries   {result.Paths,21:N0}");
    Console.WriteLine($"Distinct file IDs   {result.Files,21:N0}");
    Console.WriteLine($"FileInfo.Length sum {conventional.Bytes,21:N0} bytes");
    Console.WriteLine();
    Console.WriteLine($"{"Counting method",-20}{"Logical bytes",21}{"Allocated bytes",22}");
    Console.WriteLine($"{"Per path",-20}{result.LogicalPerPath,21:N0}{result.AllocatedPerPath,22:N0}");
    Console.WriteLine($"{"Per file ID",-20}{result.UniqueLogical,21:N0}{result.UniqueAllocated,22:N0}");

    if (args.Length == 2)
    {
        Console.WriteLine("\nMedian of 11 warm scans (elapsed time and managed allocations)");
        var paths = new Samples();
        var ids = new Samples();
        for (int i = 0; i < 11; i++)
        {
            if (i % 2 == 0) paths.Measure(() => Storage.Conventional(root));
            ids.Measure(() => Storage.ByIdentity(root));
            if (i % 2 != 0) paths.Measure(() => Storage.Conventional(root));
        }
        paths.Print("FileInfo.Length");
        ids.Print("Win32 + file IDs");
    }
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

internal sealed class Samples
{
    private readonly List<double> times = [];
    private readonly List<long> allocations = [];

    public void Measure(Action scan)
    {
        long startBytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        scan();
        double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - startBytes;
        times.Add(elapsed);
        allocations.Add(allocated);
    }

    public void Print(string label) =>
        Console.WriteLine($"{label,-20}{times.Order().ElementAt(times.Count / 2),10:N3} ms" +
            $"{allocations.Order().ElementAt(allocations.Count / 2),14:N0} bytes");
}
