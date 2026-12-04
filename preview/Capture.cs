using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Drawing;
using System.Drawing.Imaging;

class Capture
{
    static Window window;
    static ContextMenu menu;
    static Assembly app;
    static int step;
    const string description = "Ночная прогулка по набережной. Огни города и шум воды.\r\n#ночнойгород #прогулка";
    const string tags = "ночной город, прогулка, набережная";
    static T Find<T>(string name) where T : class { return (T)window.FindName(name); }
    static void Press(string name) { Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }

    static ContextMenu FindMenu(DependencyObject root)
    {
        if (root is ContextMenu) return (ContextMenu)root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = FindMenu(VisualTreeHelper.GetChild(root, i));
            if (child != null) return child;
        }
        return null;
    }

    static void Screenshot(string name)
    {
        var root = (FrameworkElement)window.Content;
        var a = root.PointToScreen(new System.Windows.Point(0,0));
        var b = root.PointToScreen(new System.Windows.Point(root.ActualWidth,root.ActualHeight));
        using (var picture = new Bitmap((int)(b.X-a.X), (int)(b.Y-a.Y)))
        using (var graphics = Graphics.FromImage(picture))
        {
            graphics.CopyFromScreen((int)a.X, (int)a.Y, 0, 0, picture.Size);
            picture.Save("screens/" + name + ".png", ImageFormat.Png);
        }
    }

    static void Tick(object sender, EventArgs args)
    {
        try
        {
            if (Application.Current == null || Application.Current.MainWindow == null) return;
            window = Application.Current.MainWindow;
            if (!window.IsVisible) return;
            switch (step++)
            {
                case 0:
                    window.Left = 0; window.Top = 0;
                    window.Width = Math.Min(956, SystemParameters.WorkArea.Width);
                    window.Height = Math.Min(764, SystemParameters.WorkArea.Height);
                    window.Activate();
                    Press("YoutubeTab");
                    Find<Expander>("MetadataDetails").IsExpanded = true;
                    break;
                case 1:
                    Find<Button>("UploadHistoryButton").BringIntoView();
                    Press("UploadHistoryButton");
                    break;
                case 2:
                    menu = PresentationSource.CurrentSources.Cast<PresentationSource>()
                        .Where(s => s.RootVisual != null && s.RootVisual != window)
                        .Select(s => FindMenu(s.RootVisual)).FirstOrDefault(m => m != null && m.IsOpen);
                    if (menu == null || menu.Items.Count != 3) throw new Exception("History menu not visible");
                    Screenshot("history-list");
                    ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    menu.IsOpen = false;
                    break;
                case 3:
                    if (Find<TextBox>("Description").Text != description || Find<TextBox>("Tags").Text != tags) throw new Exception("Selection mismatch");
                    Screenshot("history-applied");
                    Environment.Exit(0);
                    break;
            }
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.Exit(1); }
    }

    [STAThread] static void Main()
    {
        Directory.CreateDirectory("screens");
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        app = Assembly.LoadFrom(Path.GetFullPath("ssshow.exe"));
        var save = app.GetType("UploadHistory").GetMethod("Record", BindingFlags.NonPublic | BindingFlags.Static);
        save.Invoke(null, new object[]{"Утро за городом","Рассвет и пение птиц.","утро, природа"});
        Thread.Sleep(40);
        save.Invoke(null, new object[]{"Репетиция в студии","Фрагмент репетиции нового трека.","музыка, репетиция"});
        Thread.Sleep(40);
        save.Invoke(null, new object[]{"Ночной город",""+description,tags});
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(1.3) };
        timer.Tick += Tick;
        timer.Start();
        app.EntryPoint.Invoke(null, null);
        throw new Exception("Window closed before capture");
    }
}
