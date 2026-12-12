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

/// <summary>
/// errors.log: where failures inside timers and handlers go, so they never take the window down
/// but do not vanish either. Ports Write-ErrorLog and its $script:LastError and
/// $script:ErrorLogAt from Chappaai.ps1, so the .exe and the widget write the same file the same way.
/// <para>
/// Each failure is kept in <see cref="LastError"/> (for a tooltip), and written to errors.log in
/// the app folder at most once a minute for each place it happens; places are matched without
/// regard to case, as a PowerShell hashtable matches them. A log over 256 KB is renamed
/// errors.log.old (replacing an older one) before the next line goes in. Lines are
/// "yyyy-MM-dd HH:mm:ss place: message", local time, in UTF-8, with a byte order mark only at the
/// start of a new or empty file. Nothing is masked here: as in the widget, callers keep addresses
/// out of what they pass. Writing the log never throws.
/// </para>
/// <para>
/// One difference: the widget adds the script line ("(line 123)") to an error record. An
/// exception in the .exe has no script line, so only its message is written.
/// </para>
/// </summary>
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

    /// <param name="appDir">The app folder errors.log goes in (<see cref="DefaultAppDir"/> for the app);
    /// made when the first line is written. Only a full path (such as C:\...) is written to: with an
    /// empty or relative one, failures are still kept in <see cref="LastError"/> but no file is
    /// written, so the log never lands in whatever folder the process happens to start in.</param>
    /// <param name="now">The local time; the system clock when left out.</param>
    /// <param name="keep">Asked before each line is written (issue sgc-labs/Chappaai#163): while it answers false nothing goes to the file, and the failure is
    /// kept in <see cref="LastError"/> only. Left out, the log is always kept.</param>
    public ErrorLog(string appDir, Func<DateTime>? now = null, Func<bool>? keep = null)
    {
        ArgumentNullException.ThrowIfNull(appDir);
        AppDir = appDir;
        _now = now ?? (() => DateTime.Now);
        _keep = keep;
    }

    /// <summary>
    /// Ports $script:AppDir: the app's own folder under %APPDATA%, by the name the app gives (sgc-labs/sgc-shared#86: the library names no app). Read from the
    /// APPDATA variable as the widget reads it; Windows' own Roaming folder if the variable is not set. Empty when neither gives a full path (an account with no
    /// profile folder, say), where the widget cannot write the log either; an <see cref="ErrorLog"/> on an empty folder writes no file.
    /// </summary>
    /// <param name="folderName">The app's folder under %APPDATA%: one plain folder name, never a path.</param>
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

    /// <summary>Full path of errors.log.</summary>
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
                if (_keep is not null && !_keep()) { return; }            // the privacy switch is off (sgc-labs/Chappaai#163): memory only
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
