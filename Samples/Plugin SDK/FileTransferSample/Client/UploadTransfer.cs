// Copyright 2025 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using Genetec.Sdk;
using System;
using System.IO;
using System.Threading.Tasks;
using Role = Genetec.Sdk.Entities.Role;

namespace Genetec.Dap.CodeSamples.Client;

internal sealed class UploadTransfer(Role role, IProgress<int> progress)
{
    private readonly TaskCompletionSource<UploadCompleted> m_completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly object m_readLock = new();
    private BinaryReader m_reader;

    public Guid TransferId { get; } = Guid.NewGuid();
    public Guid RoleApplicationId { get; } = role.Application;

    public async Task<bool> SendAsync(IEngine engine, string sourcePath)
    {
        string fileName = Path.GetFileName(sourcePath);
        Transfer.ValidateFileName(fileName);

        using var source = File.OpenRead(sourcePath);

        if (source.Length > Transfer.MaxFileLength)
            throw new IOException("The file exceeds the database column size.");

        using var reader = new BinaryReader(source);

        role.IsOnlineChanged += OnRoleIsOnlineChanged;

        try
        {
            if (!role.IsOnline)
                throw new InvalidOperationException("The plugin role is offline.");

            var offer = new UploadOffer
            {
                TransferId = this.TransferId,
                FileName = fileName,
                FileLength = source.Length,
                Checksum = await Task.Run(() => Transfer.ComputeChecksum(source))
            };

            if (m_completion.Task.IsCanceled)
                throw new OperationCanceledException();

            lock (m_readLock)
                m_reader = reader;

            bool accepted = await engine.RequestManager.SendRequestAsync<UploadOffer, bool>(role.Guid, offer);

            if (!accepted)
                return false;

            UploadCompleted result = await m_completion.Task;

            if (!result.Succeeded)
                throw new InvalidOperationException("The plugin could not confirm the upload.");

            return true;
        }
        finally
        {
            lock (m_readLock)
                m_reader = null;

            role.IsOnlineChanged -= OnRoleIsOnlineChanged;
        }

        void OnRoleIsOnlineChanged(object sender, EventArgs args)
        {
            if (!role.IsOnline)
                Cancel();
        }
    }

    public byte[] ReadPart(long offset)
    {
        lock (m_readLock)
        {
            if (m_reader == null || m_completion.Task.IsCompleted)
                throw new InvalidOperationException("The upload is not active.");

            var source = m_reader.BaseStream;
            long length = source.Length;

            if (offset < 0 || offset >= length)
                throw new InvalidDataException("Invalid upload range.");

            source.Position = offset;
            byte[] bytes = m_reader.ReadBytes(Transfer.PartSize);

            Transfer.ReportProgress(progress, offset, bytes.Length, length);

            return bytes;
        }
    }

    public void Complete(UploadCompleted result) => m_completion.TrySetResult(result);

    public void Cancel() => m_completion.TrySetCanceled();
}
