// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Services;

using System;
using System.Collections.Generic;
using System.Text;

internal sealed class StudioLog
{
    private const int s_logLimit = 100000;

    private readonly Queue<string> m_pending = new();
    private int m_pendingCharacters;
    private int m_dropped;

    public void Clear()
    {
        lock (m_pending)
        {
            m_pending.Clear();
            m_pendingCharacters = 0;
            m_dropped = 0;
        }
    }

    public void Enqueue(string message)
    {
        lock (m_pending)
        {
            string line = $"{DateTime.Now:HH:mm:ss}  {message}{Environment.NewLine}";

            if (line.Length > s_logLimit)
                line = line.Substring(line.Length - s_logLimit);

            while (m_pendingCharacters + line.Length > s_logLimit)
            {
                m_pendingCharacters -= m_pending.Dequeue().Length;
                m_dropped++;
            }

            m_pending.Enqueue(line);
            m_pendingCharacters += line.Length;
        }
    }

    public string Drain(string output)
    {
        StringBuilder batch;

        lock (m_pending)
        {
            if (m_pending.Count == 0)
                return output;

            batch = new StringBuilder(m_pendingCharacters);

            while (m_pending.Count > 0)
                batch.Append(m_pending.Dequeue());

            if (m_dropped > 0)
                batch.AppendLine($"{DateTime.Now:HH:mm:ss}  {m_dropped} log messages dropped.");

            m_dropped = 0;
            m_pendingCharacters = 0;
        }

        string history = output + batch;
        return history.Length > s_logLimit ? history.Substring(history.Length - s_logLimit) : history;
    }
}
