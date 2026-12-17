// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System.Linq;
using System.Windows;
using System.Windows.Controls;

public partial class ConversationView : UserControl
{
    private readonly ConversationViewModel m_conversation;

    public ConversationView(ConversationViewModel conversation)
    {
        InitializeComponent();
        DataContext = m_conversation = conversation;

        Loaded += async (_, _) => await conversation.LoadRecipientsAsync();
        IsKeyboardFocusWithinChanged += (_, _) =>
        {
            conversation.IsActive = IsKeyboardFocusWithin;
            if (conversation.IsActive)
                conversation.MarkSeen();
        };
        Unloaded += (_, _) => conversation.IsActive = false;
    }

    private void OnHistoryScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeightChange > 0 && e.OriginalSource is ScrollViewer viewer)
            viewer.ScrollToEnd();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        m_conversation.SelectedRecipients = Clients.SelectedItems.Cast<Recipient>().ToArray();
}
