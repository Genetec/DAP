// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Services;

using System;
using System.Threading;
using System.Threading.Tasks;
using Genetec.Dap.CodeSamples.Models;

internal sealed class MacroExecution(ExecutionMode mode, Action<string> log)
{
    private readonly CancellationTokenSource m_cancellation = new();
    private Task m_execution = Task.CompletedTask;
    private Task m_callbacks = Task.CompletedTask;

    public bool CanStop => !m_execution.IsCompleted && m_callbacks.IsCompleted && !m_cancellation.IsCancellationRequested;

    public bool StopRequested => m_cancellation.IsCancellationRequested;

    public async Task RunAsync(Func<CancellationToken, Task> execute)
    {
        try
        {
            m_execution = execute(m_cancellation.Token);
            await m_execution;
        }
        finally
        {
            await m_callbacks;
            m_cancellation.Dispose();
        }
    }

    public void Stop()
    {
        if (!CanStop)
            return;

        log("Cancellation requested. Waiting for execution to end.");

        if (mode == ExecutionMode.Hosted)
            m_cancellation.Cancel();
        else
            m_callbacks = Task.Run(CancelLocal);
    }

    private void CancelLocal()
    {
        // A macro can register callbacks that block or throw on the cancelling thread.
        try
        {
            m_cancellation.Cancel();
        }
        catch (AggregateException error)
        {
            log($"Cancellation callback failed: {error.GetBaseException().Message}");
        }
    }

    public void DisposeSessionWhenFinished(StudioSession session)
    {
        if (m_execution.IsCompleted && m_callbacks.IsCompleted)
            session.Dispose();
        else
            _ = Task.WhenAll(m_execution, m_callbacks)
                .ContinueWith(_ => session.Dispose(), TaskScheduler.Default);
    }
}
