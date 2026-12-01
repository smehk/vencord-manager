using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed partial class Launcher
{
    private bool updatePagePending, installingUpdate;
    private string updateError;

    private void InitializeUpdatePage()
    {
        View<Border>("UpdateMark").Background = View<Border>("AppMark").Background;
        View<Button>("ReleaseAvailable").Click += (s, e) => ShowUpdatePage();
        View<Button>("UpdateInstall").Click += async (s, e) => await InstallAppUpdate();
        View<Button>("UpdateLater").Click += (s, e) => LeaveUpdatePage();
    }

    private bool UpdatePageOpen { get { return View<Border>("UpdatePage").Visibility == Visibility.Visible; } }

    // A release found during a task or a question waits until the user is free.
    private void ShowUpdateWhenIdle()
    {
        if (!updatePagePending || busy || openDialogs != 0 || receivingDrop || availableUpdate == null) return;
        ShowUpdatePage();
    }

    private void QueueUpdatePage()
    {
        window.Dispatcher.BeginInvoke(new Action(ShowUpdateWhenIdle));
    }

    private void ShowUpdatePage()
    {
        if (busy || availableUpdate == null) return;
        updatePagePending = false;
        updateError = null;
        PaintUpdatePage();
        if (!UpdatePageOpen)
        {
            var slide = new TranslateTransform();
            var content = View<Grid>("UpdateContent");
            content.RenderTransform = slide;
            motion.Play(content, CalmMotion, p => slide.Y = 12 * (1 - p));
            FadeLayer("UpdatePage", true, CalmMotion);
        }
        View<Button>("UpdateInstall").Focus();
    }

    // Also used by Escape: leaves the page, or stops the download in progress.
    private void LeaveUpdatePage()
    {
        if (installingUpdate) { CancelOperation(); return; }
        FadeLayer("UpdatePage", false, QuickMotion);
        View<Button>(currentPage).Focus();
    }

    private async Task InstallAppUpdate()
    {
        var update = availableUpdate;
        if (busy || update == null) return;
        bool started = false, ready = false;
        string error = null;
        installingUpdate = true;
        updateError = null;
        ShowUpdateProgress(0, update.Size);
        PaintUpdatePage();
        View<Button>("UpdateLater").Focus();
        await InWorkflow(async () =>
        {
            started = true;
            var token = operation.Token;
            try
            {
                await StageAppUpdate(update, token, received => ShowUpdateProgress(received, update.Size));
                ready = true;
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) throw;
                error = T("UpdateTimeout");
                throw new TimeoutException(error);
            }
            catch (Exception failure)
            {
                error = failure.Message;
                throw;
            }
        }, false);
        if (ready)
        {
            View<TextBlock>("UpdateStatus").Text = T("UpdateRestarting");
            window.Close();
            return;
        }
        installingUpdate = false;
        updateError = started ? error : T("OperationBusy");
        PaintUpdatePage();
        View<Button>("UpdateInstall").Focus();
    }

    private void ShowUpdateProgress(long received, long size)
    {
        View<ProgressBar>("UpdateProgress").Value = size <= 0 ? 0 : 100.0 * received / size;
        View<TextBlock>("UpdateStatus").Text = received >= size
            ? T("UpdateVerifying") : String.Format(T("UpdateDownloading"), Megabytes(received), Megabytes(size));
    }

    private string Megabytes(long bytes)
    {
        return (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo(language == "fr" ? "fr-FR" : language == "tr" ? "tr-TR" : "en-US"));
    }

    private void PaintUpdatePage()
    {
        var update = availableUpdate;
        if (update == null)
        {
            if (UpdatePageOpen && !installingUpdate) FadeLayer("UpdatePage", false, QuickMotion);
            return;
        }
        View<TextBlock>("UpdateTitle").Text = T("UpdateTitle");
        View<TextBlock>("UpdateFrom").Text = AppVersion.ToString(3);
        View<TextBlock>("UpdateTo").Text = update.Version.ToString(3);
        AutomationProperties.SetName(View<StackPanel>("UpdateVersions"),
            AppVersion.ToString(3) + " → " + update.Version.ToString(3));
        View<TextBlock>("UpdateInfo").Text = String.Format(T("UpdateInfo"), Megabytes(update.Size));
        View<TextBlock>("UpdateNotesTitle").Text = T("UpdateNotes");
        FillReleaseNotes(View<StackPanel>("UpdateNotes"), update.Notes);
        View<Border>("UpdateNotesCard").Visibility =
            View<StackPanel>("UpdateNotes").Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        var install = View<Button>("UpdateInstall");
        install.Content = T(updateError == null ? "UpdateInstall" : "UpdateRetry");
        install.Visibility = installingUpdate ? Visibility.Collapsed : Visibility.Visible;
        View<Button>("UpdateLater").Content = T(installingUpdate ? "GoBack" : "UpdateLater");
        View<ProgressBar>("UpdateProgress").Visibility = installingUpdate ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(View<ProgressBar>("UpdateProgress"), T("UpdateTitle"));
        var status = View<TextBlock>("UpdateStatus");
        if (!installingUpdate) status.Text = updateError ?? "";
        status.SetResourceReference(TextBlock.ForegroundProperty, updateError == null ? "Muted" : "Error");
        status.Visibility = status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    // Release notes come from GitHub: shown as plain text, without links or images.
    private static void FillReleaseNotes(StackPanel host, string notes)
    {
        host.Children.Clear();
        notes = (notes ?? "").Replace("\r", "");
        if (notes.Length > 4000) notes = notes.Substring(0, 4000) + "…";
        foreach (string raw in notes.Split('\n'))
        {
            string line = Regex.Replace(raw.Trim(), @"!?\[([^\]]*)\]\([^)]*\)", "$1");
            line = Regex.Replace(line, @"\*\*|__|`|<[^>]+>", "").Trim();
            if (line.Length == 0 || Regex.IsMatch(line, @"^[-*_]{3,}$")) continue;
            var heading = Regex.Match(line, @"^#{1,6}\s+(.+)$");
            var bullet = Regex.Match(line, @"^[-*+]\s+(.+)$");
            var text = DialogText(heading.Success ? heading.Groups[1].Value : bullet.Success ? bullet.Groups[1].Value : line,
                13, heading.Success ? "Text" : "Muted");
            if (heading.Success) text.FontWeight = FontWeights.SemiBold;
            FrameworkElement row = text;
            if (bullet.Success)
            {
                var item = new DockPanel();
                var dot = DialogText("•", 13, "AccentInk");
                dot.Margin = new Thickness(0, 0, 9, 0);
                DockPanel.SetDock(dot, Dock.Left);
                item.Children.Add(dot);
                item.Children.Add(text);
                row = item;
            }
            row.Margin = new Thickness(0, host.Children.Count == 0 ? 0 : heading.Success ? 12 : 6, 0, 0);
            host.Children.Add(row);
        }
    }
}
