// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.ViewModels;

using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Genetec.Dap.CodeSamples.Models;
using Genetec.Dap.CodeSamples.Services;
using Prism.Commands;
using Prism.Mvvm;

internal sealed class MainViewModel : BindableBase, IDisposable
{
    private readonly IStudioDialogs m_dialogs;
    private readonly StudioSession m_session;
    private readonly SynchronizationContext m_uiSynchronizationContext;

    private CancellationTokenSource m_cancellation;
    private Task m_execution = Task.CompletedTask;
    private Task m_cancelling = Task.CompletedTask;

    private readonly DispatcherTimer m_logTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly StudioLog m_log = new();

    private bool m_busy;
    private volatile bool m_disposed;

    private MacroViewModel m_selected;
    private ExecutionMode m_mode;
    private string m_output = "";
    private string m_server = "localhost";
    private string m_username = "";

    public ObservableCollection<MacroViewModel> Files { get; } = [];

    public string Server
    {
        get => m_server;
        set => SetProperty(ref m_server, value);
    }

    public string Username
    {
        get => m_username;
        set => SetProperty(ref m_username, value);
    }

    public string Output
    {
        get => m_output;
        private set => SetProperty(ref m_output, value);
    }

    public MacroViewModel Selected
    {
        get => m_selected;
        set
        {
            if (SetProperty(ref m_selected, value))
                UpdateCommands();
        }
    }

    public ExecutionMode Mode
    {
        get => m_mode;
        set
        {
            if (m_busy || !SetProperty(ref m_mode, value))
                return;

            RaisePropertyChanged(nameof(IsHosted));
            RaisePropertyChanged(nameof(RunLabel));
            RaisePropertyChanged(nameof(Hint));
        }
    }

    public bool CanCloseAfterStop => !IsHosted && m_cancellation?.IsCancellationRequested == true;

    public bool IsHosted => Mode == ExecutionMode.Hosted;

    public bool IsIdle => !m_busy;

    public bool CanEditCredentials => IsIdle && !m_session.Connected;

    public string Status => m_session.Connected ? $"Connected to {Server}" : "Not connected";

    public string ConnectionLabel => m_session.Connected ? "Disconnect" : "Connect";

    public string RunLabel => IsHosted ? "Run in Security Center" : "Run locally";

    public string Hint => !m_session.Connected
        ? "Connect to the Directory to run a macro."
        : IsHosted
            ? "Uses the macro name to find an existing macro or create one. Review the action before you confirm."
            : "Runs on this computer as the logged-on user. SDK changes affect the connected system.";

    public DelegateCommand ConnectCommand { get; }

    public DelegateCommand OpenCommand { get; }

    public DelegateCommand ReloadCommand { get; }

    public DelegateCommand ResetCommand { get; }

    public DelegateCommand RunCommand { get; }

    public DelegateCommand StopCommand { get; }

    public DelegateCommand ClearCommand { get; }

    public MainViewModel(IStudioDialogs dialogs, SynchronizationContext uiSynchronizationContext)
    {
        m_dialogs = dialogs;
        m_session = new StudioSession(m_dialogs);
        m_uiSynchronizationContext = uiSynchronizationContext;

        ConnectCommand = new DelegateCommand(() => Perform(ConnectAsync), CanConnect)
            .ObservesProperty(() => Server)
            .ObservesProperty(() => Username);

        OpenCommand = new DelegateCommand(() => Perform(OpenAsync), () => IsIdle);

        ReloadCommand = new DelegateCommand(() => Perform(() => LoadAsync(Selected.FilePath)),
            () => IsIdle && Selected != null);

        ResetCommand = new DelegateCommand(() => Selected.Reset(), () => IsIdle && Selected?.IsValid == true);

        RunCommand = new DelegateCommand(() => Perform(RunAsync), CanRun)
            .ObservesProperty(() => Mode)
            .ObservesProperty(() => Selected.EntityName)
            .ObservesProperty(() => Selected.HasValidInputs);

        StopCommand = new DelegateCommand(Stop,
            () => m_cancellation != null && m_cancelling.IsCompleted && !m_cancellation.IsCancellationRequested);

        ClearCommand = new DelegateCommand(() =>
        {
            m_log.Clear();
            Output = "";
        });

        m_logTimer.Tick += (_, _) => FlushLog();
        m_session.ConnectionLost += OnConnectionLost;

        Log($"SDK {m_session.Version}. Open a trusted file to compile it. Connect to the Directory to run it.");
    }

    private bool CanConnect()
    {
        return IsIdle && (m_session.Connected
            || (!string.IsNullOrWhiteSpace(Server) && !string.IsNullOrWhiteSpace(Username)));
    }

    private bool CanRun()
    {
        return IsIdle && m_session.Connected && Selected is { IsValid: true, HasValidInputs: true }
            && (!IsHosted || !string.IsNullOrWhiteSpace(Selected.EntityName));
    }

    private void UpdateCommands()
    {
        ConnectCommand.RaiseCanExecuteChanged();
        OpenCommand.RaiseCanExecuteChanged();
        ReloadCommand.RaiseCanExecuteChanged();
        ResetCommand.RaiseCanExecuteChanged();
        RunCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
    }

    private void UpdateState()
    {
        RaisePropertyChanged(nameof(IsIdle));
        RaisePropertyChanged(nameof(CanEditCredentials));
        RaisePropertyChanged(nameof(Status));
        RaisePropertyChanged(nameof(ConnectionLabel));
        RaisePropertyChanged(nameof(Hint));

        UpdateCommands();
    }

