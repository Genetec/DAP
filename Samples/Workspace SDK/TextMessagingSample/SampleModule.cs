// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System.Collections.Generic;
using Sdk;
using Sdk.Workspace.Modules;
using Sdk.Workspace.Monitors;

public sealed class SampleModule : Module
{
    private readonly List<MessagingNotification> m_notifications = new();
    private MessagingService m_messaging;
    private MessagingNotification m_activeNotification;
    private ConversationViewModel m_conversation;

    public override void Load()
    {
        if (Workspace.ApplicationType != ApplicationType.SecurityDesk)
            return;

        var messaging = new MessagingService();
        messaging.Initialize(Workspace);
        Workspace.Services.Register(messaging);

        m_messaging = messaging;
        Workspace.Sdk.LoggedOn += OnLoggedOn;
        Workspace.Sdk.LoggedOff += OnLoggedOff;

        StartSession();
    }

    public override void Unload()
    {
        if (m_messaging == null)
            return;

        Workspace.Sdk.LoggedOn -= OnLoggedOn;
        Workspace.Sdk.LoggedOff -= OnLoggedOff;
        EndSession();

        Workspace.Services.Unregister(m_messaging);
        m_messaging.Dispose();
        m_messaging = null;
    }

    private void OnLoggedOn(object sender, LoggedOnEventArgs e) => StartSession();

    private void OnLoggedOff(object sender, LoggedOffEventArgs e) => EndSession();

    private void StartSession()
    {
        if (m_messaging == null || m_conversation != null || !Workspace.Sdk.IsConnected)
            return;

        m_messaging.StartSession();
        m_conversation = new ConversationViewModel(Workspace);

        foreach (Monitor monitor in Workspace.Monitors)
        {
            var notification = new MessagingNotification(m_conversation, monitor, OpenMessages);
            notification.Initialize(Workspace);
            monitor.Notifications.Add(notification);
            m_notifications.Add(notification);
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
        if (m_conversation == null)
            return;

        m_activeNotification = null;

        foreach (var notification in m_notifications)
        {
            notification.Monitor.Notifications.Remove(notification);
            notification.Dispose();
        }

        m_notifications.Clear();
        m_conversation.Dispose();
        m_conversation = null;
        m_messaging.EndSession();
    }
}
