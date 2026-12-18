// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Services;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using Genetec.Dap.CodeSamples.Models;
using Genetec.Sdk;

internal sealed class LocalRun(MacroFile file, Action<string> log)
{
    public void Execute(Engine engine, Dictionary<string, object> inputs, CancellationToken token)
    {
        // Trace.Listeners is application-wide, so the log can include messages from outside the macro.
        using var listener = new MacroTraceListener(log);
        Trace.Listeners.Add(listener);

        try
        {
            ExecuteMacro(engine, inputs, token);
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }
    }

    private void ExecuteMacro(Engine engine, Dictionary<string, object> inputs, CancellationToken token)
    {
        file.VerifyForExecution();

        token.ThrowIfCancellationRequested();
        Type localType = file.GetLocalType();

        token.ThrowIfCancellationRequested();
        using var macro = (LocalUserMacro)Activator.CreateInstance(localType);

        if (macro.MacroParameters.KeepRunningAfterExecute)
        {
            throw new NotSupportedException("Use hosted execution for a persistent macro.");
        }

        macro.ExecuteLocally(engine, token, () => ApplyInputs(macro, inputs, token));
    }

    private static void ApplyInputs(LocalUserMacro macro, Dictionary<string, object> inputs, CancellationToken token)
    {
        foreach (var input in inputs)
        {
            PropertyInfo property = macro.GetType().GetProperty(input.Key,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);

            if (property?.GetSetMethod() == null || property.GetIndexParameters().Length != 0)
            {
                throw new InvalidOperationException($"Invalid macro input: {input.Key}");
            }

            token.ThrowIfCancellationRequested();
            property.SetValue(property.SetMethod.IsStatic ? null : macro, input.Value);
        }
    }

    private sealed class MacroTraceListener(Action<string> display) : TraceListener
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
}
