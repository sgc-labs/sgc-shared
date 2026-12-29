// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Sgc.Core.Tests;

/// <summary>
/// Downloading a setup file: where it goes, that nothing but the vouched-for file is ever given out, that nobody can swap it once it is
/// checked, and that nothing stays behind. Every request goes to a stand-in or to this PC's own loopback address.
/// </summary>
public sealed class UpdateDownloadTests : IDisposable
{
    private static readonly ReleaseSource Source = new("sgc-labs", "PuddleJumper", "puddle-jumper-v", "PuddleJumperSetup-",
        "PuddleJumper", "Puddle Jumper");
    private static readonly TimeSpan Patient = TimeSpan.FromSeconds(30);
    private readonly TestFolder _person = new();
    private readonly byte[] _bytes = RandomNumberGenerator.GetBytes(300_000);

    private UpdateFolder Folder => new(Source, _person.Path, () => false);

    private string Updates => _person.Combine("SGC Labs", "Puddle Jumper", "Updates");

    public void Dispose() => _person.Dispose();

    private static ReleaseVersion V(string text) =>
        ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

    private ProvenSetup Proven(long? size = null) => new(V("0.9.4"), size ?? _bytes.Length, SHA256.HashData(_bytes));

    private static HttpResponseMessage Ok(HttpContent content) => new(HttpStatusCode.OK) { Content = content };

    private sealed class Stand(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    /// <summary>A body that does not say its length, and may wait for ever or break off at its end, or come one byte at a time.</summary>
    private sealed class Body(byte[] bytes, bool hangs = false, bool breaks = false, bool drips = false) : HttpContent
    {
        public long Taken { get; private set; }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            throw new NotSupportedException("It is only ever read as it comes.");

        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new Made(this));

        private sealed class Made(Body body) : MemoryStream
        {
            private readonly MemoryStream _from = new(body.Bytes);

            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                if (body.Drips) { await Task.Delay(10, cancellationToken); }
                int read = _from.Read(body.Drips ? buffer.Span[..1] : buffer.Span);
                body.Taken += read;
                if (read == 0 && body.Hangs) { await Task.Delay(Timeout.Infinite, cancellationToken); }
                if (read == 0 && body.Breaks) { throw new IOException("The connection was cut."); }
                return read;
            }
        }

        private byte[] Bytes => bytes;

        private bool Hangs => hangs;

        private bool Breaks => breaks;

