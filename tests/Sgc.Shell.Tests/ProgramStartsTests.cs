// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace Sgc.Shell.Tests;

/// <summary>
/// The check of every program started (<see cref="ProgramStarts"/>), which each app runs over its own code: that it sees every form a start is
/// written in and nothing in a comment or a string, that it fails on a start that is not listed and on a listed one that has gone, and the
/// library's own list.
/// </summary>
public sealed class ProgramStartsTests
{
    /// <summary>The library's own starts, by file and kind, with how many of each.</summary>
    private static readonly Dictionary<string, int> Intended = new(StringComparer.Ordinal)
    {
        // The family's one start as the signed-in person: an ordinary shell start when this process is not elevated, else the desktop shell's own
        // ShellExecute (the call, and its declaration on IShellDispatch2).
        ["src/Sgc.Core/UnelevatedShell.cs: Process.Start"] = 1,
        ["src/Sgc.Core/UnelevatedShell.cs: new ProcessStartInfo"] = 1,
        ["src/Sgc.Core/UnelevatedShell.cs: native start"] = 2,
        // The start a window is given: handed to UnelevatedShell.Open, once where the app calls it and once where it is named for the tests.
        ["src/Sgc.Core/AsThePerson.cs: UnelevatedShell"] = 2,
        // An app's elevated helper, by its full path with "runas": the one start that asks Windows for administrator rights (docs/elevated-helper.md).
        ["src/Sgc.Core/ElevatedLauncher.cs: Process.Start"] = 1,
        ["src/Sgc.Core/ElevatedLauncher.cs: new ProcessStartInfo"] = 1,
        // sc.exe from System32, with no window and its privileges taken away.
        ["src/Sgc.Core/ScExe.cs: Process.Start"] = 1,
        ["src/Sgc.Core/ScExe.cs: new ProcessStartInfo"] = 1,
        // The setup window's Open buttons and links: the app, a Settings page or a web page, as the signed-in person.
        ["src/Sgc.Setup/SetupApplication.cs: UnelevatedShell"] = 1,
        // The installed app, started unseen as the signed-in person to save a choice the setup may not save itself.
        ["src/Sgc.Setup/SetupChoice.cs: UnelevatedShell"] = 1,
    };

    [Fact]
    public void EveryProgramTheLibraryStartsIsOneItMeansToStart() =>
        ProgramStarts.AssertOnlyTheIntended(Repo.Library, ["src/Sgc.Core", "src/Sgc.Shell", "src/Sgc.Setup"], Intended);

    [Fact]
    public void TheCheckSeesEveryForm()
    {
        IReadOnlyList<ProgramStart> found = ProgramStarts.FindIn("Sample.cs", """
            using P = System.Diagnostics.Process;
            using static System.Diagnostics.Process;
            using Info = global::System.Diagnostics.ProcessStartInfo;
            using Process? a = Process
                .Start(new ProcessStartInfo("x") { UseShellExecute = true });
            Func<ProcessStartInfo, Process?> b = Process.Start;
            Process c = new() { StartInfo = info };
            Process? c2 = new();
            var d = new System.Diagnostics.Process { };
            var d2 = new global::System.Diagnostics.Process();
            ProcessStartInfo e = new("y");
            ProcessStartInfo? e2 = new() { FileName = "y" };
            var e3 = new System.Diagnostics.ProcessStartInfo("y");
            Func<ProcessStartInfo, Process?> f = AsThePerson.Start;
            _ = Sgc.Core.AsThePerson
                .Start(new("z"));
            _ = UnelevatedShell.Open("https://www.example.org/");
            using Process? g = ScExe.StartWithoutPrivileges(info);
            _ = ShellExecuteEx(ref execute);
            _ = CreateProcessAsUser(token, null, line);
            _ = WinExec("x", 1);
            """);
        Assert.Equal(
        [
            "Process.Start:4", "Process.Start:6",
            "new Process:7", "new Process:8", "new Process:9", "new Process:10",
            "new ProcessStartInfo:5", "new ProcessStartInfo:11", "new ProcessStartInfo:12", "new ProcessStartInfo:13",
            "another name for Process:1", "another name for Process:2", "another name for Process:3",
            "AsThePerson:14", "AsThePerson:15",
            "UnelevatedShell:17",
            "ScExe.StartWithoutPrivileges:18",
            "native start:19", "native start:20", "native start:21",
        ], found.Select(s => s.Kind + ":" + s.Line));
        Assert.All(found, s => Assert.Equal("Sample.cs", s.File));
    }

