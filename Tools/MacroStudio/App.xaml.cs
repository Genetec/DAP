// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples;

using System.Windows;
using Genetec.Dap.CodeSamples.Views;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        SdkResolver.Initialize();
        base.OnStartup(e);

        new MainWindow().Show();
    }
}
