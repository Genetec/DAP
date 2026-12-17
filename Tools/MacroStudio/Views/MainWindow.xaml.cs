// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Views;

using System;
using System.ComponentModel;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Genetec.Dap.CodeSamples.Services;
using Genetec.Dap.CodeSamples.ViewModels;
using Microsoft.Win32;

public partial class MainWindow : Window, IStudioDialogs
{
    private readonly MainViewModel m_viewModel;

    public MainWindow()
    {
        InitializeComponent();

        m_viewModel = new MainViewModel(this, new DispatcherSynchronizationContext(Dispatcher));
        DataContext = m_viewModel;
    }

    string[] IStudioDialogs.SelectFiles()
    {
        var dialog = new OpenFileDialog { Filter = "C# macro|*.cs", Multiselect = true };

        return dialog.ShowDialog(this) == true ? dialog.FileNames : [];
    }

    SecureString IStudioDialogs.TakePassword()
    {
        SecureString password = Password.SecurePassword;
        Password.Clear();

        return password;
    }

    bool IStudioDialogs.ConfirmRun(string message)
    {
        return Dispatcher.Invoke(() => MessageBox.Show(this, message,
            "Confirm execution", MessageBoxButton.OKCancel, MessageBoxImage.Warning,
            MessageBoxResult.Cancel) == MessageBoxResult.OK);
    }

    bool IStudioDialogs.ConfirmCertificate(string host, string subject, string thumbprint)
    {
        return Dispatcher.Invoke(() => MessageBox.Show(this,
            $"The certificate for {host} is not trusted. Verify its thumbprint with the administrator before accepting.\n\n"
            + $"Subject: {subject}\nThumbprint: {thumbprint}\n\nAccept for this connection?",
            "Directory certificate", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes);
    }

    private void ScrollLog(object sender, TextChangedEventArgs e)
    {
        ((TextBox)sender).ScrollToEnd();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);

        if (e.Cancel)
            return;

        if (m_viewModel.CanCloseAfterStop)
        {
            MessageBoxResult answer = MessageBox.Show(this,
                "The local macro hasn't stopped. Exit Macro Studio now? Cleanup might not run. Changes to Security Center won't be undone.",
                "Exit Macro Studio", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);

            e.Cancel = answer != MessageBoxResult.Yes;
            return;
        }

        if (!m_viewModel.CanClose())
            e.Cancel = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        m_viewModel.Dispose();

        base.OnClosed(e);
    }
}
