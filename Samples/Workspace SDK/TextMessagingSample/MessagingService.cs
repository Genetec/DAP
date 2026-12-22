// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Sdk;
using Sdk.Queries;
using Sdk.Workflows;
using Sdk.Workspace;
using Sdk.Workspace.Services;
using Application = Sdk.Entities.Application;

internal sealed class MessagingService : IMessagingService, IDisposable
{
    private readonly ObservableCollection<Recipient> m_recipients = new();
    private IEngine m_sdk;
    private IBackgroundProcessNotificationService m_notifications;
    private Dispatcher m_dispatcher;
    private Guid m_userId;
    private int m_sessionVersion;

    private bool IsSessionActive => m_userId != Guid.Empty && m_sdk.LoginManager.LoggedUserGuid == m_userId;

    public ReadOnlyObservableCollection<Recipient> Recipients { get; private set; }

    public event EventHandler<MessageReceivedEventArgs> MessageReceived;

    public void Initialize(Workspace workspace)
    {
        m_sdk = workspace.Sdk;
        m_notifications = workspace.Services.Get<IBackgroundProcessNotificationService>();
        m_dispatcher = workspace.Dispatcher;
        Recipients = new ReadOnlyObservableCollection<Recipient>(m_recipients);

        m_sdk.RequestManager.AddAsyncRequestHandler<TextMessage, bool>(ReceiveAsync);
        m_sdk.EntitiesAdded += OnEntitiesChanged;
        m_sdk.EntitiesInvalidated += OnEntitiesChanged;
        m_sdk.EntitiesRemoved += OnEntitiesChanged;
    }

    public void Dispose()
    {
        m_sdk.EntitiesAdded -= OnEntitiesChanged;
        m_sdk.EntitiesInvalidated -= OnEntitiesChanged;
        m_sdk.EntitiesRemoved -= OnEntitiesChanged;
        m_sdk.RequestManager.RemoveAsyncRequestHandler<TextMessage, bool>(ReceiveAsync);
    }

    internal void StartSession()
    {
        // A reconnect can sign in the same user while earlier callbacks are still queued.
        m_sessionVersion++;
        m_userId = m_sdk.LoginManager.LoggedUserGuid;

        _ = LoadRecipientsAsync(m_sessionVersion);
    }

    internal void EndSession()
    {
        m_userId = Guid.Empty;
        m_recipients.Clear();
    }

    private bool IsCurrentSession(int version) => version == m_sessionVersion && IsSessionActive;

    public Task<bool> SendAsync(Recipient recipient, string text)
    {
        if (!IsSessionActive)
            throw new InvalidOperationException("The messaging session has ended.");

        var message = new TextMessage { RecipientUser = recipient.UserId, Text = text };
        return m_sdk.RequestManager.SendRequestAsync<TextMessage, bool>(recipient.ApplicationId, message);
    }

    private Task<bool> ReceiveAsync(TextMessage message, RequestManagerContext caller)
    {
        int version = m_sessionVersion;
        Guid senderUserId = caller.SourceUser;
        Guid senderApplicationId = caller.SourceApplication;

        return m_dispatcher.InvokeAsync(() =>
            IsCurrentSession(version) && Receive(message, senderUserId, senderApplicationId)).Task;
    }

    private bool Receive(TextMessage message, Guid senderUserId, Guid senderApplicationId)
    {
        if (message == null || message.RecipientUser != m_userId)
            return false;

        if (string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > TextMessage.MaxLength)
            return false;

        Application app = m_sdk.GetEntity<Application>(senderApplicationId);
        if (app == null || app.ApplicationType != ApplicationType.SecurityDesk || app.LoggedUserGuid != senderUserId)
            return false;

        MessageReceived?.Invoke(this, new MessageReceivedEventArgs
        {
            SenderUserId = senderUserId,
            SenderApplicationId = senderApplicationId,
            SenderName = app.LoggedUser?.Name ?? senderUserId.ToString(),
            ApplicationName = app.Name,
            Text = message.Text
        });

        return true;
    }

    private async Task LoadRecipientsAsync(int version)
    {
        bool success;

        try
        {
            var query = (EntityConfigurationQuery)m_sdk.ReportManager.CreateReportQuery(ReportType.EntityConfiguration);
            query.EntityTypeFilter.Add(EntityType.Application);

            QueryCompletedEventArgs result = await Task.Factory.FromAsync(query.BeginQuery, query.EndQuery, null)
                .ConfigureAwait(false);
            success = result.Success;
        }
        catch (SdkException)
        {
            success = false;
        }

        await UpdateRecipientsAsync(version, PopulateRecipients);

        void PopulateRecipients()
        {
            if (!success)
            {
                m_notifications.Notify("Could not load the list of recipients.");
                return;
            }

            foreach (Application app in m_sdk.GetEntities<Application>(EntityType.Application))
                UpdateRecipient(app.Guid);
        }
    }

    private async void OnEntitiesChanged(object sender, EntitiesUpdateEventArgs e)
    {
        int version = m_sessionVersion;
        var applicationIds = new HashSet<Guid>();
        var userIds = new HashSet<Guid>();

        foreach (var entity in e.Entities)
        {
            if (entity.EntityType == EntityType.Application)
                applicationIds.Add(entity.EntityGuid);
            else if (entity.EntityType == EntityType.User)
                userIds.Add(entity.EntityGuid);
        }

        if (applicationIds.Count == 0 && userIds.Count == 0)
            return;

        await UpdateRecipientsAsync(version, UpdateAffectedRecipients);

        void UpdateAffectedRecipients()
        {
            if (userIds.Count > 0)
            {
                foreach (Recipient recipient in Recipients)
                {
                    if (userIds.Contains(recipient.UserId))
                        applicationIds.Add(recipient.ApplicationId);
                }
            }

            foreach (Guid applicationId in applicationIds)
                UpdateRecipient(applicationId);
        }
    }

    private async Task UpdateRecipientsAsync(int version, Action update)
    {
        try
        {
            await m_dispatcher.InvokeAsync(ApplyChanges);
        }
        catch (TaskCanceledException) when (m_dispatcher.HasShutdownStarted)
        {
            return;
        }

        void ApplyChanges()
        {
            if (!IsCurrentSession(version))
                return;

            try
            {
                update();
            }
            catch (SdkException)
            {
                if (IsCurrentSession(version))
                    m_notifications.Notify("Could not update the list of recipients.");
            }
        }
    }

    private void UpdateRecipient(Guid applicationId)
    {
        if (applicationId == m_sdk.ClientGuid)
            return;

        Recipient recipient = Recipients.FirstOrDefault(r => r.ApplicationId == applicationId);

        Application app = m_sdk.GetEntity<Application>(applicationId, false);

        var user = app is { ApplicationType: ApplicationType.SecurityDesk, IsOnline: true }
            ? app.LoggedUser
            : null;

        if (recipient != null)
        {
            if (recipient.UserId == user?.Guid)
            {
                recipient.UpdateName(app, user);
                return;
            }

            m_recipients.Remove(recipient);
        }

        if (user != null)
            m_recipients.Add(new Recipient(app, user));
    }
}
