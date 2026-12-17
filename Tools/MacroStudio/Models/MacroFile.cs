// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Models;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genetec.Sdk.Scripting;
using Genetec.Sdk.Scripting.Compiler;
using Genetec.Sdk.Scripting.Interfaces.Compilation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal sealed class MacroFile
{
    private readonly HashSet<string> m_indexers = [];

    internal SyntaxTree Tree { get; }

    internal Type LocalType { get; set; }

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
            LocalType = previous.LocalType;
        }

        Details = new MacroCompiler().Compile(Source);

        if (Details.IsSuccess)
        {
            Tree = CSharpSyntaxTree.ParseText(Source);
            FindIndexers();
        }
    }

    public void VerifyForExecution()
    {
        if (!Details.IsSuccess || File.ReadAllText(Path) != Source)
        {
            throw new InvalidOperationException("Reload and compile the file before running it.");
        }
    }

    private void FindIndexers()
    {
        var indexers = Tree.GetRoot().DescendantNodes().OfType<IndexerDeclarationSyntax>().ToArray();

        if (indexers.Length == 0)
            return;

        var (model, userMacro) = GetMacroBinding();

        foreach (var indexer in indexers)
        {
            IPropertySymbol property = model.GetDeclaredSymbol(indexer);

            // An indexer can have a custom metadata name. Ignore indexers on unrelated helper classes.
            for (var type = property.ContainingType; type != null; type = type.BaseType)
            {
                if (userMacro.Equals(type))
                {
                    m_indexers.Add(property.MetadataName);
                    break;
                }
            }
        }
    }

    public bool IsIndexer(string name)
    {
        return m_indexers.Contains(name);
    }

    internal (SemanticModel Model, INamedTypeSymbol UserMacro) GetMacroBinding()
    {
        MetadataReference sdk = MetadataReference.CreateFromFile(typeof(UserMacro).Assembly.Location);

        var compilation = CSharpCompilation.Create("MacroBinding", [Tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location), sdk]);
        SemanticModel model = compilation.GetSemanticModel(Tree);

        // Resolve the SDK symbol from its assembly, not a class with the same name in the macro file.
        var assembly = (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(sdk);
        INamedTypeSymbol userMacro = assembly.GetTypeByMetadataName(typeof(UserMacro).FullName)
            ?? throw new InvalidOperationException("Couldn't resolve the SDK UserMacro class.");

        return (model, userMacro);
    }
}