    private void OnConnectionLost()
    {
        m_uiSynchronizationContext.Post(_ =>
        {
            if (m_disposed || m_session.Connected)
                return;

            Log("Directory connection lost.");
            UpdateState();
        }, null);
    }

    private async void Perform(Func<Task> operation)
    {
        if (m_busy || m_disposed)
            return;

        m_busy = true;
        UpdateState();

        try
        {
            await operation();
        }
        catch (OperationCanceledException) when (m_cancellation?.IsCancellationRequested == true)
        {
            Log("Operation cancelled.");
        }
        catch (Exception error)
        {
            Log("Error: " + error.GetBaseException().Message);
        }
        finally
        {
            await m_cancelling;

            m_logTimer.Stop();
            FlushLog();

            m_cancellation?.Dispose();
            m_cancellation = null;
            m_execution = Task.CompletedTask;
            m_cancelling = Task.CompletedTask;

            m_busy = false;

            UpdateState();
        }
    }

    private async Task ConnectAsync()
    {
        if (m_session.Connected)
        {
            await Task.Run(m_session.Disconnect);
            Log("Disconnected.");

            return;
        }

        string host = Server.Trim();
        string user = Username.Trim();
        using SecureString password = m_dialogs.TakePassword();

        Log($"Connecting to {host} as {user}...");

        try
        {
            await m_session.ConnectAsync(host, user, password);
        }
        catch (OperationCanceledException)
        {
            Log("Connection cancelled or timed out.");
            return;
        }

        Log($"Connected to {host} as {user}.");
    }

    private async Task OpenAsync()
    {
        foreach (string path in m_dialogs.SelectFiles())
        {
            try
            {
                await LoadAsync(path);
            }
            catch (Exception error)
            {
                Log($"{path}: {error.GetBaseException().Message}");
            }
        }
    }

    private async Task LoadAsync(string path)
    {
        Log($"Compiling {path}");
        var timer = Stopwatch.StartNew();

        MacroViewModel previous = Files.FirstOrDefault(
            x => string.Equals(x.FilePath, path, StringComparison.OrdinalIgnoreCase));
        MacroFile file = await Task.Run(() => new MacroFile(path, previous?.File));
        var document = new MacroViewModel(file, previous);

        if (previous == null)
            Files.Add(document);
        else
            Files[Files.IndexOf(previous)] = document;

        Selected = document;

        PostLog($"{file.Details.CompilationStatus} in {timer.ElapsedMilliseconds} ms");

        foreach (var issue in file.Details.Errors)
        {
            PostLog($"{file.Path}({issue.Line},{issue.Column}): {issue.Severity} {issue.Id} {issue.Message}");
        }

        foreach (string input in document.IgnoredInputs)
        {
            PostLog($"{input} isn't a Macro Studio input. The property keeps its value from the macro.");
        }

        if (!file.Details.IsSuccess && file.Details.Errors.Count == 0)
            PostLog(file.Details.ErrorDetails);

        FlushLog();
    }

    private async Task RunAsync()
    {
        MacroViewModel document = Selected;
        string name = IsHosted ? document.EntityName.Trim() : null;
        var inputs = document.ReadInputs();

        string target = $"{document.FilePath}\nDirectory: {Server}\nUser: {Username}";

        bool Confirm(string action) => m_dialogs.ConfirmRun($"{action}\n\n{target}");

        if (!IsHosted && !Confirm(Hint))
            return;

        m_cancellation = new CancellationTokenSource();
        StopCommand.RaiseCanExecuteChanged();

        var timer = Stopwatch.StartNew();

        Log(IsHosted ? $"Looking up macro {name}..." : $"Running {document.Name} locally...");

        m_logTimer.Start();

        m_execution = m_session.ExecuteAsync(
            document.File, Mode, name, inputs, PostLog, Confirm, m_cancellation.Token);
        await m_execution;

        if (!IsHosted)
            Log($"Completed in {timer.ElapsedMilliseconds} ms.");
    }

    private void Stop()
    {
        if (!StopCommand.CanExecute())
            return;

        Log("Cancellation requested. Waiting for execution to end.");

        if (IsHosted)
            m_cancellation.Cancel();
        else
            m_cancelling = Task.Run(CancelLocal);

        StopCommand.RaiseCanExecuteChanged();
    }

    private void CancelLocal()
    {
        // Local macros can register callbacks that block or throw on the cancelling thread.
        try
        {
            m_cancellation.Cancel();
        }
        catch (AggregateException error)
        {
            PostLog($"Cancellation callback failed: {error.GetBaseException().Message}");
        }
    }

    private void PostLog(string message)
    {
        if (!m_disposed)
            m_log.Enqueue(message);
    }

    private void Log(string message)
    {
        PostLog(message);
        FlushLog();
    }

    private void FlushLog()
    {
        Output = m_log.Drain(Output);
    }

    public bool CanClose()
    {
        if (m_busy)
            Log("Wait for the current operation to finish before closing.");

        return !m_busy;
    }

    public void Dispose()
    {
        if (m_disposed)
            return;

        m_disposed = true;
        m_logTimer.Stop();
        m_session.ConnectionLost -= OnConnectionLost;

        // A confirmed close can precede both the end of Execute and its cancellation callbacks.
        if (m_execution.IsCompleted && m_cancelling.IsCompleted)
            m_session.Dispose();
        else
            _ = Task.WhenAll(m_execution, m_cancelling)
                .ContinueWith(_ => m_session.Dispose(), TaskScheduler.Default);
    }
}
