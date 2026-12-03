// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace Midway.Core.Tests;

/// <summary>An in-memory log file, so the support log can be tested without a disk.</summary>
internal sealed class MemoryStore(byte[]? start = null) : ISupportStore
{
    public byte[]? Bytes { get; set; } = start;

    public int Writes { get; private set; }

    public bool FailWrites { get; set; }

    public bool Disposed { get; private set; }

    public string Text => Bytes is null ? string.Empty : Encoding.Latin1.GetString(Bytes);

    public byte[]? Read() => Bytes;

    public void Write(byte[] bytes)
    {
        if (FailWrites) { throw new IOException("disk full C:\\Users\\<you>"); }
        Writes++;
        Bytes = bytes;
    }

    public void Dispose() => Disposed = true;
}
