// Copyright 2025 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Server;

using System;
using System.Collections.Generic;
using Genetec.Sdk.Plugin;

public class SamplePluginDescriptor : PluginDescriptor
{
    public static readonly Guid TypeId = new Guid("620f7ea4-f240-4686-abff-b71f910ce9a4");

    public override string Description => "File transfer sample";

    public override string Name => "File transfer sample";

    public override Guid PluginGuid => TypeId;

    public override string SpecificDefaultConfig => null;

    public override bool IsSingleInstance => false;

    public override List<string> ApplicationId => new()
    {
        "KxsD11z743Hf5Gq9mv3+5ekxzemlCiUXkTFY5ba1NOGcLCmGstt2n0zYE9NsNimv", // Allow the plugin to run on a demo system
        //TODO: Add your SDK certificate application ID
    };
}
