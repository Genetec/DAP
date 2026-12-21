// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using Genetec.Sdk;
using Genetec.Sdk.Queries;
using Genetec.Sdk.Workflows;
using Genetec.Sdk.Workspace;
using Genetec.Sdk.Workspace.Services;
using System;
using System.Collections.Concurrent;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Role = Genetec.Sdk.Entities.Role;

namespace Genetec.Dap.CodeSamples.Client;

internal sealed class FileTransferService : IFileTransferService, IDisposable
{
    private readonly ConcurrentDictionary<Guid, UploadTransfer> m_uploads = new();
    private Workspace m_workspace;
    private IBackgroundProcessNotificationService m_notifications;
    private bool m_disposed;

    public void Initialize(Workspace workspace)
    {
        m_workspace = workspace;
        m_notifications = workspace.Services.Get<IBackgroundProcessNotificationService>();

        var requests = workspace.Sdk.RequestManager;
        requests.AddAsyncRequestHandler<UploadPartRequest, byte[]>(ReadPartAsync);

        try
        {
            requests.AddAsyncRequestHandler<UploadCompleted, VoidResponse>(OnUploadCompleted);
        }
        catch
        {
            requests.RemoveAsyncRequestHandler<UploadPartRequest, byte[]>(ReadPartAsync);
            throw;
        }

        workspace.Sdk.LoggedOff += OnLoggedOff;
    }

    public void Dispose()
    {
        if (m_disposed)
            return;

        m_disposed = true;
        m_workspace.Sdk.LoggedOff -= OnLoggedOff;
        CancelUploads();

        var requests = m_workspace.Sdk.RequestManager;
        requests.RemoveAsyncRequestHandler<UploadCompleted, VoidResponse>(OnUploadCompleted);
        requests.RemoveAsyncRequestHandler<UploadPartRequest, byte[]>(ReadPartAsync);
    }

    public async Task<bool> UploadAsync(
        Guid roleId,
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        if (m_disposed)
            throw new ObjectDisposedException(nameof(FileTransferService));

        cancellationToken.ThrowIfCancellationRequested();

        string fileName = Path.GetFileName(sourcePath);
        Guid processId = m_notifications.AddProcess($"Upload {fileName}");
        UploadTransfer upload = null;

        try
        {
            var role = m_workspace.Sdk.GetEntity<Role>(roleId)
                ?? throw new InvalidOperationException("Could not retrieve the plugin role.");

            var progress = new Progress<int>(percent => m_notifications.UpdateProgress(processId, percent));
            upload = new UploadTransfer(role, progress);
            m_uploads[upload.TransferId] = upload;

            using var registration = cancellationToken.Register(upload.Cancel);
            bool uploaded = await upload.SendAsync(m_workspace.Sdk, sourcePath);

            m_notifications.EndProcess(processId, BackgroundProcessResult.Success);

            return uploaded;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            m_notifications.EndProcess(processId, BackgroundProcessResult.Warning);
            throw;
        }
        catch
        {
            m_notifications.EndProcess(processId, BackgroundProcessResult.Error);
            throw;
        }
        finally
        {
            if (upload != null)
                m_uploads.TryRemove(upload.TransferId, out _);
        }
    }

    private Task<byte[]> ReadPartAsync(UploadPartRequest request, RequestManagerContext caller)
    {
        var upload = GetUpload(request?.TransferId, caller.SourceApplication);
        return Task.FromResult(upload.ReadPart(request.Offset));
    }

    private Task<VoidResponse> OnUploadCompleted(UploadCompleted result, RequestManagerContext caller)
    {
        var upload = GetUpload(result?.TransferId, caller.SourceApplication);
        upload.Complete(result);

        return Task.FromResult(new VoidResponse());
    }

    private UploadTransfer GetUpload(Guid? transferId, Guid sourceApplication)
    {
        if (transferId == null || !m_uploads.TryGetValue(transferId.Value, out var upload))
            throw new UnauthorizedAccessException("Unknown file transfer.");

        if (upload.RoleApplicationId != sourceApplication)
            throw new UnauthorizedAccessException("Unknown file transfer.");

        return upload;
    }

    private void OnLoggedOff(object sender, LoggedOffEventArgs args) => CancelUploads();

    private void CancelUploads()
    {
        foreach (var upload in m_uploads.Values)
            upload.Cancel();
    }

    public async Task DownloadAsync(
        Guid roleId,
        ServerFile file,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Guid processId = m_notifications.AddProcess($"Download {file.FileName}");

        try
        {
            var progress = new Progress<int>(percent => m_notifications.UpdateProgress(processId, percent));

            await DownloadTransfer.ReceiveAsync(
                m_workspace.Sdk.RequestManager, roleId, file.FileName, file.Checksum,
                destinationPath, progress, cancellationToken);

            m_notifications.EndProcess(processId, BackgroundProcessResult.Success);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            m_notifications.EndProcess(processId, BackgroundProcessResult.Warning);
            throw;
        }
        catch
        {
            m_notifications.EndProcess(processId, BackgroundProcessResult.Error);
            throw;
        }
    }

    public async Task<bool> DeleteAsync(Guid roleId, ServerFile file)
    {
        var request = new DeleteFileRequest
        {
            FileName = file.FileName,
            Checksum = file.Checksum
        };

        Guid processId = m_notifications.AddProcess($"Delete {file.FileName}");

        try
        {
            bool deleted = await m_workspace.Sdk.RequestManager
                .SendRequestAsync<DeleteFileRequest, bool>(roleId, request);

            m_notifications.EndProcess(processId,
                deleted ? BackgroundProcessResult.Success : BackgroundProcessResult.Error);

            return deleted;
        }
        catch
        {
            m_notifications.EndProcess(processId, BackgroundProcessResult.Error);
            throw;
        }
    }

    public async Task<ServerFile[]> GetFilesAsync(Guid roleId)
    {
        var query = (CustomQuery)m_workspace.Sdk.ReportManager.CreateReportQuery(ReportType.Custom);
        query.CustomReportId = FileListReport.Id;
        query.QueryEntities.Add(roleId);

        var report = await m_workspace.Sdk.ReportManager.QueryAsync(query, CancellationToken.None);

        var completion = report.CompletionResult;
        var failure = completion.SubResults?.FirstOrDefault(result =>
            !result.IsSuccessful || result.Error != ReportError.None);

        if (!completion.IsSuccessful || completion.Error != ReportError.None || failure != null)
        {
            ReportError error = failure?.Error ?? completion.Error;
            throw new IOException(GetErrorMessage(error));
        }

        var batch = report.Results.SingleOrDefault();

        if (batch == null)
            return Array.Empty<ServerFile>();

        if (batch.QueryResultSource != roleId)
            throw new InvalidDataException("Unexpected file list contributor.");

        return batch.ResultContainer.DataSet.Tables[0].Rows.Cast<DataRow>()
            .Select(row => new ServerFile((string)row["FileName"], (long)row["FileLength"], (byte[])row["Checksum"]))
            .ToArray();

        static string GetErrorMessage(ReportError error) => error switch
        {
            ReportError.InsufficientPrivileges => "You do not have permission to list files on this role.",
            ReportError.SystemNotRunning => "The plugin role is offline.",
            ReportError.TimeoutExpired => "The file list query timed out.",
            _ => "Could not load the file list."
        };
    }
}
