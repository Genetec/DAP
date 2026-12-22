// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;
using Prism.Mvvm;
using Application = Sdk.Entities.Application;

public sealed class Recipient : BindableBase
{
    private string m_name;

    public Guid ApplicationId { get; }
    public Guid UserId { get; }
    public string Name => m_name;

    public Recipient(Application app, Sdk.Entities.User user)
    {
        ApplicationId = app.Guid;
        UserId = user.Guid;
        UpdateName(app, user);
    }

    internal void UpdateName(Application app, Sdk.Entities.User user) =>
        SetProperty(ref m_name, $"{user.Name} ({app.Name})", nameof(Name));
}
