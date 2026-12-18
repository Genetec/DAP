// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Prism.Commands;
using Prism.Mvvm;
using Sdk.Workspace.Services;

public sealed class ConversationViewModel : BindableBase
{
    private readonly MessagingSession m_session;
    private readonly IBackgroundProcessNotificationService m_notifications;
    private bool m_isReady = true;
    private bool m_recipientsLoaded;
    private int m_unreadCount;
    private string m_messageText = string.Empty;
    private Recipient[] m_selectedRecipients = Array.Empty<Recipient>();

    public ConversationViewModel(MessagingSession session, IBackgroundProcessNotificationService notifications)
    {
        m_session = session;
        m_notifications = notifications;
        m_session.MessageReceived += OnMessageReceived;

        SendCommand = new DelegateCommand(async () => await SendAsync(), CanSend)
            .ObservesProperty(() => IsReady)
            .ObservesProperty(() => MessageText)
            .ObservesProperty(() => SelectedRecipients);
    }

    public ObservableCollection<Recipient> Recipients => m_session.Recipients;
    public ObservableCollection<string> Messages { get; } = new();
    public DelegateCommand SendCommand { get; }

    public string MessageText
    {
        get => m_messageText;
        set => SetProperty(ref m_messageText, value);
    }

    public Recipient[] SelectedRecipients
    {
        get => m_selectedRecipients;
        set => SetProperty(ref m_selectedRecipients, value);
    }

    public bool IsActive { get; set; }
    public bool IsReady { get => m_isReady; private set => SetProperty(ref m_isReady, value); }
    public int UnreadCount { get => m_unreadCount; private set => SetProperty(ref m_unreadCount, value); }

    public void MarkSeen() => UnreadCount = 0;

    public async Task LoadRecipientsAsync()
    {
        if (m_recipientsLoaded || !IsReady || !m_session.IsCurrent)
            return;

        IsReady = false;
        try
        {
            await m_session.LoadRecipientsAsync();
            m_recipientsLoaded = true;
        }
        catch (Exception ex)
        {
            if (m_session.IsCurrent)
                m_notifications.Notify($"Could not load recipients: {ex.Message}");
        }
        finally
        {
            IsReady = true;
        }
    }

    private void OnMessageReceived(string name, string applicationName, string text)
    {
        Messages.Add($"{DateTime.Now:t}  {name} ({applicationName}): {text}");
        if (!IsActive)
        {
            UnreadCount++;
            try
            {
                m_notifications.Notify($"New message from {name}: {text}");
            }
            catch (Exception)
            {
                // The message is already in the conversation. A failed popup must not change the reply.
                Messages.Add("Security Desk could not display the message notification.");
            }
        }
    }

    private bool CanSend() =>
        IsReady &&
        SelectedRecipients.Length > 0 &&
        !string.IsNullOrWhiteSpace(MessageText) &&
        m_session.IsCurrent;

    private async Task SendAsync()
    {
        if (!CanSend())
            return;

        Recipient[] recipients = SelectedRecipients;
        string text = MessageText.Trim();

        MessageText = string.Empty;
        IsReady = false;

        try
        {
            Messages.Add($"{DateTime.Now:t}  You to {string.Join(", ", recipients.Select(r => r.Name))}: {text}");
            await Task.WhenAll(recipients.Select(r => SendToClientAsync(r, text)));
        }
        finally
        {
            IsReady = true;
        }
    }

    private async Task SendToClientAsync(Recipient recipient, string text)
    {
        try
        {
            bool received = await m_session.SendAsync(recipient, text);
            Messages.Add(received ? $"Delivered to {recipient.Name}." : $"Rejected by {recipient.Name}.");
        }
        catch (Exception ex)
        {
            Messages.Add($"Delivery to {recipient.Name} not confirmed: {ex.Message}");
        }
    }
}
