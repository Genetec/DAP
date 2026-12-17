// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples;

using System;
using System.Threading;
using Genetec.Sdk;
using Genetec.Sdk.Diagnostics.Logging.Core;

public abstract class LocalUserMacro : Genetec.Sdk.Scripting.UserMacro
{
    private static readonly Logger s_logger = Logger.CreateClassLogger(typeof(LocalUserMacro));

    // These values belong to this local run, not to a macro entity in Security Center.
    public new Guid InstanceGuid { get; private set; }

    public new CancellationToken MacroAbortToken { get; private set; }

    public new DateTime UtcStartTimestamp { get; private set; }

    public new Logger MacroLogger => s_logger;

    protected override string LoggerName => InstanceGuid.ToString("N");

    public override string ToString()
    {
        return $"{GetType().Name} (local instance: {InstanceGuid})";
    }

    protected new void Trace(string message)
    {
        MacroLogger.TraceInformation(message);
    }

    internal void ExecuteLocally(Engine engine, CancellationToken token, Action applyInputs = null)
    {
        token.ThrowIfCancellationRequested();

        if (engine?.IsConnected != true)
        {
            throw new InvalidOperationException("The macro requires a Directory connection.");
        }

        SetSynergisSdk(engine);
        MacroAbortToken = token;
        InstanceGuid = Guid.NewGuid();
        UtcStartTimestamp = DateTime.UtcNow;

        bool completed = false;

        try
        {
            applyInputs?.Invoke();
            token.ThrowIfCancellationRequested();

            Execute();
            token.ThrowIfCancellationRequested();

            completed = true;
        }
        finally
        {
            try
            {
                CleanUp();
            }
            catch (Exception error) when (!completed)
            {
                // Preserve the original exception if cleanup also fails.
                MacroLogger.TraceError(error, "CleanUp failed.");
            }
        }
    }
}
