// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Services;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Genetec.Dap.CodeSamples.Models;
using Genetec.Sdk;
using Genetec.Sdk.Scripting.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal sealed class LocalRun(MacroFile file)
{
    public void Execute(Engine engine, Dictionary<string, object> inputs, CancellationToken token)
    {
        file.VerifyForExecution();

        token.ThrowIfCancellationRequested();
        file.LocalType ??= CompileLocal();

        token.ThrowIfCancellationRequested();
        using var macro = (LocalUserMacro)Activator.CreateInstance(file.LocalType);

        if (macro.MacroParameters.KeepRunningAfterExecute)
        {
            throw new NotSupportedException("Use hosted execution for a persistent macro.");
        }

        macro.ExecuteLocally(engine, token, () => ApplyInputs(macro, inputs, token));
    }

    private void ApplyInputs(LocalUserMacro macro, Dictionary<string, object> inputs, CancellationToken token)
    {
        foreach (var input in inputs)
        {
            PropertyInfo property = file.LocalType.GetProperty(input.Key,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);

            if (property?.GetSetMethod() == null || property.GetIndexParameters().Length != 0)
            {
                throw new InvalidOperationException($"Invalid macro input: {input.Key}");
            }

            token.ThrowIfCancellationRequested();
            property.SetValue(property.SetMethod.IsStatic ? null : macro, input.Value);
        }
    }

    private string CreateLocalSource()
    {
        var (model, userMacro) = file.GetMacroBinding();
        SyntaxNode root = file.Tree.GetRoot();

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

    private Type CompileLocal()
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
