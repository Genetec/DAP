// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Models;

using Genetec.Dap.CodeSamples.Services;
using Genetec.Sdk.Scripting.Compiler;
using Genetec.Sdk.Scripting.Interfaces.Compilation;
using System;
using System.Collections.Generic;
using System.IO;

internal sealed class MacroFile
{
    private readonly HashSet<string> m_indexers = [];
    private readonly LocalMacroCompiler m_compiler;
    private Type m_localType;

    public string Path { get; }

    public string Name => System.IO.Path.GetFileName(Path);

    public string Source { get; }

    public ICompilationDetails Details { get; }

    public MacroFile(string path, MacroFile previous = null)
    {
        Path = path;
        Source = File.ReadAllText(path);

        if (previous?.Source == Source && previous.Path == path)
        {
            m_localType = previous.m_localType;
        }

        Details = new MacroCompiler().Compile(Source);

        if (Details.IsSuccess)
        {
            m_compiler = new LocalMacroCompiler(Source);
            m_indexers = m_compiler.FindIndexers();
        }
    }

    public void VerifyForExecution()
    {
        if (!Details.IsSuccess || File.ReadAllText(Path) != Source)
        {
            throw new InvalidOperationException("Reload and compile the file before running it.");
        }
    }

    public bool IsIndexer(string name) => m_indexers.Contains(name);

    public Type GetLocalType() => m_localType ??= m_compiler.Compile();
}
