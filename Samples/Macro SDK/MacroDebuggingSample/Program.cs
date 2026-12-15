// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

// Only this project uses the local base class. Config Tool imports MyMacro.cs alone.
global using UserMacro = LocalUserMacro;

using System;
using System.Threading;
using System.Threading.Tasks;
using Genetec.Dap.CodeSamples;
using Genetec.Sdk;
using Genetec.Sdk.Diagnostics.Logging.Core;

await new MacroDebuggingSample().RunAsync();

internal sealed class MacroDebuggingSample : SampleBase
{
    protected override Task RunAsync(Engine engine, CancellationToken token)
    {
        using var macro = new LogSdkUserMacro { Message = "Running from Visual Studio" };
        macro.ExecuteLocally(engine, token);

        Console.WriteLine("Macro completed.");
        return Task.CompletedTask;
    }
}

public abstract class LocalUserMacro : Genetec.Sdk.Scripting.UserMacro
{
    private static readonly Logger s_logger = Logger.CreateClassLogger(typeof(LocalUserMacro));

    // These values belong to this local run, not to a macro entity in Security Center.
    public new Guid InstanceGuid { get; private set; }
    public new CancellationToken MacroAbortToken { get; private set; }
    public new DateTime UtcStartTimestamp { get; private set; }
    public new Logger MacroLogger => s_logger;

    protected override string LoggerName => InstanceGuid.ToString("N");

    public override string ToString() => $"{GetType().Name} (local instance: {InstanceGuid})";

    protected new void Trace(string message) => MacroLogger.TraceInformation(message);

    internal void ExecuteLocally(Engine engine, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        SetSynergisSdk(engine);
        MacroAbortToken = token;
        InstanceGuid = Guid.NewGuid();
        UtcStartTimestamp = DateTime.UtcNow;

        bool completed = false;
        try
        {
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
