// Copyright 2025 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using Genetec.Sdk;
using Genetec.Sdk.Entities;
using Genetec.Sdk.Entities.CustomEvents;
using Genetec.Sdk.Events;
using Genetec.Sdk.EventsArgs;
using Genetec.Sdk.Plugin;
using Genetec.Sdk.Plugin.Interfaces;
using Genetec.Sdk.Queries;
using Genetec.Sdk.Workflows;
using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Genetec.Dap.CodeSamples.Server;

[PluginProperty(typeof(SamplePluginDescriptor))]
public sealed class SamplePlugin : Plugin, IPluginDatabaseSupport
{
    private readonly FileDatabase m_database = new();
    private readonly CancellationTokenSource m_stopping = new();
    private int m_fileListChangedId;

    public DatabaseManager DatabaseManager => m_database;

    public override List<ReportQueryType> SupportedQueries => new() { ReportQueryType.Custom };
    public override List<Guid> SupportedCustomReports => new() { FileListReport.Id };

    protected override void OnPluginLoaded()
    {
        m_fileListChangedId = GetOrCreateFileListEvent();

        Engine.RequestManager.AddAsyncRequestHandler<UploadOffer, bool>(UploadAsync);
        Engine.RequestManager.AddAsyncRequestHandler<DownloadPartRequest, DownloadPart>(ReadPartAsync);
        Engine.RequestManager.AddAsyncRequestHandler<DeleteFileRequest, bool>(DeleteAsync);
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing)
            return;

        m_stopping.Cancel();

        if (Engine != null)
        {
            Engine.RequestManager.RemoveAsyncRequestHandler<UploadOffer, bool>(UploadAsync);
            Engine.RequestManager.RemoveAsyncRequestHandler<DownloadPartRequest, DownloadPart>(ReadPartAsync);
            Engine.RequestManager.RemoveAsyncRequestHandler<DeleteFileRequest, bool>(DeleteAsync);
        }

