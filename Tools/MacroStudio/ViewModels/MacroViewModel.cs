// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.ViewModels;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genetec.Dap.CodeSamples.Models;
using Prism.Mvvm;

internal sealed class MacroViewModel : BindableBase
{
    private readonly Dictionary<(string Name, Type Type), (string Text, bool IsChecked)> m_savedInputs;

    private string m_entityName;

    public MacroFile File { get; }

    public string Name => File.Name;

    public string FilePath => File.Path;

    public bool IsValid => File.Details.IsSuccess;

    public bool HasValidInputs => Parameters.All(p => !p.HasError);

    public string Status => $"{File.Details.CompilationStatus}   /   {FilePath}";

    public string EntityName
    {
        get => m_entityName;
        set => SetProperty(ref m_entityName, value);
    }

    public IReadOnlyList<ParameterViewModel> Parameters { get; }

    private IReadOnlyList<string> IgnoredInputs { get; }

    public string EmptyMessage => !IsValid
        ? "Check the diagnostics below."
        : Parameters.Count == 0 ? "No parameters." : "";

    public MacroViewModel(MacroFile file, MacroViewModel previous)
    {
        File = file;
        m_entityName = previous?.EntityName ?? Path.GetFileNameWithoutExtension(file.Path);

        var inputs = new List<ParameterViewModel>();
        var ignored = new List<string>();
        var savedInputs = previous?.SnapshotInputs();

        if (IsValid)
        {
            foreach (var input in file.Details.ExecutionParameters)
            {
                if (file.IsIndexer(input.Name) || !ParameterValue.Supports(input.Type))
                {
                    ignored.Add($"{input.Name} ({input.Type.Name})");
                    continue;
                }

                var parameter = new ParameterViewModel(input.Name, input.Type, input.Value);
                if (savedInputs != null && savedInputs.TryGetValue((input.Name, input.Type), out var saved))
                {
                    if (parameter.IsBoolean)
                        parameter.IsChecked = saved.IsChecked;
                    else
                        parameter.Text = saved.Text;
                }

                parameter.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(ParameterViewModel.HasError))
                        RaisePropertyChanged(nameof(HasValidInputs));
                };

                inputs.Add(parameter);
            }
        }
        else
        {
            // Keep only the edits across failed compilations, not the previous document.
            m_savedInputs = savedInputs;
        }

        Parameters = inputs;
        IgnoredInputs = ignored;
    }

    private Dictionary<(string Name, Type Type), (string Text, bool IsChecked)> SnapshotInputs()
    {
        return m_savedInputs ?? Parameters.ToDictionary(p => (p.Name, p.Type), p => (p.Text, p.IsChecked));
    }

    public IEnumerable<string> GetDiagnostics(long elapsedMilliseconds)
    {
        var details = File.Details;
        yield return $"{details.CompilationStatus} in {elapsedMilliseconds} ms";

        foreach (var issue in details.Errors)
            yield return $"{FilePath}({issue.Line},{issue.Column}): {issue.Severity} {issue.Id} {issue.Message}";

        foreach (string input in IgnoredInputs)
            yield return $"{input} isn't a Macro Studio input. The property keeps its value from the macro.";

        if (!details.IsSuccess && details.Errors.Count == 0)
            yield return details.ErrorDetails;
    }

    public void Reset()
    {
        foreach (ParameterViewModel parameter in Parameters)
            parameter.Reset();
    }

    public Dictionary<string, object> ReadInputs()
    {
        return Parameters.ToDictionary(p => p.Name, p => p.Value);
    }
}
