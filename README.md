# NTFS hard links and storage accounting

Windows File Explorer showed **5.00 TB** under **Size on disk** for a folder on a drive it listed as **893 GB**. A C# scan of that folder found **1,001 names, one NTFS file ID and 5,500,002,304 allocated bytes**.

This Windows console app measures the same directory two ways. It sums `FileInfo.Length` for each path, then reads NTFS directory entries through Win32 and counts each file ID once. It also reports allocated bytes under both counting methods.

## How the experiment started

I was experimenting with links in Git Bash on Windows. I ran `ln -s original.txt atalho.txt` and saw two regular 13-byte files in the listing. I compared a copy, a Windows shortcut (`.lnk`) and a working symbolic link with `ls -li` and `readlink`. That led me to try `ln` without `-s`, which creates a hard link.

With six names for a 100,000-byte file, Explorer showed **600,000 bytes** for *Size* and **614,400 bytes** for *Size on disk*. I wanted to know whether both totals would keep growing with each new name.

For the larger test, I created one 5,500,000,000-byte file and ran the hard-link operation 1,000 times locally. Including the first name, that produced 1,001 entries in the same folder. I then compared Explorer with a conventional C# sum before adding file ID tracking.

| Measurement in bytes | Six names | 1,001 names |
|---|---:|---:|
| Explorer · Size | 600,000 | 5,505,500,000,000 |
| Explorer · Size on disk | 614,400 | 5,505,502,306,304 |
| C# · Sum of FileInfo.Length | 600,000 | 5,505,500,000,000 |
| Win32 · Allocated bytes summed per path | 614,400 | 5,505,502,306,304 |
| Win32 · Logical bytes per distinct ID | 100,000 | 5,500,000,000 |
| Win32 · Allocated bytes per distinct ID | 102,400 | 5,500,002,304 |

In the larger test, **5,500,002,304 × 1,001 = 5,505,502,306,304**. The per-path calculation matches Explorer to the byte. The drive and folder labels above are quoted as displayed. All calculations use bytes.

<details>
<summary>Diagram of the 1,001-entry test</summary>

![Directory entries sharing one file ID and the resulting logical and allocated totals](docs/ntfs-hard-links.png)

</details>

## Reproduce the small test

Use Windows, a local NTFS drive, PowerShell and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Run these commands from the repository root.

```powershell
dotnet build -c Release
$small = .\scripts\New-Lab.ps1
dotnet run --project src -c Release --no-build -- "$small"
explorer.exe "$small"
```

Open the folder's **Properties** and compare its totals with the console output. Expect six file paths and one file ID. Allocation may vary with cluster size, compression and other filesystem settings.

### Reproduce the larger test

The command below creates a new file that can consume **5.5 GB** of free space. Each run creates a fresh subfolder under `lab/`. The script prints the path and leaves the files in place for inspection. Remove the generated subfolder when finished. Git ignores the entire lab directory.

```powershell
$large = .\scripts\New-Lab.ps1 -Bytes 5500000000 -Links 1000
dotnet run --project src -c Release --no-build -- "$large" --benchmark
```

To run the same link operation in Git Bash, start in a **fresh** lab directory containing only `arquivo.bin`. You can create it with `.\scripts\New-Lab.ps1 -Bytes 5500000000 -Links 0` in PowerShell. Use this loop as an alternative to the 1,000-link script run.

```bash
for i in {1..1000}; do
  ln arquivo.bin "arquivo${i}.bin" || break
done
ls -li arquivo.bin arquivo1.bin arquivo1000.bin
```

The analyzer accepts any suitable test directory as its first argument. It reads directory metadata and leaves the files unchanged.

## What the numbers mean

| Question | Calculation |
|---|---|
| How much logical data would I read through every name? | Sum `EndOfFile` per path. The conventional scan uses `FileInfo.Length`. |
| What happens if I charge every path for the file's allocation? | Sum `AllocationSize` per path. This matched Explorer in both experiments. |
| How much logical data do distinct files contain? | Sum `EndOfFile` once per file ID on this volume. |
| How many allocated file bytes are represented in this tree? | Sum `AllocationSize` once per file ID on this volume. |

**Unique allocation and reclaimable space are different.** If a file has a name inside the scanned directory and another outside, both directories can report its full allocation. Deleting either name alone leaves the data accessible through the other. This tool measures the allocation represented in one tree. It does not estimate the free space gained from deletion.

## Implementation and limits

- [Storage.cs](src/Storage.cs) streams both scans. A single hash set spans the entire tree, so links in different subdirectories share the same identity. Independent copies count separately even when their contents are identical.
- [NativeDirectory.cs](src/NativeDirectory.cs) opens each directory and calls `GetFileInformationByHandleEx` with `FileIdExtdDirectoryInfo`. A reusable 64 KiB buffer holds variable-length records. Each record supplies a 128-bit file ID, logical length and allocation.
- The comparison assumes a stable tree on one local NTFS volume. It skips reparse points, including symbolic links, junctions and nested mount points. A cross-volume implementation would need to include the volume identity in its key.
- The two scans run sequentially. The command fails on enumeration errors or a mismatch in file count or logical totals. Matching totals cannot guarantee a consistent snapshot during concurrent writes.
- The totals exclude directory metadata and alternate data streams. They do not measure changes in volume free space. The examples use ordinary, uncompressed files.

## Tests and timing

```powershell
dotnet test -c Release
dotnet run --project src -c Release -- "$small" --benchmark
```

The [integration tests](tests/StorageTests.cs) use temporary directories on NTFS. They cover an empty tree, both link counts, an independent copy, nested and external links, a hidden empty file, and reparse-point filtering. The 1,000-link test uses a 100,000-byte file to exercise multiple directory batches cheaply.

The optional benchmark uses the initial comparison as a warm-up, alternates scan order and reports medians over 11 runs per method. It measures elapsed time and managed bytes allocated on the calling thread. Those values depend on caching and the machine. Managed allocations exclude native memory and do not represent peak RAM. The Win32 scan computes additional metrics, so these timings compare two complete approaches.

## References

- [Microsoft Learn · Hard links and junctions](https://learn.microsoft.com/en-us/windows/win32/fileio/hard-links-and-junctions)
- [Microsoft Learn · How hard links affect Explorer's WinSxS folder totals](https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/determine-the-actual-size-of-the-winsxs-folder)
- [Microsoft Learn · FILE_ID_EXTD_DIR_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_id_extd_dir_info)
- [Raymond Chen · Computing the size of a directory is more than just adding file sizes](https://devblogs.microsoft.com/oldnewthing/20041228-00/?p=36863)

[MIT License](LICENSE)
