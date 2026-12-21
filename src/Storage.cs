namespace NtfsHardLink;

internal readonly record struct Totals(
    long Paths, int Files, long LogicalPerPath, long AllocatedPerPath,
    long UniqueLogical, long UniqueAllocated);

internal static class Storage
{
    // A hard link is a regular entry. Skip reparse points, including volume mounts.
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = false
    };

    public static (long Paths, long Bytes) Conventional(DirectoryInfo root)
    {
        long paths = 0;
        long bytes = 0;
        foreach (var file in root.EnumerateFiles("*", Options))
        {
            paths++;
            bytes = checked(bytes + file.Length);
        }
        return (paths, bytes);
    }

    public static Totals ByIdentity(DirectoryInfo root)
    {
        // One local volume per scan, so the file ID is sufficient within this set.
        var seen = new HashSet<(ulong Low, ulong High)>();
        long paths = 0, logical = 0, allocated = 0, uniqueLogical = 0, uniqueAllocated = 0;
        var buffer = new byte[64 * 1024];
        foreach (var directory in root.EnumerateDirectories("*", Options).Prepend(root))
        {
            foreach (var entry in NativeDirectory.Files(directory, buffer))
            {
                checked
                {
                    paths++;
                    logical += entry.EndOfFile;
                    allocated += entry.AllocationSize;

                    if (!seen.Add((entry.FileIdLow, entry.FileIdHigh)))
                        continue;

                    uniqueLogical += entry.EndOfFile;
                    uniqueAllocated += entry.AllocationSize;
                }
            }
        }
        return new(paths, seen.Count, logical, allocated, uniqueLogical, uniqueAllocated);
    }
}
