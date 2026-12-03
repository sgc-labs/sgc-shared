// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// WPF loads a window's XAML through a shared package that is not safe for two threads loading at once ("Index was out of range" in
// PackagePart.GetStream, seen on a two-core build machine). Every window test runs on its own thread, so the test classes run one
// after another, not side by side.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
