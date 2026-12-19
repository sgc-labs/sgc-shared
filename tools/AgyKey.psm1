# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
Starting agy (the Antigravity CLI) for the audit runner, with a Gemini API key for that one process only, or with no key at all.
Loads in Windows PowerShell 5.1 and PowerShell 7.

- Get-AgyApiKey reads a generic credential from Windows Credential Manager (CredReadW, CRED_TYPE_GENERIC, freed with CredFree).
  The credential's blob is the key as UTF-16 text, as cmdkey and the Credential Manager window store a generic password.
- Invoke-AgyProcess starts agy with UseShellExecute off and its own copy of this process's environment: with -ApiKey it adds
  GEMINI_API_KEY to that copy, without it removes GEMINI_API_KEY from it. This process's own environment, the user's and the
  machine's are never changed, and the key is never on the command line. agy reads the key only from that variable, and only
  when its settings say modelProvider "gemini" (antigravity.google/docs/cli/install); the runner sets that per run with
  agy's --settings, which is never saved.
- Output is read as UTF-8 (agy is a Go program), stdout first, then stderr, and every copy of the key is replaced before
  anything is returned.
#>
Set-StrictMode -Version 3

if (-not ('SgcAgyCredential' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class SgcAgyCredential
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CREDENTIAL
    {
        public uint Flags; public uint Type; public IntPtr TargetName; public IntPtr Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize; public IntPtr CredentialBlob; public uint Persist;
        public uint AttributeCount; public IntPtr Attributes; public IntPtr TargetAlias; public IntPtr UserName;
    }
    const uint CRED_TYPE_GENERIC = 1;
    const int ERROR_NOT_FOUND = 1168;
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);
    [DllImport("advapi32.dll")]
    static extern void CredFree(IntPtr buffer);

    // the key, or null when there is no generic credential with that target
    public static string Read(string target)
    {
        IntPtr p;
        if (!CredRead(target, CRED_TYPE_GENERIC, 0, out p))
        {
            int e = Marshal.GetLastWin32Error();
            if (e == ERROR_NOT_FOUND) return null;
            throw new System.ComponentModel.Win32Exception(e);
        }
        try
        {
            CREDENTIAL c = (CREDENTIAL)Marshal.PtrToStructure(p, typeof(CREDENTIAL));
            if (c.CredentialBlobSize == 0 || c.CredentialBlob == IntPtr.Zero) return null;
            byte[] b = new byte[c.CredentialBlobSize];
            Marshal.Copy(c.CredentialBlob, b, 0, b.Length);
            string s = Encoding.Unicode.GetString(b).Trim();
            Array.Clear(b, 0, b.Length);
            return s.Length == 0 ? null : s;
        }
        finally { CredFree(p); }
    }
}
'@
}

# The Gemini API key stored under this target in Windows Credential Manager (a generic credential of this user), or $null.
function Get-AgyApiKey {
    [CmdletBinding()]
    param([string]$Target = 'SGC-Gemini-API-Key')
    [SgcAgyCredential]::Read($Target)
}

# One argument quoted as CommandLineToArgvW and the C runtime read it back: Windows PowerShell 5.1 (.NET Framework) has only
# ProcessStartInfo.Arguments, one string, where PowerShell 7 has ArgumentList.
function ConvertTo-AgyCommandLineArgument([string]$Value) {
    if ($Value.Length -gt 0 -and $Value -notmatch '[\s"]') { return $Value }
    $sb = New-Object Text.StringBuilder
    [void]$sb.Append('"')
    $slashes = 0
    foreach ($c in $Value.ToCharArray()) {
        if ($c -eq [char]92) { $slashes++; continue }
        if ($c -eq '"') { [void]$sb.Append([char]92, $slashes * 2 + 1); [void]$sb.Append('"') }
        else { if ($slashes) { [void]$sb.Append([char]92, $slashes) }; [void]$sb.Append($c) }
        $slashes = 0
    }
    if ($slashes) { [void]$sb.Append([char]92, $slashes * 2) }
    [void]$sb.Append('"')
    $sb.ToString()
}

# Starts agy (an .exe, or a .ps1 stand-in run by this same PowerShell) in a folder and waits for it. Returns the output lines,
# with every copy of the key replaced, and the exit code.
function Invoke-AgyProcess {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$FilePath,
        [string[]]$ArgumentList = @(),
        [Parameter(Mandatory)][string]$WorkingDirectory,
        [string]$ApiKey
    )
    $file = $FilePath
    $all = @($ArgumentList)
    if ([IO.Path]::GetExtension($FilePath) -eq '.ps1') {
        $file = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
        $all = @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $FilePath) + $all
    }
    $psi = New-Object Diagnostics.ProcessStartInfo
    $psi.FileName = $file
    $psi.WorkingDirectory = $WorkingDirectory
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = New-Object Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object Text.UTF8Encoding($false)
    if ($psi.PSObject.Properties.Name -contains 'ArgumentList') { foreach ($a in $all) { $psi.ArgumentList.Add([string]$a) } }
    else { $psi.Arguments = (@($all | ForEach-Object { ConvertTo-AgyCommandLineArgument ([string]$_) }) -join ' ') }
    # the child's own copy of this process's environment (Environment in .NET Core and .NET Framework 4.6 and later)
    # (assigned inside the if, not from it: the output of an if would be enumerated into an array of its entries)
    if ($psi.PSObject.Properties.Name -contains 'Environment') { $envBlock = $psi.Environment } else { $envBlock = $psi.EnvironmentVariables }
    [void]$envBlock.Remove('GEMINI_API_KEY')
    if ($ApiKey) { $envBlock['GEMINI_API_KEY'] = $ApiKey }

    $p = New-Object Diagnostics.Process
    $p.StartInfo = $psi
    try {
        [void]$p.Start()
        $stdout = $p.StandardOutput.ReadToEndAsync()
        $stderr = $p.StandardError.ReadToEndAsync()
        $p.WaitForExit()
        $text = $stdout.Result.TrimEnd() + "`n" + $stderr.Result.TrimEnd()
        if ($ApiKey) { $text = $text.Replace($ApiKey, '[the API key, removed]') }
        [pscustomobject]@{
            Output   = @($text.Trim() -split '\r?\n')
            ExitCode = $p.ExitCode
        }
    } finally {
        if ($ApiKey) { [void]$envBlock.Remove('GEMINI_API_KEY') }
        $p.Dispose()
    }
}

Export-ModuleMember -Function Get-AgyApiKey, ConvertTo-AgyCommandLineArgument, Invoke-AgyProcess