        private bool Drips => drips;
    }

    private Task<(DownloadEnd End, UpdateFile? File)> Run(
        HttpContent content, ProvenSetup? setup = null, UpdateFolder? folder = null, Action<long>? progress = null,
        DownloadLimits? limits = null, CancellationToken cancel = default) =>
        Run(new Stand(_ => Ok(content)), setup, folder, progress, limits, cancel);

    private async Task<(DownloadEnd End, UpdateFile? File)> Run(
        HttpMessageHandler stand, ProvenSetup? setup = null, UpdateFolder? folder = null, Action<long>? progress = null,
        DownloadLimits? limits = null, CancellationToken cancel = default)
    {
        using HttpMessageInvoker http = new(stand);
        return await UpdateDownload.RunAsync(http, Source, setup ?? Proven(), folder ?? Folder, progress ?? (_ => { }),
            limits ?? new(Patient, Patient), cancel);
    }

    private void NothingStays()
    {
        Assert.Empty(Directory.EnumerateDirectories(Updates));
        Assert.True(Folder.RemoveLeftovers());
        Assert.False(Directory.Exists(Updates));
    }

    // --- the good way ---

    [Fact]
    public async Task TheVouchedForFileIsDownloadedFromItsOneAddressAndGivenOut()
    {
        List<long> told = [];
        Stand stand = new(r => r.RequestUri!.Host == "github.com"
            ? new HttpResponseMessage(HttpStatusCode.Found) { Headers =
                { Location = new Uri("https://release-assets.githubusercontent.com/a/b?c=d") } }
            : Ok(new ByteArrayContent(_bytes)));
        (DownloadEnd end, UpdateFile? file) = await Run(stand, progress: told.Add);
        using (file)
        {
            Assert.Equal(DownloadEnd.Ready, end);
            string path = file!.PathToStart()!;
            Assert.Equal("PuddleJumperSetup-0.9.4.exe", Path.GetFileName(path));
            Assert.Matches("^[0-9a-f]{32}$", Path.GetFileName(Path.GetDirectoryName(path)!));
            Assert.Equal(Updates, Path.GetDirectoryName(Path.GetDirectoryName(path)!));
            Assert.Single(Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(path)!));
            Assert.Equal(_bytes, await File.ReadAllBytesAsync(path));
        }
        Assert.Equal(new Uri("https://github.com/sgc-labs/PuddleJumper/releases/download/puddle-jumper-v0.9.4/PuddleJumperSetup-0.9.4.exe"),
            stand.Asked[0].RequestUri);
        Assert.Equal(["User-Agent"], stand.Asked[1].Headers.Select(h => h.Key));
        Assert.Equal(_bytes.Length, told[^1]);
        Assert.Equal(told.Distinct(), told);
        Assert.Equal(told.Order(), told);
        NothingStays();
    }

    [Fact]
    public async Task EachDownloadHasAFolderOfItsOwn()
    {
        (_, UpdateFile? one) = await Run(new ByteArrayContent(_bytes));
        string first = one!.PathToStart()!;
        one.Dispose();
        (_, UpdateFile? two) = await Run(new ByteArrayContent(_bytes));
        Assert.NotEqual(first, two!.PathToStart());
        two.Dispose();
    }

    // --- nothing but the vouched-for file ---

    [Fact]
    public async Task AFileWithOneByteChangedIsNotGivenOut()
    {
        byte[] other = [.. _bytes];
        other[^1] ^= 1;
        (DownloadEnd end, UpdateFile? file) = await Run(new ByteArrayContent(other));
        Assert.Equal((DownloadEnd.FailedCheck, null), (end, file));
        NothingStays();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task ALengthThatIsNotTheVouchedForOneIsRefusedUnread(int more)
    {
        ByteArrayContent content = new(_bytes);
        (DownloadEnd end, UpdateFile? file) = await Run(content, Proven(_bytes.Length - more),
            progress: _ => Assert.Fail("Nothing of it is read."));
        Assert.Equal((DownloadEnd.FailedCheck, null), (end, file));
        NothingStays();
    }

    [Fact]
    public async Task ABodyWithoutEndIsReadOneBytePastTheSizeAtMost()
    {
        Body body = new(new byte[5_000_000]);
        (DownloadEnd end, _) = await Run(body);
        Assert.Equal(DownloadEnd.FailedCheck, end);
        Assert.Equal(_bytes.Length + 1, body.Taken);
        NothingStays();
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.PartialContent)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task AnyAnswerButOkStopsIt(HttpStatusCode code)
    {
        (DownloadEnd end, UpdateFile? file) =
            await Run(new Stand(_ => new HttpResponseMessage(code) { Content = new ByteArrayContent(_bytes) }));
        Assert.Equal((DownloadEnd.Stopped, null), (end, file));
        NothingStays();
    }

    [Fact]
    public async Task ARedirectAwayFromGithubStopsIt()
    {
        Stand stand =
            new(_ => new HttpResponseMessage(HttpStatusCode.Found) { Headers =
                { Location = new Uri("https://example.com/PuddleJumperSetup-0.9.4.exe") } });
        Assert.Equal(DownloadEnd.Stopped, (await Run(stand)).End);
        Assert.Single(stand.Asked);
        NothingStays();
    }

    // --- ended early ---

    [Fact]
    public async Task ABodyThatEndsEarlyOrBreaksOffStopsIt()
    {
        Assert.Equal(DownloadEnd.Stopped, (await Run(new Body(_bytes[..1000]))).End);
        Assert.Equal(DownloadEnd.Stopped, (await Run(new Body(_bytes[..1000], breaks: true))).End);
        NothingStays();
    }

    [Fact]
    public async Task TooLongWithoutDataStopsIt()
    {
        (DownloadEnd end, _) = await Run(new Body(_bytes[..1000], hangs: true), limits: new(TimeSpan.FromMilliseconds(200), Patient));
        Assert.Equal(DownloadEnd.Stopped, end);
        NothingStays();
    }

    [Fact]
    public async Task ALittleNowAndThenDoesNotKeepItGoingForEver()
    {
        Body body = new(_bytes, drips: true);
        (DownloadEnd end, _) = await Run(body, limits: new(Patient, TimeSpan.FromMilliseconds(500)));
        Assert.Equal(DownloadEnd.Stopped, end);
        Assert.InRange(body.Taken, 0, 1000);
        NothingStays();
    }

    [Theory]
    [InlineData(39, DownloadEnd.NoSpace)]
    [InlineData(112, DownloadEnd.NoSpace)]
    [InlineData(1295, DownloadEnd.NoSpace)]
    [InlineData(32, DownloadEnd.Stopped)]
    [InlineData(742, DownloadEnd.Stopped)]
    [InlineData(995, DownloadEnd.Stopped)]
    [InlineData(5, DownloadEnd.FailedCheck)]
    [InlineData(1117, DownloadEnd.FailedCheck)]
    public void AFullDiskAndAFileInUseAreToldApart(int error, object end)
    {
        Assert.Equal(end, UpdateDownload.EndOf(new IOException("x", unchecked((int)0x80070000) | error), DownloadEnd.FailedCheck));
        Assert.Equal(end, UpdateDownload.EndOf(new IOException("x", new Win32Exception(error)), DownloadEnd.FailedCheck));
        Assert.Equal(DownloadEnd.FailedCheck,
            UpdateDownload.EndOf(new UnauthorizedAccessException("x", new Win32Exception(error)), DownloadEnd.FailedCheck));
    }

    [Fact]
    public void AFileSomethingElseKeepsOpenCountsAsInUse()
    {
        string path = _person.MakeFile("new.exe");
        using SafeNode folder = SafeFs.OpenRoot(_person.Path, directory: true);
        using FileStream scan = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        Exception refused = Assert.ThrowsAny<IOException>(() => SafeFs.HoldChild(folder, "new.exe", directory: false).Dispose());
        Assert.Equal(DownloadEnd.Stopped, UpdateDownload.EndOf(refused, DownloadEnd.FailedCheck));
    }

    [Fact]
    public async Task CancellingEndsItAndLeavesNothing()
    {
        using CancellationTokenSource cancel = new();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(new Body(_bytes[..10_000], hangs: true),
            progress: _ => cancel.Cancel(), cancel: cancel.Token));
        NothingStays();
    }

    [Fact]
    public async Task AConnectionCutHalfwayStopsItOverARealSocket()
    {
        using TcpListener server = new(IPAddress.Loopback, 0);
        server.Start();
        Task answering = Task.Run(async () =>
        {
            using TcpClient client = await server.AcceptTcpClientAsync();
            NetworkStream stream = client.GetStream();
            _ = await stream.ReadAsync(new byte[4096]);
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {_bytes.Length}\r\n\r\n"));
            await stream.WriteAsync(_bytes.AsMemory(0, 100_000));
        });
        using SocketsHttpHandler real = new() { UseProxy = false };
        Assert.Equal(DownloadEnd.Stopped, (await Run(new ToThisPc(((IPEndPoint)server.LocalEndpoint).Port, real))).End);
        await answering;
        NothingStays();
    }

    private sealed class ToThisPc(int port, HttpMessageHandler real) : DelegatingHandler(real)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new Uri($"http://127.0.0.1:{port}/");
            return base.SendAsync(request, cancellationToken);
        }
    }

    // --- held ---

    [Fact]
    public async Task ACheckedFileCannotBeChangedSwappedMovedOrDeletedYetCanBeReadAndStarted()
    {
        (_, UpdateFile? file) = await Run(new ByteArrayContent(_bytes));
        using (file)
        {
            string path = file!.PathToStart()!, room = Path.GetDirectoryName(path)!, other = _person.MakeFile("other.exe", "other");
            Assert.ThrowsAny<IOException>(() => new FileStream(path, FileMode.Open, FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete).Dispose());
            Assert.ThrowsAny<IOException>(() => File.Delete(path));
            Assert.ThrowsAny<IOException>(() => File.Move(path, path + ".old"));
            Refused(() => File.Move(other, path, overwrite: true));
            Refused(() => File.Replace(other, path, null));
            foreach (string folder in new[] { room, Updates, Path.GetDirectoryName(Updates)!, _person.Combine("SGC Labs") })
            {
                Refused(() => Directory.Move(folder, folder + ".old"));
            }
            // as Windows opens a program to start it
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) { }
            Assert.Equal(path, file.PathToStart());
            Assert.Equal(_bytes, await File.ReadAllBytesAsync(path));
        }
        NothingStays();

        static void Refused(Action act) =>
            Assert.True(Record.Exception(act) is IOException or UnauthorizedAccessException, "It was let through.");
    }

    [Fact]
    public async Task ProgressIsToldOnceForEachPercent()
    {
        List<long> told = [];
        byte[] small = _bytes[..400];
        ProvenSetup setup = new(V("0.9.4"), small.Length, SHA256.HashData(small));
        (DownloadEnd end, UpdateFile? file) = await Run(new Body(small, drips: true), setup, progress: told.Add);   // comes in 400 pieces
        using (file) { Assert.Equal(DownloadEnd.Ready, end); }
        Assert.Equal(Enumerable.Range(1, 100).Select(i => i * 4L), told);
    }

    [Fact]
    public async Task AFileSwappedBetweenWritingAndHoldingIsNotGivenOut()
    {
        using UpdateFile file = Folder.NewFile(Proven());
        file.Reserve();
        file.Write(_bytes, 0);
        string path = Directory.EnumerateFiles(Updates, "*.exe", SearchOption.AllDirectories).Single();
        // Something that waits for the moment the file is let go of, as it is between being written and being held, and puts another in its
        // place: even one with the right bytes is not the one that was written.
        bool swapped = false, over = false;
        Thread swapper = new(() =>
        {
            while (!Volatile.Read(ref over))
            {
                try
                {
                    File.Move(path, _person.Combine("taken.exe"));
                    File.WriteAllBytes(path, _bytes);
                    Volatile.Write(ref swapped, true);
                    return;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Yield(); }
            }
        });
        swapper.Start();
        bool proven = false;   // who wins is luck: AnotherFileInItsPlaceIsNotGivenOutEvenWithTheRightBytes shows the rule itself every time
        Exception? refused = await Record.ExceptionAsync(async () => proven = await file.ProveAsync(CancellationToken.None));
        Volatile.Write(ref over, true);
        swapper.Join();
        Assert.False(proven && swapped, "A swapped file was given out.");
        Assert.True(refused is null or IOException or UnauthorizedAccessException, refused?.ToString());
        file.Dispose();
        Assert.Null(file.PathToStart());
    }

    [Fact]
    public async Task AnotherFileInItsPlaceIsNotGivenOutEvenWithTheRightBytes()
    {
        string room = _person.MakeDirectory("room");
        await File.WriteAllBytesAsync(Path.Join(room, "x.exe"), _bytes);
        using SafeNode root = SafeFs.OpenRoot(_person.Path, directory: true);
        SafeNode held = SafeFs.HoldChild(root, "room", directory: true);
        SafeNode written = SafeFs.CreateChild(held, "written", directory: false, securityDescriptor: null, exclusive: true);
        using UpdateFile file = new(Proven(), Path.Join(room, "x.exe"), SafeFs.HoldChild(root, "room", directory: true),
            SafeFs.CreateChild(root, "busy", directory: false, securityDescriptor: null), held, written);
        file.Write(_bytes, 0);
        Assert.False(await file.ProveAsync(CancellationToken.None));
        Assert.Null(file.PathToStart());
    }

    [Theory]
    [InlineData("version.dll", false)]
    [InlineData("PuddleJumperSetup-0.9.4.exe.local", true)]
    public async Task ACheckedFileWithAnythingBesideItIsNotStarted(string name, bool folder)
    {
        (_, UpdateFile? file) = await Run(new ByteArrayContent(_bytes));
        using (file)
        {
            string path = file!.PathToStart()!, planted = Path.Combine(Path.GetDirectoryName(path)!, name);
            if (folder) { Directory.CreateDirectory(planted); } else { await File.WriteAllTextAsync(planted, "x"); }
            Assert.Null(file.PathToStart());
            if (folder) { Directory.Delete(planted); } else { File.Delete(planted); }
            Assert.Equal(path, file.PathToStart());
        }
    }

    [Fact]
    public async Task ACheckedFileMadeIntoALinkIsNotStarted()
    {
        (_, UpdateFile? file) = await Run(new ByteArrayContent(_bytes));
        using (file)
        {
            string path = file!.PathToStart()!;
            Host.SetReparseTag(path);   // needs no right that holding the file keeps back
            Assert.Null(file.PathToStart());
        }
    }

    [Fact]
    public async Task ACheckedFileWindowsKnowsByAnotherPathIsNotStarted()
    {
        (DownloadEnd end, UpdateFile? file) = await Run(new ByteArrayContent(_bytes),
            folder: new(Source, Path.Join(_person.Path, "."), () => false));
        using (file)
        {
            Assert.Equal(DownloadEnd.Ready, end);
            Assert.Null(file!.PathToStart());
        }
    }

    [Fact]
    public void AFileIsNeverGivenOutUnproven()
    {
        using UpdateFile file = Folder.NewFile(Proven());
        Assert.Null(file.PathToStart());
        file.Reserve();
        file.Write(_bytes, 0);
        Assert.Null(file.PathToStart());
    }

    [Fact]
    public async Task AScannerThatKeepsTheNewFileOpenForAWhileIsWaitedFor()
    {
        const string name = "new.exe";
        await File.WriteAllBytesAsync(_person.Combine(name), _bytes);
        using SafeNode room = SafeFs.OpenRoot(_person.Path, directory: true);
        Task<SafeNode> holding;
        using (new FileStream(_person.Combine(name), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            holding = UpdateFolder.HoldAsync(room, name, CancellationToken.None);
            Assert.False(holding.IsCompleted);   // refused once, and waiting
        }
        using SafeNode held = await holding.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Throws<IOException>(() => File.Delete(_person.Combine(name)));
    }

    /// <summary>With a full disk the file cannot be made, and then it is not there: the full disk is what is told.</summary>
    [Fact]
    public void AFileThatCannotBeMadeSaysWhyNotThatItIsMissing()
    {
        IOException full = new("full", new System.ComponentModel.Win32Exception(112));
        IOException told = Assert.Throws<IOException>(() => UpdateFolder.OpenOrMake<int>(() => throw new FileNotFoundException(), () => throw full));
        Assert.Same(full, told);
        Assert.Equal(DownloadEnd.NoSpace, UpdateDownload.EndOf(told, DownloadEnd.NoFolder));
        int opened = 0;
        Assert.Equal(7, UpdateFolder.OpenOrMake(() => opened++ == 0 ? throw new FileNotFoundException() : 7, () => throw new IOException("exists")));
    }

    /// <summary>Time that passes only while a file is tried; a pause is over at once and counts as its length.</summary>
    private sealed class TryClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Now += dueTime;
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    [Theory]
    [InlineData(0, 26)]     // the pauses alone: 0.0 s, 0.2 s and so on to 5.0 s
    [InlineData(1000, 5)]   // slow tries end at 1.0, 2.2, 3.4, 4.6 and 5.8 s
    [InlineData(9000, 1)]
    public async Task AFileThatStaysHeldIsGivenUpByTheClockHoweverLongATryTakes(int tryTakes, int tries)
    {
        TryClock clock = new();
        int tried = 0;
        await Assert.ThrowsAsync<IOException>(() => UpdateFolder.HoldAsync(
            () =>
            {
                tried++;
                clock.Now += TimeSpan.FromMilliseconds(tryTakes);
                throw new IOException("held");
            },
            clock,
            CancellationToken.None).WaitAsync(Patient));
        Assert.Equal(tries, tried);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9000)]   // the time is up as well: still a cancel, not a failed download
    public async Task ACancelWhileAHeldFileIsTriedIsSeenRightAfterThatTry(int tryTakes)
    {
        TryClock clock = new();
        using CancellationTokenSource stop = new();
        int tried = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => UpdateFolder.HoldAsync(
            () =>
            {
                tried++;
                clock.Now += TimeSpan.FromMilliseconds(tryTakes);
                stop.Cancel();
                throw new IOException("held");
            },
            clock,
            stop.Token).WaitAsync(Patient));
        Assert.Equal(1, tried);
    }

    [Fact]
    public async Task AFileSomethingCanStillWriteToThroughItsMemoryIsNeverHeld()
    {
        // Opened for writing in the moment before it is held, mapped, and the handle closed again:
        // no open handle is left, yet the bytes could still be changed.
        const string name = "new.exe";
        string path = _person.Combine(name);
        await File.WriteAllBytesAsync(path, _bytes);
        using SafeNode room = SafeFs.OpenRoot(_person.Path, directory: true);
        using (MemoryMappedFile map = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.ReadWrite))
        using (MemoryMappedViewAccessor view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.ReadWrite))
        {
            map.Dispose();   // closes the file and the section; only the view is left
            Assert.Throws<IOException>(() => SafeFs.HoldChild(room, name, directory: false).Dispose());
            view.Write(0, (byte)(_bytes[0] ^ 1));   // it could indeed have been changed
        }
        using SafeNode held = SafeFs.HoldChild(room, name, directory: false);
        Assert.NotEqual(_bytes[0], (await File.ReadAllBytesAsync(path))[0]);
    }

    [Fact]
    public async Task LettingGoLeavesTheFileForTheSetupThatRunsFromIt()
    {
        (_, UpdateFile? file) = await Run(new ByteArrayContent(_bytes));
        string path = file!.PathToStart()!;
        file.LetGo();
        file.Dispose();
        Assert.Null(file.PathToStart());
        Assert.True(File.Exists(path));
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(Folder.RemoveLeftovers());
            Assert.True(File.Exists(path));
        }
        Assert.True(Folder.RemoveLeftovers());
        Assert.False(Directory.Exists(Updates));
    }

    // --- the folder ---

    [Theory]
    [InlineData(false)]
    [InlineData(true)]    // left by an update that ended in the middle
    public async Task OneUpdateAtATimeForEachPerson(bool left)
    {
        if (left) { _person.MakeFile(@"SGC Labs\Puddle Jumper\Updates\busy"); }
        (_, UpdateFile? file) = await Run(new ByteArrayContent(_bytes));
        using (file)
        {
            string path = file!.PathToStart()!;
            Assert.Equal((DownloadEnd.Stopped, null), await Run(new ByteArrayContent(_bytes)));
            Assert.False(Folder.RemoveLeftovers());
            Assert.Equal(path, file.PathToStart());
        }
        NothingStays();
    }

    [Fact]
    public async Task ACopyWithAdministratorRightsNeitherDownloadsNorCleansUp()
    {
        UpdateFolder elevated = new(Source, _person.Path, () => true);
        Assert.Equal((DownloadEnd.NoFolder, null), await Run(new ByteArrayContent(_bytes), folder: elevated));
        Assert.False(Directory.Exists(_person.Combine("SGC Labs")));
        string left = _person.MakeFile(@"SGC Labs\Puddle Jumper\Updates\0123456789abcdef0123456789abcdef\PuddleJumperSetup-0.9.3.exe");
        Assert.False(elevated.RemoveLeftovers());
        Assert.True(File.Exists(left));
    }

    [Theory]
    [InlineData("SGC Labs")]
    [InlineData(@"SGC Labs\Puddle Jumper")]
    [InlineData(@"SGC Labs\Puddle Jumper\Updates")]
    public async Task ALinkInThePathIsRefusedAndNothingIsWrittenOrDeletedThroughIt(string where)
    {
        string elsewhere = _person.MakeDirectory("elsewhere");
        string kept = _person.MakeFile(@"elsewhere\0123456789abcdef0123456789abcdef\PuddleJumperSetup-0.9.3.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(_person.Combine(where))!);
        Host.MakeJunction(_person.Combine(where), elsewhere);
        Assert.Equal((DownloadEnd.NoFolder, null), await Run(new ByteArrayContent(_bytes)));
        Assert.False(Folder.RemoveLeftovers());
        Assert.True(File.Exists(kept));
        Assert.Single(Directory.EnumerateFileSystemEntries(elsewhere));
    }

    [Fact]
    public void CleaningUpTakesOnlyWhatAnUpdateNames()
    {
        string room = @"SGC Labs\Puddle Jumper\Updates\", hex = "0123456789abcdef0123456789abcdef";
        string old = _person.MakeFile(room + hex + @"\PuddleJumperSetup-0.9.3.exe");
        string[] kept =
        [
            _person.MakeFile(room + "fedcba9876543210fedcba9876543210\\mine.txt"),
            _person.MakeFile(room + "fedcba9876543210fedcba9876543210\\sub\\PuddleJumperSetup-0.9.3.exe"),
            _person.MakeFile(room + "photos\\PuddleJumperSetup-0.9.3.exe"),
            _person.MakeFile(room + "PuddleJumperSetup-0.9.3.exe"),
            _person.MakeFile(@"elsewhere\PuddleJumperSetup-0.9.3.exe"),
        ];
        Host.MakeJunction(_person.Combine("SGC Labs", "Puddle Jumper", "Updates", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"),
            _person.Combine("elsewhere"));
        Assert.False(Folder.RemoveLeftovers());
        Assert.False(Directory.Exists(Path.GetDirectoryName(old)));
        Assert.All(kept, k => Assert.True(File.Exists(k), k));
    }

    [Fact]
    public void WithNothingLeftThereIsNothingToCleanUpAndNoFolderIsMade()
    {
        Assert.True(Folder.RemoveLeftovers());
        Assert.Empty(Directory.EnumerateFileSystemEntries(_person.Path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // Windows lets one of two names go while the program runs, unless told not to
    public void ASetupThatStillRunsKeepsItsNameAndItsFolder(bool secondName)
    {
        string folder = _person.MakeDirectory("SGC Labs", "Puddle Jumper", "Updates", new string('a', 32)),
            setup = Path.Join(folder, "PuddleJumperSetup-0.9.4.exe");
        File.Copy(Path.Join(Environment.SystemDirectory, "ping.exe"), setup);
        if (secondName) { Host.MakeHardLink(_person.Combine("second.exe"), setup); }
        using Process running = Process.Start(new ProcessStartInfo(setup,
            "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        try
        {
            Assert.False(Folder.RemoveLeftovers());
            Assert.True(File.Exists(setup));
            Assert.False(running.HasExited);
        }
        finally
        {
            running.Kill();
            running.WaitForExit();
        }
        Assert.True(Folder.RemoveLeftovers());
        Assert.False(File.Exists(setup));
    }

    // --- what vouches ---

    [Fact]
    public void AVouchedForFileHasASaneSizeAndAWholeHash()
    {
        byte[] hash = new byte[32];
        foreach (long size in new[] { long.MinValue, -1, 0, ProvenSetup.MostBytes + 1, long.MaxValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ProvenSetup(V("0.9.4"), size, hash));
        }
        foreach (int length in new[] { 0, 31, 33 })
        {
            Assert.Throws<ArgumentException>(() => new ProvenSetup(V("0.9.4"), 1, new byte[length]));
        }
        ProvenSetup setup = new(V("0.9.4"), ProvenSetup.MostBytes, hash);
        hash[0] = 1;
        Assert.Equal(0, setup.Sha256[0]);
    }
}
