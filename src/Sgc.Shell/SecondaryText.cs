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
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;

namespace Sgc.Shell;

/// <summary>Whether Windows is in a high contrast theme, as one question every window asks the same way.</summary>
public static class Contrast
{
    [ThreadStatic]
    private static bool? s_forced;

    /// <summary>True while a high contrast theme is on: colours are then Windows' own and nothing is dimmed or tinted.</summary>
    public static bool IsHigh => s_forced ?? SystemParameters.HighContrast;

    /// <summary>Windows' text colour in high contrast, for what is drawn once and not from the window's own resources. While a test stands in for a dark theme it is the light one of Windows' own two.</summary>
    public static System.Windows.Media.Color Text => s_forced is true && !SystemParameters.HighContrast ? SystemColors.WindowColor : SystemColors.WindowTextColor;

    /// <summary>True for the <see cref="SystemParameters"/> property that <see cref="IsHigh"/> reads.</summary>
    /// <param name="e">The change Windows reported.</param>
    public static bool IsHighContrastSetting(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e.PropertyName == nameof(SystemParameters.HighContrast);
    }

    /// <summary>For the tests: answers as if high contrast were <paramref name="on"/>, on this thread, until the result is disposed.</summary>
    internal static IDisposable Force(bool on)
    {
        bool? before = s_forced;
        s_forced = on;
        SecondaryText.Refresh();
        return new Undo(() =>
        {
            s_forced = before;
            SecondaryText.Refresh();
        });
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}

/// <summary>
/// Secondary text (a note, small print): the theme's text colour at three quarters strength.
/// High contrast themes get full strength, because text there must be exactly the Windows colour and dimmed text is unreadable.
/// Follows theme switches while a window is open.
/// </summary>
public static class SecondaryText
{
    /// <summary>The strength of secondary text outside high contrast.</summary>
    public const double Strength = 0.75;

    /// <summary>Set to true on an element to make it secondary text.</summary>
    public static readonly DependencyProperty DimProperty =
        DependencyProperty.RegisterAttached("Dim", typeof(bool), typeof(SecondaryText), new PropertyMetadata(false, OnDimChanged));

    /// <summary>Whether the element is secondary text.</summary>
    /// <param name="element">The element.</param>
    public static bool GetDim(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(DimProperty);
    }

    /// <summary>Makes the element secondary text, or not.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True for secondary text.</param>
    public static void SetDim(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(DimProperty, value);
    }

    /// <summary>How strong secondary text is now: <see cref="Strength"/>, or 1 in high contrast.</summary>
    public static double Opacity => Contrast.IsHigh ? 1.0 : Strength;

    /// <summary>Says again how strong secondary text is (high contrast was switched on or off).</summary>
    public static void Refresh() => Source.Instance.Changed();

    private static void OnDimChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not UIElement ui) { return; }
        if ((bool)e.NewValue)
        {
            _ = BindingOperations.SetBinding(ui, UIElement.OpacityProperty,
                new Binding(nameof(Source.Value)) { Source = Source.Instance, Mode = BindingMode.OneWay });
        }
        else
        {
            BindingOperations.ClearBinding(ui, UIElement.OpacityProperty);
        }
    }

    /// <summary>The one object every secondary text binds to; it passes on Windows' high contrast switch.</summary>
    private sealed class Source : INotifyPropertyChanged
    {
        // One per UI thread (an app has one; each test body has its own), so a change never reaches an element on another thread.
        [ThreadStatic]
        private static Source? s_instance;

        internal static Source Instance => s_instance ??= new Source();

        private Source() => SystemParameters.StaticPropertyChanged += (_, e) => { if (Contrast.IsHighContrastSetting(e)) { Changed(); } };

        public event PropertyChangedEventHandler? PropertyChanged;

#pragma warning disable CA1822 // a binding reads an instance property
        public double Value => Opacity;
#pragma warning restore CA1822

        internal void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    }
}
