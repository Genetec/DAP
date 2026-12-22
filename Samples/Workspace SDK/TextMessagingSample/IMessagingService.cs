// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Sdk.Workspace.Services;

public interface IMessagingService : IService
{
    ReadOnlyObservableCollection<Recipient> Recipients { get; }

    event EventHandler<MessageReceivedEventArgs> MessageReceived;

    Task<bool> SendAsync(Recipient recipient, string text);
}
