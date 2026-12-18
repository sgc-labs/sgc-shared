// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Globalization;
using System.Text;

namespace Sgc.Core;

/// <summary>Logs failures from timers and handlers to errors.log, so they neither take the window down nor vanish.
/// Ports Write-ErrorLog, $script:LastError and $script:ErrorLogAt from Chappaai.ps1, so the .exe and the widget write the same file the same way.
/// Each failure goes to <see cref="LastError"/> (for a tooltip); each place, matched case-insensitively like a PowerShell hashtable, is logged at most once a minute.
/// Over 256 KB the log is renamed errors.log.old (replacing an older one) before the next line.
/// Lines are "yyyy-MM-dd HH:mm:ss place: message", local time, UTF-8, with a BOM only at the start of a new or empty file.
/// Nothing is masked: as in the widget, callers keep addresses out. Writing the log never throws.
/// Unlike the widget, no script line ("(line 123)") is added: a .exe exception has none.</summary>
public sealed class ErrorLog
{
    /// <summary>The size errors.log may pass before it is moved to errors.log.old: 256 KB.</summary>
    public const long SizeLimit = 256 * 1024;

    /// <summary>How long after logging a place the same place is logged again.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private readonly Func<DateTime> _now;
    private readonly Dictionary<string, DateTime> _loggedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private readonly Func<bool>? _keep;
    private string _lastError = "";

    /// <param name="appDir">Folder for errors.log (<see cref="DefaultAppDir"/> for the app), created on the first write.
    /// Must be a full path (such as C:\...); otherwise no file is written and failures go only to <see cref="LastError"/>,
    /// so the log never lands in the process's start folder.</param>
    /// <param name="now">Local time source; the system clock when left out.</param>
    /// <param name="keep">Checked before each write; while false, failures go only to <see cref="LastError"/>. Left out, the log is always written.</param>
    public ErrorLog(string appDir, Func<DateTime>? now = null, Func<bool>? keep = null)
    {
        ArgumentNullException.ThrowIfNull(appDir);
        AppDir = appDir;
        _now = now ?? (() => DateTime.Now);
        _keep = keep;
    }

    /// <summary>
    /// Ports $script:AppDir: the app's folder under %APPDATA%, named by the app (the library names none).
    /// Reads the APPDATA variable as the widget does, else Windows' Roaming folder. Empty when neither is a full path
    /// (e.g. no profile folder); the widget cannot log then either, and an <see cref="ErrorLog"/> on an empty folder writes no file.
    /// </summary>
    /// <param name="folderName">One plain folder name, never a path.</param>
    public static string AppDirFor(string folderName) =>
        AppDirFrom(Environment.GetEnvironmentVariable("APPDATA"),
                   Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), folderName);

    /// <summary>
    /// The app's folder <paramref name="folderName"/> under <paramref name="appData"/>, or under <paramref name="roaming"/> when
    /// that is empty; empty when the folder chosen is not a full path.
    /// </summary>
    internal static string AppDirFrom(string? appData, string? roaming, string folderName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderName);
        if (folderName is "." or ".." || folderName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || folderName.Trim() != folderName)
        {
            throw new ArgumentException("The folder name must be one plain folder name, not a path.", nameof(folderName));
        }
        string? folder = string.IsNullOrEmpty(appData) ? roaming : appData;
        return !string.IsNullOrEmpty(folder) && Path.IsPathFullyQualified(folder) ? Path.Combine(folder, folderName) : "";
    }

    /// <summary>The folder errors.log goes in; nothing is written unless it is a full path.</summary>
    public string AppDir { get; }

    public string FilePath => Path.Combine(AppDir, "errors.log");

    /// <summary>
    /// Ports $script:LastError: the latest failure as "HH:mm:ss place: message", kept even when
    /// it was not written to the log; empty until the first.
    /// </summary>
    public string LastError
    {
        get { lock (_gate) { return _lastError; } }
    }

    /// <summary>Logs <paramref name="error"/>'s message under <paramref name="where"/>.</summary>
    public void Write(string where, Exception error) => Write(where, error?.Message ?? "");

    /// <summary>Logs a plain <paramref name="message"/> under <paramref name="where"/>.</summary>
    public void Write(string where, string message)
    {
        try
        {
            lock (_gate)
            {
                where ??= "";
                DateTime now = _now();
                string msg = where + ": " + message;
                _lastError = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " " + msg;
                if (!Path.IsPathFullyQualified(AppDir)) { return; }       // never a file in the current folder
                if (_keep is not null && !_keep()) { return; }            // the privacy switch is off: memory only
                if (_loggedAt.TryGetValue(where, out DateTime at) && now - at < Interval) { return; }
                _loggedAt[where] = now;
                Directory.CreateDirectory(AppDir);
                string log = FilePath;
                var info = new FileInfo(log);
                if (info.Exists && info.Length > SizeLimit) { File.Move(log, log + ".old", overwrite: true); }
                // a mark only when the file starts empty, as Add-Content -Encoding UTF8 writes it
                File.AppendAllText(log, now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + msg + "\r\n",
                                   new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            }
        }
        catch (Exception)
        {
            // never fatal, as in the widget: a log that cannot be written is let go
        }
    }
}
