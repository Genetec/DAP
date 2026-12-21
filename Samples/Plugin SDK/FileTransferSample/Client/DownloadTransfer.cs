// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using Genetec.Sdk.Workflows;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Genetec.Dap.CodeSamples.Client;

internal static class DownloadTransfer
{
    public static async Task ReceiveAsync(
        RequestManager requests, Guid roleId, string fileName,
        byte[] expectedChecksum, string destination, IProgress<int> progress,
        CancellationToken cancellationToken)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(destination));
        string temporary = Path.Combine(directory, Path.GetRandomFileName());

        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.None, Transfer.PartSize, FileOptions.Asynchronous);

        try
        {
            using (output)
            {
                await DownloadPartsAsync();

                byte[] checksum = await Task.Run(() => Transfer.ComputeChecksum(output), cancellationToken);

                if (!checksum.SequenceEqual(expectedChecksum))
                    throw new InvalidDataException("The downloaded file checksum does not match.");
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(destination))
                File.Replace(temporary, destination, null);
            else
                File.Move(temporary, destination);
        }
        finally
        {
            File.Delete(temporary);
        }

        async Task DownloadPartsAsync()
        {
            var request = new DownloadPartRequest { FileName = fileName };
            long? fileLength = null;

            do
            {
                cancellationToken.ThrowIfCancellationRequested();

                DownloadPart part = await requests.SendRequestAsync<DownloadPartRequest, DownloadPart>(
                    roleId, request);

                cancellationToken.ThrowIfCancellationRequested();

                ValidatePart(part, request.Offset, fileLength);
                fileLength ??= part.FileLength;

                byte[] bytes = part.Bytes;

                await output.WriteAsync(bytes, 0, bytes.Length, cancellationToken);

                Transfer.ReportProgress(progress, request.Offset, bytes.Length, part.FileLength);

                request.Offset += bytes.Length;
            } while (request.Offset < fileLength);
        }

        void ValidatePart(DownloadPart part, long offset, long? fileLength)
        {
            if (part == null || part.Checksum?.Length != Transfer.ChecksumLength || part.Bytes == null)
                throw new InvalidDataException("The role returned an invalid file part.");

            if (!part.Checksum.SequenceEqual(expectedChecksum))
                throw new InvalidDataException("The selected file has changed. Select the file again.");

            long length = part.FileLength;

            if ((fileLength.HasValue && length != fileLength.Value) ||
                length < offset || length > Transfer.MaxFileLength ||
                part.Bytes.Length != Math.Min(Transfer.PartSize, length - offset))
                throw new InvalidDataException("The role returned an invalid file range.");
        }
    }
}
