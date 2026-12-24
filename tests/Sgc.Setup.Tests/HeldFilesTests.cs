// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.Setup;

namespace Sgc.Setup.Tests;

public sealed class HeldFilesTests : IDisposable
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    private readonly string _folder = Directory.CreateTempSubdirectory("sgc-held-").FullName;
    private readonly List<IReadOnlyList<string>> _found = [];

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void AFreeFileNeedsNoWait()
    {
        Make("App.exe");
        Assert.Empty(HeldFiles.Wait(_folder, Long, _found.Add));
        Assert.Empty(_found);
    }

    [Fact]
    public void AFileThatStaysHeldIsGivenWhenTheTimeIsUp()
    {
        Make("App.exe");
        string held = Make(Path.Combine("current", "App.dll"));
        using FileStream reader = Hold(held);
        Assert.Equal([held], HeldFiles.Wait(_folder, Short, _found.Add));
        Assert.Equal([held], Assert.Single(_found));
    }

    [Fact]
    public void AFileThatIsLetGoEndsTheWait()
    {
        using FileStream reader = Hold(Make("App.exe"));
        Assert.Empty(HeldFiles.Wait(_folder, Long, _ => reader.Dispose()));
    }

    [Fact]
    public void AProgramThatRunsDoesNotHoldItsFile()
    {
        string program = Environment.ProcessPath!;
        Assert.DoesNotContain(program, HeldFiles.Wait(Path.GetDirectoryName(program)!, TimeSpan.Zero, _found.Add));
    }

    [Fact]
    public void AFolderThatIsNotThereHoldsNothing() =>
        Assert.Empty(HeldFiles.Wait(Path.Combine(_folder, "none"), Long, _found.Add));

    private static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

    private string Make(string name)
    {
        string path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }
}
