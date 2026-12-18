// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;
using Application = Sdk.Entities.Application;

public sealed class Recipient
{
    public Guid ApplicationId { get; }
    public Guid UserId { get; }
    public string Name { get; }

    public Recipient(Application app, Sdk.Entities.User user)
    {
        ApplicationId = app.Guid;
        UserId = user.Guid;
        Name = $"{user.Name} ({app.Name})";
    }
}
