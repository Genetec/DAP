// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;
using System.ComponentModel;
using Sdk.Controls;
using Sdk.Workspace.Monitors;
using Sdk.Workspace.Monitors.Notifications;

internal sealed class MessagingNotification : Notification
{
    private readonly ConversationViewModel m_conversation;
    private readonly Monitor m_monitor;
    private readonly MessagingNotificationView m_view;
    private PinnablePopup m_popup;

    public override string Name => "Messages";
    protected override bool HasNotifications => m_conversation.UnreadCount > 0;

    public MessagingNotification(ConversationViewModel conversation, Monitor monitor, Action<MessagingNotification> open)
    {
        m_conversation = conversation;
        m_monitor = monitor;
        m_view = new MessagingNotificationView { DataContext = conversation };
        m_view.OpenMessages.Click += (_, _) => open(this);
        View = m_view;
        conversation.PropertyChanged += OnConversationChanged;
    }

    public void ShowPopup()
    {
        if (m_popup == null)
        {
            m_conversation.SelectedRecipients = Array.Empty<Recipient>();
            m_popup = new PinnablePopup(Guid.NewGuid(), m_monitor.Window)
            {
                Header = Name,
                PlacementTarget = m_view.OpenMessages,
                PopupContent = new ConversationView(m_conversation)
            };
            m_popup.Initialize(Workspace);
        }

        m_popup.Show();
        m_conversation.MarkSeen();
    }

    public void ClosePopup()
    {
        m_popup?.Hide();
        m_popup?.Dispose();
        m_popup = null;
    }

    private void OnConversationChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConversationViewModel.UnreadCount))
            RefreshVisibility();
    }

    public override void Dispose()
    {
        m_conversation.PropertyChanged -= OnConversationChanged;
        ClosePopup();
        base.Dispose();
    }
}
