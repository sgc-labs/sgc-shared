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
using System.Windows.Controls;
using System.Windows.Media;
using Sgc.Shell.Design;

namespace Sgc.Setup;

/// <summary>The app's own picture over the words, in the ring's place.</summary>
public sealed partial class SetupWindow
{
    private readonly FrameworkElement? _picture;
    private bool _pictureInstalled;

    // an app's drawing that fails leaves the ring alone, and never costs a person the window
    private static Func<CraftLook, Drawing>? Safe(Func<CraftLook, Drawing>? craft) => craft is null ? null : look =>
    {
#pragma warning disable CA1031   // whatever the drawing does wrong
        try { return craft(look) ?? new DrawingGroup(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return new DrawingGroup(); }
#pragma warning restore CA1031
    };

    private static FrameworkElement? Made(Func<FrameworkElement>? picture)
    {
#pragma warning disable CA1031   // as above
        try { return picture?.Invoke(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return null; }
#pragma warning restore CA1031
    }

    /// <summary>The ring fills as the bar does, and is lit once the app is installed; a removal fills nothing.</summary>
    private static RingState RingOf(SetupScreen screen) => screen.IsInstalled ? RingState.Whole
        : screen.ShowsProgress && screen.Job != SetupJob.Remove ? RingState.Filling
        : RingState.Off;

    private void FillPicture(double part)
    {
        if (_screen is not { } screen || RingOf(screen) != RingState.Filling) { return; }
        APicture.Fill = part;
        if (_picture is null) { return; }
#pragma warning disable CA1031   // as above
        try { _facts.PictureProgress?.Invoke(_picture, part); }
        catch (Exception e) when (e is not OutOfMemoryException) { /* it stays as it was */ }
#pragma warning restore CA1031
    }

    private void TellPicture(bool installed)
    {
        if (_picture is null || _pictureInstalled == installed) { return; }
        _pictureInstalled = installed;
#pragma warning disable CA1031   // as above
        try { _facts.PictureInstalled?.Invoke(_picture, installed); }
        catch (Exception e) when (e is not OutOfMemoryException) { /* it stays as it was */ }
#pragma warning restore CA1031
    }

    // Over the words and not among them, so that no page scrolls it out of view in part.
    private void PutPicture(FrameworkElement picture)
    {
        APicture.Visibility = Visibility.Collapsed;
        APictureRow.Height = new GridLength(0);   // or the words would stand below its empty row
        Panel page = (Panel)AScroll.Parent;
        page.Children.Remove(AScroll);
        PictureRoom room = new() { Stays = true, Most = Math.Min(APictureRow.MaxHeight, picture.MaxHeight) };
        if (picture.MinHeight > 0) { room.Least = picture.MinHeight; }
        _ = room.Children.Add(picture);
        _ = room.Children.Add(AScroll);
        page.Children.Insert(0, room);
    }
}
