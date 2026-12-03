# Third-party notices

Midway, MALP and Puddle Jumper are free software under the GNU General Public License, version 3
or later: see [LICENSE](LICENSE). Each also contains other people's work, under that work's own
licence. This file gives each part's name, version, copyright and licence, and the full licence
text wherever the licence asks for it to be passed on.

## Not shipped yet

Nothing listed here is shipped yet. The PowerShell version of Midway bundles no third-party code:
it runs on the Windows PowerShell and .NET Framework that come with Windows, and it downloads tor
from the Tor Project when it sets up a relay rather than bundling it.

The parts below are for the single-file .exe versions of Midway and MALP, for Puddle Jumper, and
for the Snowflake proxy that Midway and Puddle Jumper will run. The proxy comes first: it will
ship in Midway's PowerShell release as `snowflake\midway-snowflake.exe`, with its own notices
beside it in `snowflake\THIRD-PARTY-NOTICES.txt`, before any .exe version is released. The versions
given are the ones checked so far. Before each release that ships one of these parts, this file
is checked again against what the build actually contains, and the versions become the ones
shipped.

## Which app ships what

| Part | Licence | Midway | MALP | Puddle Jumper |
|---|---|---|---|---|
| [.NET runtime and WPF](#net-runtime-and-wpf) | MIT | yes | yes | yes |
| [System.Management, System.CodeDom](#systemmanagement-and-systemcodedom) (speed limits) | MIT | yes | yes | yes |
| [H.NotifyIcon.Wpf](#hnotifyiconwpf) (tray icon) | MIT | yes | yes | yes |
| [Velopack](#velopack) (installer and updates) | MIT | yes | yes | yes |
| [Rust crates inside Velopack's programs](#rust-crates-inside-velopacks-programs) (installer) | MIT, ISC, BSD-3-Clause, Zlib, Unicode-3.0, Apache-2.0 and others | no | no | yes |
| [TraceEvent](#traceevent) (traffic per app) | MIT | no | only if traffic per app is built | no |
| [Snowflake proxy, Go and 39 Go modules](#snowflake-proxy-and-its-go-modules) | BSD-3-Clause, BSD-2-Clause, MIT, Apache-2.0, 0BSD | yes | no | yes |
| [Tor's country lists](#tors-country-lists) (`geoip`, `geoip6`) | CC BY-SA 4.0 | no | no | yes |

## In all three apps

### .NET runtime and WPF

- **Version:** .NET 10, the version the release is built with. It is inside each .exe, so nothing
  has to be installed first.
- **Copyright:** Copyright (c) .NET Foundation and Contributors
- **Licence:** MIT. The runtime (dotnet/runtime) and WPF (dotnet/wpf) use the same text:

<pre>
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

The runtime contains other people's work too. Its own notices file (THIRD-PARTY-NOTICES.TXT in
the dotnet/runtime repository) is to be passed on with each .exe release.

### System.Management and System.CodeDom

- **Version:** 10.0.0 (both), from NuGet; they are packed into each .exe. Used to read and change this PC's own
  speed limits (Windows QoS policies) through Windows' management interface.
- **Copyright:** Copyright (c) .NET Foundation and Contributors (the packages say © Microsoft Corporation)
- **Licence:** MIT, the same text as the .NET runtime above (both are built from dotnet/runtime).

### H.NotifyIcon.Wpf

- **Version:** 2.4.1
- **Copyright:** Copyright (c) 2020 havendv
- **Licence:** MIT

<pre>
MIT License

Copyright (c) 2020 havendv

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

H.NotifyIcon continues Philipp Sumi's WPF NotifyIcon (hardcodet/wpf-notifyicon), which is also
under MIT:

<pre>
The MIT License (MIT)

Copyright (c) Philipp Sumi

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

### Velopack

- **Version:** 1.2.161
- **Copyright:** Copyright © 2021 Caelan Sayler; Copyright © 2024 Velopack Ltd.
- **Licence:** MIT
- **In Puddle Jumper:** the library is inside `PuddleJumper.App.exe`, used only for its startup code (it makes no update
  check and no download), and the installer carries Velopack's own programs from the same release: `Update.exe`, the
  Start menu stub (`Puddle Jumper.exe`) and the library the MSI uses, which are written in Rust: the licences of the
  crates inside them are in [Rust crates inside Velopack's programs](#rust-crates-inside-velopacks-programs). The installer is made with the `vpk` tool
  (1.2.161, MIT, never shipped). Midway and MALP list it in the table above for when they have an installer; neither
  has one yet.

<pre>
Copyright © 2021 Caelan Sayler
Copyright © 2024 Velopack Ltd.

Permission is hereby granted,  free of charge,  to any person obtaining a
copy of this software and associated documentation files (the "Software"),
to deal in the Software without restriction, including without limitation
the rights to  use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom the
Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
</pre>

## In Puddle Jumper's installer only

### Rust crates inside Velopack's programs

- **Version:** the crates Velopack 1.2.161 is built from (its `Cargo.lock` at the tag `1.2.161`), 183 in the table below
- **Licence:** each crate's own, shown in the table (MIT, ISC, BSD-3-Clause, Zlib, Unicode-3.0, Apache-2.0, CDLA-Permissive-2.0, and ring's ISC and Apache-2.0 mix). Where a crate offers a choice (for example "MIT or Apache-2.0"), the table names the one used here.
- **In Puddle Jumper:** the installer carries three programs that Velopack writes in Rust: `Update.exe`, the Start menu stub (`Puddle Jumper.exe`) and the library the MSI uses (`velopack_wix.dll`, held inside the MSI). They are put together from these crates, and a licence asks for each crate's notice to travel with the programs, so it is here. This file goes into the installer (`tools\PjPack` refuses a publish folder without it, and the MSI puts it in `current\`) and the About window's notices button opens it. Midway and MALP have no installer yet, so they carry none of this.

How the list was made, so it can be made again for another Velopack version:

1. From Velopack's own `Cargo.toml` files at the tag `1.2.161` (`src/bins` for `Update.exe` and the stub, `src/wix-dll` for the MSI library, and the `velopack` and `velopack_l18n` crates they use) for 64-bit Windows, resolved with the tag's `Cargo.lock`. Left out: crates that run only while Velopack is compiled (macros, build scripts, tests) and the crates only its `Setup.exe` uses (image handling): `Setup.exe` is deleted by `tools\PjPack` and never published.
2. Checked against the files themselves in the `vpk` 1.2.161 package and the MSI that `tools\PjPack` makes: the Rust compiler leaves the paths of the source files it used inside a program, and these name 72 of the crates ("yes" in the last column). The other crates are in the list because Velopack's build includes them, but they leave no such trace (small crates with nothing that can fail, or parts the linker kept out), so a given program may hold fewer than the table lists (a few entries, such as `libc`, may belong only to Velopack's builds for other systems: the list was made from its files, without running its build). The licence of every crate was read from its own published package on crates.io, at the version in the table.
3. A test (`PjVelopackNoticesTests`) reads the `vpk` package's `Update.exe` and stub, finds every crate they name, and fails if one is missing from this table or the table has a licence text it does not give.

The crate's copyright line is as its own licence file gives it (e-mail addresses left out); "none in the crate" means the published crate has no copyright line. The words of each licence are below the table.

| Crate | Version | Licence used | Copyright | In the programs' files |
|---|---|---|---|---|
| adler2 | 2.0.1 | MIT | none in the crate | no |
| aho-corasick | 1.1.5 | MIT | Copyright (c) 2015 Andrew Gallant | yes |
| aligned | 0.4.3 | MIT | Copyright (c) 2017 Jorge Aparicio | no |
| anstream | 1.0.0 | MIT | Copyright (c) Individual contributors | yes |
| anstyle | 1.0.14 | MIT | Copyright (c) Individual contributors | yes |
| anstyle-parse | 1.0.0 | MIT | Copyright (c) Individual contributors | no |
| anstyle-query | 1.1.5 | MIT | Copyright (c) Individual contributors | no |
| anstyle-wincon | 3.0.11 | MIT | Copyright (c) Individual contributors | no |
| anyhow | 1.0.104 | MIT | none in the crate | yes |
| as-slice | 0.2.1 | MIT | Copyright (c) 2018 Jorge Aparicio | no |
| base64 | 0.23.1 | MIT | Copyright (c) 2025 Alice Maz, Marshall Pierce | yes |
| bitflags | 2.13.2 | MIT | Copyright (c) 2014 The Rust Project Developers | no |
| block-buffer | 0.12.1 | MIT | Copyright (c) 2018-2025 The RustCrypto Project Developers | no |
| bumpalo | 3.20.3 | MIT | Copyright (c) 2019 Nick Fitzgerald | yes |
| bytes | 1.12.1 | MIT | Copyright (c) 2018 Carl Lerche | yes |
| cfb | 0.15.0 | MIT | Copyright (c) 2017 Matthew D. Steele | yes |
| cfg-if | 1.0.5 | MIT | Copyright (c) 2014 Alex Crichton | no |
| chacha20 | 0.10.2 | MIT | Copyright (c) 2019-2026 The RustCrypto Project Developers | yes |
| chrono | 0.4.45 | MIT | Copyright (c) 2014, Kang Seonghoon | yes |
| clap | 4.6.7 | MIT | Copyright (c) Individual contributors | no |
| clap_builder | 4.6.7 | MIT | Copyright (c) Individual contributors | yes |
| clap_lex | 1.1.1 | MIT | Copyright (c) Individual contributors | yes |
| colorchoice | 1.0.5 | MIT | Copyright (c) Individual contributors | no |
| const-oid | 0.10.2 | MIT | Copyright (c) 2020-2026 The RustCrypto Project Developers | no |
| cpufeatures | 0.3.1 | MIT | Copyright (c) 2020-2026 The RustCrypto Project Developers | no |
| crc32fast | 1.5.2 | MIT | Copyright (c) 2018 Sam Rijs, Alex Crichton and contributors | yes |
| crossbeam-deque | 0.8.8 | MIT | Copyright (c) 2019 The Crossbeam Project Developers | yes |
| crossbeam-epoch | 0.9.21 | MIT | Copyright (c) 2019 The Crossbeam Project Developers | yes |
| crossbeam-utils | 0.8.23 | MIT | Copyright (c) 2019 The Crossbeam Project Developers | no |
| crypto-common | 0.2.2 | MIT | Copyright (c) 2021-2026 RustCrypto Developers | no |
| cvt | 0.1.2 | Apache-2.0 | none in the crate | no |
| deranged | 0.5.8 | MIT | Copyright (c) 2024 Jacob Pratt et al | no |
| digest | 0.11.3 | MIT | Copyright (c) 2017-2025 RustCrypto Developers; Copyright (c) 2017 Artyom Pavlov | no |
| either | 1.18.0 | MIT | Copyright (c) 2015 | no |
| equivalent | 1.0.2 | MIT | Copyright (c) 2016--2023 | no |
| flate2 | 1.1.10 | MIT | Copyright (c) 2014-2026 Alex Crichton | yes |
| fluent | 0.17.0 | MIT | Copyright 2017 Mozilla | no |
| fluent-bundle | 0.16.0 | MIT | Copyright 2017 Mozilla | yes |
| fluent-langneg | 0.13.1 | MIT | none in the crate | yes |
| fluent-langneg | 0.14.2 | MIT | none in the crate | no |
| fluent-syntax | 0.12.0 | MIT | Copyright 2017 Mozilla | yes |
| fnv | 1.0.7 | MIT | Copyright (c) 2017 Contributors | no |
| form_urlencoded | 1.2.2 | MIT | Copyright (c) 2013-2016 The rust-url developers | no |
| fs_at | 0.2.1 | Apache-2.0 | none in the crate | yes |
| fs_extra | 1.3.0 | MIT | Copyright (c) 2017 Denis Kurilenko | no |
| getrandom | 0.2.17 | MIT | Copyright (c) 2018-2024 The rust-random Project Developers; Copyright (c) 2014 The Rust Project Developers | no |
| getrandom | 0.4.3 | MIT | Copyright (c) 2018-2026 The rust-random Project Developers; Copyright (c) 2014 The Rust Project Developers | no |
| glob | 0.3.4 | MIT | Copyright (c) 2014 The Rust Project Developers | yes |
| hashbrown | 0.17.1 | MIT | Copyright (c) 2016 Amanieu d'Antras | yes |
| http | 1.5.0 | MIT | Copyright (c) 2017 http-rs authors | yes |
| httparse | 1.10.1 | MIT | Copyright (c) 2015-2025 Sean McArthur | yes |
| hybrid-array | 0.4.15 | MIT | Copyright (c) 2022-2026 The RustCrypto Project Developers | no |
| icu_collections | 2.3.0 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| icu_locale_core | 2.3.0 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| icu_locid | 1.5.0 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | yes |
| icu_locid_transform | 1.5.0 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| icu_locid_transform_data | 1.5.1 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| icu_normalizer | 2.3.0 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| icu_normalizer_data | 2.3.0 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| icu_properties | 2.3.0 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| icu_properties_data | 2.3.0 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| icu_provider | 1.5.0 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| icu_provider | 2.3.1 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| idna | 1.1.0 | MIT | Copyright (c) 2013-2025 The rust-url developers | no |
| idna_adapter | 1.2.2 | MIT | Copyright (c) The rust-url developers | no |
| indexmap | 2.14.2 | MIT | Copyright (c) 2016--2017 | yes |
| intl-memoizer | 0.5.3 | MIT | Copyright 2017 Mozilla | yes |
| intl_pluralrules | 7.0.2 | MIT | none in the crate | yes |
| is_terminal_polyfill | 1.70.2 | MIT | Copyright (c) Individual contributors | no |
| itoa | 1.0.18 | MIT | none in the crate | yes |
| lazy_static | 1.5.0 | MIT | Copyright (c) 2010 The Rust Project Developers | yes |
| libc | 0.2.189 | MIT | Copyright (c) The Rust Project Developers | no |
| libloading | 0.9.0 | ISC | Copyright © 2015, Simonas Kazlauskas | no |
| libm | 0.2.16 | MIT | Copyright (c) 2018 Jorge Aparicio; Copyright © 2005-2020 Rich Felker, et al; Copyright © 1993,2004 Sun Microsystems or; Copyright © 2003-2011 David Schultz or; Copyright © 2003-2009 Steven G. Kargl or; Copyright © 2003-2009 Bruce D. Evans or; Copyright © 2008 Stephen L. Moshier or; Copyright © 2017-2018 Arm Limited | no |
| litemap | 0.7.5 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| litemap | 0.8.3 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| log | 0.4.34 | MIT | Copyright (c) 2014 The Rust Project Developers | no |
| log-panics | 2.1.0 | MIT | Copyright (c) 2016 The rust-log-panics Developers | yes |
| memchr | 2.8.3 | MIT | Copyright (c) 2015 Andrew Gallant | yes |
| miniz_oxide | 0.9.1 | MIT | Copyright 2013-2014 RAD Game Tools and Valve Software; Copyright 2010-2014 Rich Geldreich and Tenacious Software LLC; Copyright (c) 2017 Frommi; Copyright (c) 2017-2024 oyvindln | no |
| normpath | 1.5.2 | MIT | Copyright (c) 2020 dylni (https://github.com/dylni) | yes |
| num-conv | 0.2.2 | MIT | Copyright (c) Jacob Pratt | no |
| num-traits | 0.2.19 | MIT | Copyright (c) 2014 The Rust Project Developers | no |
| once_cell | 1.21.4 | MIT | none in the crate | no |
| once_cell_polyfill | 1.70.2 | MIT | Copyright (c) Individual contributors | no |
| oneshot | 0.2.1 | MIT | none in the crate | yes |
| os_info | 3.15.0 | MIT | Copyright (c) 2017 Stanislav Tkach | no |
| percent-encoding | 2.3.2 | MIT | Copyright (c) 2013-2025 The rust-url developers | no |
| potential_utf | 0.1.6 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| powerfmt | 0.2.0 | MIT | Copyright (c) 2023 Jacob Pratt et al | no |
| pretty-bytes-rust | 0.3.0 | Apache-2.0 | none in the crate | no |
| progress-streams | 1.1.0 | MIT | Copyright (c) 2018 System76 | no |
| rand | 0.10.3 | MIT | Copyright 2018 Developers of the Rand project; Copyright (c) 2014 The Rust Project Developers | yes |
| rand_core | 0.10.1 | MIT | Copyright (c) 2018-2026 The Rand Project Developers | no |
| rayon | 1.12.0 | MIT | Copyright (c) 2010 The Rust Project Developers | yes |
| rayon-core | 1.13.0 | MIT | Copyright (c) 2010 The Rust Project Developers | yes |
| regex | 1.13.1 | MIT | Copyright (c) 2014 The Rust Project Developers | yes |
| regex-automata | 0.4.18 | MIT | Copyright (c) 2014 The Rust Project Developers | yes |
| regex-syntax | 0.8.11 | MIT | Copyright (c) 2014 The Rust Project Developers | yes |
| remove_dir_all | 1.0.0 | MIT | Copyright (c) 2017 Aaron Power | no |
| ring | 0.17.14 | Apache-2.0 AND ISC | Copyright (c) 2009 The Go Authors. All rights reserved; Copyright 2015 The Chromium Authors. All rights reserved; Copyright 2015-2025 Brian Smith | yes |
| rustc-demangle | 0.1.28 | MIT | Copyright (c) 2014 Alex Crichton | yes |
| rustc-hash | 2.1.3 | MIT | none in the crate | yes |
| rustls | 0.23.45 | MIT | Copyright (c) 2016 Joseph Birr-Pixton | yes |
| rustls-pki-types | 1.15.1 | MIT | Copyright (c) 2023 Dirkjan Ochtman | yes |
| rustls-webpki | 0.103.15 | ISC | Copyright 2015 Brian Smith | yes |
| same-file | 1.0.6 | MIT | Copyright (c) 2017 Andrew Gallant | no |
| self_cell | 1.3.0 | Apache-2.0 | none in the crate | no |
| semver | 1.0.28 | MIT | none in the crate | yes |
| serde | 1.0.229 | MIT | none in the crate | no |
| serde_core | 1.0.229 | MIT | none in the crate | no |
| serde_json | 1.0.151 | MIT | none in the crate | no |
| sha1 | 0.11.0 | MIT | Copyright (c) 2016-2026 The RustCrypto Project Developers; Copyright (c) 2016 Artyom Pavlov; Copyright (c) 2009-2013 Mozilla Foundation; Copyright (c) 2006-2009 Graydon Hoare | no |
| sha1_smol | 1.0.1 | BSD-3-Clause | Copyright (c) 2018, the respective contributors, as shown by the AUTHORS file; Copyright (c) 2006-2009 Graydon Hoare; Copyright (c) 2009-2013 Mozilla Foundation | no |
| sha2 | 0.11.0 | MIT | Copyright (c) 2016-2026 The RustCrypto Project Developers; Copyright (c) 2016 Artyom Pavlov; Copyright (c) 2009-2013 Mozilla Foundation; Copyright (c) 2006-2009 Graydon Hoare | no |
| simd-adler32 | 0.3.10 | MIT | Copyright (c) [2021] [Marvin Countryman] | no |
| simple-stopwatch | 0.1.4 | MIT | Copyright (c) 2018 Huw Bowles | no |
| simplelog | 0.12.2 | MIT | Copyright (c) 2015 Victor Brekenfeld | yes |
| smallvec | 1.16.1 | MIT | Copyright (c) 2018 The Servo Project Developers | yes |
| stable_deref_trait | 1.2.1 | MIT | Copyright (c) 2017 Robert Grosse | no |
| strsim | 0.11.1 | MIT | Copyright (c) 2015 Danny Guo; Copyright (c) 2016 Titus Wormer; Copyright (c) 2018 Akash Kurdekar | yes |
| strum | 0.28.0 | MIT | Copyright (c) 2019 Peter Glotfelty | no |
| subtle | 2.6.1 | BSD-3-Clause | Copyright (c) 2016-2017 Isis Agora Lovecruft, Henry de Valence. All rights reserved; Copyright (c) 2016-2024 Isis Agora Lovecruft. All rights reserved | no |
| sys-locale | 0.3.2 | MIT | Copyright (c) 2021 1Password | no |
| termcolor | 1.4.1 | MIT | Copyright (c) 2015 Andrew Gallant | yes |
| thiserror | 2.0.20 | MIT | none in the crate | no |
| time | 0.1.45 | MIT | Copyright (c) 2014 The Rust Project Developers | yes |
| time | 0.3.55 | MIT | Copyright (c) Jacob Pratt et al | yes |
| time-core | 0.1.9 | MIT | Copyright (c) Jacob Pratt et al | no |
| tinystr | 0.7.6 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | yes |
| tinystr | 0.8.4 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| type-map | 0.5.1 | MIT | Copyright (c) 2022 Jacob Brown; Copyright (c) 2017-NOW Actix Team | yes |
| typed-path | 0.12.3 | MIT | none in the crate | yes |
| typenum | 1.20.1 | MIT | Copyright (c) 2014 Paho Lurie-Gregg | no |
| unic-langid | 0.9.6 | MIT | none in the crate | no |
| unic-langid-impl | 0.9.6 | MIT | none in the crate | no |
| untrusted | 0.9.0 | ISC | none in the crate | yes |
| ureq | 3.4.2 | MIT | Copyright (c) 2019 Martin Algesten | yes |
| ureq-proto | 0.6.4 | MIT | Copyright 2022 Martin Algesten | yes |
| url | 2.5.8 | MIT | Copyright (c) 2013-2025 The rust-url developers | no |
| utf8-zero | 0.8.1 | MIT | none in the crate | yes |
| utf8_iter | 1.0.4 | MIT | none in the crate | no |
| utf8parse | 0.2.2 | MIT | Copyright (c) 2016 Joe Wilm | no |
| uuid | 1.26.1 | MIT | Copyright (c) 2014 The Rust Project Developers; Copyright (c) 2018 Ashley Mannix, Christopher Armstrong, Dylan DPC, Hunar Roop Kahlon | no |
| walkdir | 2.5.0 | MIT | Copyright (c) 2015 Andrew Gallant | yes |
| web-time | 1.1.0 | MIT | Copyright (c) 2023 dAxpeDDa | no |
| webpki-roots | 1.0.9 | CDLA-Permissive-2.0 | none in the crate | no |
| widestring | 1.2.1 | MIT | none in the crate | yes |
| winapi | 0.3.9 | MIT | Copyright (c) 2015-2018 The winapi-rs Developers | no |
| winapi-util | 0.1.11 | MIT | Copyright (c) 2017 Andrew Gallant | yes |
| windows | 0.62.2 | MIT | Copyright (c) Microsoft Corporation | yes |
| windows-collections | 0.3.2 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-core | 0.62.2 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-future | 0.3.2 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-link | 0.2.1 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-numerics | 0.3.1 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-result | 0.4.1 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-strings | 0.5.1 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-sys | 0.52.0 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-sys | 0.59.0 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-sys | 0.61.2 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-targets | 0.52.6 | MIT | Copyright (c) Microsoft Corporation | no |
| windows-threading | 0.2.1 | MIT | Copyright (c) Microsoft Corporation | no |
| windows_x86_64_msvc | 0.52.6 | MIT | Copyright (c) Microsoft Corporation | no |
| winreg | 0.56.0 | MIT | Copyright (c) 2015 Igor Shaula | yes |
| writeable | 0.5.5 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| writeable | 0.6.4 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| xdialog | 3.1.9 | MIT | Copyright © 2024 Caelan Sayler, Velopack Ltd | yes |
| xml | 1.4.0 | MIT | Copyright (c) 2014 Vladimir Matveev | yes |
| yoke | 0.7.5 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| yoke | 0.8.3 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| zerofrom | 0.1.8 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| zeroize | 1.9.0 | MIT | Copyright (c) 2018-2026 The RustCrypto Project Developers | no |
| zerotrie | 0.2.5 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| zerovec | 0.10.4 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | yes |
| zerovec | 0.11.8 | Unicode-3.0 | Copyright © 2020-2024 Unicode, Inc | no |
| zip | 8.6.0 | MIT | Copyright (c) 2014 Mathijs van de Nes | yes |
| zlib-rs | 0.6.8 | Zlib | (C) 2024 Trifecta Tech Foundation | yes |
| zmij | 1.0.23 | MIT | none in the crate | no |
| zopfli | 0.8.3 | Apache-2.0 | Copyright 2011 Google Inc | yes |
| zstd | 0.14.0 | BSD-3-Clause | Copyright (c) 2026, Alexandre Bury | no |
| zstd-safe | 8.0.0 | BSD-3-Clause | Copyright (c) 2026, Alexandre Bury | yes |
| zstd-sys | 2.1.0+zstd.1.5.7 | BSD-3-Clause | Copyright (c) 2026, Alexandre Bury; Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved | no |

#### MIT licence

For every crate in the table with the licence MIT:

<pre>
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

The copyright line of each is the one in the table. Where the table says "none in the crate", the crate's authors hold it.

#### Apache-2.0 licence

For `cvt`, `fs_at`, `pretty-bytes-rust`, `self_cell` and `zopfli` (the licence of `ring`'s Apache-2.0 parts is in its own part, below). These crates ship no NOTICE file.

<pre>
                              Apache License
                        Version 2.0, January 2004
                     http://www.apache.org/licenses/

TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

1. Definitions.

   "License" shall mean the terms and conditions for use, reproduction,
   and distribution as defined by Sections 1 through 9 of this document.

   "Licensor" shall mean the copyright owner or entity authorized by
   the copyright owner that is granting the License.

   "Legal Entity" shall mean the union of the acting entity and all
   other entities that control, are controlled by, or are under common
   control with that entity. For the purposes of this definition,
   "control" means (i) the power, direct or indirect, to cause the
   direction or management of such entity, whether by contract or
   otherwise, or (ii) ownership of fifty percent (50%) or more of the
   outstanding shares, or (iii) beneficial ownership of such entity.

   "You" (or "Your") shall mean an individual or Legal Entity
   exercising permissions granted by this License.

   "Source" form shall mean the preferred form for making modifications,
   including but not limited to software source code, documentation
   source, and configuration files.

   "Object" form shall mean any form resulting from mechanical
   transformation or translation of a Source form, including but
   not limited to compiled object code, generated documentation,
   and conversions to other media types.

   "Work" shall mean the work of authorship, whether in Source or
   Object form, made available under the License, as indicated by a
   copyright notice that is included in or attached to the work
   (an example is provided in the Appendix below).

   "Derivative Works" shall mean any work, whether in Source or Object
   form, that is based on (or derived from) the Work and for which the
   editorial revisions, annotations, elaborations, or other modifications
   represent, as a whole, an original work of authorship. For the purposes
   of this License, Derivative Works shall not include works that remain
   separable from, or merely link (or bind by name) to the interfaces of,
   the Work and Derivative Works thereof.

   "Contribution" shall mean any work of authorship, including
   the original version of the Work and any modifications or additions
   to that Work or Derivative Works thereof, that is intentionally
   submitted to Licensor for inclusion in the Work by the copyright owner
   or by an individual or Legal Entity authorized to submit on behalf of
   the copyright owner. For the purposes of this definition, "submitted"
   means any form of electronic, verbal, or written communication sent
   to the Licensor or its representatives, including but not limited to
   communication on electronic mailing lists, source code control systems,
   and issue tracking systems that are managed by, or on behalf of, the
   Licensor for the purpose of discussing and improving the Work, but
   excluding communication that is conspicuously marked or otherwise
   designated in writing by the copyright owner as "Not a Contribution."

   "Contributor" shall mean Licensor and any individual or Legal Entity
   on behalf of whom a Contribution has been received by Licensor and
   subsequently incorporated within the Work.

2. Grant of Copyright License. Subject to the terms and conditions of
   this License, each Contributor hereby grants to You a perpetual,
   worldwide, non-exclusive, no-charge, royalty-free, irrevocable
   copyright license to reproduce, prepare Derivative Works of,
   publicly display, publicly perform, sublicense, and distribute the
   Work and such Derivative Works in Source or Object form.

3. Grant of Patent License. Subject to the terms and conditions of
   this License, each Contributor hereby grants to You a perpetual,
   worldwide, non-exclusive, no-charge, royalty-free, irrevocable
   (except as stated in this section) patent license to make, have made,
   use, offer to sell, sell, import, and otherwise transfer the Work,
   where such license applies only to those patent claims licensable
   by such Contributor that are necessarily infringed by their
   Contribution(s) alone or by combination of their Contribution(s)
   with the Work to which such Contribution(s) was submitted. If You
   institute patent litigation against any entity (including a
   cross-claim or counterclaim in a lawsuit) alleging that the Work
   or a Contribution incorporated within the Work constitutes direct
   or contributory patent infringement, then any patent licenses
   granted to You under this License for that Work shall terminate
   as of the date such litigation is filed.

4. Redistribution. You may reproduce and distribute copies of the
   Work or Derivative Works thereof in any medium, with or without
   modifications, and in Source or Object form, provided that You
   meet the following conditions:

   (a) You must give any other recipients of the Work or
       Derivative Works a copy of this License; and

   (b) You must cause any modified files to carry prominent notices
       stating that You changed the files; and

   (c) You must retain, in the Source form of any Derivative Works
       that You distribute, all copyright, patent, trademark, and
       attribution notices from the Source form of the Work,
       excluding those notices that do not pertain to any part of
       the Derivative Works; and

   (d) If the Work includes a "NOTICE" text file as part of its
       distribution, then any Derivative Works that You distribute must
       include a readable copy of the attribution notices contained
       within such NOTICE file, excluding those notices that do not
       pertain to any part of the Derivative Works, in at least one
       of the following places: within a NOTICE text file distributed
       as part of the Derivative Works; within the Source form or
       documentation, if provided along with the Derivative Works; or,
       within a display generated by the Derivative Works, if and
       wherever such third-party notices normally appear. The contents
       of the NOTICE file are for informational purposes only and
       do not modify the License. You may add Your own attribution
       notices within Derivative Works that You distribute, alongside
       or as an addendum to the NOTICE text from the Work, provided
       that such additional attribution notices cannot be construed
       as modifying the License.

   You may add Your own copyright statement to Your modifications and
   may provide additional or different license terms and conditions
   for use, reproduction, or distribution of Your modifications, or
   for any such Derivative Works as a whole, provided Your use,
   reproduction, and distribution of the Work otherwise complies with
   the conditions stated in this License.

5. Submission of Contributions. Unless You explicitly state otherwise,
   any Contribution intentionally submitted for inclusion in the Work
   by You to the Licensor shall be under the terms and conditions of
   this License, without any additional terms or conditions.
   Notwithstanding the above, nothing herein shall supersede or modify
   the terms of any separate license agreement you may have executed
   with Licensor regarding such Contributions.

6. Trademarks. This License does not grant permission to use the trade
   names, trademarks, service marks, or product names of the Licensor,
   except as required for reasonable and customary use in describing the
   origin of the Work and reproducing the content of the NOTICE file.

7. Disclaimer of Warranty. Unless required by applicable law or
   agreed to in writing, Licensor provides the Work (and each
   Contributor provides its Contributions) on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
   implied, including, without limitation, any warranties or conditions
   of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
   PARTICULAR PURPOSE. You are solely responsible for determining the
   appropriateness of using or redistributing the Work and assume any
   risks associated with Your exercise of permissions under this License.

8. Limitation of Liability. In no event and under no legal theory,
   whether in tort (including negligence), contract, or otherwise,
   unless required by applicable law (such as deliberate and grossly
   negligent acts) or agreed to in writing, shall any Contributor be
   liable to You for damages, including any direct, indirect, special,
   incidental, or consequential damages of any character arising as a
   result of this License or out of the use or inability to use the
   Work (including but not limited to damages for loss of goodwill,
   work stoppage, computer failure or malfunction, or any and all
   other commercial damages or losses), even if such Contributor
   has been advised of the possibility of such damages.

9. Accepting Warranty or Additional Liability. While redistributing
   the Work or Derivative Works thereof, You may choose to offer,
   and charge a fee for, acceptance of support, warranty, indemnity,
   or other liability obligations and/or rights consistent with this
   License. However, in accepting such obligations, You may act only
   on Your own behalf and on Your sole responsibility, not on behalf
   of any other Contributor, and only if You agree to indemnify,
   defend, and hold each Contributor harmless for any liability
   incurred by, or claims asserted against, such Contributor by reason
   of your accepting any such warranty or additional liability.

END OF TERMS AND CONDITIONS

APPENDIX: How to apply the Apache License to your work.

   To apply the Apache License to your work, attach the following
   boilerplate notice, with the fields enclosed by brackets "[]"
   replaced with your own identifying information. (Don't include
   the brackets!)  The text should be enclosed in the appropriate
   comment syntax for the file format. We also recommend that a
   file or class name and description of purpose be included on the
   same "printed page" as the copyright notice for easier
   identification within third-party archives.

Copyright [yyyy] [name of copyright owner]

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

	http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
</pre>

#### Unicode-3.0 licence (icu_collections, ...)

For the 24 crates below that name Unicode-3.0 as their licence (icu_collections, icu_locale_core, icu_locid, icu_locid_transform, icu_locid_transform_data, icu_normalizer, icu_normalizer_data, icu_properties, icu_properties_data, icu_provider, litemap, potential_utf, tinystr, writeable, yoke, zerofrom, zerotrie, zerovec):

<pre>
UNICODE LICENSE V3

COPYRIGHT AND PERMISSION NOTICE

Copyright © 2020-2024 Unicode, Inc.

NOTICE TO USER: Carefully read the following legal agreement. BY
DOWNLOADING, INSTALLING, COPYING OR OTHERWISE USING DATA FILES, AND/OR
SOFTWARE, YOU UNEQUIVOCALLY ACCEPT, AND AGREE TO BE BOUND BY, ALL OF THE
TERMS AND CONDITIONS OF THIS AGREEMENT. IF YOU DO NOT AGREE, DO NOT
DOWNLOAD, INSTALL, COPY, DISTRIBUTE OR USE THE DATA FILES OR SOFTWARE.

Permission is hereby granted, free of charge, to any person obtaining a
copy of data files and any associated documentation (the "Data Files") or
software and any associated documentation (the "Software") to deal in the
Data Files or Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, and/or sell
copies of the Data Files or Software, and to permit persons to whom the
Data Files or Software are furnished to do so, provided that either (a)
this copyright and permission notice appear with all copies of the Data
Files or Software, or (b) this copyright and permission notice appear in
associated Documentation.

THE DATA FILES AND SOFTWARE ARE PROVIDED "AS IS", WITHOUT WARRANTY OF ANY
KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF
THIRD PARTY RIGHTS.

IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE
BE LIABLE FOR ANY CLAIM, OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES,
OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS,
WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION,
ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THE DATA
FILES OR SOFTWARE.

Except as contained in this notice, the name of a copyright holder shall
not be used in advertising or otherwise to promote the sale, use or other
dealings in these Data Files or Software without prior written
authorization of the copyright holder.

SPDX-License-Identifier: Unicode-3.0

—

Portions of ICU4X may have been adapted from ICU4C and/or ICU4J.
ICU 1.8.1 to ICU 57.1 © 1995-2016 International Business Machines Corporation and others.
</pre>

#### BSD-3-Clause licence (sha1_smol)

For `sha1_smol`:

<pre>
BSD 3-Clause License

Copyright (c) 2018, the respective contributors, as shown by the AUTHORS file.
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

* Redistributions of source code must retain the above copyright notice, this
  list of conditions and the following disclaimer.

* Redistributions in binary form must reproduce the above copyright notice,
  this list of conditions and the following disclaimer in the documentation
  and/or other materials provided with the distribution.

* Neither the name of the copyright holder nor the names of its
  contributors may be used to endorse or promote products derived from
  this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

-----

src/simd.rs is licensed under the MIT license:

Copyright (c) 2006-2009 Graydon Hoare
Copyright (c) 2009-2013 Mozilla Foundation

Permission is hereby granted, free of charge, to any
person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the
Software without restriction, including without
limitation the rights to use, copy, modify, merge,
publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software
is furnished to do so, subject to the following
conditions:

The above copyright notice and this permission notice
shall be included in all copies or substantial portions
of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF
ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED
TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A
PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT
SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR
IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
</pre>

#### BSD-3-Clause licence (subtle)

For `subtle`:

<pre>
Copyright (c) 2016-2017 Isis Agora Lovecruft, Henry de Valence. All rights reserved.
Copyright (c) 2016-2024 Isis Agora Lovecruft. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

1. Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright
notice, this list of conditions and the following disclaimer in the
documentation and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS
IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED
TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A
PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED
TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR
PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF
LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING
NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE. 
</pre>

#### BSD-3-Clause licence (zstd, ...)

For `zstd`, `zstd-safe`, `zstd-sys`:

<pre>
BSD 3-Clause License

Copyright (c) 2026, Alexandre Bury

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

#### ISC licence (libloading)

For `libloading`:

<pre>
Copyright © 2015, Simonas Kazlauskas

Permission to use, copy, modify, and/or distribute this software for any purpose with or without
fee is hereby granted, provided that the above copyright notice and this permission notice appear
in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH REGARD TO THIS
SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE
AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT,
NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF
THIS SOFTWARE.
</pre>

#### ISC licence (rustls-webpki)

For `rustls-webpki`:

<pre>
Except as otherwise noted, this project is licensed under the following
(ISC-style) terms:

Copyright 2015 Brian Smith.

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHORS DISCLAIM ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHORS BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

The files under third-party/chromium are licensed as described in
third-party/chromium/LICENSE.
</pre>

#### ISC licence (untrusted)

For `untrusted`:

<pre>
// Copyright 2015-2016 Brian Smith.
//
// Permission to use, copy, modify, and/or distribute this software for any
// purpose with or without fee is hereby granted, provided that the above
// copyright notice and this permission notice appear in all copies.
//
// THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHORS DISCLAIM ALL WARRANTIES
// WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
// MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHORS BE LIABLE FOR
// ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
// WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
// ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
// OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
</pre>

#### Zlib licence (zlib-rs)

For `zlib-rs`:

<pre>
(C) 2024 Trifecta Tech Foundation 

This software is provided 'as-is', without any express or implied
warranty. In no event will the authors be held liable for any damages
arising from the use of this software.

Permission is granted to anyone to use this software for any purpose,
including commercial applications, and to alter it and redistribute it
freely, subject to the following restrictions:

1. The origin of this software must not be misrepresented; you must not
   claim that you wrote the original software. If you use this software
   in a product, an acknowledgment in the product documentation would be
   appreciated but is not required.

2. Altered source versions must be plainly marked as such, and must not be
   misrepresented as being the original software.

3. This notice may not be removed or altered from any source distribution.
</pre>

#### CDLA-Permissive-2.0 licence (webpki-roots)

For `webpki-roots`:

<pre>
# Community Data License Agreement - Permissive - Version 2.0

This is the Community Data License Agreement - Permissive, Version
2.0 (the "agreement"). Data Provider(s) and Data Recipient(s) agree
as follows:

## 1. Provision of the Data

1.1. A Data Recipient may use, modify, and share the Data made
available by Data Provider(s) under this agreement if that Data
Recipient follows the terms of this agreement.

1.2. This agreement does not impose any restriction on a Data
Recipient's use, modification, or sharing of any portions of the
Data that are in the public domain or that may be used, modified,
or shared under any other legal exception or limitation.

## 2. Conditions for Sharing Data

2.1. A Data Recipient may share Data, with or without modifications, so
long as the Data Recipient makes available the text of this agreement
with the shared Data.

## 3. No Restrictions on Results

3.1. This agreement does not impose any restriction or obligations
with respect to the use, modification, or sharing of Results.

## 4. No Warranty; Limitation of Liability

4.1. All Data Recipients receive the Data subject to the following
terms:

THE DATA IS PROVIDED ON AN "AS IS" BASIS, WITHOUT REPRESENTATIONS,
WARRANTIES OR CONDITIONS OF ANY KIND, EITHER EXPRESS OR IMPLIED
INCLUDING, WITHOUT LIMITATION, ANY WARRANTIES OR CONDITIONS OF TITLE,
NON-INFRINGEMENT, MERCHANTABILITY OR FITNESS FOR A PARTICULAR PURPOSE.

NO DATA PROVIDER SHALL HAVE ANY LIABILITY FOR ANY DIRECT, INDIRECT,
INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING
WITHOUT LIMITATION LOST PROFITS), HOWEVER CAUSED AND ON ANY THEORY OF
LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING
NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE DATA OR RESULTS,
EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGES.

## 5. Definitions

5.1. "Data" means the material received by a Data Recipient under
this agreement.

5.2. "Data Provider" means any person who is the source of Data
provided under this agreement and in reliance on a Data Recipient's
agreement to its terms.

5.3. "Data Recipient" means any person who receives Data directly
or indirectly from a Data Provider and agrees to the terms of this
agreement.

5.4. "Results" means any outcome obtained by computational analysis
of Data, including for example machine learning models and models'
insights.
</pre>

#### The Zstandard library inside zstd-sys (BSD-3-Clause)

For the C library `zstd-sys` compiles in (its own `zstd/LICENSE`; Meta Platforms, Inc.):

<pre>
BSD License

For Zstandard software

Copyright (c) Meta Platforms, Inc. and affiliates. All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

 * Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

 * Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

 * Neither the name Facebook, nor Meta, nor the names of its contributors may
   be used to endorse or promote products derived from this software without
   specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

#### ring

`ring` has its own licence files: this is its `LICENSE`, then `LICENSE-other-bits` (the ISC text it names), then `LICENSE-BoringSSL` (the Apache 2.0 text and the BoringSSL notices). Its `once_cell` copy is under the MIT licence above.

<pre>
*ring* uses an "ISC" license, like BoringSSL used to use, for new code
files. See LICENSE-other-bits for the text of that license.

See LICENSE-BoringSSL for code that was sourced from BoringSSL under the
Apache 2.0 license. Some code that was sourced from BoringSSL under the ISC
license. In each case, the license info is at the top of the file.

See src/polyfill/once_cell/LICENSE-APACHE and src/polyfill/once_cell/LICENSE-MIT
for the license to code that was sourced from the once_cell project.

---- LICENSE-other-bits ----

Copyright 2015-2025 Brian Smith.

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY
SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION
OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN
CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

---- LICENSE-BoringSSL ----

                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.


Licenses for support code
-------------------------

Parts of the TLS test suite are under the Go license. This code is not included
in BoringSSL (i.e. libcrypto and libssl) when compiled, however, so
distributing code linked against BoringSSL does not trigger this license:

Copyright (c) 2009 The Go Authors. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * Neither the name of Google Inc. nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.


BoringSSL uses the Chromium test infrastructure to run a continuous build,
trybots etc. The scripts which manage this, and the script for generating build
metadata, are under the Chromium license. Distributing code linked against
BoringSSL does not trigger this license.

Copyright 2015 The Chromium Authors. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * Neither the name of Google Inc. nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

## In MALP only

### TraceEvent

- **Version:** 4.0.2 (Microsoft.Diagnostics.Tracing.TraceEvent, from the PerfView repository)
- **Copyright:** Copyright (c) .NET Foundation and Contributors
- **Licence:** MIT
- Shipped only if MALP's traffic per app is built. It needs a feasibility test first.

<pre>
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

## In Midway and Puddle Jumper

### Tor's country lists

**Tor's country lists (`geoip`, `geoip6`)**, from the Tor Expert Bundle 16.0.3, converted by the Tor Project from the IPFire Location database, made 13 Nov 2026. IPFire Project, https://location.ipfire.org/. Licence: Creative Commons Attribution-ShareAlike 4.0 International, https://creativecommons.org/licenses/by-sa/4.0/. The files are shipped unchanged, with their headers.

These are data files, not code. Puddle Jumper copies them, unchanged, into the proxy's folder, where the proxy reads them to count the people it helps by country. They are not part of the program's own code and were not changed or added to.

### Snowflake proxy and its Go modules

Midway and Puddle Jumper will run the Tor Project's Snowflake proxy as `midway-snowflake.exe`
(issue #125): a small Go program of Midway's own that uses the Tor Project's proxy library
(`proxy/lib`, version v2.15.4) unchanged, in place of the Tor Project's own `proxy/main.go`.
Neither app is made by, endorsed by or affiliated with the Tor Project.

`midway-snowflake.exe` is not built yet. Until it is, the list below comes from a build of the
Tor Project's own proxy program, `snowflake-proxy.exe`: version v2.15.4 (commit 1c64498), built
for Windows from its source with nothing changed, with Go 1.27.4. The list for
`midway-snowflake.exe` may differ, so it is made again from that program once it is built, and
that is the list that ships.

The list is the one Go wrote into the program itself, so it names exactly the modules inside it,
not everything the source mentions. It is made by `tools\Get-GoLicences.ps1` from the module cache
and the Go folder the program was built with, and each licence was recognised from its own
licence file. The list below was made with:

```
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Get-GoLicences.ps1 -Binary <snowflake-proxy.exe> `
    -ModuleCache <GOPATH>\pkg\mod -GoRoot <Go folder> -MainSource <snowflake source> `
    -NoticesPath THIRD-PARTY-NOTICES.md -OutFile THIRD-PARTY-NOTICES.md
```

For `midway-snowflake.exe`, whose main module is Midway's own code, `-MainSource` gives way to
`-OwnMain`. With `-Format Text -OutFile snowflake\THIRD-PARTY-NOTICES.txt` in place of the last
line, the same command makes the plain-text notices that ship beside it.

Notes on the list:
- Go itself and some modules also come with Google's patent grant (a PATENTS file). It asks for
  nothing to be passed on, so it is not copied here.
- Where a licence file names a year but no holder, or still has its template's placeholders, the
  list says so and gives the line as written.
- A licence that asks for nothing to be passed on, such as the BSD Zero Clause licence, is listed
  anyway.
- A licence file in a folder below a module's top folder covers the code in that folder. When its
  text differs from the module's own and that code is inside the program, it has a row of its own;
  any left out because their code is not inside the program are named after the table.
- An e-mail address inside a licence is written with an HTML code for its "@", so the page shows it
  as written.

<!-- go-licences:begin (made by tools\Get-GoLicences.ps1; do not edit by hand) -->

Read from the build information inside `snowflake-proxy.exe` (go1.27.4): 39 Go modules and Go itself, and the main module, in 42 rows. Each licence was recognised from its own licence file. A text used by more than one row is printed once.

| Component | Version | Licence | Copyright, as its licence or NOTICE file gives it | Text |
|---|---|---|---|---|
| `gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2` | v2.15.4 | BSD-3-Clause | Copyright (c) 2016, Serene Han, Arlo Breault<br>Copyright (c) 2019-2020, The Tor Project, Inc | [G1](#g1) |
| Go standard library and runtime | go1.27.4 | BSD-3-Clause | Copyright 2009 The Go Authors. | [G2](#g2) |
| `github.com/beorn7/perks` | v1.0.1 | MIT | Copyright (C) 2013 Blake Mizerany | [G3](#g3) |
| `github.com/cespare/xxhash/v2` | v2.3.0 | MIT | Copyright (c) 2016 Caleb Spare | [G4](#g4) |
| `github.com/google/uuid` | v1.6.0 | BSD-3-Clause | Copyright (c) 2009,2014 Google Inc. All rights reserved. | [G5](#g5) |
| `github.com/gorilla/websocket` | v1.5.3 | BSD-2-Clause | Copyright (c) 2013 The Gorilla WebSocket Authors. All rights reserved. | [G6](#g6) |
| `github.com/miekg/dns` | v1.1.72 | BSD-3-Clause | Copyright (c) 2009, The Go Authors. Extensions copyright (c) 2011, Miek Gieben. | [G7](#g7) |
| `github.com/munnerz/goautoneg` | v0.0.0-20191010083416-a7dc8b61c822 | BSD-3-Clause | Copyright (c) 2011, Open Knowledge Foundation Ltd. | [G8](#g8) |
| `github.com/patrickmn/go-cache` | v2.1.0+incompatible | MIT | Copyright (c) 2012-2017 Patrick Mylund Nielsen and the go-cache contributors | [G9](#g9) |
| `github.com/pion/datachannel` | v1.6.2 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/dtls/v3` | v3.1.14 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/ice/v4` | v4.4.1 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/interceptor` | v0.1.47 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/logging` | v0.2.4 | MIT | Copyright (c) 2023 The Pion community &lt;https://pion.ly&gt; | [G11](#g11) |
| `github.com/pion/mdns/v2` | v2.1.0 | MIT | Copyright (c) 2018 (as written: no holder named) | [G12](#g12) |
| `github.com/pion/randutil` | v0.1.0 | MIT | Copyright (c) 2020 Pion | [G13](#g13) |
| `github.com/pion/rtcp` | v1.2.17 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/rtp` | v1.10.5 | MIT | Copyright (c) &lt;year&gt; &lt;copyright holders&gt; (as written: the template was not filled in) | [G14](#g14) |
| `github.com/pion/sctp` | v1.11.1 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/sdp/v3` | v3.0.19 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/srtp/v3` | v3.0.13 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/stun/v3` | v3.1.6 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/transport/v4` | v4.1.0 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/transport/v5` | v5.0.0 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/turn/v5` | v5.0.12 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/pion/webrtc/v4` | v4.2.18 | MIT | Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt; | [G10](#g10) |
| `github.com/prometheus/client_golang` | v1.24.1 | Apache-2.0, with a NOTICE | Copyright 2012-2015 The Prometheus Authors<br>Copyright 2013-2015 Blake Mizerany, Björn Rabenstein<br>Copyright 2010 The Go Authors | [G15](#g15) |
| `github.com/prometheus/client_golang/internal/github.com/golang/gddo` | v1.24.1 | BSD-3-Clause | Copyright (c) 2013 The Go Authors. All rights reserved. | [G16](#g16) |
| `github.com/prometheus/client_model` | v0.6.2 | Apache-2.0, with a NOTICE | Copyright 2012-2015 The Prometheus Authors | [G15](#g15) |
| `github.com/prometheus/common` | v0.70.1 | Apache-2.0, with a NOTICE | Copyright 2015 The Prometheus Authors | [G15](#g15) |
| `github.com/realclientip/realclientip-go` | v1.0.0 | 0BSD | none named in the licence file | [G17](#g17) |
| `github.com/theodorsm/covert-dtls` | v1.5.1 | MIT | Copyright (c) 2024 Theodor S. Midtlien | [G18](#g18) |
| `github.com/txthinking/runnergroup` | v0.0.0-20250224021307-5864ffeb65ae | MIT | Copyright (c) 2020-present Cloud &lt;cloud&#64;txthinking.com&gt; https://www.txthinking.com | [G19](#g19) |
| `github.com/txthinking/socks5` | v0.0.0-20260601051520-339b044ab0eb | MIT | Copyright (c) 2015-present Cloud &lt;cloud&#64;txthinking.com&gt; https://www.txthinking.com | [G20](#g20) |
| `github.com/wlynxg/anet` | v0.0.5 | BSD-3-Clause | Copyright (c) 2023, wlynxg | [G21](#g21) |
| `gitlab.torproject.org/tpo/anti-censorship/geoip` | v0.0.0-20210928150955-7ce4b3d98d01 | BSD-3-Clause | Copyright (c) 2021, The Tor Project, Inc | [G22](#g22) |
| `gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/ptutil` | v0.0.0-20250815012447-418f76dcf315 | BSD-3-Clause | Copyright (c) 2016, Serene Han, Arlo Breault<br>Copyright (c) 2019-2024, The Tor Project, Inc | [G23](#g23) |
| `golang.org/x/crypto` | v0.59.0 | BSD-3-Clause | Copyright 2009 The Go Authors. | [G2](#g2) |
| `golang.org/x/net` | v0.62.0 | BSD-3-Clause | Copyright 2009 The Go Authors. | [G2](#g2) |
| `golang.org/x/sys` | v0.50.0 | BSD-3-Clause | Copyright 2009 The Go Authors. | [G2](#g2) |
| `golang.org/x/time` | v0.15.0 | BSD-3-Clause | Copyright 2009 The Go Authors. | [G2](#g2) |
| `google.golang.org/protobuf` | v1.36.11 | BSD-3-Clause | Copyright (c) 2018 The Go Authors. All rights reserved. | [G24](#g24) |

Licence files in folders whose code is not inside this program were left out: `github.com/pion/webrtc/v4/test-wasm`.

#### NOTICE of `github.com/prometheus/client_golang` v1.24.1

<pre>
Prometheus instrumentation library for Go applications
Copyright 2012-2015 The Prometheus Authors

This product includes software developed at
SoundCloud Ltd. (http://soundcloud.com/).


The following components are included in this product:

perks - a fork of https://github.com/bmizerany/perks
https://github.com/beorn7/perks
Copyright 2013-2015 Blake Mizerany, Björn Rabenstein
See https://github.com/beorn7/perks/blob/master/README.md for license details.

Go support for Protocol Buffers - Google's data interchange format
http://github.com/golang/protobuf/
Copyright 2010 The Go Authors
See source code for license details.
</pre>

#### NOTICE of `github.com/prometheus/client_model` v0.6.2

<pre>
Data model artifacts for Prometheus.
Copyright 2012-2015 The Prometheus Authors

This product includes software developed at
SoundCloud Ltd. (http://soundcloud.com/).
</pre>

#### NOTICE of `github.com/prometheus/common` v0.70.1

<pre>
Common libraries shared by Prometheus Go components.
Copyright 2015 The Prometheus Authors

This product includes software developed at
SoundCloud Ltd. (http://soundcloud.com/).
</pre>

#### G1

BSD-3-Clause, the text used by: `gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2`.

<pre>
              This file contains the license for "Snowflake"
     a free software project which provides a WebRTC pluggable transport.

================================================================================
Copyright (c) 2016, Serene Han, Arlo Breault
Copyright (c) 2019-2020, The Tor Project, Inc

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

  * Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

  * Redistributions in binary form must reproduce the above copyright notice,
this list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

  * Neither the names of the copyright owners nor the names of its
contributors may be used to endorse or promote products derived from this
software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
================================================================================
</pre>

#### G2

BSD-3-Clause, the text used by: `Go standard library and runtime`, `golang.org/x/crypto`, `golang.org/x/net`, `golang.org/x/sys`, `golang.org/x/time`.

<pre>
Copyright 2009 The Go Authors.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * Neither the name of Google LLC nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

#### G3

MIT, the text used by: `github.com/beorn7/perks`.

<pre>
Copyright (C) 2013 Blake Mizerany

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
"Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
</pre>

#### G4

MIT, the text used by: `github.com/cespare/xxhash/v2`.

<pre>
Copyright (c) 2016 Caleb Spare

MIT License

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
"Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
</pre>

#### G5

BSD-3-Clause, the text used by: `github.com/google/uuid`.

<pre>
Copyright (c) 2009,2014 Google Inc. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * Neither the name of Google Inc. nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

#### G6

BSD-2-Clause, the text used by: `github.com/gorilla/websocket`.

<pre>
Copyright (c) 2013 The Gorilla WebSocket Authors. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

  Redistributions of source code must retain the above copyright notice, this
  list of conditions and the following disclaimer.

  Redistributions in binary form must reproduce the above copyright notice,
  this list of conditions and the following disclaimer in the documentation
  and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

#### G7

BSD-3-Clause, the text used by: `github.com/miekg/dns`.

<pre>
BSD 3-Clause License

Copyright (c) 2009, The Go Authors. Extensions copyright (c) 2011, Miek Gieben. 
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

#### G8

BSD-3-Clause, the text used by: `github.com/munnerz/goautoneg`.

<pre>
Copyright (c) 2011, Open Knowledge Foundation Ltd.
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

    Redistributions of source code must retain the above copyright
    notice, this list of conditions and the following disclaimer.

    Redistributions in binary form must reproduce the above copyright
    notice, this list of conditions and the following disclaimer in
    the documentation and/or other materials provided with the
    distribution.

    Neither the name of the Open Knowledge Foundation Ltd. nor the
    names of its contributors may be used to endorse or promote
    products derived from this software without specific prior written
    permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

#### G9

MIT, the text used by: `github.com/patrickmn/go-cache`.

<pre>
Copyright (c) 2012-2017 Patrick Mylund Nielsen and the go-cache contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
</pre>

#### G10

MIT, the text used by: `github.com/pion/datachannel`, `github.com/pion/dtls/v3`, `github.com/pion/ice/v4`, `github.com/pion/interceptor`, `github.com/pion/rtcp`, `github.com/pion/sctp`, `github.com/pion/sdp/v3`, `github.com/pion/srtp/v3`, `github.com/pion/stun/v3`, `github.com/pion/transport/v4`, `github.com/pion/transport/v5`, `github.com/pion/turn/v5`, `github.com/pion/webrtc/v4`.

<pre>
MIT License

Copyright (c) 2026 The Pion community &lt;https://pion.ly&gt;

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
</pre>

#### G11

MIT, the text used by: `github.com/pion/logging`.

<pre>
MIT License

Copyright (c) 2023 The Pion community &lt;https://pion.ly&gt;

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
</pre>

#### G12

MIT, the text used by: `github.com/pion/mdns/v2`.

<pre>
MIT License

Copyright (c) 2018 

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

#### G13

MIT, the text used by: `github.com/pion/randutil`.

<pre>
MIT License

Copyright (c) 2020 Pion

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

#### G14

MIT, the text used by: `github.com/pion/rtp`.

<pre>
MIT License

Copyright (c) &lt;year&gt; &lt;copyright holders&gt;

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
</pre>

#### G15

Apache-2.0, the text used by: `github.com/prometheus/client_golang`, `github.com/prometheus/client_model`, `github.com/prometheus/common`.

<pre>
                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.
</pre>

#### G16

BSD-3-Clause, the text used by: `github.com/prometheus/client_golang/internal/github.com/golang/gddo`.

<pre>
Copyright (c) 2013 The Go Authors. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * Neither the name of Google Inc. nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

#### G17

0BSD, the text used by: `github.com/realclientip/realclientip-go`.

<pre>
BSD Zero Clause License

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH
REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY
AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT,
INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM
LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR
OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR
PERFORMANCE OF THIS SOFTWARE.
</pre>

#### G18

MIT, the text used by: `github.com/theodorsm/covert-dtls`.

<pre>
MIT License

Copyright (c) 2024 Theodor S. Midtlien

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

#### G19

MIT, the text used by: `github.com/txthinking/runnergroup`.

<pre>
The MIT License (MIT)

Copyright (c) 2020-present Cloud &lt;cloud&#64;txthinking.com&gt; https://www.txthinking.com

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

#### G20

MIT, the text used by: `github.com/txthinking/socks5`.

<pre>
MIT License

Copyright (c) 2015-present Cloud &lt;cloud&#64;txthinking.com&gt; https://www.txthinking.com

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
</pre>

#### G21

BSD-3-Clause, the text used by: `github.com/wlynxg/anet`.

<pre>
BSD 3-Clause License

Copyright (c) 2023, wlynxg

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

#### G22

BSD-3-Clause, the text used by: `gitlab.torproject.org/tpo/anti-censorship/geoip`.

<pre>
              This file contains the license for "geoip"

================================================================================
Copyright (c) 2021, The Tor Project, Inc

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

  * Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

  * Redistributions in binary form must reproduce the above copyright notice,
this list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

  * Neither the names of the copyright owners nor the names of its
contributors may be used to endorse or promote products derived from this
software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
================================================================================
</pre>

#### G23

BSD-3-Clause, the text used by: `gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/ptutil`.

<pre>
              This file contains the license for "ptutil"
     a free software project which provides a utils for pluggable transport.

================================================================================
Copyright (c) 2016, Serene Han, Arlo Breault
Copyright (c) 2019-2024, The Tor Project, Inc

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

  * Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

  * Redistributions in binary form must reproduce the above copyright notice,
this list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

  * Neither the names of the copyright owners nor the names of its
contributors may be used to endorse or promote products derived from this
software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
================================================================================
</pre>

#### G24

BSD-3-Clause, the text used by: `google.golang.org/protobuf`.

<pre>
Copyright (c) 2018 The Go Authors. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * Neither the name of Google Inc. nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
</pre>

<!-- go-licences:end -->

## Not included

- **tor and the other programs in the Tor Project's expert bundle.** Midway downloads them from the
  Tor Project when it sets up a relay, and checks the signature before using them; they are not
  bundled, and they come with their own licences. Tor is under the BSD 3-Clause licence.
- **Windows, Windows PowerShell and the .NET Framework** that the PowerShell version runs on come
  with Windows.
- **Tools used only to build or test** (the .NET SDK, Go, xUnit, coverlet) are not shipped.

## Still to check before the first .exe release

- Each part against the files every published build actually contains, including the libraries'
  own NuGet dependencies (H.NotifyIcon.Wpf, for example, brings other H.NotifyIcon packages).
- The runtime's licence as shipped. A self-contained build takes the runtime from Microsoft's
  runtime packs: confirm they are under MIT (the .NET SDK's own folder carries Microsoft's ".NET
  Library" terms, not MIT), and pass on the runtime's THIRD-PARTY-NOTICES.TXT.
- Velopack's Update.exe, its stub and the library the MSI uses are written in Rust: their crates are listed above (#199). The list is for Velopack 1.2.161 only: with any other version of Velopack, make it again (the steps are given with the list) and the test `PjVelopackNoticesTests` will fail until it matches.
- TraceEvent's package may bring native support files from Microsoft under other terms: take only
  what traffic per app needs, and check their terms.
- A plain-text copy of this file beside each .exe, in the release zip. The Go part can already be
  made as plain text with `tools\Get-GoLicences.ps1 -Format Text`.
