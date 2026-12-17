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
    private readonly Dictionary<(string Name, Type Type), ParameterViewModel> m_lastValid;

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

    public IReadOnlyList<string> IgnoredInputs { get; }

    public string EmptyMessage => !IsValid
        ? "Check the diagnostics below."
        : Parameters.Count == 0 ? "No parameters." : "";

    public MacroViewModel(MacroFile file, MacroViewModel previous)
    {
        File = file;
        m_entityName = previous?.EntityName ?? Path.GetFileNameWithoutExtension(file.Path);

        var inputs = new List<ParameterViewModel>();
        var ignored = new List<string>();
        m_lastValid = previous?.m_lastValid ?? [];

        if (IsValid)
        {
            foreach (var input in file.Details.ExecutionParameters)
            {
                if (file.IsIndexer(input.Name) || !ParameterValue.Supports(input.Type))
                {
                    ignored.Add($"{input.Name} ({input.Type.Name})");
                    continue;
                }

                m_lastValid.TryGetValue((input.Name, input.Type), out ParameterViewModel old);
                var parameter = new ParameterViewModel(input.Name, input.Type, input.Value, old);

                parameter.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(ParameterViewModel.HasError))
                        RaisePropertyChanged(nameof(HasValidInputs));
                };

                inputs.Add(parameter);
            }

            m_lastValid = inputs.ToDictionary(p => (p.Name, p.Type));
        }

        Parameters = inputs;
        IgnoredInputs = ignored;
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
