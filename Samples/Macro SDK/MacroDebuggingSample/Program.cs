// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

// Only this project uses the local base class. Config Tool imports MyMacro.cs alone.
global using UserMacro = Genetec.Dap.CodeSamples.LocalUserMacro;

using System;
using System.Threading;
using System.Threading.Tasks;
using Genetec.Dap.CodeSamples;
using Genetec.Sdk;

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
