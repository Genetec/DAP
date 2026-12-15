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
        token.ThrowIfCancellationRequested();

        using var macro = new LogSdkUserMacro { Message = "Running from Visual Studio" };
        macro.SetSynergisSdk(engine);
        macro.Execute();

        Console.WriteLine("Macro completed.");
        return Task.CompletedTask;
    }
}

public abstract class LocalUserMacro : Genetec.Sdk.Scripting.UserMacro
{
    private static readonly Logger s_logger = Logger.CreateClassLogger(typeof(LocalUserMacro));

    public new Logger MacroLogger => s_logger;

    protected new void Trace(string message) => MacroLogger.TraceInformation(message);
}
