# Third-party notices

The shared library (Sgc.Core, Sgc.Shell) is free software under the GNU General Public License, version 3 or later: see [LICENSE](LICENSE).
It contains no third-party code, and no third-party package is shipped from it: its test projects use xunit, coverlet and the .NET test SDK, which are used to
build and test and are not shipped. The developer tools in `tools/claude` install two Python packages into a private environment on
the developer's PC when first run, and nothing of them is kept in this repository or shipped: `anthropic` 2.17.0 (Apache-2.0) and
`claude-agent-sdk` 0.2.190 (MIT; it brings its own copy of the Claude Code program, under Anthropic's own terms). The apps built on it (Chappa'ai, MALP and Puddle Jumper) list what they ship in their own repositories.
