// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using System;
using System.Linq;

namespace Genetec.Dap.CodeSamples.Client;

public sealed class ServerFile(string fileName, long fileLength, byte[] checksum)
    : IEquatable<ServerFile>
{
    public string FileName { get; } = fileName;
    public long FileLength { get; } = fileLength;
    public byte[] Checksum { get; } = checksum;

    public string DisplaySize => FileLength switch
    {
        < 1024 => $"{FileLength} B",
        < 1024 * 1024 => $"{FileLength / 1024d:N1} KB",
        < 1024 * 1024 * 1024 => $"{FileLength / (1024d * 1024):N1} MB",
        _ => $"{FileLength / (1024d * 1024 * 1024):N1} GB"
    };

    public bool Equals(ServerFile other) =>
        other is not null &&
        FileName == other.FileName &&
        Checksum.SequenceEqual(other.Checksum);

    public override bool Equals(object obj) =>
        Equals(obj as ServerFile);

    public override int GetHashCode() =>
        FileName.GetHashCode();
}
