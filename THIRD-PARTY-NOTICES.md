<!-- SPDX-License-Identifier: GPL-3.0-or-later
     Copyright (C) 2026 SGC Labs contributors -->

# Third-party notices

The shared library is free software under the GNU General Public License, version 3 or later: see [LICENSE](LICENSE). Two of its
parts carry third-party code into the apps built on it, and the tray-app template names a third-party package:

| Part | Third-party code | Licence |
|---|---|---|
| `Sgc.Setup` (the setup window) | `WixToolset.BootstrapperApplicationApi` 7.0.1, from the WiX Toolset: its `WixToolset.BootstrapperApplicationApi.dll` and `mbanative.dll` run beside an app's setup window, each a file of its own | Microsoft Reciprocal License (MS-RL); source at https://github.com/wixtoolset/wix/tree/v7.0.1 |
| `Sgc.Launcher` (the elevated launcher, `sgc-launcher.exe`) | Built with Go 1.27.5: Go's runtime and part of its standard library, and no other module | BSD-3-Clause, Copyright 2009 The Go Authors |
| `templates/tray-app` (the start of a new app) | NuGet package `H.NotifyIcon.Wpf` 2.4.1 (the tray icon), which brings `H.NotifyIcon` and `H.GeneratedIcons.System.Drawing` 2.4.1. None of it is kept in this repository: an app made from the template downloads and ships it | MIT; source at https://github.com/HavenDV/H.NotifyIcon |

`Sgc.Core` and `Sgc.Shell` contain no third-party code and bring no third-party package. The test projects use xunit, coverlet and the
.NET test SDK, which are used to build and test and are not shipped.

Also used by the developer, and not shipped:

- **`govulncheck` v1.11.0** (module `golang.org/x/vuln`, BSD-3-Clause, Copyright 2009 The Go Authors): Go's scanner for known security
  holes. The launcher build downloads and runs it unless its tests are skipped; nothing of it is kept in this repository.
- **The `anthropic` Python package** (2.17.0, Apache-2.0), pinned in `tools/claude/requirements.txt`: the tools there install it into a
  private environment on the developer's PC when first run, and nothing of it is kept in this repository. pip installs what it needs
  with it. Only `anthropic` is pinned, so the other versions can differ; these were installed when this list was written:
  MIT: `annotated-types`, `anyio`, `docstring_parser`, `h11`, `jiter`, `pydantic`, `pydantic_core`, `truststore`, `typing-inspection`.
  BSD-3-Clause: `httpcore2`, `httpx2`, `idna`. Apache-2.0: `opentelemetry-api`. MIT or Apache-2.0: `sniffio`. PSF-2.0: `typing_extensions`.

One third-party file is kept in this repository: `tools/tor-browser-developers.asc`, the Tor Project's public signing key for its
downloads (Tor Browser Developers, fingerprint `EF6E 286D DA85 EA2A 4BA7  DE68 4E2C 6E87 9329 8290`). It is a public key, not code, and
the file states no licence. Puddle Jumper's build tool checks the signature of the Tor Expert Bundle with it.

Each app built on the library (Chappa'ai, MALP and Puddle Jumper) lists everything it ships, with the full licence texts, in the
`THIRD-PARTY-NOTICES.md` of its own repository. Puddle Jumper's has both parts above: the WiX Toolset under "In Puddle Jumper's setup
program only", and Go under "Elevated launcher".