        m_stopping.Dispose();
    }

    private int GetOrCreateFileListEvent()
    {
        var configuration = Engine.GetEntity<SystemConfiguration>(SystemConfiguration.SystemConfigurationGuid);
        var service = configuration.CustomEventService;
        var existing = service.CustomEvents.FirstOrDefault(e => e.Name == Transfer.FileListChanged);

        if (existing == null)
        {
            try
            {
                var definition = service.CreateCustomEventBuilder()
                    .SetName(Transfer.FileListChanged)
                    .SetEntityType(EntityType.Role)
                    .Build();

                return service.Add(definition).Id;
            }
            catch (ArgumentException) when (service.CustomEvents.Any(e => e.Name == Transfer.FileListChanged))
            {
                // Another instance registered the definition during startup.
            }

            existing = service.GetCustomEvent(Transfer.FileListChanged);
        }

        if (existing.SourceEntityType != EntityType.Role)
            throw new InvalidOperationException("The file list event must use a role as its source.");

        return existing.Id;
    }

    private void TryNotifyFileListChanged()
    {
        try
        {
            var occurrence = (CustomEventInstance)Engine.ActionManager.BuildEvent(EventType.CustomEvent, PluginGuid);
            occurrence.Id = new CustomEventId(m_fileListChangedId);

            Engine.ActionManager.RaiseEvent(occurrence);
        }
        catch (Exception)
        {
            // A notification failure must not change the result of a committed operation.
        }
    }

    private async Task<bool> DeleteAsync(DeleteFileRequest request, RequestManagerContext caller)
    {
        if (request == null || request.Checksum?.Length != Transfer.ChecksumLength)
            throw new InvalidDataException("Invalid delete request.");

        Transfer.ValidateFileName(request.FileName);

        bool deleted;

        try
        {
            deleted = await m_database.DeleteAsync(request, caller.RequestCancellationToken).ConfigureAwait(false);
        }
        catch (SqlException ex)
        {
            throw new IOException("The plugin could not confirm the deletion.", ex);
        }

        if (deleted)
            TryNotifyFileListChanged();

        return deleted;
    }

    private static void ValidateOffer(UploadOffer offer)
    {
        if (offer == null ||
            offer.TransferId == Guid.Empty ||
            offer.FileLength < 0 ||
            offer.FileLength > Transfer.MaxFileLength ||
            offer.Checksum?.Length != Transfer.ChecksumLength)
        {
            throw new InvalidDataException("Invalid upload offer.");
        }

        Transfer.ValidateFileName(offer.FileName);
    }

    private async Task<bool> UploadAsync(UploadOffer offer, RequestManagerContext caller)
    {
        ValidateOffer(offer);

        CancellationToken token = caller.RequestCancellationToken;
        CancellationToken stopping = m_stopping.Token;
        token.ThrowIfCancellationRequested();

        try
        {
            if (await m_database.HasMatchingChecksumAsync(offer.FileName, offer.Checksum, token).ConfigureAwait(false))
                return false;
        }
        catch (SqlException ex)
        {
            throw new IOException("The plugin could not check the stored file.", ex);
        }

        token.ThrowIfCancellationRequested();
        stopping.ThrowIfCancellationRequested();

        // The offer's cancellation token belongs to the request, not the accepted transfer.
        Guid clientId = caller.SourceApplication;
        _ = Task.Run(() => ReceiveUploadAsync(offer, clientId, stopping), stopping);
        return true;
    }

    private async Task ReceiveUploadAsync(UploadOffer offer, Guid clientId, CancellationToken token)
    {
        var result = new UploadCompleted { TransferId = offer.TransferId };

        try
        {
            string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, Transfer.PartSize, FileOptions.DeleteOnClose | FileOptions.Asynchronous);

            await RequestFilePartsAsync(file).ConfigureAwait(false);

            token.ThrowIfCancellationRequested();
            byte[] checksum = Transfer.ComputeChecksum(file);
            token.ThrowIfCancellationRequested();

            if (!checksum.SequenceEqual(offer.Checksum))
                throw new InvalidDataException("The uploaded file checksum does not match.");

            file.Position = 0;
            await m_database.SaveAsync(offer.FileName, offer.Checksum, file, token).ConfigureAwait(false);
            result.Succeeded = true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception)
        {
            result.Succeeded = false;
        }

        if (token.IsCancellationRequested)
            return;

        if (result.Succeeded)
            TryNotifyFileListChanged();

        try
        {
            await Engine.RequestManager.SendRequestAsync<UploadCompleted, VoidResponse>(
                clientId, result).ConfigureAwait(false);
        }
        catch (SdkException)
        {
            // Failure to deliver the result cannot undo a committed upload.
        }

        async Task RequestFilePartsAsync(FileStream destination)
        {
            var request = new UploadPartRequest { TransferId = offer.TransferId };

            while (request.Offset < offer.FileLength)
            {
                token.ThrowIfCancellationRequested();

                byte[] bytes = await Engine.RequestManager.SendRequestAsync<UploadPartRequest, byte[]>(
                    clientId, request).ConfigureAwait(false);

                if (bytes?.Length != Math.Min(Transfer.PartSize, offer.FileLength - request.Offset))
                    throw new InvalidDataException("Invalid upload part.");

                await destination.WriteAsync(bytes, 0, bytes.Length, token).ConfigureAwait(false);

                request.Offset += bytes.Length;
            }
        }
    }

    protected override void OnQueryReceived(ReportQueryReceivedEventArgs args)
    {
        if (args.Query is CustomQuery query)
            _ = RunFileListReportAsync(args, query);
    }

    private async Task<bool> CanListFilesAsync(Guid userId, Guid applicationId)
    {
        if (userId == Guid.Empty || applicationId == Guid.Empty)
            return false;

        var application = Engine.GetEntity<Application>(applicationId);

        if (application == null || !application.IsOnline)
            return false;

        if (application.LoggedUserGuid != userId)
            return false;

        return await Engine.SecurityManager.IsPrivilegeGrantedAsync(
            SdkPrivilege.ViewRoleProperties.Id, userId, applicationId, PluginGuid);
    }

    private async Task RunFileListReportAsync(ReportQueryReceivedEventArgs args, CustomQuery query)
    {
        try
        {
            if (query.QueryEntities.Contains(PluginGuid))
            {
                bool canListFiles = await CanListFilesAsync(query.Instigator, args.QuerySource);

                if (!canListFiles)
                {
                    Engine.ReportManager.SendQueryCompleted(
                        args.MessageId, args.QuerySource, PluginGuid,
                        false, ReportError.InsufficientPrivileges, null);

                    return;
                }

                DataTable files = await m_database.ListFilesAsync();

                if (files.Rows.Count > 0)
                    SendResults(files);
            }

            Engine.ReportManager.SendQueryCompleted(
                args.MessageId, args.QuerySource, PluginGuid, true, ReportError.None, null);
        }
        catch (Exception)
        {
            Engine.ReportManager.SendQueryCompleted(
                args.MessageId, args.QuerySource, PluginGuid,
                false, ReportError.Unknown, Severity.Error, "The plugin could not return the file list.");
        }

        void SendResults(DataTable files)
        {
            var data = new DataSet();
            data.Tables.Add(files);

            Engine.ReportManager.SendQueryResult(args.MessageId, new ReportQueryResults(query.ReportQueryType)
            {
                QuerySource = args.QuerySource,
                ResultSource = PluginGuid,
                Results = data,
                Succeeded = true,
                WaitForCompletion = false
            });
        }
    }

    private async Task<DownloadPart> ReadPartAsync(DownloadPartRequest request, RequestManagerContext caller)
    {
        if (request == null || request.Offset < 0 || request.Offset >= Transfer.MaxFileLength)
            throw new InvalidDataException("Invalid download range.");

        Transfer.ValidateFileName(request.FileName);

        try
        {
            return await m_database.ReadPartAsync(request, caller.RequestCancellationToken).ConfigureAwait(false);
        }
        catch (SqlException ex)
        {
            throw new IOException("The plugin could not read the requested file part.", ex);
        }
    }
}
