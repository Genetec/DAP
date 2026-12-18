// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.ViewModels;

using System;
using Genetec.Dap.CodeSamples.Models;
using Prism.Mvvm;

internal sealed class ParameterViewModel : BindableBase
{
    private readonly object m_defaultValue;

    private string m_text;
    private object m_parsedValue;
    private bool m_isChecked;

    public string Name { get; }

    public Type Type { get; }

    public string Label => $"{Name}   ({Type.Name})";

    public bool IsBoolean => Type == typeof(bool);

    public string Text
    {
        get => m_text;
        set
        {
            if (IsBoolean || !SetProperty(ref m_text, value))
                return;

            bool hadError = HasError;
            (m_parsedValue, ErrorMessage) = ParameterValue.ParseText(Type, value);

            if (hadError == HasError)
                return;

            RaisePropertyChanged(nameof(ErrorMessage));
            RaisePropertyChanged(nameof(HasError));
        }
    }

    public bool IsChecked
    {
        get => m_isChecked;
        set => SetProperty(ref m_isChecked, value);
    }

    public ParameterViewModel(string name, Type type, object value)
    {
        Name = name;
        Type = type;
        m_defaultValue = value;

        Reset();
    }

    public void Reset()
    {
        if (IsBoolean)
            IsChecked = m_defaultValue is true;
        else
            Text = ParameterValue.Format(m_defaultValue);
    }

    public object Value => IsBoolean ? IsChecked : m_parsedValue;

    public bool HasError => ErrorMessage != null;

    public string ErrorMessage { get; private set; }
}
