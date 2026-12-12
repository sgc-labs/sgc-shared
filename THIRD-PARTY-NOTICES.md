# Third-party notices

The shared library is free software under the GNU General Public License, version 3 or later: see [LICENSE](LICENSE). Two of its
parts carry third-party code into the apps built on it:

| Part | Third-party code | Licence |
|---|---|---|
| `Sgc.Setup` (the setup window) | `WixToolset.BootstrapperApplicationApi` 7.0.1, from the WiX Toolset: its `WixToolset.BootstrapperApplicationApi.dll` and `mbanative.dll` run beside an app's setup window, each a file of its own | Microsoft Reciprocal License (MS-RL); source at https://github.com/wixtoolset/wix/tree/v7.0.1 |
| `Sgc.Launcher` (the elevated launcher, `sgc-launcher.exe`) | Built with Go 1.27.5: Go's runtime and part of its standard library, and no other module | BSD-3-Clause, Copyright 2009 The Go Authors |

`Sgc.Core` and `Sgc.Shell` contain no third-party code and bring no third-party package. The test projects use xunit, coverlet and the
.NET test SDK, which are used to build and test and are not shipped. The developer tools in `tools/claude` install two Python packages
into a private environment on the developer's PC when first run, and nothing of them is kept in this repository or shipped:
`anthropic` 2.17.0 (Apache-2.0) and `claude-agent-sdk` 0.2.190 (MIT; it brings its own copy of the Claude Code program, under
Anthropic's own terms).

Each app built on the library (Chappa'ai, MALP and Puddle Jumper) lists everything it ships, with the full licence texts, in the
`THIRD-PARTY-NOTICES.md` of its own repository. Puddle Jumper's has both parts above: the WiX Toolset under "In Puddle Jumper's setup
program only", and Go under "Elevated launcher".
