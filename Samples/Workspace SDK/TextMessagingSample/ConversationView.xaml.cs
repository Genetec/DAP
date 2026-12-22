// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.TextMessaging;

using System.Linq;
using System.Windows.Controls;

public partial class ConversationView : UserControl
{
    public ConversationView(ConversationViewModel conversation)
    {
        InitializeComponent();

        DataContext = conversation;

        RecipientList.SelectionChanged += (_, _) =>
            conversation.SelectedRecipients = RecipientList.SelectedItems.Cast<Recipient>().ToArray();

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
        if (e.ExtentHeightChange <= 0 || e.OriginalSource is not ScrollViewer viewer)
            return;

        double previousHeight = e.ExtentHeight - e.ExtentHeightChange;
        double previousOffset = e.VerticalOffset - e.VerticalChange;
        double previousViewport = e.ViewportHeight - e.ViewportHeightChange;

        if (previousOffset + previousViewport >= previousHeight)
            viewer.ScrollToEnd();
    }
}
