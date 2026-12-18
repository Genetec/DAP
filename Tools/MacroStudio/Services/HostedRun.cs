// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Services;

using Genetec.Dap.CodeSamples.Models;
using Genetec.Sdk;
using Genetec.Sdk.Entities;
using Genetec.Sdk.Queries;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

internal sealed class HostedRun(Engine engine, Action<string> log)
{
    private enum Outcome
    {
        Completed,
        Aborted
    }

    private static readonly TimeSpan s_reconcileInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan s_inactiveTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_stopLookupTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_stopConfirmationTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_retryInterval = TimeSpan.FromMilliseconds(500);

    private readonly Engine m_engine = engine;
    private readonly Action<string> m_log = log;

    private readonly TaskCompletionSource<(Guid Entity, Guid Execution)> m_dispatch =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource<(Outcome State, MacroEventArgs Args)> m_terminal =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task RunAsync(MacroFile file, string name, Dictionary<string, object> inputs,
        Func<string, bool> confirm, CancellationToken token)
    {
        file.VerifyForExecution();

        Macro macro = await PrepareMacroAsync(file, name, confirm, token);

        if (macro != null)
            await ExecuteAndMonitorAsync(macro, inputs, token);
    }

    private async Task<Macro> PrepareMacroAsync(MacroFile file, string name, Func<string, bool> confirm,
        CancellationToken token)
    {
        Macro macro = ResolveMacro(name);

        // Keep the selection only for this confirmation. Resolve the name again on every run.
        Guid? originalId = macro?.Guid;
        string originalSource = macro?.SourceCode;
        bool update = macro != null && originalSource != file.Source;

        string action = macro == null
            ? $"Create '{name}' in Security Center and run it? The macro will remain in Security Center."
            : update
                ? $"Replace the saved source of '{macro.Name}' ({macro.Guid}) with this file and run it?\nThis changes the macro for everyone who uses it."
                : $"Run '{macro.Name}' ({macro.Guid}) in Security Center without changing its source?";

        token.ThrowIfCancellationRequested();

        if (!confirm(action))
        {
            m_log("Run cancelled. No changes made.");
            return null;
        }

        file.VerifyForExecution();

        macro = ResolveMacro(name);

        if (macro?.Guid != originalId || macro?.SourceCode != originalSource)
        {
            m_log("The macro changed during confirmation. Review it in Config Tool and try again.");
            return null;
        }

        token.ThrowIfCancellationRequested();

        if (macro == null)
        {
            macro = await CreateAndPublishAsync(name, file.Source, token);
        }
        else if (update)
        {
            macro.SetSourceCode(file.Source);
            m_log($"Updated {macro.Name} ({macro.Guid}).");
        }
        else
        {
            m_log($"Using {macro.Name} ({macro.Guid}).");
        }

        token.ThrowIfCancellationRequested();

#if MACRO_DRAFTS
        if (macro.IsDraft)
            throw new InvalidOperationException("Macro is still in draft.");
#endif

        if (!string.Equals(macro.Name, name, StringComparison.OrdinalIgnoreCase) || macro.SourceCode != file.Source)
            throw new InvalidOperationException("Published name or source could not be verified.");

        return macro;
    }

    private async Task<Macro> CreateAndPublishAsync(string name, string source, CancellationToken token)
    {
        Macro macro = await m_engine.TransactionManager.ExecuteTransactionAsync(() =>
        {
            var created = (Macro)m_engine.CreateEntity(name, EntityType.Macro);
            created.SetSourceCode(source);

            return created;
        });

        m_log($"Created {name} ({macro.Guid}).");

#if MACRO_DRAFTS
        if (macro.IsDraft)
        {
            token.ThrowIfCancellationRequested();

            if (macro.Name != name || macro.SourceCode != source)
                throw new InvalidOperationException("The draft changed before publication.");

            macro.PublishMacro();
        }
#endif

        return macro;
    }

    private Macro ResolveMacro(string name)
    {
        var query = (EntityConfigurationQuery)m_engine.ReportManager.CreateReportQuery(ReportType.EntityConfiguration);
        query.EntityTypeFilter.Add(EntityType.Macro);
        query.StrictResults = true;
        query.Name = name;
        query.NameSearchMode = StringSearchMode.Is;
        query.PageSize = 2;

        QueryCompletedEventArgs result = query.Query();

        if (result.Data.Rows.Count == 0)
            return null;

        if (result.Data.Rows.Count > 1)
        {
            throw new InvalidOperationException(
                $"Multiple macros match '{name}'. Resolve the duplicate names in Config Tool before running.");
        }

        Guid id = (Guid)result.Data.Rows[0][nameof(Guid)];
        Macro macro = m_engine.GetEntity<Macro>(id);

#if MACRO_DRAFTS
        if (macro.IsDraft)
        {
            throw new InvalidOperationException($"'{name}' is a draft. Review it in Config Tool before running it.");
        }
#endif

        return macro;
    }

