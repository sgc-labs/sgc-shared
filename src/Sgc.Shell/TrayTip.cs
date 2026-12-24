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
using System.Windows.Threading;

namespace Sgc.Shell;

/// <summary>
/// Whose tip a tray icon has. Windows 11 names the icon by the words it was added with, and by the tip's words only while the tip is Windows' own.
/// So there it is Windows' own until the pointer comes, and the app's card takes its place while the pointer is on the icon. Windows 10 always names the icon by the tip.
/// </summary>
public sealed class TrayTip : IDisposable
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(500);

    private readonly bool _follows;
    private readonly Func<bool> _pointedAt;
    private readonly Action _changed;
    private readonly DispatcherTimer _look;

    /// <param name="cardIsOpen">Whether the card shows now.</param>
    /// <param name="changed">Gives Windows the tip's words again, with <see cref="IsWindowsOwn"/> as it is then.</param>
    /// <param name="windows11">Usually <see cref="OnWindows11"/>.</param>
    public TrayTip(Func<Guid> icon, Func<bool> cardIsOpen, Action changed, bool windows11)
        : this(() => cardIsOpen() || TrayKeys.IconPointedAt(icon()) is not null, changed, windows11, LookEvery)
    {
        ArgumentNullException.ThrowIfNull(icon);
        ArgumentNullException.ThrowIfNull(cardIsOpen);
        ArgumentNullException.ThrowIfNull(changed);
    }

    internal TrayTip(Func<bool> pointedAt, Action changed, bool windows11, TimeSpan every)
    {
        (_pointedAt, _changed, _follows, IsWindowsOwn) = (pointedAt, changed, windows11, windows11);
        _look = new DispatcherTimer { Interval = every };
        _look.Tick += (_, _) => PointerMayBeGone();
    }

    public static bool OnWindows11 => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>Whether Windows may show the tip itself.</summary>
    public bool IsWindowsOwn { get; private set; }

    /// <summary>The words to give Windows for a tip that begins with the app's name. Windows 11 says that name itself, from the add.</summary>
    public string WordsOf(string tip, string app)
    {
        ArgumentNullException.ThrowIfNull(tip);
        string name = app + " - ";
        return _follows && tip.StartsWith(name, StringComparison.Ordinal) ? tip[name.Length..] : tip;
    }

    /// <summary>For each move of the pointer on the icon.</summary>
    public void PointerMoved()
    {
        if (!_follows || !IsWindowsOwn) { return; }
        IsWindowsOwn = false;
        _changed();
        _look.Start();
    }

    private void PointerMayBeGone()
    {
        if (_pointedAt()) { return; }
        _look.Stop();
        IsWindowsOwn = true;
        _changed();
    }

    /// <inheritdoc />
    public void Dispose() => _look.Stop();
}
