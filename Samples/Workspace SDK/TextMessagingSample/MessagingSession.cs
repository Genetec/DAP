// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Sdk;
using Sdk.Queries;
using Sdk.Workflows;
using Application = Sdk.Entities.Application;

public sealed class MessagingSession : IDisposable
{
    private readonly IEngine m_sdk;
    private readonly Dispatcher m_dispatcher;
    private readonly Guid m_user;
    private bool m_started;

    public MessagingSession(IEngine sdk, Dispatcher dispatcher)
    {
        m_sdk = sdk;
        m_dispatcher = dispatcher;
        m_user = sdk.LoggedUser.Guid;
    }

    public ObservableCollection<Recipient> Recipients { get; } = new();
    public bool IsCurrent => m_started && m_sdk.IsConnected && m_sdk.LoggedUser?.Guid == m_user;

    public event Action<string, string, string> MessageReceived;

    public void Start()
    {
        if (m_started)
            return;

        m_sdk.RequestManager.AddAsyncRequestHandler<TextMessage, bool>(ReceiveAsync);
        m_sdk.EntitiesAdded += OnEntitiesChanged;
        m_sdk.EntitiesInvalidated += OnEntitiesChanged;
        m_sdk.EntitiesRemoved += OnEntitiesChanged;
        m_started = true;
    }

    public void Dispose()
    {
        if (!m_started)
            return;

        m_started = false;
        m_sdk.EntitiesAdded -= OnEntitiesChanged;
        m_sdk.EntitiesInvalidated -= OnEntitiesChanged;
        m_sdk.EntitiesRemoved -= OnEntitiesChanged;
        m_sdk.RequestManager.RemoveAsyncRequestHandler<TextMessage, bool>(ReceiveAsync);
        MessageReceived = null;
    }

    public Task<bool> SendAsync(Recipient recipient, string text)
    {
        var message = new TextMessage { RecipientUser = recipient.UserId, Text = text };
        return m_sdk.RequestManager.SendRequestAsync<TextMessage, bool>(recipient.ApplicationId, message);
    }

    private Task<bool> ReceiveAsync(TextMessage message, RequestManagerContext caller)
    {
        Guid sender = caller.SourceUser;
        Guid application = caller.SourceApplication;
        return m_dispatcher.InvokeAsync(() => Receive(message, sender, application)).Task;
    }

    private bool Receive(TextMessage message, Guid sender, Guid application)
    {
        if (!IsCurrent || message == null || message.RecipientUser != m_user ||
            string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > 1000)
            return false;

        Application app = m_sdk.GetEntity<Application>(application);
        if (app == null || app.ApplicationType != ApplicationType.SecurityDesk || app.LoggedUserGuid != sender)
            return false;

        string name = app.LoggedUser?.Name ?? sender.ToString();
        MessageReceived?.Invoke(name, app.Name, message.Text);
        return true;
    }

    public async Task LoadRecipientsAsync()
    {
        var query = (EntityConfigurationQuery)m_sdk.ReportManager.CreateReportQuery(ReportType.EntityConfiguration);
        query.EntityTypeFilter.Add(EntityType.Application);
        query.DownloadAllRelatedData = true;
        QueryCompletedEventArgs result = await Task.Factory.FromAsync(query.BeginQuery, query.EndQuery, null);
        if (!IsCurrent)
            return;
        if (!result.Success)
            throw new InvalidOperationException(result.Error.ToString());

        foreach (Application app in m_sdk.GetEntities<Application>(EntityType.Application))
            UpdateRecipient(app.Guid);
    }

    private void OnEntitiesChanged(object sender, EntitiesUpdateEventArgs e)
    {
        Guid[] applicationIds = e.Entities
            .Where(entity => entity.EntityType == EntityType.Application)
            .Select(entity => entity.EntityGuid)
            .Distinct()
            .ToArray();
        if (applicationIds.Length == 0)
            return;

        m_dispatcher.InvokeAsync(() =>
        {
            if (!IsCurrent)
                return;

            foreach (Guid applicationId in applicationIds)
                UpdateRecipient(applicationId);
        });
    }

    private void UpdateRecipient(Guid applicationId)
    {
        if (!IsCurrent || applicationId == m_sdk.ClientGuid)
            return;

        Recipient recipient = Recipients.FirstOrDefault(r => r.ApplicationId == applicationId);
        Application app = m_sdk.GetEntity<Application>(applicationId, false);
        Sdk.Entities.User user = app != null && app.ApplicationType == ApplicationType.SecurityDesk && app.IsOnline
            ? app.LoggedUser : null;

        if (recipient != null)
        {
            if (recipient.UserId == user?.Guid)
                return;

            Recipients.Remove(recipient);
        }

        if (user != null)
            Recipients.Add(new Recipient(app, user));
    }
}
