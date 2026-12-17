// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Services;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using Genetec.Dap.CodeSamples.Models;
using Genetec.Sdk;
using Genetec.Sdk.EventsArgs;

internal sealed class StudioSession(IStudioDialogs dialogs) : IDisposable
{
    private Engine m_engine;
    private bool m_disposed;

    public bool Connected => m_engine?.IsConnected == true;

    public Version Version => Engine.ProductVersion;

    public event Action ConnectionLost;

    public async Task ConnectAsync(string server, string user, SecureString password)
    {
        ThrowIfDisposed();

        Disconnect();

        m_engine = new Engine();

        try
        {
            m_engine.LoggedOff += LoggedOff;
            m_engine.RequestDirectoryCertificateValidation += ValidateCertificate;

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            ConnectionStateCode result = await m_engine.LogOnAsync(server, user, password, timeout.Token);

            if (result != ConnectionStateCode.Success)
            {
                throw new InvalidOperationException($"Logon failed: {result}");
            }
        }
        catch
        {
            Disconnect();
            throw;
        }
    }

    private void LoggedOff(object sender, LoggedOffEventArgs e)
    {
        ConnectionLost?.Invoke();
    }

    private void ValidateCertificate(object sender, DirectoryCertificateValidationEventArgs e)
    {
        if (e.CertificateExpired || e.CertificateRevoked || e.CertificateDnsMismatch || !e.CertificateIsUntrustedRoot)
        {
            return;
        }

        e.AcceptDirectory = dialogs.ConfirmCertificate(e.DirectoryHostName,
            e.DirectoryCertificate.Subject, e.DirectoryCertificate.Thumbprint);
    }

    public Task ExecuteAsync(MacroFile file, ExecutionMode mode, string name,
        Dictionary<string, object> inputs, Action<string> log, Func<string, bool> confirmHosted, CancellationToken token)
    {
        ThrowIfDisposed();

        Engine current = m_engine is { IsConnected: true } connected
            ? connected
            : throw new InvalidOperationException("Connect to the Directory first.");

        return mode switch
        {
            ExecutionMode.Local => Task.Run(() =>
            {
                using var listener = new StudioListener(log);
                Trace.Listeners.Add(listener);

                try
                {
                    new LocalRun(file).Execute(current, inputs, token);
                }
                finally
                {
                    Trace.Listeners.Remove(listener);
                }
            }, token),

            ExecutionMode.Hosted => Task.Run(() =>
                new HostedRun(current, log).RunAsync(file, name, inputs, confirmHosted, token), token),

            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }

    private sealed class StudioListener(Action<string> display) : TraceListener
    {
        public override void Write(string message)
        {
            WriteLine(message);
        }

        public override void WriteLine(string message)
        {
            if (!string.IsNullOrEmpty(message))
                display(message);
        }
    }

    public void Disconnect()
    {
        Engine current = m_engine;

        if (current == null)
            return;

        m_engine = null;
        current.LoggedOff -= LoggedOff;
        current.RequestDirectoryCertificateValidation -= ValidateCertificate;

        try
        {
            if (current.IsConnected)
                current.LogOff();
        }
        finally
        {
            current.Dispose();
        }
    }

    private void ThrowIfDisposed()
    {
        if (m_disposed)
            throw new ObjectDisposedException(nameof(StudioSession));
    }

    public void Dispose()
    {
        if (m_disposed)
            return;

        m_disposed = true;

        Disconnect();
    }
}
