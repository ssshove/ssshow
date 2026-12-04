using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Collections.Generic;

class DraftTest
{
    const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly string storage = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ssshow","upload-draft.json");
    static readonly string video = Path.GetFullPath("draft-video.mp4");
    const string title = "Черновик 🎬";
    const string description = "Первая строка\r\n#кино #музыка";
    const string tags = "закат, ночь";
    static Window window;
    static Type studio, publication;
    static object session;
    static T UI<T>(string name) where T:class { return (T)window.FindName(name); }
    static void Check(bool value,string message) { if(!value) throw new Exception(message); }
    static void Tick()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += delegate { timer.Stop(); frame.Continue=false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    static void Drop() { studio.GetMethod("Drop",all).Invoke(session,new object[]{new[]{video}}); }

    [STAThread] static void Main(string[] args)
    {
        try { Run(args); Console.WriteLine("Passed draft case " + args[1]); Environment.Exit(0); }
        catch(Exception ex){Console.Error.WriteLine(ex);Environment.Exit(1);}
    }
    static void Run(string[] args)
    {
        var assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        studio=assembly.GetType("Studio",true); publication=assembly.GetType("Publication",true);
        new Application();
        session=Activator.CreateInstance(studio,all,null,new object[]{true},null);
        window=(Window)studio.GetField("Window",all).GetValue(session);
        var name=UI<TextBox>("ClipTitle"); var desc=UI<TextBox>("Description"); var tag=UI<TextBox>("Tags");
        var privacy=UI<ComboBox>("Privacy"); var date=UI<DatePicker>("PublishDate"); var time=UI<TextBox>("PublishTime");
        DateTime day=DateTime.Today.AddDays(4);
        switch(args[1])
        {
            case "write":
                ((Button)window.FindName("YoutubeTab")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                File.WriteAllBytes(video,new byte[]{1,2,3});
                Drop(); name.Text=title; desc.Text=description; tag.Text=tags;
                privacy.SelectedIndex=3; date.SelectedDate=day; time.Text="16:30";
                Tick(); Check(File.Exists(storage),"Timer did not write a draft"); break;
            case "restore":
                Check(name.Text==title && desc.Text==description && tag.Text==tags,"Text round trip");
                Check(privacy.SelectedIndex==3 && date.SelectedDate==day && time.Text=="16:30","Schedule round trip");
                Check((string)studio.GetField("upload",all).GetValue(session)==video,"Real upload path not restored");
                Check(UI<FrameworkElement>("Publishing").Visibility==Visibility.Visible,"YouTube tab not reopened");
                desc.Text="Последнее изменение"; window.Close();
                Check(File.ReadAllText(storage).Contains("Последнее изменение"),"Immediate close lost pending edit");
                break;
            case "missing":
                Check(name.Text==title && desc.Text=="Последнее изменение" && tag.Text==tags,"Missing file lost edits");
                Check(string.IsNullOrEmpty((string)studio.GetField("upload",all).GetValue(session)),"Invalid path in uploader");
                Check(UI<TextBlock>("DraftNotice").Text.Contains("заново"),"Missing-file message");
                File.WriteAllBytes(video,new byte[]{1,2,3});
                Drop(); Check(name.Text==title,"Relinking overwrote saved title"); Tick(); break;
            case "complete":
                Check(desc.Text=="Последнее изменение","Draft missing before submission");
                var older = publication.GetMethod("Read",all).Invoke(null,new object[]{window});
                desc.Text="Правка во время загрузки"; Tick();
                var response=new Dictionary<string,object>{{"id","TestId"}};
                publication.GetMethod("CheckResponse",all).Invoke(older,new object[]{response});
                Check(File.ReadAllText(storage).Contains(desc.Text),"Older success removed newer edits");
                var latest = publication.GetMethod("Read",all).Invoke(null,new object[]{window});
                publication.GetMethod("CheckResponse",all).Invoke(latest,new object[]{new Dictionary<string,object>()});
                Check(File.Exists(storage),"Failed upload cleared draft");
                publication.GetMethod("CheckResponse",all).Invoke(latest,new object[]{response});
                Check(!File.Exists(storage),"Uploaded draft still saved"); window.Close();
                Check(!File.Exists(storage),"Closing recreated uploaded draft"); break;
            case "empty":
                Check(name.Text!=title && !File.Exists(storage),"Unexpected completed draft on restart"); break;
            default: throw new Exception("Unknown case");
        }
    }
}
