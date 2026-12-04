using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed class DraftFields
{
    public string FilePath { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public string Tags { get; set; }
    public int Privacy { get; set; }
    public string Date { get; set; }
    public string Time { get; set; }
}

// The draft belongs to this Windows user. No account data or video bytes enter it.
internal sealed class UploadDraft
{
    static readonly ConditionalWeakTable<Window, UploadDraft> Windows = new ConditionalWeakTable<Window, UploadDraft>();
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ssshow");
    static readonly string FileName = Path.Combine(Folder, "upload-draft.json");
    readonly Window window;
    readonly DispatcherTimer timer;
    readonly TextBlock notice;
    readonly TextBlock fileLabel;
    readonly ComboBox privacy;
    readonly DatePicker date;
    readonly TextBox title, description, tags, time;
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    string previous;
    string missingPath;
    bool restored;

    UploadDraft(Window window)
    {
        this.window = window;
        notice = (TextBlock)window.FindName("DraftNotice");
        fileLabel = (TextBlock)window.FindName("UploadFileLabel");
        privacy = (ComboBox)window.FindName("Privacy");
        date = (DatePicker)window.FindName("PublishDate");
        title = Box("ClipTitle"); description = Box("Description"); tags = Box("Tags"); time = Box("PublishTime");
        timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher) { Interval = TimeSpan.FromMilliseconds(450) };
        timer.Tick += delegate { Flush(); };
    }
    TextBox Box(string name) { return (TextBox)window.FindName(name); }

    internal static string Attach(Window window, string selectedFile)
    {
        var draft = new UploadDraft(window);
        Windows.Add(window, draft);
        selectedFile = draft.Restore(selectedFile);
        draft.fileLabel.ToolTip = selectedFile;
        draft.previous = draft.Snapshot();
        draft.Listen();
        return selectedFile;
    }

    string Restore(string currentPath)
    {
        try
        {
            if (!File.Exists(FileName)) return currentPath;
            var saved = json.Deserialize<DraftFields>(File.ReadAllText(FileName));
            if (saved == null || saved.Privacy < 0 || saved.Privacy > 3) throw new InvalidDataException();
            DateTime day = DateTime.MinValue;
            if (!string.IsNullOrEmpty(saved.Date) && !DateTime.TryParseExact(saved.Date, "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) throw new InvalidDataException();
            title.Text = saved.Title ?? "";
            description.Text = saved.Description ?? "";
            tags.Text = saved.Tags ?? "";
            privacy.SelectedIndex = saved.Privacy;
            if (day != DateTime.MinValue && day < DateTime.Today) date.DisplayDateStart = day;
            date.SelectedDate = day == DateTime.MinValue ? (DateTime?)null : day;
            time.Text = saved.Time ?? "";
            restored = true;
            if (!string.IsNullOrEmpty(saved.FilePath) && !File.Exists(saved.FilePath))
            {
                missingPath = saved.FilePath;
                Status("Черновик восстановлен. Выбери MP4 заново: " + Path.GetFileName(missingPath));
                return "";
            }
            Status("Черновик восстановлен");
            return saved.FilePath ?? "";
        }
        catch (Exception ex)
        {
            if (!StorageError(ex) && !(ex is ArgumentException) && !(ex is InvalidOperationException)) throw;
            Status("Не удалось прочитать черновик");
            return currentPath;
        }
    }

    internal static string TitleForFile(string suggested, Window window)
    {
        UploadDraft draft;
        if (Windows.TryGetValue(window, out draft) && draft.missingPath != null &&
            string.Equals(suggested, Path.GetFileNameWithoutExtension(draft.missingPath), StringComparison.OrdinalIgnoreCase))
            return draft.title.Text;
        return suggested;
    }

    internal static void Resume(Window window)
    {
        UploadDraft draft;
        if (Windows.TryGetValue(window, out draft) && draft.restored)
            ((Button)window.FindName("YoutubeTab")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    void Listen()
    {
        foreach (var box in new[]{title,description,tags,time}) box.TextChanged += delegate { Queue(); };
        privacy.SelectionChanged += delegate { Queue(); };
        date.SelectedDateChanged += delegate { Queue(); };
        var fileProperty = DependencyPropertyDescriptor.FromProperty(FrameworkElement.ToolTipProperty, typeof(TextBlock));
        EventHandler changed = delegate
        {
            if (!string.IsNullOrEmpty(fileLabel.ToolTip as string)) missingPath = null;
            Queue();
        };
        fileProperty.AddValueChanged(fileLabel, changed);
        window.Closing += delegate { Flush(); };
        window.Closed += delegate { timer.Stop(); fileProperty.RemoveValueChanged(fileLabel, changed); };
    }

    void Queue() { if (!timer.IsEnabled) timer.Start(); }
    void Status(string message)
    {
        notice.Text = message;
        notice.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
    string Snapshot()
    {
        return json.Serialize(new DraftFields {
            FilePath = missingPath ?? (fileLabel.ToolTip as string) ?? "",
            Title = title.Text, Description = description.Text, Tags = tags.Text,
            Privacy = privacy.SelectedIndex, Date = date.SelectedDate.HasValue ?
                date.SelectedDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "", Time = time.Text
        });
    }

    static bool StorageError(Exception ex) { return ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException; }

    static void WithLock(Action action)
    {
        using (var mutex = new Mutex(false, @"Local\ssshow-upload-draft-v1"))
        {
            bool held;
            try { held = mutex.WaitOne(TimeSpan.FromSeconds(1)); } catch (AbandonedMutexException) { held = true; }
            if (!held) throw new IOException("Черновик занят");
            try { action(); } finally { mutex.ReleaseMutex(); }
        }
    }

    string Flush()
    {
        timer.Stop();
        string value = Snapshot();
        if (value == previous) return value;
        try
        {
            WithLock(delegate
            {
                Directory.CreateDirectory(Folder);
                string temp = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".draft.tmp");
                try
                {
                    File.WriteAllText(temp, value, new UTF8Encoding(false));
                    if (File.Exists(FileName)) File.Replace(temp, FileName, null);
                    else File.Move(temp, FileName);
                }
                finally { File.Delete(temp); }
            });
            previous = value;
            Status(missingPath == null ? "Черновик сохранён" : "Черновик сохранён. Выбери MP4 заново.");
            return value;
        }
        catch (Exception ex) { if (!StorageError(ex)) throw; Status("Не удалось сохранить черновик"); return null; }
    }

    internal static string ForUpload(Window window)
    {
        UploadDraft draft;
        return Windows.TryGetValue(window, out draft) ? draft.Flush() : null;
    }
    internal static void Complete(string uploaded)
    {
        if (uploaded == null) return;
        try
        {
            WithLock(delegate
            {
                if (File.Exists(FileName) && File.ReadAllText(FileName) == uploaded) File.Delete(FileName);
            });
        }
        catch (Exception ex) { if (!StorageError(ex)) throw; }
    }
    internal static void ShowCompletion(Window window, string uploaded)
    {
        UploadDraft draft;
        if (uploaded != null && Windows.TryGetValue(window,out draft) && draft.Snapshot()==uploaded && !File.Exists(FileName))
            draft.Status("");
    }
}
