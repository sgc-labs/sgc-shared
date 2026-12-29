<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Third-party notices

The shared library is free software under the GNU General Public License, version 3 or later: see [LICENSE](LICENSE). Three of its
parts carry third-party code into an app that uses them:

| Part | Third-party code | Licence |
|---|---|---|
| `Sgc.Tray` (the icon by the clock) | `H.NotifyIcon.Wpf` 2.4.1, which brings `H.NotifyIcon` and `H.GeneratedIcons.System.Drawing` 2.4.1 of the same project: three files beside the app | MIT, Copyright 2020 havendv, with parts Copyright Philipp Sumi; the text is at the end of this page |
| `Sgc.Setup` (the setup window) | `WixToolset.BootstrapperApplicationApi` 7.0.1, from the WiX Toolset: its `WixToolset.BootstrapperApplicationApi.dll` and `mbanative.dll` run beside an app's setup window, each a file of its own | Microsoft Reciprocal License (MS-RL); source at https://github.com/wixtoolset/wix/tree/v7.0.1 |
| `Sgc.Launcher` (the elevated launcher, `sgc-launcher.exe`) | Built with Go 1.27.5: Go's runtime and part of its standard library, and no other module | BSD-3-Clause, Copyright 2009 The Go Authors |

`Sgc.Core` and `Sgc.Shell` contain no third-party code and bring no third-party package. The test projects use xunit, coverlet and the
.NET test SDK, which are used to build and test and are not shipped.

Also used by the developer, and not shipped:

- **`govulncheck` v1.11.0** (module `golang.org/x/vuln`, BSD-3-Clause, Copyright 2009 The Go Authors): Go's scanner for known security
  holes. The launcher build downloads and runs it unless its tests are skipped; nothing of it is kept in this repository.
- **The `anthropic` Python package** (2.17.0, Apache-2.0), with what it needs, each pinned with its hashes in
  `tools/claude/requirements.txt`: the tools there install them into a private environment on the developer's PC when first run, and
  nothing of them is kept in this repository. What it needs, at the versions that file pins:
  MIT: `annotated-types`, `anyio`, `docstring_parser`, `h11`, `jiter`, `pydantic`, `pydantic_core`, `truststore`, `typing-inspection`.
  BSD-3-Clause: `httpcore2`, `httpx2`, `idna`. Apache-2.0: `opentelemetry-api`. MIT or Apache-2.0: `sniffio`. PSF-2.0: `typing_extensions`.

One third-party file is kept in this repository: `tools/tor-browser-developers.asc`, the Tor Project's public signing key for its
downloads (Tor Browser Developers, fingerprint `EF6E 286D DA85 EA2A 4BA7  DE68 4E2C 6E87 9329 8290`). It is a public key, not code, and
the file states no licence. Puddle Jumper's build tool checks the signature of the Tor Expert Bundle with it.

Each app built on the library (Chappa'ai, MALP and Puddle Jumper) lists everything it ships, with the full licence texts, in the
`THIRD-PARTY-NOTICES.md` of its own repository. Puddle Jumper's has two of the parts above: the WiX Toolset under "In Puddle Jumper's setup
program only", and Go under "Elevated launcher".

## H.NotifyIcon.Wpf

- **Version:** 2.4.1, with H.NotifyIcon and H.GeneratedIcons.System.Drawing 2.4.1, the two libraries of the same project it uses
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
