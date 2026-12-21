// Copyright 2025 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using Genetec.Dap.CodeSamples.Server;
using Genetec.Sdk;
using Genetec.Sdk.Workspace.Pages;
using Genetec.Sdk.Workspace.Services;
using Microsoft.Win32;
using Prism.Commands;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Role = Genetec.Sdk.Entities.Role;
using SystemConfiguration = Genetec.Sdk.Entities.SystemConfiguration;

namespace Genetec.Dap.CodeSamples.Client;

internal sealed class FileTransferPage : ConfigPage, IDisposable
{
    private Guid m_roleId;
    private SystemConfiguration m_configuration;
    private int m_fileListChangedId;
    private bool m_active;
    private bool m_disposed;
    private bool m_isBusy;
    private int m_refreshVersion;
    private ServerFile[] m_files = Array.Empty<ServerFile>();
    private ServerFile m_selectedFile;
    private IFileTransferService m_fileTransferService;
    private IBackgroundProcessNotificationService m_notifications;

    public FileTransferPage()
    {
        Dispatcher.Invoke(InitializeCommands);
    }

    private void InitializeCommands()
    {
        UploadCommand = new DelegateCommand(
            () => _ = UploadAsync(),
            () => CanTransfer && CanEditFiles)
            .ObservesProperty(() => CanTransfer);

        DownloadCommand = new DelegateCommand(
            () => _ = DownloadAsync(),
            () => CanTransfer && CanViewFiles && SelectedFile != null)
            .ObservesProperty(() => CanTransfer)
            .ObservesProperty(() => SelectedFile);

        DeleteCommand = new DelegateCommand(
            () => _ = DeleteAsync(),
            () => CanTransfer && CanEditFiles && SelectedFile != null)
            .ObservesProperty(() => CanTransfer)
            .ObservesProperty(() => SelectedFile);
    }

    public DelegateCommand UploadCommand { get; private set; }
    public DelegateCommand DownloadCommand { get; private set; }
    public DelegateCommand DeleteCommand { get; private set; }

    public bool CanTransfer => m_active && m_roleId != Guid.Empty && !IsBusy;

    private bool CanViewFiles =>
        m_roleId != Guid.Empty && Workspace.Sdk.IsConnected &&
        Workspace.Sdk.SecurityManager.IsPrivilegeGranted(SdkPrivilege.ViewRoleProperties.Id, m_roleId);

    private bool CanEditFiles =>
        m_roleId != Guid.Empty && Workspace.Sdk.IsConnected &&
        Workspace.Sdk.SecurityManager.IsPrivilegeGranted(SdkPrivilege.EditRoleProperties.Id, m_roleId);

    protected override EntityType EntityType => EntityType.Role;

    protected override Guid Entity
    {
        set
        {
            if (m_disposed)
                return;

            var role = Workspace.Sdk.GetEntity(value) as Role;
            Guid roleId = role?.SubType == SamplePluginDescriptor.TypeId ? value : Guid.Empty;

            if (m_roleId != roleId)
            {
                m_roleId = roleId;
                ClearFiles();
                OnPropertyChanged(nameof(CanTransfer));
            }

            IsVisible = m_roleId != Guid.Empty;
        }
    }

    private bool IsBusy
    {
        get => m_isBusy;
        set
        {
            m_isBusy = value;
            OnPropertyChanged(nameof(CanTransfer));
        }
    }

    public ServerFile[] Files
    {
        get => m_files;
        private set
        {
            m_files = value;
            OnPropertyChanged();
        }
    }

    public ServerFile SelectedFile
    {
        get => m_selectedFile;
        set
        {
            if (m_selectedFile == value)
                return;

            m_selectedFile = value;
            OnPropertyChanged();
        }
    }

    protected override void Initialize()
    {
        m_fileTransferService = Workspace.Services.Get<IFileTransferService>();
        m_notifications = Workspace.Services.Get<IBackgroundProcessNotificationService>();

        View = new FileTransferView { DataContext = this };
    }

    protected override void Activate()
    {
        if (m_active || m_disposed)
            return;

        m_active = true;

        m_configuration = Workspace.Sdk.GetEntity<SystemConfiguration>(SystemConfiguration.SystemConfigurationGuid);

        if (m_configuration != null)
        {
            m_configuration.CustomEventsChanged += OnCustomEventsChanged;
            UpdateFileListEventId(m_configuration);
        }

        Workspace.Sdk.AddToEventFilter(EventType.CustomEvent);
        Workspace.Sdk.EventReceived += OnEventReceived;

        ClearFiles();
        OnPropertyChanged(nameof(CanTransfer));

        _ = RefreshFilesAsync();
    }

