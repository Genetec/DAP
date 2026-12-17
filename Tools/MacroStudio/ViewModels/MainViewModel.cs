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

    private MacroExecution m_execution;

    private readonly DispatcherTimer m_logTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly StudioLog m_log = new();

    private bool m_isIdle = true;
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
        set => SetProperty(ref m_selected, value);
    }

    public ExecutionMode Mode
    {
        get => m_mode;
        set
        {
            if (!IsIdle || !SetProperty(ref m_mode, value))
                return;

            RaisePropertyChanged(nameof(IsHosted));
            RaisePropertyChanged(nameof(RunLabel));
            RaisePropertyChanged(nameof(Hint));
        }
    }

    public bool CanCloseAfterStop => !IsHosted && m_execution?.StopRequested == true;

    public bool IsHosted => Mode == ExecutionMode.Hosted;

    public bool IsIdle
    {
        get => m_isIdle;
        private set
        {
            if (SetProperty(ref m_isIdle, value))
                RaisePropertyChanged(nameof(CanEditCredentials));
        }
    }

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
            .ObservesProperty(() => IsIdle)
            .ObservesProperty(() => Server)
            .ObservesProperty(() => Username);

        OpenCommand = new DelegateCommand(() => Perform(OpenAsync), () => IsIdle)
            .ObservesProperty(() => IsIdle);

        ReloadCommand = new DelegateCommand(() => Perform(() => LoadAsync(Selected.FilePath)),
            () => IsIdle && Selected != null)
            .ObservesProperty(() => IsIdle)
            .ObservesProperty(() => Selected);

        ResetCommand = new DelegateCommand(() => Selected.Reset(), () => IsIdle && Selected?.IsValid == true)
            .ObservesProperty(() => IsIdle)
            .ObservesProperty(() => Selected);

        RunCommand = new DelegateCommand(() => Perform(RunAsync), CanRun)
            .ObservesProperty(() => IsIdle)
            .ObservesProperty(() => Mode)
            .ObservesProperty(() => Selected.EntityName)
            .ObservesProperty(() => Selected.HasValidInputs);

        StopCommand = new DelegateCommand(Stop, () => m_execution?.CanStop == true);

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

    private void UpdateConnection()
    {
        RaisePropertyChanged(nameof(CanEditCredentials));
        RaisePropertyChanged(nameof(Status));
        RaisePropertyChanged(nameof(ConnectionLabel));
        RaisePropertyChanged(nameof(Hint));

        // Connection changes come from the SDK, not a bindable property.
        ConnectCommand.RaiseCanExecuteChanged();
        RunCommand.RaiseCanExecuteChanged();
    }

    private void OnConnectionLost()
    {
        m_uiSynchronizationContext.Post(_ =>
        {
            if (m_disposed || m_session.Connected)
                return;

            Log("Directory connection lost.");
            UpdateConnection();
        }, null);
    }

    private async void Perform(Func<Task> operation)
    {
        if (!IsIdle || m_disposed)
            return;

        IsIdle = false;

        try
        {
            await operation();
        }
        catch (Exception error)
        {
            Log("Error: " + error.GetBaseException().Message);
        }
        finally
        {
            IsIdle = true;
        }
    }

    private async Task ConnectAsync()
    {
        try
        {
            if (m_session.Connected)
            {
                await Task.Run(m_session.Disconnect);
                Log("Disconnected.");
                return;
            }

            await LogOnAsync();
        }
        finally
        {
            UpdateConnection();
        }
    }

    private async Task LogOnAsync()
    {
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

        foreach (string message in document.GetDiagnostics(timer.ElapsedMilliseconds))
            PostLog(message);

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

        var timer = Stopwatch.StartNew();
        Log(IsHosted ? $"Looking up macro {name}..." : $"Running {document.Name} locally...");

        m_execution = new MacroExecution(Mode, PostLog);
        m_logTimer.Start();

        try
        {
            Task run = m_execution.RunAsync(token => m_session.ExecuteAsync(
                document.File, Mode, name, inputs, PostLog, Confirm, token));
            StopCommand.RaiseCanExecuteChanged();
            await run;

            if (!IsHosted)
                Log($"Completed in {timer.ElapsedMilliseconds} ms.");
        }
        catch (OperationCanceledException) when (m_execution.StopRequested)
        {
            Log("Operation cancelled.");
        }
        finally
        {
            m_execution = null;
            StopCommand.RaiseCanExecuteChanged();
            m_logTimer.Stop();
            FlushLog();
        }
    }

    private void Stop()
    {
        m_execution?.Stop();
        StopCommand.RaiseCanExecuteChanged();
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
        if (!IsIdle)
            Log("Wait for the current operation to finish before closing.");

        return IsIdle;
    }

    public void Dispose()
    {
        if (m_disposed)
            return;

        m_disposed = true;
        m_logTimer.Stop();
        m_session.ConnectionLost -= OnConnectionLost;

        if (m_execution == null)
            m_session.Dispose();
        else
            m_execution.DisposeSessionWhenFinished(m_session);
    }
}
