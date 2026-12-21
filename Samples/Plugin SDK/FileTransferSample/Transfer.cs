// Copyright 2025 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using Genetec.Sdk;
using Genetec.Sdk.Workflows;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Security.Cryptography;

namespace Genetec.Dap.CodeSamples;

internal static class Transfer
{
    public const string FileListChanged = "File transfer sample: File list changed";
    public const int PartSize = 512 * 1024;
    public const long MaxFileLength = int.MaxValue;
    public const int MaxFileNameLength = 255;
    public const int ChecksumLength = 32;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³"
    };

    public static byte[] ComputeChecksum(Stream stream)
    {
        stream.Position = 0;

        using var sha256 = SHA256.Create();

        return sha256.ComputeHash(stream);
    }

    public static void ReportProgress(
        IProgress<int> progress, long offset, int bytesTransferred, long fileLength)
    {
        long totalTransferred = offset + bytesTransferred;

        if (totalTransferred >= fileLength)
            return;

        int previousPercent = (int)(offset * 100 / fileLength);
        int currentPercent = (int)(totalTransferred * 100 / fileLength);

        if (currentPercent > previousPercent)
            progress.Report(currentPercent);
    }

    public static void ValidateFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) ||
            fileName.Length > MaxFileNameLength ||
            fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            fileName.EndsWith(".", StringComparison.Ordinal) ||
            fileName.EndsWith(" ", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Invalid file name.");
        }

        // Windows reserves device names even when followed by an extension.
        string baseName = fileName.Split('.')[0].TrimEnd(' ');

        if (ReservedNames.Contains(baseName))
            throw new InvalidDataException("The file name is reserved by Windows.");
    }
}

[DataContract]
public sealed class UploadOffer : IActionRequestWithPrivileges
{
    [DataMember] public Guid TransferId { get; set; }
    [DataMember] public string FileName { get; set; }
    [DataMember] public long FileLength { get; set; }
    [DataMember] public byte[] Checksum { get; set; }

    public void EvaluateActionSecurity(RequestManagerPrivilegeContext context)
    {
        foreach (Guid roleId in context.RequestContext.DestinationEntities)
            context.AddRequiredPrivilege(roleId, SdkPrivilege.EditRoleProperties);
    }
}

[DataContract]
public sealed class UploadPartRequest
{
    [DataMember] public Guid TransferId { get; set; }
    [DataMember] public long Offset { get; set; }
}

[DataContract]
public sealed class UploadCompleted
{
    [DataMember] public Guid TransferId { get; set; }
    [DataMember] public bool Succeeded { get; set; }
}

[DataContract]
public sealed class VoidResponse
{
}

[DataContract]
public sealed class DeleteFileRequest : IActionRequestWithPrivileges
{
    [DataMember] public string FileName { get; set; }
    [DataMember] public byte[] Checksum { get; set; }

    public void EvaluateActionSecurity(RequestManagerPrivilegeContext context)
    {
        foreach (Guid roleId in context.RequestContext.DestinationEntities)
            context.AddRequiredPrivilege(roleId, SdkPrivilege.EditRoleProperties);
    }
}

internal static class FileListReport
{
    internal static readonly Guid Id = new Guid("e033b30b-6349-48d5-ae1a-c6ebd1aaf15c");
}

[DataContract]
public sealed class DownloadPartRequest : IActionRequestWithPrivileges
{
    [DataMember] public string FileName { get; set; }
    [DataMember] public long Offset { get; set; }

    public void EvaluateActionSecurity(RequestManagerPrivilegeContext context)
    {
        foreach (Guid roleId in context.RequestContext.DestinationEntities)
            context.AddRequiredPrivilege(roleId, SdkPrivilege.ViewRoleProperties);
    }
}

[DataContract]
public sealed class DownloadPart
{
    [DataMember] public long FileLength { get; set; }
    [DataMember] public byte[] Checksum { get; set; }
    [DataMember] public byte[] Bytes { get; set; }
}
