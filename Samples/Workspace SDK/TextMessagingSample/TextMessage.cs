// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;
using System.Runtime.Serialization;

[DataContract]
public sealed class TextMessage
{
    [DataMember] public Guid RecipientUser { get; set; }
    [DataMember] public string Text { get; set; }
}
