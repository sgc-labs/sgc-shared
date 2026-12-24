// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Text.RegularExpressions;
using static Sgc.Core.SafeFs;

namespace Sgc.Core.Tests;

/// <summary>
/// Each Windows call of the handle walk made to fail in turn (<see cref="Faults"/>). A healthy disk never shows these paths: the call
/// before has just worked on the same file.
/// </summary>
public sealed class SafeFsFaultTests
{
    private const int DeviceError = 1117;   // ERROR_IO_DEVICE: what no other cause in these tests gives

    /// <summary>What one name on the way costs, and what the drive and the last name cost.</summary>
    private static readonly NativeCall[] Drive = [NativeCall.OpenDrive, NativeCall.ReadKind, NativeCall.ReadPath],
        Name = [NativeCall.OpenName, NativeCall.ReadKind], End = [NativeCall.ReadPath];

    private static int NamesIn(string path) => path.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length - 1;

    private static NativeCall[] Walk(string path) => [.. Drive, .. Enumerable.Repeat(Name, NamesIn(path)).SelectMany(n => n), .. End];

    /// <summary>
    /// Runs it once whole, then once for each Windows call it makes, that call failing.
    /// Each time it must fail as it says it does and leave no handle open.
    /// </summary>
    /// <param name="calls">The Windows calls it makes, in order.</param>
    /// <param name="run">The work; what it gives back is closed here.</param>
    /// <param name="before">Puts the disk as the work expects it.</param>
    /// <param name="after">Looks at the disk after a failure, given which call failed.</param>
    private static void FailsAtEachCall(NativeCall[] calls, Func<IDisposable?> run, Action? before = null, Action<int>? after = null)
    {
        before?.Invoke();
        using (Faults whole = new())
        {
            run()?.Dispose();
            Assert.Equal(calls, whole.Calls);
            Assert.All(whole.Handles, h => Assert.True(h.IsClosed));
        }
        for (int i = 0; i < calls.Length; i++)
        {
            before?.Invoke();
            using (Faults faults = new(i, DeviceError))
            {
                IOException e = Assert.ThrowsAny<IOException>(() => run()?.Dispose());
                Assert.Equal(i + 1, faults.Calls.Count);   // nothing goes on after it
                Assert.All(faults.Handles, h => Assert.True(h.IsClosed, $"a handle is open after call {i}, {calls[i]}"));
                if (Array.IndexOf(calls, NativeCall.Rename) is >= 0 and int rename && i > rename)
                {
                    Exception? look = Assert.IsType<RenameNotConfirmedException>(e).InnerException;   // renamed, and says so
                    Assert.Equal(DeviceError, Assert.IsType<Win32Exception>(look?.InnerException).NativeErrorCode);
                }
                else if (calls[i] == NativeCall.ReadPath)
                {
                    Assert.Contains("somewhere else", Assert.IsType<UnsafePathException>(e).Message, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Equal(DeviceError, Assert.IsType<Win32Exception>(Assert.IsType<IOException>(e).InnerException).NativeErrorCode);
                }
                Assert.False(IsNotThere(e));
            }
            after?.Invoke(i);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOpenFromTheDriveDown(bool directory)
    {
        using TestFolder folder = new();
        string path = directory ? folder.MakeDirectory("a", "b") : folder.MakeFile(@"a\b");
        FailsAtEachCall(Walk(path), () => OpenRoot(path, directory, directory ? SafeAccess.None : SafeAccess.Read));
    }

    [Fact]
    public void AnOpenOfADrive()
    {
        string drive = Path.GetPathRoot(Environment.SystemDirectory)!;
        FailsAtEachCall([.. Drive, .. End], () => OpenRoot(drive, directory: true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOpenOfAChild(bool directory)
    {
        using TestFolder folder = new();
        _ = directory ? folder.MakeDirectory("child") : folder.MakeFile("child");
        using SafeNode parent = OpenRoot(folder.Path, directory: true);
        FailsAtEachCall(Name, () => OpenChild(parent, "child", directory));
        OpenChild(parent, "child", directory).Dispose();   // the folder it was opened from still works
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheMakingOfAChild(bool directory)
    {
        using TestFolder folder = new();
        string child = folder.Combine("child");
        using SafeNode parent = OpenRoot(folder.Path, directory: true);
        FailsAtEachCall(Name, () => CreateChild(parent, "child", directory, securityDescriptor: null),
            before: () => { if (directory && Directory.Exists(child)) { Directory.Delete(child); } else { File.Delete(child); } },
            after: at => Assert.Equal(at == 1, Path.Exists(child)));   // made, and then the look at it failed: left there, empty
    }

    [Fact]
    public void ARename()
    {
        using TestFolder folder = new();
        string from = folder.Combine("from"), to = folder.Combine("to");
        using SafeNode parent = OpenRoot(folder.Path, directory: true);
        NativeCall[] calls = [.. Name, NativeCall.OpenThread, NativeCall.Rename, .. Name];
        FailsAtEachCall(calls, () =>
        {
            RenameChild(parent, "from", "to", replace: true);
            return null;
        },
            before: () =>
            {
                File.WriteAllText(from, "new");
                File.WriteAllText(to, "old");
            },
            after: at =>
            {
                bool moved = at > Array.IndexOf(calls, NativeCall.Rename);   // only the look at it afterwards failed
                Assert.Equal(!moved, File.Exists(from));
                Assert.Equal(moved ? "new" : "old", File.ReadAllText(to));
            });
    }

    /// <summary>Part of a folder's names is never given as all of them: a check of a whole folder goes by this list.</summary>
    [Fact]
    public void AListing()
    {
        using TestFolder folder = new();
        _ = folder.MakeFile("one");
        using SafeNode parent = OpenRoot(folder.Path, directory: true);
        FailsAtEachCall([NativeCall.List, NativeCall.List], () =>
        {
            Assert.Equal("one", Assert.Single(ListChildren(parent)).Name);
            return null;
        });
    }

    [Fact]
    public void ADelete()
    {
        using TestFolder folder = new();
        string child = folder.Combine("child");
        using SafeNode parent = OpenRoot(folder.Path, directory: true);
        FailsAtEachCall([NativeCall.OpenName, NativeCall.OpenThread, NativeCall.Delete], () =>
        {
            DeleteChild(parent, "child");
            return null;
        },
            before: () => File.WriteAllText(child, "x"),
            after: _ => Assert.True(File.Exists(child)));
    }

    /// <summary>An older Windows 10, or a drive that is not NTFS, does not know the POSIX delete (error 1, 50 or 87).</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    [InlineData(87)]
    public void ADeleteWhereOnlyTheClassicOneWorks(int error)
    {
        using TestFolder folder = new();
        string child = folder.MakeFile("child");
        File.SetAttributes(child, FileAttributes.ReadOnly);
        using SafeNode parent = OpenRoot(folder.Path, directory: true);
        NativeCall[] calls = [NativeCall.OpenName, NativeCall.OpenThread, NativeCall.Delete,
            NativeCall.OpenThread, NativeCall.DeleteClassic];
        using (Faults first = new(2, error))
        {
            DeleteChild(parent, "child");
            Assert.Equal(calls, first.Calls);
            Assert.All(first.Handles, h => Assert.True(h.IsClosed));
        }
        Assert.False(File.Exists(child));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChangeOfPermissions(bool directory)
    {
        using TestFolder folder = new();
        string path = directory ? folder.MakeDirectory("child") : folder.MakeFile("child");
        using SafeNode node = OpenRoot(path, directory, SafeAccess.SetSecurity);
        string me = Host.CurrentUserSid;
        byte[] was = GetSecurity(node), other = FromSddl($"O:{me}G:{me}D:P(A;;FA;;;{me})(A;;FR;;;SY)");
        FailsAtEachCall([NativeCall.OpenThread, NativeCall.SetSecurity], () =>
        {
            SetSecurity(node, other);
            return null;
        },
            before: () => SetSecurity(node, was),   // the whole run changed them
            after: _ => Assert.Equal(was, GetSecurity(node)));
        SetSecurity(node, other);
        // the change asked for is one that shows, or "as they were" would prove nothing
        Assert.Equal(ToSddl(other), ToSddl(GetSecurity(node)));
        Assert.NotEqual(ToSddl(was), ToSddl(other));
    }

    [Fact]
    public void ARenameOfAFileThatIsHeld()
    {
        using TestFolder folder = new();
        string from = folder.Combine("from"), to = folder.Combine("to");
        using SafeNode parent = OpenRoot(folder.Path, directory: true);
        NativeCall[] calls = [.. Name, NativeCall.OpenThread, NativeCall.Rename, .. Name];
        SafeNode? file = null;
        try
        {
            FailsAtEachCall(calls, () =>
            {
                RenameChild(parent, file!, "from", "to", replace: true);
                return null;
            },
                before: () =>
                {
                    file?.Dispose();
                    File.Delete(from);
                    File.WriteAllText(to, "old");
                    file = CreateChild(parent, "from", directory: false, securityDescriptor: null, toRename: true);
                    ReplaceAll(file, "new"u8);
                },
                after: at =>
                {
                    Assert.Equal("new"u8.ToArray(), ReadAll(file!, 10));   // the caller's handle stays the caller's
                    file!.Dispose();
                    bool moved = at > Array.IndexOf(calls, NativeCall.Rename);
                    Assert.Equal(!moved, File.Exists(from));
                    Assert.Equal(moved ? "new" : "old", File.ReadAllText(to));
                });
        }
        finally
        {
            file?.Dispose();
        }
    }

    // The look at the name and the rename are two calls. Who swaps the file between them gains nothing:
    // the handle names the file, and the folder's handle the folder.
    [Fact]
    public void AFileSwappedInAfterTheLookIsNotTheOnePutInPlace()
    {
        using TestFolder folder = new();
        _ = folder.MakeDirectory("elsewhere");
        using SafeNode parent = OpenRoot(folder.Path, directory: true);
        using SafeNode file = CreateChild(parent, "from", directory: false, securityDescriptor: null, toRename: true);
        ReplaceAll(file, "written"u8);
        using (Faults swap = new()
        {
            Before = call =>
            {
                if (call != NativeCall.Rename) { return; }
                File.Move(folder.Combine("from"), folder.Combine("elsewhere", "aside"));
                _ = folder.MakeFile("from", "somebody else's");
            },
        })
        {
            RenameChild(parent, file, "from", "to", replace: true);
        }
        file.Dispose();
        Assert.Equal("written", File.ReadAllText(folder.Combine("to")));
        Assert.Equal("somebody else's", File.ReadAllText(folder.Combine("from")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder.Combine("elsewhere")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFileSwappedInAfterTheRenameIsNotTakenForTheOnePutInPlace(bool another)
    {
        using TestFolder folder = new();
        using SafeNode parent = OpenRoot(folder.Path, directory: true);
        using SafeNode file = CreateChild(parent, "from", directory: false, securityDescriptor: null, toRename: true);
        bool renamed = false;
        using Faults swap = new()
        {
            Before = call =>
            {
                if (renamed && call == NativeCall.OpenName)
                {
                    File.Move(folder.Combine("to"), folder.Combine("aside"));
                    if (another) { _ = folder.MakeFile("to", "somebody else's"); }
                }
                renamed = call == NativeCall.Rename;
            },
        };
        IOException e = Assert.Throws<RenameNotConfirmedException>(() => RenameChild(parent, file, "from", "to", replace: true));
        Assert.False(IsNotThere(e));
    }

    /// <summary>The checks give a reason instead, and never the answer "only administrators can change this".</summary>
    [Fact]
    public void ACheckOfAFolderAndAllAboveIt()
    {
        string path = Environment.SystemDirectory;
        NativeCall[] security = [NativeCall.ReadSecurity, NativeCall.ReadSecurity];   // its length, then itself
        List<NativeCall> calls = [.. Drive, .. security];
        for (int left = NamesIn(path); left > 0; left--)
        {
            calls.AddRange(left > 1 ? [.. Name, .. security] : [.. Name, .. End, .. security]);
        }

        using (Faults whole = new())
        {
            Assert.Null(AdminOnly.CheckChain(path));
            Assert.Equal(calls, whole.Calls);
            Assert.All(whole.Handles, h => Assert.True(h.IsClosed));
        }
        for (int i = 0; i < calls.Count; i++)
        {
            using (Faults faults = new(i, DeviceError))
            {
                string? reason = AdminOnly.CheckChain(path);
                Assert.NotNull(reason);
                Assert.Contains(calls[i] == NativeCall.ReadPath ? "somewhere else" : "error 1117", reason, StringComparison.Ordinal);
                Assert.Equal(i + 1, faults.Calls.Count);
                Assert.All(faults.Handles, h => Assert.True(h.IsClosed, $"a handle is open after call {i}, {calls[i]}"));
            }
            using Faults opened = new(i, DeviceError);
            Assert.ThrowsAny<IOException>(() => AdminOnly.OpenChecked(path, directory: true));
            Assert.All(opened.Handles, h => Assert.True(h.IsClosed, $"a handle is open after call {i}, {calls[i]}"));
        }
    }

    /// <summary>Windows gives a handle with "somebody still holds a lock" too, one for each try. None is used and none is left.</summary>
    [Fact]
    public void AnOpenThatIsGivenUpLeavesNoHandle()
    {
        using TestFolder folder = new();
        string held = folder.MakeFile("held");
        using IDisposable holder = Host.HoldOplock(held);
        using Faults watch = new();
        Assert.ThrowsAny<IOException>(() => OpenRoot(held, directory: false, SafeAccess.Read));
        Assert.Equal(NamesIn(held) + HeldTries, watch.Calls.Count(c => c == NativeCall.OpenName));
        Assert.Contains(watch.Handles.TakeLast(HeldTries), h => !h.IsInvalid);
        Assert.All(watch.Handles, h => Assert.True(h.IsClosed));
    }

    [Fact]
    public void WithoutAFaultNothingFailsAndOneThreadHasOneAtATime()
    {
        Assert.False(Faults.Fails(NativeCall.OpenName));
        using (Faults faults = new(0, DeviceError))
        {
            Assert.Throws<InvalidOperationException>(() => new Faults());
            Assert.Empty(faults.Calls);
            bool elsewhere = true;
            Thread other = new(() => elsewhere = Faults.Fails(NativeCall.OpenName));
            other.Start();
            other.Join();
            Assert.False(elsewhere);   // another thread's work is not touched
            Assert.True(Faults.Fails(NativeCall.OpenName));
        }
        Assert.False(Faults.Fails(NativeCall.OpenName));
    }

    [Fact]
    public void NothingThatShipsMakesOne()
    {
        string src = Path.Combine(RepoRoot.Library, "src");
        // any use of the name but the three that do nothing without one
        Regex made = new(@"\bFaults\b(?!\.(Fails|Status|Seen)\()", RegexOptions.CultureInvariant);
        foreach (string use in new[] { "using SafeFs.Faults faults = new(1);", "_ = new Faults(1);", "Faults? f = new(1);",
            "static SafeFs.Faults Make() => new(1);", "using F = Sgc.Core.SafeFs.Faults;" })
        {
            Assert.Matches(made, use);
        }
        Assert.DoesNotMatch(made, "if (Faults.Fails(call)) { status = Faults.Status(); } Faults.Seen(handle);");
        string[] files = [.. Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != "SafeFsFaults.cs" && !f.Contains(@"\obj\", StringComparison.Ordinal))];
        Assert.Contains(files, f => Path.GetFileName(f) == "SafeFs.cs");
        Assert.DoesNotContain(files, f => made.IsMatch(File.ReadAllText(f)));
    }
}
