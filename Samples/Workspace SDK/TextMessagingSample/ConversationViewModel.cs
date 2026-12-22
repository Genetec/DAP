// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Prism.Commands;
using Prism.Mvvm;
using Sdk.Workspace;
using Sdk.Workspace.Services;

public sealed class ConversationViewModel : BindableBase, IDisposable
{
    private readonly IMessagingService m_messaging;
    private readonly IBackgroundProcessNotificationService m_notifications;
    private bool m_isBusy;
    private int m_unreadCount;
    private string m_messageText = string.Empty;
    private Recipient[] m_selectedRecipients = Array.Empty<Recipient>();

    public ConversationViewModel(Workspace workspace)
    {
        m_messaging = workspace.Services.Get<IMessagingService>();
        m_notifications = workspace.Services.Get<IBackgroundProcessNotificationService>();

        m_messaging.MessageReceived += OnMessageReceived;

        SendCommand = new DelegateCommand(async () => await SendAsync(), CanSend)
            .ObservesProperty(() => IsBusy)
            .ObservesProperty(() => MessageText)
            .ObservesProperty(() => SelectedRecipients);
    }

    public ReadOnlyObservableCollection<Recipient> Recipients => m_messaging.Recipients;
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
    public bool IsBusy { get => m_isBusy; private set => SetProperty(ref m_isBusy, value); }
    public int UnreadCount { get => m_unreadCount; private set => SetProperty(ref m_unreadCount, value); }

    public void MarkSeen() => UnreadCount = 0;

    public void Dispose()
    {
        m_messaging.MessageReceived -= OnMessageReceived;
    }

    private void OnMessageReceived(object sender, MessageReceivedEventArgs e)
    {
        Messages.Add($"{DateTime.Now:t}  {e.SenderName} ({e.ApplicationName}): {e.Text}");

        if (IsActive)
            return;

        UnreadCount++;
        m_notifications.Notify($"New message from {e.SenderName}.");
    }

    private bool CanSend() =>
        !IsBusy &&
        SelectedRecipients.Length > 0 &&
        !string.IsNullOrWhiteSpace(MessageText);

    private async Task SendAsync()
    {
        Recipient[] recipients = SelectedRecipients;
        string text = MessageText.Trim();

        MessageText = string.Empty;
        IsBusy = true;

        try
        {
            Messages.Add($"{DateTime.Now:t}  You to {string.Join(", ", recipients.Select(r => r.Name))}: {text}");
            await Task.WhenAll(recipients.Select(SendToClientAsync));
        }
        finally
        {
            IsBusy = false;
        }

        async Task SendToClientAsync(Recipient recipient)
        {
            string recipientName = recipient.Name;
            bool accepted;

            try
            {
                accepted = await m_messaging.SendAsync(recipient, text);
            }
            catch (Exception)
            {
                Messages.Add($"Delivery to {recipientName} could not be confirmed.");
                return;
            }

            Messages.Add(accepted
                ? $"Delivered to {recipientName}."
                : $"Message not delivered to {recipientName}.");
        }
    }
}