    private async Task ExecuteAndMonitorAsync(Macro macro, Dictionary<string, object> inputs, CancellationToken token)
    {
        Guid entity = macro.Guid;
        var parameters = macro.DefaultParameters;

        foreach (var input in inputs)
        {
            var parameter = parameters.FirstOrDefault(p => p.Name == input.Key);

            if (parameter == null || parameter.Type != input.Value?.GetType())
            {
                throw new InvalidOperationException(
                    $"The published macro doesn't accept input {input.Key} with this type.");
            }

            parameter.Value = input.Value;
        }

        try
        {
            macro.Completed += Completed;
            macro.Aborted += Aborted;

            token.ThrowIfCancellationRequested();

            Guid execution = macro.Execute(parameters);
            m_dispatch.SetResult((entity, execution));
            m_log($"Dispatched execution {execution}.");

            var result = await MonitorAsync(entity, execution, token);
            m_log($"{result.State}: {execution}");

            if (result.Args.RuntimeException != null)
            {
                throw new InvalidOperationException("Hosted execution failed.", result.Args.RuntimeException);
            }

            if (result.State == Outcome.Aborted)
            {
                if (result.StopRequested)
                    throw new OperationCanceledException(token);

                throw new InvalidOperationException("Execution aborted. No exception details were returned.");
            }
        }
        finally
        {
            m_dispatch.TrySetResult(default);

            macro.Completed -= Completed;
            macro.Aborted -= Aborted;
        }
    }

    private void Completed(object sender, MacroEventArgs e)
    {
        _ = RecordAsync(Outcome.Completed, e);
    }

    private void Aborted(object sender, MacroEventArgs e)
    {
        _ = RecordAsync(Outcome.Aborted, e);
    }

    private async Task RecordAsync(Outcome state, MacroEventArgs args)
    {
        // A short macro can finish before Execute returns its execution ID.
        var (entity, execution) = await m_dispatch.Task;

        if (execution != Guid.Empty && args.InstanceGuid == execution && args.MacroGuid == entity)
        {
            m_terminal.TrySetResult((state, args));
        }
    }

    private async Task<(Outcome State, MacroEventArgs Args, bool StopRequested)> MonitorAsync(
        Guid entity, Guid execution, CancellationToken token)
    {
        var stop = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = token.Register(() => stop.TrySetResult(true));

        var sinceLastActive = Stopwatch.StartNew();

        while (m_engine.IsConnected)
        {
            await Task.WhenAny(m_terminal.Task, stop.Task, Task.Delay(s_reconcileInterval));

            if (m_terminal.Task.IsCompleted || !m_engine.IsConnected || token.IsCancellationRequested)
                break;

            if (IsActive(entity, execution))
                sinceLastActive.Restart();
            else if (sinceLastActive.Elapsed >= s_inactiveTimeout)
                break;
        }

        bool stopRequested = false;
        if (token.IsCancellationRequested)
            stopRequested = await RequestStopAsync(entity, execution);

        if (!m_terminal.Task.IsCompleted)
        {
            throw new InvalidOperationException(
                $"Outcome unconfirmed for {execution}. Check running instances in Security Center.");
        }

        var result = await m_terminal.Task;
        return (result.State, result.Args, stopRequested);
    }

    private bool IsActive(Guid entity, Guid execution)
    {
        return m_engine.GetMacroInstances().Any(x => x.Entity == entity && x.ExecutionId == execution);
    }

    private async Task<bool> RequestStopAsync(Guid entity, Guid execution)
    {
        // Stop can arrive before the new instance appears in the Directory.
        var wait = Stopwatch.StartNew();

        while (!m_terminal.Task.IsCompleted && m_engine.IsConnected && wait.Elapsed < s_stopLookupTimeout)
        {
            if (IsActive(entity, execution))
            {
                m_engine.ActionManager.StopMacro(execution);
                m_log($"Requested stop: {execution}");

                await Task.WhenAny(m_terminal.Task, Task.Delay(s_stopConfirmationTimeout));
                return true;
            }

            await Task.WhenAny(m_terminal.Task, Task.Delay(s_retryInterval));
        }

        return false;
    }
}
