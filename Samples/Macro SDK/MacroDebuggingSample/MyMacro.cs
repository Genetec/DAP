// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using Genetec.Sdk.Scripting;
using Genetec.Sdk.Scripting.Interfaces.Attributes;

[MacroParameters(SingleInstance = true)]
public sealed class LogSdkUserMacro : UserMacro
{
    public string Message { get; set; }

    public override void Execute()
    {
        string userName = Sdk.LoggedUser.Name;
        string text = $"{Message} (SDK user: {userName})";

        MacroLogger.TraceInformation(text);
    }
}
