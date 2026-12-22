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
using System.Text.Json;

namespace Sgc.Core;

/// <summary>
/// An app's settings, kept as a flat JSON object (settings.json). Each app declares its own keys
/// and defaults. Keys ignore case, as in a PowerShell hashtable. Undeclared keys in the file are
/// not loaded and are dropped at the next save. Ports $script:Cfg, ConvertTo-CfgValue,
/// Read-CfgFile, Load-Cfg, Sync-FileOnlyKeys and Save-Cfg from Chappaai.ps1.
/// </summary>
public sealed class SettingsStore
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object?> _defaults = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _order = [];
    private readonly string[] _fileOnlyKeys;
    private readonly Action<string, Exception>? _logError;
    private string? _loadProblem;   // why the last Load failed: the settings held now are not the ones in the file

    /// <param name="path">Full path of the settings file.</param>
    /// <param name="defaults">Each setting's name and default. The default's type (bool, double, int or string) is the setting's type.</param>
    /// <param name="fileOnlyKeys">Settings with no control in the app: they are only ever changed by editing the file, so what is on disk wins at each save.</param>
    /// <param name="logError">Told where and why when a save fails ('saving settings'); a failed save is never fatal and never silent.</param>
    public SettingsStore(string path, IEnumerable<KeyValuePair<string, object>> defaults, IEnumerable<string>? fileOnlyKeys = null, Action<string, Exception>? logError = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(defaults);
        Path = path;
        foreach (KeyValuePair<string, object> kv in defaults) { this[kv.Key] = kv.Value; _defaults[kv.Key] = kv.Value; }
        // only declared settings are read from the file, file-only ones included
        _fileOnlyKeys = fileOnlyKeys?.Where(_defaults.ContainsKey).ToArray() ?? [];
        _logError = logError;
    }

    /// <summary>Full path of the settings file.</summary>
    public string Path { get; }

    /// <summary>
    /// Ports $script:CfgUnreadable: '' normally; what is wrong when the file exists but will not
    /// parse. While it is set, <see cref="Save"/> never overwrites the file.
    /// </summary>
    public string Unreadable { get; private set; } = "";

    /// <summary>The settings' names, in the order declared.</summary>
    public IReadOnlyList<string> Keys => _order;

    /// <summary>A setting's value; null when there is no such setting.</summary>
    public object? this[string key]
    {
        get => _values.TryGetValue(key, out object? v) ? v : null;
        set
        {
            if (!_values.ContainsKey(key)) { _order.Add(key); }
            _values[key] = value;
        }
    }

    /// <summary>
    /// A setting as the type asked for, or the fallback when it holds something else (a port
    /// setting that would not parse is kept as its text, for validation to report).
    /// </summary>
    public T Get<T>(string key, T fallback) => this[key] is T v ? v : fallback;

    /// <summary>
    /// Ports ConvertTo-CfgValue: a value from the file as the type of the setting it is for, so
    /// "false" for a bool stays false. A bool that will not parse keeps the present value; so does
    /// a double. An int that will not parse, or is out of range, is kept as its text so validation
    /// can report it. Anything else becomes text.
    /// </summary>
    public static object? ConvertValue(object? present, JsonElement value) => ConvertValue(present, present, value);

    /// <summary>
    /// The same, with the setting's type taken from <paramref name="typeOf"/> (its default), so a
    /// number setting that once held text reads a corrected number as a number again; a value that
    /// will not parse keeps <paramref name="keep"/>. NaN and infinities are refused: they are not
    /// JSON, so a file holding one could never be read back.
    /// </summary>
    internal static object? ConvertValue(object? typeOf, object? keep, JsonElement value)
    {
        string text = PsJson.ToPsString(value);
        if (typeOf is bool)
        {
            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) { return value.GetBoolean(); }
            return bool.TryParse(text, out bool b) ? b : keep;
        }
        if (typeOf is double or int)
        {
            if (FrameworkNumber.TryParseDouble(text, NumberStyles.Float, out double d) && double.IsFinite(d))
            {
                if (typeOf is int)
                {
                    if (d < int.MinValue || d > int.MaxValue) { return text; }
                    return Convert.ToInt32(d);   // rounds halves to even, as PowerShell's [int]
                }
                return d;
            }
            return typeOf is int ? text : keep;
        }
        return text;
    }

    /// <summary>
    /// Ports Load-Cfg: reads every declared setting that the file has (and is not null there).
    /// No file: the values stay as they are. A file that will not parse: the values stay, and
    /// <see cref="Unreadable"/> says why.
    /// </summary>
    public void Load()
    {
        try
        {
            bool there = File.Exists(Path);
            ReadInto(_order.ToArray());
            if (there) { _loadProblem = null; }   // a file that is away for a moment has not been read
        }
        catch (Exception ex)
        {
            Unreadable = _loadProblem = FileName + " could not be read (" + ex.Message + "). " +
                         "Using defaults and leaving the file untouched. In paths, write each \\ as \\\\.";
        }
    }

    /// <summary>
    /// Ports Sync-FileOnlyKeys: picks up edits made to the file-only settings while the app runs,
    /// so a save does not put the old values back. After a <see cref="Load"/> that failed, a file that is still there waits for the next
    /// <see cref="Load"/>, even when it has been repaired since: the other settings in it are not known here, and a save would replace them.
    /// </summary>
    public void SyncFileOnlyKeys()
    {
        if (_loadProblem is not null && File.Exists(Path)) { Unreadable = _loadProblem; return; }
        try
        {
            ReadInto(_fileOnlyKeys);
        }
        catch (Exception ex)
        {
            Unreadable = FileName + " could not be read (" + ex.Message + "). " +
                         "The file is left untouched. In paths, write each \\ as \\\\.";
        }
    }

    /// <summary>
    /// Ports Save-Cfg: writes all settings to a .tmp file and swaps it in, so a crash cannot leave half a file.
    /// Never overwrites a file that will not parse, since the user may be mid-edit, nor one that the last <see cref="Load"/> could not read. Returns true when written.
    /// </summary>
    public bool Save()
    {
        try
        {
            string? dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
            SyncFileOnlyKeys();
            if (Unreadable.Length > 0) { return false; }
            string tmp = Path + ".tmp";
            File.WriteAllText(tmp, ToJson() + "\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            if (_loadProblem is null && File.Exists(Path)) { File.Replace(tmp, Path, null); }
            else { File.Move(tmp, Path); }   // fails when a file has come back since the look above
            _loadProblem = null;   // the file now holds these settings
            return true;
        }
        catch (Exception ex)
        {
            _logError?.Invoke("saving settings", ex);
            return false;
        }
    }

    /// <summary>
    /// The settings as the file's text: one flat object, laid out as Windows PowerShell 5.1's
    /// ConvertTo-Json lays it out.
    /// </summary>
    public string ToJson()
    {
        var sb = new StringBuilder("{\r\n");
        for (int i = 0; i < _order.Count; i++)
        {
            sb.Append("    \"");
            AppendEscaped(sb, _order[i]);
            sb.Append("\":  ");
            AppendValue(sb, _values[_order[i]]);
            sb.Append(i < _order.Count - 1 ? ",\r\n" : "\r\n");
        }
        if (_order.Count == 0) { sb.Append("\r\n"); }
        return sb.Append('}').ToString();
    }

    private string FileName => System.IO.Path.GetFileName(Path);

    /// <summary>Ports Read-CfgFile: null when there is no file (or nothing in it); throws when it will not parse.</summary>
    private JsonDocument? ReadFile()
    {
        if (!File.Exists(Path)) { return null; }
        return PsJson.Parse(File.ReadAllText(Path, Encoding.UTF8));
    }

    private void ReadInto(string[] keys)
    {
        using JsonDocument? raw = ReadFile();
        Unreadable = "";
        if (raw is null) { return; }
        Dictionary<string, JsonElement> props = PsJson.Properties(raw.RootElement);
        foreach (string k in keys)
        {
            if (props.TryGetValue(k, out JsonElement v) && v.ValueKind != JsonValueKind.Null)
            {
                // the type comes from the default, not the value held now (which may be the text of
                // a port that would not parse); the PowerShell took it from the value held now
                this[k] = ConvertValue(_defaults.TryGetValue(k, out object? d) ? d : this[k], this[k], v);
            }
        }
    }

    private static void AppendValue(StringBuilder sb, object? value)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        switch (value)
        {
            case null: sb.Append("null"); break;
            case bool b: sb.Append(b ? "true" : "false"); break;
            // NaN and infinities are not JSON: written as null, which reads back as the default,
            // so the file never becomes one that cannot be read
            case double d: sb.Append(double.IsFinite(d) ? d.ToString("R", inv) : "null"); break;
            case float f: sb.Append(float.IsFinite(f) ? f.ToString("R", inv) : "null"); break;
            case sbyte or byte or short or ushort or int or uint or long or ulong or decimal:
                sb.Append(((IFormattable)value).ToString(null, inv));
                break;
            default:
                sb.Append('"');
                AppendEscaped(sb, value as string ?? Convert.ToString(value, inv) ?? "");
                sb.Append('"');
                break;
        }
    }

    // the escapes Windows PowerShell 5.1 writes: the usual ones, and < > & ' as \u00xx
    private static void AppendEscaped(StringBuilder sb, string s)
    {
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < ' ' || c is '<' or '>' or '&' or '\'' or '\u0085' || c == (char)0x2028 || c == (char)0x2029)
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else { sb.Append(c); }
                    break;
            }
        }
    }
}
