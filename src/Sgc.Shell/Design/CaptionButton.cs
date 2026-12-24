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
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace Sgc.Shell.Design;

/// <summary>What one of Windows' three buttons does.</summary>
internal enum CaptionPart
{
    /// <summary>Puts the window on the taskbar.</summary>
    Minimise,

    /// <summary>Makes the window as large as its screen, or its own size again.</summary>
    Maximise,

    /// <summary>Closes the window.</summary>
    Close,
}

/// <summary>
/// Minimise, Maximise or Close in the family's title bar. The keyboard does not stop on it, as it does not on Windows' own (Alt+Space and
/// Alt+F4); a screen reader and voice control find it by its name.
/// </summary>
internal sealed class CaptionButton : Button
{
    private readonly Window _window;
    private readonly CaptionPart _part;
    private readonly CaptionSign _sign;

    internal CaptionButton(Window window, CaptionPart part)
    {
        (_window, _part) = (window, part);
        SetResourceReference(StyleProperty, "Brand.Style.Button.TitleBar");
        if (part == CaptionPart.Close)
        {
            SetResourceReference(BrandMotion.HoverFillProperty, "Brand.HeaderCloseHover");
            SetResourceReference(BrandMotion.PressFillProperty, "Brand.HeaderClosePressed");
            SetResourceReference(WindowBar.LitInkProperty, "Brand.OnTitleBarClose");
        }
        (Focusable, IsTabStop) = (false, false);
        Content = _sign = new CaptionSign(part);
        WindowChrome.SetIsHitTestVisibleInChrome(this, true);
        window.StateChanged += (_, _) => Named();
        Named();
    }

    /// <summary>What the button does.</summary>
    internal CaptionPart Part => _part;

    /// <summary>Whether a point of the screen, as a mouse message gives it, is on the button.</summary>
    internal bool IsUnder(IntPtr place)
    {
        if (!IsVisible || PresentationSource.FromVisual(this) is null) { return false; }
        (int x, int y) = WindowBar.PlaceOf(place);
        return new Rect(PointToScreen(default), PointToScreen(new Point(ActualWidth, ActualHeight))) is var box && x >= box.Left
            && x < box.Right && y >= box.Top && y < box.Bottom;
    }

    /// <summary>Lights and presses the button, for the mouse that Windows keeps for itself.</summary>
    internal void Show(bool pointedAt, bool held)
    {
        SetValue(WindowBar.PointedAtProperty, pointedAt);
        IsPressed = held;
    }

    /// <summary>Does what a click does.</summary>
    internal void Choose() => OnClick();

    /// <inheritdoc />
    protected override void OnClick()
    {
        base.OnClick();
        switch (_part)
        {
            case CaptionPart.Minimise:
                SystemCommands.MinimizeWindow(_window);
                break;
            case CaptionPart.Maximise when _window.WindowState == WindowState.Maximized:
                SystemCommands.RestoreWindow(_window);
                break;
            case CaptionPart.Maximise:
                SystemCommands.MaximizeWindow(_window);
                break;
            default:
                SystemCommands.CloseWindow(_window);
                break;
        }
    }

    private void Named()
    {
        bool full = _window.WindowState == WindowState.Maximized;
        AutomationProperties.SetName(this, _part switch
        {
            CaptionPart.Minimise => "Minimise",
            CaptionPart.Maximise => full ? "Restore" : "Maximise",
            _ => "Close",
        });
        _sign.Full = full;
    }
}

/// <summary>The sign of Minimise, Maximise, Restore or Close, to the measure of Windows' own: 10 wide and 10 high.</summary>
internal sealed class CaptionSign : PixelSign
{
    private readonly CaptionPart _part;
    private bool _full;

    internal CaptionSign(CaptionPart part) : base(10, 10) => _part = part;

    /// <summary>Whether the window is maximised: Maximise is then Restore.</summary>
    internal bool Full
    {
        get => _full;
        set
        {
            _full = value;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void Draw(DrawingContext on, Brush ink, double width, double height, double line)
    {
        Pen pen = new(ink, line);
        double half = line / 2;
        switch (_part)
        {
            case CaptionPart.Minimise:
                on.DrawRectangle(ink, null, new Rect(0, Math.Floor((height - line) / 2), width, line));
                break;
            case CaptionPart.Maximise when !Full:
                on.DrawRoundedRectangle(null, pen, new Rect(half, half, width - line, height - line), line, line);
                break;
            case CaptionPart.Maximise:
                double back = Pixels(2);   // how much the window behind shows, above and to the right
                on.DrawRoundedRectangle(null, pen, new Rect(half, back + half, width - back - line, height - back - line), line, line);
                on.DrawRectangle(ink, null, new Rect(back, 0, width - back, line));
                on.DrawRectangle(ink, null, new Rect(width - line, 0, line, height - back));
                break;
            default:
                Pen slanting = new(ink, line) { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square };
                on.DrawLine(slanting, new Point(half, half), new Point(width - half, height - half));
                on.DrawLine(slanting, new Point(width - half, half), new Point(half, height - half));
                break;
        }
    }
}
