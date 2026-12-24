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

// Built for .NET Framework 4.8 only (Sgc.Shell.csproj): the few newer pieces of .NET the shared window code uses, so one source builds for
// .NET 11 (every app) and 4.8 (a setup window). Each is the plain equivalent of the .NET 11 type or call.

// C# records and init-only setters, required members, and the argument name a guard reports, need these to exist; .NET 5 and 7 have them.
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit;

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property,
        Inherited = false)]
    internal sealed class RequiredMemberAttribute : Attribute;

    [AttributeUsage(AttributeTargets.All, AllowMultiple = true, Inherited = false)]
    internal sealed class CompilerFeatureRequiredAttribute(string featureName) : Attribute
    {
        public string FeatureName { get; } = featureName;

        public bool IsOptional { get; init; }
    }

    [AttributeUsage(AttributeTargets.Parameter)]
    internal sealed class CallerArgumentExpressionAttribute(string parameterName) : Attribute
    {
        public string ParameterName { get; } = parameterName;
    }
}

// What a guard tells the nullable checks: after it returns, the argument is not null. .NET Core 3.0 and later have it.
namespace System.Diagnostics.CodeAnalysis
{
    [AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.ReturnValue)]
    internal sealed class NotNullAttribute : Attribute;

    [AttributeUsage(AttributeTargets.Constructor, Inherited = false)]
    internal sealed class SetsRequiredMembersAttribute : Attribute;
}

namespace Sgc.Shell
{
    /// <summary>.NET 9's lock type; on 4.8 a plain object, which <c>lock</c> takes in the same way.</summary>
    internal sealed class Lock;
}

// In System, as the types they extend are, so every file finds them without a using of its own (Sgc.Shell and Sgc.Setup both compile this
// file).
namespace System
{
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using System.Runtime.CompilerServices;
    using System.Text;

    /// <summary>The newer calls, as C# extension members on the same types, so the call sites read as they do on .NET 11.</summary>
    internal static class Net48Calls
    {
        extension(ArgumentNullException)
        {
            /// <summary>As .NET 6's: throws when <paramref name="argument"/> is null.</summary>
            public static void ThrowIfNull([NotNull] object? argument,
                [CallerArgumentExpression(nameof(argument))] string? paramName = null)
            {
                if (argument is null) { throw new ArgumentNullException(paramName); }
            }
        }

        extension(ArgumentException)
        {
            /// <summary>As .NET 8's: throws when <paramref name="argument"/> is null, empty or only white space.</summary>
            public static void ThrowIfNullOrWhiteSpace([NotNull] string? argument,
                [CallerArgumentExpression(nameof(argument))] string? paramName = null)
            {
                if (argument is null) { throw new ArgumentNullException(paramName); }
                if (string.IsNullOrWhiteSpace(argument))
                {
                    throw new ArgumentException("The value cannot be an empty string or composed entirely of whitespace.", paramName);
                }
            }
        }

        extension(Math)
        {
            /// <summary>As .NET Core 2.0's.</summary>
            public static int Clamp(int value, int min,
                int max) =>
                    min > max ? throw new ArgumentException("min is above max.", nameof(min))
                        : value < min ? min
                        : value > max ? max
                        : value;

            /// <summary>As .NET Core 2.0's.</summary>
            public static double Clamp(double value, double min,
                double max) =>
                    min > max ? throw new ArgumentException("min is above max.", nameof(min))
                        : value < min ? min
                        : value > max ? max
                        : value;
        }

        extension(System.IO.Path)
        {
            /// <summary>
            /// As .NET Core 2.1's on Windows: true for a path fixed to one drive or share (<c>C:\…</c>, <c>\\server\…</c>, <c>\\?\…</c>),
            /// false for one that depends on the current folder or drive (<c>C:x</c>, <c>\x</c>, <c>x</c>).
            /// </summary>
            public static bool IsPathFullyQualified(string path)
            {
                if (path is null) { throw new ArgumentNullException(nameof(path)); }
                if (path.Length < 2) { return false; }
                if (IsSeparator(path[0])) { return path[1] == '?' || IsSeparator(path[1]); }
                return path.Length >= 3 && path[1] == ':' && IsSeparator(path[2]) && (path[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
            }
        }

        private static bool IsSeparator(char c) => c is '/' or '\\';

        extension(Enum)
        {
            /// <summary>As .NET 5's.</summary>
            public static T[] GetValues<T>() where T : struct, Enum => (T[])Enum.GetValues(typeof(T));
        }

        extension(string text)
        {
            /// <summary>As .NET Core 2.0's: an ordinal comparison of the last character.</summary>
            public bool EndsWith(char value) => text.Length > 0 && text[text.Length - 1] == value;

            /// <summary>As .NET Core 2.1's.</summary>
            public bool Contains(string value, StringComparison comparisonType) => text.IndexOf(value, comparisonType) >= 0;

            /// <summary>
            /// Matches .NET Core 2.0's ordinal Replace. Other comparisons throw, because a culture-aware match can differ in length from
            /// <paramref name="oldValue"/>.
            /// </summary>
            public string Replace(string oldValue, string? newValue, StringComparison comparisonType)
            {
                if (comparisonType is not (StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase))
                {
                    throw new NotSupportedException("Only ordinal comparisons are supported on .NET Framework 4.8.");
                }
                if (oldValue is null) { throw new ArgumentNullException(nameof(oldValue)); }
                if (oldValue.Length == 0) { throw new ArgumentException("The value cannot be an empty string.", nameof(oldValue)); }
                int at = text.IndexOf(oldValue, comparisonType);
                if (at < 0) { return text; }
                StringBuilder result = new(text.Length);
                int from = 0;
                while (at >= 0)
                {
                    _ = result.Append(text, from, at - from).Append(newValue);
                    from = at + oldValue.Length;
                    at = text.IndexOf(oldValue, from, comparisonType);
                }
                return result.Append(text, from, text.Length - from).ToString();
            }
        }

        extension<TKey, TValue>(Dictionary<TKey, TValue> dictionary) where TKey : notnull
        {
            /// <summary>As .NET Core 2.0's.</summary>
            public TValue? GetValueOrDefault(TKey key) => dictionary.TryGetValue(key, out TValue? value) ? value : default;
        }
    }
}
