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
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// An app's version as its release tags write it: three numbers and an optional pre-release label (0.9.2, 0.8.0-beta).
/// Only this exact shape is accepted, with numbers of at most four digits and a short label, so text from the internet can only parse as a version.
/// Ordering follows Semantic Versioning 2.0.0, section 11: a pre-release sorts before the release with the same numbers.
/// </summary>
public sealed class ReleaseVersion : IComparable<ReleaseVersion>, IEquatable<ReleaseVersion>
{
    // every shape here ends at \z, not $, which would also let a final line break through
    private static readonly Regex Shape = new(
        "^(0|[1-9][0-9]{0,3})[.](0|[1-9][0-9]{0,3})[.](0|[1-9][0-9]{0,3})(?:-([0-9A-Za-z-]+(?:[.][0-9A-Za-z-]+)*))?\\z",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>The longest label (the part after the dash) that is accepted.</summary>
    internal const int MaxLabel = 32;

    private readonly string[] _label;

    private ReleaseVersion(int major, int minor, int patch, string[] label)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        _label = label;
        Text = string.Create(CultureInfo.InvariantCulture, $"{major}.{minor}.{patch}") + (label.Length == 0 ? string.Empty : "-" + string.Join('.', label));
    }

    /// <summary>The first number.</summary>
    public int Major { get; }

    /// <summary>The second number.</summary>
    public int Minor { get; }

    /// <summary>The third number.</summary>
    public int Patch { get; }

    /// <summary>True for a pre-release (a label such as beta).</summary>
    public bool IsPreRelease => _label.Length > 0;

    /// <summary>The version as it is shown: 0.9.2, or 0.8.0-beta.</summary>
    public string Text { get; }

    /// <summary>Reads <paramref name="text"/> as a version; false, with null, for anything that is not exactly the shape above.</summary>
    public static bool TryParse(string? text, out ReleaseVersion? version)
    {
        version = null;
        if (string.IsNullOrEmpty(text) || text.Length > 14 + 1 + MaxLabel) { return false; }
        Match m;
        try { m = Shape.Match(text); }
        catch (RegexMatchTimeoutException) { return false; }
        if (!m.Success) { return false; }
        string[] label = m.Groups[4].Success ? m.Groups[4].Value.Split('.') : [];
        if (m.Groups[4].Success && m.Groups[4].Value.Length > MaxLabel) { return false; }
        foreach (string part in label)
        {
            if (part.Length > 1 && part[0] == '0' && part.All(char.IsAsciiDigit)) { return false; }   // no leading zeros in a number (section 9)
        }
        version = new ReleaseVersion(Number(m.Groups[1].Value), Number(m.Groups[2].Value), Number(m.Groups[3].Value), label);
        return true;
    }

    private static int Number(string digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>Semantic Versioning's order (section 11): numbers first; then a pre-release before a release; then label part by part.</summary>
    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null) { return 1; }
        int c = Major.CompareTo(other.Major);
        if (c == 0) { c = Minor.CompareTo(other.Minor); }
        if (c == 0) { c = Patch.CompareTo(other.Patch); }
        if (c != 0) { return c; }
        if (_label.Length == 0 && other._label.Length == 0) { return 0; }
        if (_label.Length == 0) { return 1; }          // a release comes after its own pre-releases
        if (other._label.Length == 0) { return -1; }
        for (int i = 0; i < Math.Min(_label.Length, other._label.Length); i++)
        {
            c = ComparePart(_label[i], other._label[i]);
            if (c != 0) { return c; }
        }
        return _label.Length.CompareTo(other._label.Length);   // more parts, with all before equal, is the later one
    }

    private static int ComparePart(string a, string b)
    {
        bool an = a.All(char.IsAsciiDigit), bn = b.All(char.IsAsciiDigit);
        if (an && bn) { return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b); }   // numbers, without leading zeros, by size
        if (an != bn) { return an ? -1 : 1; }   // a number comes before a word
        return Math.Sign(string.CompareOrdinal(a, b));   // words in ASCII order
    }

    /// <summary>True when <paramref name="other"/> is the same version.</summary>
    public bool Equals(ReleaseVersion? other) => other is not null && CompareTo(other) == 0;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ReleaseVersion other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Text);

    /// <inheritdoc />
    public override string ToString() => Text;

    /// <summary>True when <paramref name="a"/> comes after <paramref name="b"/>.</summary>
    public static bool operator >(ReleaseVersion a, ReleaseVersion b) => a is not null && a.CompareTo(b) > 0;

    /// <summary>True when <paramref name="a"/> comes before <paramref name="b"/>.</summary>
    public static bool operator <(ReleaseVersion a, ReleaseVersion b) => b is not null && b.CompareTo(a) > 0;

    /// <summary>True when <paramref name="a"/> is the same version as <paramref name="b"/> or comes after it.</summary>
    public static bool operator >=(ReleaseVersion a, ReleaseVersion b) => !(a < b);

    /// <summary>True when <paramref name="a"/> is the same version as <paramref name="b"/> or comes before it.</summary>
    public static bool operator <=(ReleaseVersion a, ReleaseVersion b) => !(a > b);

    /// <summary>True when the two are the same version.</summary>
    public static bool operator ==(ReleaseVersion? a, ReleaseVersion? b) => a is null ? b is null : a.Equals(b);

    /// <summary>True when the two are not the same version.</summary>
    public static bool operator !=(ReleaseVersion? a, ReleaseVersion? b) => !(a == b);
}
