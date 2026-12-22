// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;

public sealed class MessageReceivedEventArgs : EventArgs
{
    public Guid SenderUserId { get; init; }
    public Guid SenderApplicationId { get; init; }
    public string SenderName { get; init; }
    public string ApplicationName { get; init; }
    public string Text { get; init; }
}
