// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

// Some tests change what the whole test process holds (the rights of its token, environment, the current folder), so the test
// classes run one after another, not side by side. A build machine with two cores showed the race (a right read as switched
// off while another class switched it).
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
