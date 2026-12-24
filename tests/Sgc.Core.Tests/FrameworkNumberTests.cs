// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core.Tests;

/// <summary>A double becomes the decimal the .NET Framework made of it: 15 significant digits.</summary>
public sealed class FrameworkNumberTests
{
    [Theory]
    [InlineData(2.3, "2.3")]
    [InlineData(10.6, "10.6")]
    [InlineData(1.005, "1.005")]
    [InlineData(-2.3, "-2.3")]
    [InlineData(0.1 + 0.2, "0.3")]
    [InlineData(123456789012345678.0, "123456789012346000")]
    [InlineData(0.0, "0")]
    [InlineData(1e-30, "0")]
    [InlineData(-1e-30, "0")]
    public void FifteenSignificantDigits(double value, string text)
        =>
            Assert.Equal(text,
                FrameworkNumber.ToDecimal(value)
                    .ToString("0.##########################", System.Globalization.CultureInfo.InvariantCulture));
}
