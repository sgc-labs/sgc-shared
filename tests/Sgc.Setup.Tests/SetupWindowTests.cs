// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace Sgc.Setup.Tests;

/// <summary>
/// The real setup window, drawn (DESIGN_SYSTEM.md sections 5, 10 and 12; issue #42): every screen of every job with neutral sample words. The band says the app's name
/// and carries its mark, the buttons sit in the footer inside the window, the one primary button is the rightmost, and at the largest text size the footer stays in view
/// while the page scrolls. With <c>SGC_LOOKS_DIR</c> set to a folder each screen is written there as <c>setup-{step}-{job}-{set}.png</c> and <c>…-150.png</c>, in the light,
/// dark and high contrast sets; otherwise nothing is written.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]
public sealed class SetupWindowTests
{
    private const string App = "Sample App";

    private static SetupPage Page(string headline, string line = "", string[]? facts = null, string[]? more = null, string primary = "") =>
        new(headline, line, facts ?? [], more ?? [], primary);

    // sample words of the length an app's are, so the pictures show the window as a person sees it: one statement, a short line, the facts, Learn more
    private static readonly SetupWords Words = new()
    {
        Checking = Page("Checking this PC"),
        Install = Page("Install Sample App?", "It is for everyone who uses this PC.",
            ["Sample App does one useful thing on this PC.", "It reads nothing of yours.", "Nothing changes until you start it."],
            ["Sample App is free software under the GNU General Public License, version 3 or later.", "Removing it later removes everything it put on this PC."], "Install"),
        Update = Page("Update Sample App?", "Sample App closes while it updates.", more: ["Your settings are kept."], primary: "Update"),
        Repair = Page("Sample App is installed", "Repair puts back any missing files.", primary: "Repair"),
        Remove = Page("Remove Sample App?", "Everything it put on this PC goes too.", primary: "Remove"),
        Working = Jobs(j => Page($"{Verb(j)} Sample App", $"{Verb(j)} files")),
        Done = Jobs(j => j == SetupJob.Remove ? Page("Sample App is removed", "Nothing it put on this PC is left.") : Page($"Sample App is {Past(j)}", "Open it to start.", primary: "Open Sample App")),
        Failed = Jobs(j => Page($"Sample App was not {Past(j)}", "Nothing on this PC was changed.", more: ["Windows stopped with error {code}."])),
        Cancelled = Page("Nothing was changed"),
        NewerInstalled = Page("A newer Sample App is installed", "Nothing was changed."),
        WindowsUpdates = Page("Windows needs its updates first", "Install them, then try again."),
        RemoveEarlier = Page("Remove the earlier Sample App first", "Then run this again.", primary: "Open installed apps"),
        Preparing = "Getting ready",
        CancelButton = "Cancel",
        CloseButton = "Close",
        RemoveButton = "Remove Sample App…",
        LearnMoreButton = "Learn more",
        CheckingStatus = "Checking…",
    };

    private static Dictionary<SetupJob, SetupPage> Jobs(Func<SetupJob, SetupPage> page) => Enum.GetValues<SetupJob>().ToDictionary(j => j, page);

    private static string Verb(SetupJob job) => job switch { SetupJob.Install => "Installing", SetupJob.Update => "Updating", SetupJob.Repair => "Repairing", _ => "Removing" };

    private static string Past(SetupJob job) => job switch { SetupJob.Install => "installed", SetupJob.Update => "updated", SetupJob.Repair => "repaired", _ => "removed" };

    // a stand-in mark: the library holds no app's mark
    private static readonly SetupFacts Facts = new(App, () => new Ellipse { Width = 28, Height = 28, Stroke = Brushes.SteelBlue, StrokeThickness = 3 }, Words, "Sample App\\SampleApp.exe");

