using System.ComponentModel;
using System.Runtime.InteropServices;
using Xunit;

namespace NtfsHardLink.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("NtfsHardLink-");

    [Fact]
    public void EmptyTreeHasZeroTotals()
    {
        root.CreateSubdirectory("empty");
        Assert.Equal(default(Totals), Scan());
    }

    [Theory]
    [InlineData(5)]
    [InlineData(1000)]
    public void LinksMultiplyPerPathTotalsAcrossDirectoryBatches(int links)
    {
        string original = CreateFile("original.bin", 100_000);
        var initial = Scan();
        for (int i = 0; i < links; i++)
            Link(Path.Combine(root.FullName, $"link-{i}.bin"), original);

        var result = Scan();
        Assert.Equal(links + 1, result.Paths);
        Assert.Equal(1, result.Files);
        Assert.Equal(100_000L * (links + 1), result.LogicalPerPath);
        Assert.Equal(100_000, result.UniqueLogical);
        Assert.True(initial.UniqueAllocated > 0);
        Assert.Equal(initial.UniqueAllocated, result.UniqueAllocated);
        Assert.Equal(initial.UniqueAllocated * (links + 1), result.AllocatedPerPath);
    }

    [Fact]
    public void IdenticalCopyHasItsOwnIdButNestedLinkSharesTheOriginal()
    {
        string original = CreateFile("original.bin", 8192);
        var sub = root.CreateSubdirectory("sub");
        File.Copy(original, Path.Combine(sub.FullName, "copy.bin"));
        Link(Path.Combine(sub.FullName, "link.bin"), original);
        var result = Scan();
        Assert.Equal(3, result.Paths);
        Assert.Equal(2, result.Files);
        Assert.Equal(24576, result.LogicalPerPath);
        Assert.Equal(16384, result.UniqueLogical);
    }

    [Fact]
    public void LinkToAFileOutsideTheScanStillContributesItsFullSize()
    {
        string original = CreateFile("outside.bin", 8192);
        var sub = root.CreateSubdirectory("inside");
        Link(Path.Combine(sub.FullName, "only-link.bin"), original);
        var inside = Storage.ByIdentity(sub);
        Assert.Equal(1, inside.Files);
        Assert.Equal(8192, inside.UniqueLogical);
        Assert.Equal(Scan().UniqueAllocated, inside.UniqueAllocated);
    }

    [Fact]
    public void EmptyHiddenFileStillHasAnIdentity()
    {
        string path = CreateFile("empty", 0);
        File.SetAttributes(path, FileAttributes.Hidden);
        var result = Scan();
        Assert.Equal(1, result.Files);
        Assert.Equal(0, result.UniqueLogical);
    }

    [Fact]
    public void SkipsASymbolicLinkOrJunction()
    {
        string original = CreateFile("target", 4096);
        try
        {
            File.CreateSymbolicLink(Path.Combine(root.FullName, "alias"), original);
        }
        catch (IOException ex) when ((ex.HResult & 0xffff) == 1314)
        {
            // Exercise the same reparse-point filter with a directory junction instead.
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                WorkingDirectory = root.FullName,
                Arguments = "/d /c mklink /J alias .",
                CreateNoWindow = true,
                UseShellExecute = false
            })!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }
        Assert.Equal(1, Scan().Paths);
    }

    private Totals Scan()
    {
        var result = Storage.ByIdentity(root);
        Assert.Equal(Storage.Conventional(root), (result.Paths, result.LogicalPerPath));
        return result;
    }

    private string CreateFile(string name, int bytes)
    {
        string path = Path.Combine(root.FullName, name);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    private static void Link(string link, string original)
    {
        if (!CreateHardLinkW(link, original, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateHardLinkW(string fileName, string existing, IntPtr security);

    public void Dispose() => root.Delete(recursive: true);
}
