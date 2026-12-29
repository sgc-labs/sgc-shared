# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# The code checkers and the Go they need, each pinned. Hash is the maker's own for the download; ProgramHash (SHA-256) is of one
# file of what was unpacked, and tells that this version is there.
@{
    'golangci-lint' = @{
        Version = '2.16.0'
        Url = 'https://github.com/golangci/golangci-lint/releases/download/v2.16.0/golangci-lint-2.16.0-windows-amd64.zip'
        Algorithm = 'SHA256'
        Hash = '56481aba18cd0c47d93598c85e369090375e83c0ee1da0b4e08f381d6cec8219'
        Program = 'golangci-lint-2.16.0-windows-amd64/golangci-lint.exe'
        ProgramHash = 'bb253754dba95383312641b3afae5cde1f9003a7d36e1a9cc4bb0f9a62033b2c'
    }
    'go' = @{
        Version = '1.27.5'
        Url = 'https://go.dev/dl/go1.27.5.windows-amd64.zip'
        Algorithm = 'SHA256'
        Hash = 'd32fac0b088b92c35df5c230fd5e8a71f3b68c5196c5c53dd349cbcb989e1847'
        Program = 'go/bin/go.exe'
        ProgramHash = 'cd2b16395b939317e74e2237612ebd7a95cca6d423427f71905fb26341cdb109'
    }
    'zizmor' = @{
        Version = '1.33.1'
        Url = 'https://github.com/zizmorcore/zizmor/releases/download/v1.33.1/zizmor-x86_64-pc-windows-msvc.zip'
        Algorithm = 'SHA256'
        Hash = 'f02ebeedf651da468b4de19d31f0609050af74e11be41dc46d82e355cf44f68b'
        Program = 'zizmor.exe'
        ProgramHash = '6c5bcf74e991144c9923fd61e599ebaab412b642d0f6ae6fa566233027b52ab6'
    }
    'PSScriptAnalyzer' = @{
        Version = '1.25.0'
        Url = 'https://www.powershellgallery.com/api/v2/package/PSScriptAnalyzer/1.25.0'
        Algorithm = 'SHA512'
        Hash = 'e7fb573262e604bab29914ae62921d24b97c2f88b519b41277b403ef6ce163f14b7d1b36dc73449a68e5ae5a8d9502891b10c264131fd1813adf29bf131c1663'
        Program = 'PSScriptAnalyzer.psd1'
        ProgramHash = '2b219f688bcdd67101040f845e530b22907d39bbf49089b4b5b2afaba7996791'
    }
    'InspectCode' = @{
        Version = '2026.3.2.1'
        Url = 'https://api.nuget.org/v3-flatcontainer/jetbrains.resharper.globaltools/2026.3.2.1/jetbrains.resharper.globaltools.2026.3.2.1.nupkg'
        Algorithm = 'SHA512'
        Hash = '7053a9cf34b6e1a242fdcde72babffe80b078571be9446a93441e1935f7f60c9661cf8ea66c470ab5c0e96513d8de151499e3f5ebc16b72632bd492b994ebfdc'
        Program = 'tools/net10.0/any/JetBrains.CommandLine.Products.dll'
        ProgramHash = '926c1cbaaa06792ea76713fe518d9f8d9f326f1511f97b2857835754611c5895'
    }
}
