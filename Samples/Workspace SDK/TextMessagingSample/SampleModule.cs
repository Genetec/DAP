// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System.Collections.Generic;
using Sdk;
using Sdk.Workspace.Modules;
using Sdk.Workspace.Monitors;
using Sdk.Workspace.Services;

public sealed class SampleModule : Module
{
    private readonly Dictionary<Monitor, MessagingNotification> m_notifications = new();
    private MessagingSession m_session;
    private MessagingNotification m_activeNotification;
    private bool m_loaded;

    public override void Load()
    {
        if (Workspace.ApplicationType != ApplicationType.SecurityDesk)
            return;

        m_loaded = true;
        Workspace.Sdk.LoggedOn += OnLoggedOn;
        Workspace.Sdk.LoggedOff += OnLoggedOff;

        if (Workspace.Sdk.IsConnected)
            StartSession();
    }

    public override void Unload()
    {
        m_loaded = false;
        Workspace.Sdk.LoggedOn -= OnLoggedOn;
        Workspace.Sdk.LoggedOff -= OnLoggedOff;
        EndSession();
    }

    private void OnLoggedOn(object sender, LoggedOnEventArgs e) =>
        Dispatcher.InvokeAsync(StartSession);

    private void OnLoggedOff(object sender, LoggedOffEventArgs e) =>
        Dispatcher.InvokeAsync(EndSession);

    private void StartSession()
    {
        if (!m_loaded || m_session != null || !Workspace.Sdk.IsConnected)
            return;

        var notifications = Workspace.Services.Get<IBackgroundProcessNotificationService>();
        m_session = new MessagingSession(Workspace.Sdk, Dispatcher);
        var conversation = new ConversationViewModel(m_session, notifications);
        m_session.Start();

        foreach (Monitor monitor in Workspace.Monitors)
        {
            var notification = new MessagingNotification(conversation, monitor, OpenMessages);
            notification.Initialize(Workspace);
            monitor.Notifications.Add(notification);
            m_notifications.Add(monitor, notification);
        }
    }

    private void OpenMessages(MessagingNotification notification)
    {
        if (m_activeNotification != notification)
        {
            m_activeNotification?.ClosePopup();
            m_activeNotification = notification;
        }
        notification.ShowPopup();
    }

    private void EndSession()
    {
        m_session?.Dispose();
        m_session = null;
        m_activeNotification = null;

        foreach (var entry in m_notifications)
        {
            entry.Key.Notifications.Remove(entry.Value);
            entry.Value.Dispose();
        }
        m_notifications.Clear();
    }
}
