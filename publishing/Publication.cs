using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

internal sealed class Publication
{
    readonly string privacy;
    readonly DateTime? utc;
    bool confirmed;
    string submittedDraft;

    private Publication(string privacy, DateTime? utc)
    {
        this.privacy = privacy;
        this.utc = utc;
    }

    internal static Publication Read(Window window)
    {
        var plan = ReadSettings(window);
        plan.submittedDraft = UploadDraft.ForUpload(window);
        return plan;
    }

    static Publication ReadSettings(Window window)
    {
        var access = (ComboBox)window.FindName("Privacy");
        switch (access.SelectedIndex)
        {
            case 0: return new Publication("private", null);
            case 1: return new Publication("unlisted", null);
            case 2: return new Publication("public", null);
            case 3: break;
            default: throw new InvalidDataException("Выбери доступ к ролику.");
        }
        var date = (DatePicker)window.FindName("PublishDate");
        var time = (TextBox)window.FindName("PublishTime");
        return Scheduled(date.SelectedDate, time.Text, TimeZoneInfo.Local);
    }

    internal static Publication Scheduled(DateTime? date, string time, TimeZoneInfo zone)
    {
        DateTime clock;
        if (!date.HasValue || !DateTime.TryParseExact(time.Trim(), new[] {"H:mm", "HH:mm"},
                CultureInfo.InvariantCulture, DateTimeStyles.None, out clock))
            throw new InvalidDataException("Выбери дату и введи время в формате ЧЧ:ММ.");
        DateTime local = DateTime.SpecifyKind(date.Value.Date.Add(clock.TimeOfDay), DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
            throw new InvalidDataException("В это время меняется часовой пояс. Выбери другое время.");
        var schedule = new Publication("private", TimeZoneInfo.ConvertTimeToUtc(local, zone));
        schedule.ValidateTime();
        return schedule;
    }

    void ValidateTime()
    {
        if (utc.HasValue && utc.Value <= DateTime.UtcNow)
            throw new InvalidDataException("Время публикации уже прошло. Выбери дату и время в будущем.");
    }

    internal static object Metadata(object snippet, Publication plan)
    {
        plan.ValidateTime();
        var status = new Dictionary<string, object> { { "privacyStatus", plan.privacy } };
        if (plan.utc.HasValue)
            status.Add("publishAt", plan.utc.Value.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        return new Dictionary<string, object> { { "snippet", snippet }, { "status", status } };
    }

    internal void CheckResponse(Dictionary<string, object> response)
    {
        object id, state, timestamp;
        if (response != null && response.TryGetValue("id", out id) && !string.IsNullOrEmpty(id as string))
            UploadDraft.Complete(submittedDraft);
        if (!utc.HasValue || response == null || !response.TryGetValue("status", out state)) return;
        var status = state as IDictionary<string, object>;
        DateTimeOffset accepted;
        if (status != null && status.TryGetValue("publishAt", out timestamp) &&
            DateTimeOffset.TryParse(timestamp as string, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out accepted))
            confirmed = accepted.UtcDateTime == utc.Value;
    }

    internal static void Attach(Window window)
    {
        var access = (ComboBox)window.FindName("Privacy");
        var panel = (StackPanel)window.FindName("SchedulePanel");
        var date = (DatePicker)window.FindName("PublishDate");
        ((TextBlock)window.FindName("PublishZone")).Text = "Часовой пояс компьютера: " + TimeZoneInfo.Local.DisplayName;
        date.DisplayDateStart = DateTime.Today;
        access.SelectionChanged += delegate
        {
            bool scheduled = access.SelectedIndex == 3;
            panel.Visibility = scheduled ? Visibility.Visible : Visibility.Collapsed;
            if (scheduled && !date.SelectedDate.HasValue)
            {
                date.SelectedDate = DateTime.Today.AddDays(1);
                ((TextBox)window.FindName("PublishTime")).Text = "12:00";
            }
        };
        var link = (TextBox)window.FindName("UploadedUrl");
        var copy = (Button)window.FindName("CopyUploadedUrl");
        copy.Click += delegate
        {
            try { Clipboard.SetText(link.Text); copy.Content = "Скопировано"; }
            catch (ExternalException) { link.Focus(); link.SelectAll(); MessageBox.Show(window, "Ссылка выделена. Нажми Ctrl+C, чтобы скопировать её.", "ssshow"); }
        };
        ((Button)window.FindName("OpenUploadedUrl")).Click += delegate
        {
            try { Process.Start(new ProcessStartInfo(link.Text) { UseShellExecute = true }); }
            catch (Win32Exception) { MessageBox.Show(window, "Браузер не открылся. Скопируй ссылку и открой её вручную.", "ssshow"); }
        };
    }

    internal static void ShowResult(Window window, string url, string title, Publication plan)
    {
        UploadDraft.ShowCompletion(window, plan.submittedDraft);
        ((TextBox)window.FindName("UploadedUrl")).Text = url;
        ((TextBlock)window.FindName("UploadedTitle")).Text = title;
        ((Button)window.FindName("CopyUploadedUrl")).Content = "Скопировать ссылку";
        var schedule = (TextBlock)window.FindName("UploadedSchedule");
        schedule.Visibility = plan.utc.HasValue ? Visibility.Visible : Visibility.Collapsed;
        if (plan.utc.HasValue)
            schedule.Text = plan.confirmed
                ? "Публикация: " + plan.utc.Value.ToLocalTime().ToString("dd.MM.yyyy HH:mm") + " (местное время)"
                : "Видео загружено. Проверь время публикации в YouTube Studio: YouTube не подтвердил расписание.";
        var result = (FrameworkElement)window.FindName("UploadResult");
        result.Visibility = Visibility.Visible;
        result.BringIntoView();
    }
}