    /// <summary>Every screen the window can show: each step of each job, and every refusal.</summary>
    public static TheoryData<SetupStep, SetupJob, SetupRefusal> Screens()
    {
        TheoryData<SetupStep, SetupJob, SetupRefusal> all = [];
        all.Add(SetupStep.Checking, SetupJob.Install, SetupRefusal.None);
        foreach (SetupJob job in Enum.GetValues<SetupJob>())
        {
            foreach (SetupStep step in new[] { SetupStep.Ready, SetupStep.Working, SetupStep.Done, SetupStep.Failed })
            {
                all.Add(step, job, SetupRefusal.None);
            }
        }
        all.Add(SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None);
        all.Add(SetupStep.Refused, SetupJob.Install, SetupRefusal.NewerInstalled);
        all.Add(SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsUpdates);
        all.Add(SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier);
        return all;
    }

    private static SetupWindow Shown(SetupStep step, SetupJob job, SetupRefusal refusal)
    {
        SetupWindow w = new(Facts);
        w.Present(SetupScreens.For(step, job, refusal, Words, 1603));
        if (step == SetupStep.Working) { w.Progress(40); w.Step(Words.Working[job].Line); }
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        return w;
    }

    // where an element is in the window's client area
    private static Rect Box(SetupWindow w, FrameworkElement e) => e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));

    [Theory]
    [MemberData(nameof(Screens))]
    public void EveryScreenHasTheBandTheStatementAndItsButtonsInTheFooterInsideTheWindow(SetupStep step, SetupJob job, SetupRefusal refusal) => Sta.Run(() =>
    {
        SetupWindow w = Shown(step, job, refusal);
        try
        {
            Assert.Equal(App, w.AHeader.Title);
            Assert.NotNull(w.AHeader.Mark);
            Assert.False(string.IsNullOrWhiteSpace(w.AHero.Headline));
            Size client = Looks.ClientSize(w);
            Button[] shown = [.. new[] { w.ADanger, w.ASecondary, w.APrimary }.Where(b => b.Visibility == Visibility.Visible)];
            Assert.NotEmpty(shown);
            foreach (Button b in shown)
            {
                Rect box = Box(w, b);
                Assert.True(box.Left >= 0 && box.Right <= client.Width + 0.5 && box.Bottom <= client.Height + 0.5, $"{step} {job}: \"{b.Content}\" is not inside the window ({box}, client {client})");
                Assert.True(b.ActualWidth + b.Margin.Left + b.Margin.Right + 0.5 >= b.DesiredSize.Width,   // DesiredSize holds the margin too
                     $"{step} {job}: \"{b.Content}\" is cut off");
            }
            // everything on the page is centred under the centred statement (sgc-labs/PuddleJumper#119): Learn more by its box, the facts and the step by their text
            double middle = (Box(w, w.AHero).Left + Box(w, w.AHero).Right) / 2;
            if (w.AMore.Visibility == Visibility.Visible)
            {
                Rect more = Box(w, w.AMore);
                Assert.True(Math.Abs(((more.Left + more.Right) / 2) - middle) <= 1, $"{step} {job}: Learn more is not centred under the statement ({more}, middle {middle})");
            }
            Assert.Equal(TextAlignment.Center, w.AStep.TextAlignment);
            foreach (TextBlock fact in Looks.Walk(w.AFacts).OfType<TextBlock>()) { Assert.Equal(TextAlignment.Center, fact.TextAlignment); }
            // a screen with something to decide or open has its one primary button, rightmost; while it checks or works there is only Cancel
            bool decides = step is not (SetupStep.Checking or SetupStep.Working);
            Assert.Equal(decides ? Visibility.Visible : Visibility.Collapsed, w.APrimary.Visibility);
            Button rightmost = decides ? w.APrimary : w.ASecondary;
            Assert.Equal(shown.Max(b => Box(w, b).Right), Box(w, rightmost).Right);
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Theory]
    [InlineData(SetupStep.Ready, SetupJob.Install)]
    [InlineData(SetupStep.Ready, SetupJob.Repair)]
    [InlineData(SetupStep.Working, SetupJob.Update)]
    [InlineData(SetupStep.Failed, SetupJob.Remove)]
    public void AtTheLargestTextTheFooterStaysInViewAndThePageScrolls(SetupStep step, SetupJob job) => Sta.Run(() =>
    {
        using (TextScale.Force(225))
        {
            SetupWindow w = Shown(step, job, SetupRefusal.None);
            try
            {
                w.AMore.IsExpanded = true;
                Looks.Settle(w);
                Size client = Looks.ClientSize(w);
                Rect primary = Box(w, w.APrimary);
                Assert.True(primary.Bottom <= client.Height + 0.5, $"{step} {job} at 225%: the footer is out of the window ({primary}, client {client})");
                Assert.True(w.ActualHeight <= (ScreenLimits.ScreenOf(w) ?? ScreenLimits.RoomyScreen).Height + 0.5,   // the screen it is on: out of sight, the roomy one in either run
                     $"{step} {job} at 225%: the window is taller than its screen");
                Assert.True(w.AScroll.ExtentHeight <= w.AScroll.ViewportHeight + 0.5 || w.AScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible,
                    $"{step} {job} at 225%: the page is longer than its room and cannot be scrolled");
            }
            finally { w.MayClose = true; w.Close(); }
        }
    });

    [Fact]
    public void OnASmallScreenTheWindowKeepsToItThePageScrollsByKeyboardAndTheButtonsStayInView() => Sta.Run(() =>
    {
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1200, 330));   // a small screen at high scaling
        SetupWindow w = Shown(SetupStep.Ready, SetupJob.Install, SetupRefusal.None);
        try
        {
            w.AMore.IsExpanded = true;
            Looks.Settle(w);
            Assert.True(w.ActualHeight <= 330.5, $"{w.ActualHeight} tall on a screen 330 tall");
            Assert.True(w.AScroll.ScrollableHeight > 0);
            Assert.True(w.AScroll.IsTabStop && w.AScroll.Focusable);   // Tab reaches the page, then the arrow and Page keys scroll it
            Assert.True(Box(w, w.APrimary).Bottom <= Looks.ClientSize(w).Height + 0.5);
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Fact]
    public void ThePicturesOfEveryScreenInEverySetAt100And150() => Sta.Run(() =>
    {
        string? folder = Environment.GetEnvironmentVariable("SGC_LOOKS_DIR") is { Length: > 0 } f ? f : null;
        Func<BrandMode> was = BrandTheme.Reader;
        try
        {
            foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast })
            {
                BrandTheme.Reader = () => mode;
                foreach (object[] row in Screens())
                {
                    (SetupStep step, SetupJob job, SetupRefusal refusal) = ((SetupStep)row[0], (SetupJob)row[1], (SetupRefusal)row[2]);
                    SetupWindow w = Shown(step, job, refusal);
                    try
                    {
                        BitmapSource at100 = Looks.Picture(w, 1, Colors.Magenta);
                        Looks.Pixels pixels = new(at100);
                        Assert.Equal(0, pixels.Count(Colors.Magenta));   // the window paints all of itself, in every set
                        if (folder is null) { continue; }
                        string name = string.Create(CultureInfo.InvariantCulture,
                            $"setup-{step}-{(refusal == SetupRefusal.None ? job.ToString() : refusal.ToString())}-{Slug(mode)}").ToLowerInvariant();
                        Save(at100, System.IO.Path.Combine(folder, name + ".png"));
                        BitmapSource at150 = Looks.Picture(w, 1.5, Colors.Magenta);
                        Assert.True(at150.PixelWidth >= at100.PixelWidth * 1.45, $"{name}: the 150% picture is not drawn larger");
                        Save(at150, System.IO.Path.Combine(folder, name + "-150.png"));
                    }
                    finally { w.MayClose = true; w.Close(); }
                }
            }
        }
        finally { BrandTheme.Reader = was; }
    });

    private static string Slug(BrandMode mode) => mode switch { BrandMode.Light => "light", BrandMode.Dark => "dark", _ => "high-contrast" };

    private static void Save(BitmapSource picture, string path)
    {
        _ = Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream file = File.Create(path);
        png.Save(file);
    }
}
