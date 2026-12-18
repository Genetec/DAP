// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Services;

using System.Security;

internal interface IStudioDialogs
{
    string[] SelectFiles();

    SecureString TakePassword();

    bool ConfirmRun(string message);

    bool ConfirmCertificate(string host, string subject, string thumbprint);
}
