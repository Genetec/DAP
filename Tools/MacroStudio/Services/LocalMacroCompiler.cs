// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Services;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Genetec.Sdk.Scripting;
using Genetec.Sdk.Scripting.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal sealed class LocalMacroCompiler(string source)
{
    private readonly SyntaxTree m_tree = CSharpSyntaxTree.ParseText(source);

    public HashSet<string> FindIndexers()
    {
        HashSet<string> names = [];
        var indexers = m_tree.GetRoot().DescendantNodes().OfType<IndexerDeclarationSyntax>().ToArray();

        if (indexers.Length == 0)
            return names;

        var (model, userMacro) = GetMacroBinding();

        foreach (var indexer in indexers)
        {
            IPropertySymbol property = model.GetDeclaredSymbol(indexer);

            for (var type = property.ContainingType; type != null; type = type.BaseType)
            {
                if (userMacro.Equals(type))
                {
                    names.Add(property.MetadataName);
                    break;
                }
            }
        }

        return names;
    }

    private (SemanticModel Model, INamedTypeSymbol UserMacro) GetMacroBinding()
    {
        MetadataReference sdk = MetadataReference.CreateFromFile(typeof(UserMacro).Assembly.Location);

        var compilation = CSharpCompilation.Create("MacroBinding", [m_tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location), sdk]);
        SemanticModel model = compilation.GetSemanticModel(m_tree);

        var assembly = (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(sdk);
        INamedTypeSymbol userMacro = assembly.GetTypeByMetadataName(typeof(UserMacro).FullName)
            ?? throw new InvalidOperationException("Couldn't resolve the SDK UserMacro class.");

        return (model, userMacro);
    }

    private string CreateLocalSource()
    {
        var (model, userMacro) = GetMacroBinding();
        SyntaxNode root = m_tree.GetRoot();

        // Partial declarations share a class symbol, even if only one part specifies public.
        var candidates = root.DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .Where(c => c.BaseList != null)
            .Select(c => new { Class = model.GetDeclaredSymbol(c), Base = c.BaseList.Types[0].Type })
            .Where(c => c.Class.DeclaredAccessibility == Accessibility.Public && !c.Class.IsAbstract)
            .Where(c => userMacro.Equals(model.GetTypeInfo(c.Base).Type))
            .ToArray();

        if (candidates.Select(c => c.Class).Distinct().Count() != 1)
        {
            throw new InvalidOperationException(
                "For local execution, derive one public, nonabstract class directly from Genetec.Sdk.Scripting.UserMacro.");
        }

        SyntaxNode localRoot = root.ReplaceNodes(candidates.Select(c => c.Base), ReplaceBase);
        return localRoot.ToFullString();
    }

    private static TypeSyntax ReplaceBase(TypeSyntax original, TypeSyntax _)
    {
        TypeSyntax replacement = SyntaxFactory.ParseTypeName($"global::{typeof(LocalUserMacro).FullName}");

        // Keep comments and line breaks even when the qualified name spans several lines.
        var trailing = original.DescendantTrivia().Where(t => t.SpanStart >= original.SpanStart);
        return replacement.WithLeadingTrivia(original.GetLeadingTrivia()).WithTrailingTrivia(trailing);
    }

    public Type Compile()
    {
        string source = CreateLocalSource();
        string[] references = [typeof(LocalUserMacro).Assembly.Location];
        FileInfo output = new MacroCompiler().CompileToFile(source, references);

        try
        {
            Assembly assembly = Assembly.Load(File.ReadAllBytes(output.FullName));

            return assembly.GetExportedTypes()
                .SingleOrDefault(t => !t.IsAbstract && typeof(LocalUserMacro).IsAssignableFrom(t))
                ?? throw new InvalidOperationException("The compiled assembly doesn't contain a local macro.");
        }
        finally
        {
            output.Delete();
        }
    }
}