    protected override void Deactivate()
    {
        if (!m_active)
            return;

        m_active = false;
        m_refreshVersion++;

        Workspace.Sdk.EventReceived -= OnEventReceived;

        if (m_configuration != null)
        {
            m_configuration.CustomEventsChanged -= OnCustomEventsChanged;
            m_configuration = null;
        }

        m_fileListChangedId = 0;
        OnPropertyChanged(nameof(CanTransfer));
    }

    public void Dispose()
    {
        if (m_disposed)
            return;

        m_disposed = true;
        Deactivate();
        IsVisible = false;
    }

    private void OnCustomEventsChanged(object sender, EventArgs args)
    {
        if (sender is SystemConfiguration configuration && ReferenceEquals(configuration, m_configuration))
            UpdateFileListEventId(configuration);
    }

    private void UpdateFileListEventId(SystemConfiguration configuration)
    {
        var definition = configuration.CustomEventService.CustomEvents.FirstOrDefault(e =>
            e.Name == Transfer.FileListChanged && e.SourceEntityType == EntityType.Role);

        m_fileListChangedId = definition?.Id ?? 0;
    }

    private void OnEventReceived(object sender, EventReceivedEventArgs args)
    {
        if (!m_active || m_fileListChangedId == 0)
            return;

        if (args is not CustomEventReceivedEventArgs occurrence)
            return;

        if (occurrence.SourceGuid != m_roleId || occurrence.CustomEventId != m_fileListChangedId)
            return;

        _ = RefreshFilesAsync();
    }

    private async Task UploadAsync()
    {
        Guid roleId = m_roleId;

        IsBusy = true;

        try
        {
            var dialog = new OpenFileDialog { Multiselect = true };

            if (dialog.ShowDialog() != true)
                return;

            foreach (string path in dialog.FileNames)
            {
                if (!m_active || m_roleId != roleId || !CanEditFiles)
                    return;

                await UploadFileAsync(path);
            }
        }
        catch (Exception)
        {
            m_notifications.Notify("Could not start the upload.");
        }
        finally
        {
            IsBusy = false;
        }

        async Task UploadFileAsync(string path)
        {
            string fileName = Path.GetFileName(path);

            try
            {
                bool uploaded = await m_fileTransferService.UploadAsync(roleId, path);

                m_notifications.Notify(uploaded
                    ? $"Uploaded {fileName}."
                    : $"{fileName} is unchanged. Upload skipped.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                m_notifications.Notify($"Could not upload {fileName}. {ex.Message}");
            }
            catch (Exception)
            {
                m_notifications.Notify($"Could not confirm the upload of {fileName}.");
            }
        }
    }

    private async Task DownloadAsync()
    {
        ServerFile file = SelectedFile;
        Guid roleId = m_roleId;

        IsBusy = true;

        try
        {
            Transfer.ValidateFileName(file.FileName);

            var dialog = new SaveFileDialog { FileName = file.FileName };

            if (dialog.ShowDialog() != true || !m_active || m_roleId != roleId || !CanViewFiles)
                return;

            await m_fileTransferService.DownloadAsync(roleId, file, dialog.FileName);

            m_notifications.Notify("Download complete.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            m_notifications.Notify($"Could not download {file.FileName}. {ex.Message}");
        }
        catch (Exception)
        {
            m_notifications.Notify($"Could not download {file.FileName} from the plugin role.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task DeleteAsync()
    {
        Guid roleId = m_roleId;
        ServerFile file = SelectedFile;

        IsBusy = true;

        try
        {
            bool deleted = await m_fileTransferService.DeleteAsync(roleId, file);

            if (deleted)
            {
                m_notifications.Notify($"Deleted {file.FileName}.");
                return;
            }

            m_notifications.Notify($"Could not delete {file.FileName}. The file changed or was removed.");

            if (m_active && roleId == m_roleId)
                await RefreshFilesAsync();
        }
        catch (Exception)
        {
            m_notifications.Notify($"Could not confirm the deletion of {file.FileName}.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ClearFiles()
    {
        SelectedFile = null;
        Files = Array.Empty<ServerFile>();
    }

    private async Task RefreshFilesAsync()
    {
        Guid roleId = m_roleId;
        int refreshVersion = ++m_refreshVersion;

        try
        {
            if (!CanViewFiles)
            {
                ClearFiles();
                return;
            }

            ServerFile[] files = await m_fileTransferService.GetFilesAsync(roleId);

            if (!IsCurrentRefresh())
                return;

            if (!CanViewFiles)
            {
                ClearFiles();
                return;
            }

            var selection = SelectedFile;
            Files = files;

            SelectedFile = Files.FirstOrDefault(file => file.Equals(selection));
        }
        catch (Exception ex)
        {
            if (!IsCurrentRefresh())
                return;

            ClearFiles();

            m_notifications.Notify(ex is IOException ? ex.Message : "Could not load the file list.");
        }

        bool IsCurrentRefresh() =>
            refreshVersion == m_refreshVersion && roleId == m_roleId;
    }
}
