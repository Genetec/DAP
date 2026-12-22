// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using Genetec.Sdk.Workspace.Services;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Genetec.Dap.CodeSamples.Client;

public interface IFileTransferService : IService
{
    Task<bool> UploadAsync(
        Guid roleId,
        string sourcePath,
        CancellationToken cancellationToken = default);

    Task DownloadAsync(
        Guid roleId,
        ServerFile file,
        string destinationPath,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid roleId, ServerFile file);

    Task<ServerFile[]> GetFilesAsync(Guid roleId);
}
