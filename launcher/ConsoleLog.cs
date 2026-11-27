using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed partial class Launcher
{
    private Run logRun;
    private int savedLogLength;
    private bool previousCarriageReturn;
    private readonly object outputLock = new object();
    private readonly Queue<KeyValuePair<int, string>> pendingOutput = new Queue<KeyValuePair<int, string>>();
    private readonly PipeLine[] pipeLines = { new PipeLine(), new PipeLine() };
    private bool outputScheduled, outputDropped;
    private int omittedLines, outputGeneration;

    private sealed class PipeLine
    {
        public Run Run;
        public string Role, ActiveRole;
        public bool Carriage;
    }

    private void ResetLog()
    {
        lock (outputLock) { pendingOutput.Clear(); outputDropped = false; }
        log.Document.Blocks.Clear();
        log.Document.PagePadding = new Thickness(0);
        savedLogLength = 0;
        previousCarriageReturn = false;
        logRun = null;
        foreach (var pipe in pipeLines) { pipe.Run = null; pipe.ActiveRole = pipe.Role = null; pipe.Carriage = false; }
        omittedLines = 0;
        UpdateLogNotice();
    }

    private void QueueOutput(int generation, int stream, string text)
    {
        lock (outputLock)
        {
            if (generation != outputGeneration) return;
            if (pendingOutput.Count >= 240) { pendingOutput.Dequeue(); outputDropped = true; }
            pendingOutput.Enqueue(new KeyValuePair<int, string>(stream, text));
            if (outputScheduled) return;
            outputScheduled = true;
        }
        window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => DrainOutput(24)));
    }

    private bool FollowingLog()
    {
        var viewer = log.Template == null ? null : log.Template.FindName("PART_ContentHost", log) as ScrollViewer;
        return viewer == null || viewer.ScrollableHeight - viewer.VerticalOffset < 16;
    }

    private void DrainOutput(int maximum)
    {
        bool follow = FollowingLog();
        log.BeginChange();
        try
        {
            for (int i = 0; i < maximum; i++)
            {
                KeyValuePair<int, string> chunk;
                lock (outputLock)
                {
                    if (outputDropped) { omittedLines++; outputDropped = false; }
                    if (pendingOutput.Count == 0) break;
                    chunk = pendingOutput.Dequeue();
                }
                AppendPipe(pipeLines[chunk.Key], chunk.Value);
            }
        }
        finally { log.EndChange(); }
        lock (outputLock)
        {
            outputScheduled = pendingOutput.Count != 0;
            if (outputScheduled)
                window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => DrainOutput(24)));
        }
        UpdateLogNotice();
        if (follow) log.ScrollToEnd();
    }

    private void CompleteOutput()
    {
        lock (outputLock) outputGeneration++;
        DrainOutput(Int32.MaxValue);
        foreach (var pipe in pipeLines)
        {
            pipe.Run = null;
            pipe.Role = pipe.ActiveRole = null;
            pipe.Carriage = false;
        }
    }

    private void AppendPipe(PipeLine pipe, string text)
    {
        var segment = new System.Text.StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\x1e' && i + 1 < text.Length)
            {
                char role = text[++i];
                pipe.ActiveRole = role == 'E' ? "Error" : role == 'G' ? "Good" : role == 'W' ? "Warning" : role == 'M' ? "Muted" : null;
                if (pipe.Role == null) pipe.Role = pipe.ActiveRole;
                continue;
            }
            if (c == '\r' || c == '\n')
            {
                WritePipe(pipe, segment.ToString());
                segment.Clear();
                if (c == '\n') { pipe.Run = null; pipe.Role = pipe.ActiveRole; }
                pipe.Carriage = c == '\r';
                continue;
            }
            if (pipe.Carriage && pipe.Run != null)
            {
                savedLogLength -= pipe.Run.Text.Length;
                pipe.Run.Text = "";
                pipe.Role = pipe.ActiveRole;
            }
            pipe.Carriage = false;
            segment.Append(c);
        }
        if (segment.Length != 0) WritePipe(pipe, segment.ToString());
    }

    private void WritePipe(PipeLine pipe, string text)
    {
        if (pipe.Run == null || !(pipe.Run.Parent is Paragraph) || ((Paragraph)pipe.Run.Parent).Parent == null)
        {
            pipe.Run = new Run();
            log.Document.Blocks.Add(new Paragraph(pipe.Run) { Margin = new Thickness(0, 0, 0, 2) });
        }
        string line = pipe.Run.Text + text;
        if (line.Length > 32000) { line = "… " + line.Substring(line.Length - 31998); omittedLines++; }
        savedLogLength += line.Length - pipe.Run.Text.Length;
        pipe.Run.Text = line;
        pipe.Run.SetResourceReference(TextElement.ForegroundProperty, pipe.Role ?? LogRole(line));
        TrimLog();
    }

    private void TrimLog()
    {
        while (log.Document.Blocks.Count > 1400 || savedLogLength > 160000)
        {
            var first = (Paragraph)log.Document.Blocks.FirstBlock;
            savedLogLength -= ((Run)first.Inlines.FirstInline).Text.Length;
            log.Document.Blocks.Remove(first);
            omittedLines++;
        }
    }

    private void UpdateLogNotice()
    {
        var notice = View<TextBlock>("LogNotice");
        if (notice == null) return;
        notice.Visibility = omittedLines == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (omittedLines != 0) notice.Text = T("LogTrimmed");
    }

    private string LogText()
    {
        if (log.Document.Blocks.Count == 0) return "";
        string value = new TextRange(log.Document.ContentStart, log.Document.ContentEnd).Text;
        return logRun == null || !value.EndsWith(Environment.NewLine, StringComparison.Ordinal)
            ? value : value.Substring(0, value.Length - Environment.NewLine.Length);
    }

    private void AddLine(string line)
    {
        if (logRun != null) FinishLogLine();
        AppendOutput(line + "\n");
        UpdateLogNotice();
    }

    private void AppendOutput(string text)
    {
        bool follow = FollowingLog();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char current = text[i];
            if (current != '\n' && current != '\r')
            {
                previousCarriageReturn = false;
                continue;
            }
            if (i > start) WriteLogSegment(text.Substring(start, i - start));
            if (current != '\n' || !previousCarriageReturn) FinishLogLine();
            previousCarriageReturn = current == '\r';
            start = i + 1;
        }
        if (start < text.Length) WriteLogSegment(text.Substring(start));
        if (follow) log.ScrollToEnd();
    }

    private void EnsureLogLine()
    {
        if (logRun != null) return;
        logRun = new Run();
        log.Document.Blocks.Add(new Paragraph(logRun) { Margin = new Thickness(0, 0, 0, 2) });
    }

    private void WriteLogSegment(string segment)
    {
        EnsureLogLine();
        var value = logRun.Text + segment;
        if (value.Length > 32000) value = "… " + value.Substring(value.Length - 31998);
        savedLogLength += value.Length - logRun.Text.Length;
        logRun.Text = value;
        logRun.SetResourceReference(TextElement.ForegroundProperty, LogRole(value));
    }

    private void FinishLogLine()
    {
        EnsureLogLine();
        logRun = null;
        TrimLog();
    }

    private static string LogRole(string value)
    {
        string line = value.TrimStart();
        if (line.StartsWith("❯", StringComparison.Ordinal)) return "CommandText";
        if (line.StartsWith("+++") || line.StartsWith("---") || line.StartsWith("@@")
            || line.StartsWith("diff --git") || line.StartsWith("index ") || line.IndexOf(".map", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Muted";
        if (line.StartsWith("-") || line.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0
            || line.IndexOf("fatal", StringComparison.OrdinalIgnoreCase) >= 0
            || line.IndexOf("erreur", StringComparison.OrdinalIgnoreCase) >= 0) return "Error";
        if (line.IndexOf("warning", StringComparison.OrdinalIgnoreCase) >= 0 || line.IndexOf("modified:", StringComparison.OrdinalIgnoreCase) >= 0
            || line.IndexOf("avertissement", StringComparison.OrdinalIgnoreCase) >= 0
            || line.IndexOf("modifié", StringComparison.OrdinalIgnoreCase) >= 0) return "Warning";
        if (line.StartsWith("+") || line.StartsWith("✓") || line.StartsWith("Done in ", StringComparison.OrdinalIgnoreCase)
            || line.StartsWith("Success", StringComparison.OrdinalIgnoreCase) || line.IndexOf("new file:", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Good";
        if (line.StartsWith("On branch ") || line.StartsWith("Sur la branche ") || line.StartsWith("commit ")
            || line.StartsWith("Author:") || line.StartsWith("Date:") || line.StartsWith("dist/") || line.StartsWith(@"dist\"))
            return "Muted";
        return "Text";
    }
}