    [Fact]
    public void NothingInACommentOrAStringIsAStart()
    {
        Assert.Empty(ProgramStarts.FindIn("Sample.cs", """"
            // Process.Start("in a comment")
            /* new Process()
               over two lines: Process.Start */
            /// <see cref="Process.Start(ProcessStartInfo)"/> and <c>AsThePerson.Start</c>
            string a = "Process.Start(";
            string b = @"new ProcessStartInfo(""z"")";
            string c = @"""UnelevatedShell.Open"" in a verbatim string that begins with a quotation mark";
            string d = $"{name}: Process.Start";
            string e = """
                new Process()
                """;
            char f = '"'; string g = "ShellExecute"; char h = '\''; string i = "WinExec";
            string j = "a \" quotation mark, then Process.Start";
            ProcessStarted += OnStarted; Processes.Start(); int newProcess = 1;
            """"));
    }

    [Fact]
    public void CodeAfterAStringOrACommentIsStillRead()
    {
        // each kind of string and comment ends where C# ends it: a start after it on the same line is found
        foreach (string before in new[]
        {
            "string a = \"x\";", "string a = @\"x\"\"y\";", "string a = @\"\"\"x\";", "string a = \"\"\"x\"\"\";", "char a = '\"';", "char a = '\\'';",
            "/* x */", "string a = \"\\\\\";", "string a = $@\"{b}\"\"\";", "string a = \"\";",
        })
        {
            ProgramStart found = Assert.Single(ProgramStarts.FindIn("Sample.cs", before + " _ = Process.Start(info);"));
            Assert.Equal("Process.Start", found.Kind);
        }
    }

    [Fact]
    public void TheTextKeepsItsLengthAndItsLines()
    {
        string text = "a /* b\r\nc */ d \"e\" // f\n'g' @\"h\"\"i\" \"\"\"j\nk\"\"\" l";
        string code = ProgramStarts.CodeOnly(text);
        Assert.Equal(text.Length, code.Length);
        Assert.Equal(text.Count(c => c == '\n'), code.Count(c => c == '\n'));
        Assert.DoesNotContain("b", code, StringComparison.Ordinal);
        Assert.DoesNotContain("e", code, StringComparison.Ordinal);
        Assert.DoesNotContain("j", code, StringComparison.Ordinal);
        Assert.Contains("l", code, StringComparison.Ordinal);
    }

    [Fact]
    public void AStartThatIsNotListedFailsAndSoDoesAListedOneThatHasGone()
    {
        string root = Path.Combine(Path.GetTempPath(), "sgc-program-starts-" + Guid.NewGuid().ToString("N"));
        string app = Path.Combine(root, "src", "SampleApp.App");
        try
        {
            Directory.CreateDirectory(Path.Combine(app, "obj"));
            Directory.CreateDirectory(Path.Combine(app, "Windows"));
            File.WriteAllText(Path.Combine(app, "Windows", "About.xaml.cs"), "_ = AsThePerson.Start(new ProcessStartInfo(Address) { UseShellExecute = true });\n");
            File.WriteAllText(Path.Combine(app, "obj", "Generated.cs"), "_ = Process.Start(info);\n");   // build output is not the app's own code
            Dictionary<string, int> listed = new(StringComparer.Ordinal)
            {
                ["src/SampleApp.App/Windows/About.xaml.cs: AsThePerson"] = 1,
                ["src/SampleApp.App/Windows/About.xaml.cs: new ProcessStartInfo"] = 1,
            };
            ProgramStarts.AssertOnlyTheIntended(root, ["src/SampleApp.App"], listed);

            // one more start, in a new file
            File.WriteAllText(Path.Combine(app, "Tool.cs"), "\n\n_ = Process.Start(info);\n");
            Exception added = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => ProgramStarts.AssertOnlyTheIntended(root, ["src/SampleApp.App"], listed));
            Assert.Contains("src/SampleApp.App/Tool.cs: Process.Start: 1 in the code, 0 on the list", added.Message, StringComparison.Ordinal);
            Assert.Contains("src/SampleApp.App/Tool.cs:3 Process.Start", added.Message, StringComparison.Ordinal);   // and where it is
            File.Delete(Path.Combine(app, "Tool.cs"));

            // a second start of a listed kind in a listed file
            File.AppendAllText(Path.Combine(app, "Windows", "About.xaml.cs"), "_ = AsThePerson.Start(other);\n");
            Exception more = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => ProgramStarts.AssertOnlyTheIntended(root, ["src/SampleApp.App"], listed));
            Assert.Contains("About.xaml.cs: AsThePerson: 2 in the code, 1 on the list", more.Message, StringComparison.Ordinal);

            // a listed start that is no longer there: the list says what the code does, so it fails too
            File.WriteAllText(Path.Combine(app, "Windows", "About.xaml.cs"), "// nothing started\n");
            Exception gone = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => ProgramStarts.AssertOnlyTheIntended(root, ["src/SampleApp.App"], listed));
            Assert.Contains("About.xaml.cs: AsThePerson: 0 in the code, 1 on the list", gone.Message, StringComparison.Ordinal);

            // a folder that is not there is a mistake in the test, never a pass
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => ProgramStarts.AssertOnlyTheIntended(root, ["src/SampleApp.Core"], new Dictionary<string, int>()));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
