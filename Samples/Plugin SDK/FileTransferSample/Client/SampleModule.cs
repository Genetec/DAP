// Copyright 2025 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Client;

using Genetec.Sdk;
using Genetec.Sdk.Workspace.Modules;
using Genetec.Sdk.Workspace.Services;

public class SampleModule : Module
{
    private FileTransferService m_fileTransferService;
    private FileTransferPage m_page;

    public override void Load()
    {
        if (Workspace.ApplicationType != ApplicationType.ConfigTool)
            return;

        var service = new FileTransferService();
        service.Initialize(Workspace);

        try
        {
            Workspace.Services.Register(service);
            m_fileTransferService = service;

            var page = new FileTransferPage();
            page.Initialize(Workspace);
            Workspace.Services.Get<IConfigurationService>().Register(page);
            m_page = page;
        }
        catch
        {
            if (m_fileTransferService != null)
                Workspace.Services.Unregister(service);

            service.Dispose();
            m_fileTransferService = null;
            throw;
        }
    }

    public override void Unload()
    {
        if (m_page != null)
        {
            m_page.Dispose();
            Workspace.Services.Get<IConfigurationService>().Unregister(m_page);
            m_page = null;
        }

        if (m_fileTransferService != null)
        {
            m_fileTransferService.Dispose();
            Workspace.Services.Unregister(m_fileTransferService);
            m_fileTransferService = null;
        }
    }
}
