using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

class VerifyPublication
{
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    sealed class FakeYoutube : HttpMessageHandler
    {
        internal Dictionary<string,object> Metadata;
        internal bool Confirm;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            if (req.Method == HttpMethod.Post)
            {
                Metadata = Json.Deserialize<Dictionary<string,object>>(await req.Content.ReadAsStringAsync());
                var response = new HttpResponseMessage(HttpStatusCode.OK);
                response.Headers.Location = new Uri("https://www.googleapis.com/upload/test-session");
                return response;
            }
            Check(req.Method == HttpMethod.Put && req.RequestUri.AbsolutePath=="/upload/test-session", "Unexpected request");
            var status = Confirm ? Metadata["status"] : new Dictionary<string,object>();
            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent(Json.Serialize(new { id = "DemoVideo123", status = status })) };
        }
    }

    static object Call(Type t, string method, params object[] args) { return t.GetMethod(method,Flags).Invoke(null,args); }
    static void Reject(Action action)
    {
        try { action(); } catch(TargetInvocationException ex) { if(ex.InnerException is InvalidDataException) return; throw; }
        throw new Exception("Invalid schedule accepted");
    }

    [STAThread] static void Main(string[] args)
    {
        try { Run(args); Environment.Exit(0); }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.Exit(1); }
    }

    static void Run(string[] args)
    {
        var timeout = new System.Threading.Timer(delegate { Console.Error.WriteLine("Timed out in Windows test"); Environment.Exit(1); }, null, 60000, Timeout.Infinite);
        Console.WriteLine("Checking method wiring");
        var app = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        Check(app.GetName().Version==new Version(1,0,3,0), "Assembly version");
        var planType = app.GetType("Publication", true);
        var studio = app.GetType("Studio", true);
        var youtube = app.GetType("YouTube",true);
        foreach (var t in app.GetTypes().Where(t => t.FullName.Contains("StartUpload") || t.FullName.Contains("<Publish>")))
        {
            var next = t.GetMethod("MoveNext",BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if(next!=null) RuntimeHelpers.PrepareMethod(next.MethodHandle);
        }
        Console.WriteLine("Opening publishing form");
        var application = new Application();
        var session = Activator.CreateInstance(studio, BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,new object[]{false},null);
        Window window = (Window)studio.GetField("Window",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(session);
        ((Button)window.FindName("YoutubeTab")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var privacy = (ComboBox)window.FindName("Privacy");
        var date = (DatePicker)window.FindName("PublishDate");
        var clock = (TextBox)window.FindName("PublishTime");
        var result = (FrameworkElement)window.FindName("UploadResult");
        var schedule = (TextBlock)window.FindName("UploadedSchedule");
        Check(privacy.SelectedIndex==0 && result.Visibility==Visibility.Collapsed, "Private default and empty result");
        File.WriteAllBytes("mock-video.mp4",new byte[] {1,2,3,4});
        DateTime day=DateTime.Today.AddDays(4);
        for (int i=0;i<5;i++)
        {
            Console.WriteLine("Testing upload mode " + i);
            privacy.SelectedIndex=Math.Min(i,3);
            bool timed=i>=3;
            Check(((FrameworkElement)window.FindName("SchedulePanel")).Visibility==(timed?Visibility.Visible:Visibility.Collapsed),"Schedule visibility");
            if(timed) { date.SelectedDate=day; clock.Text="18:45"; }
            var plan=Call(planType,"Read",window);
            var server=new FakeYoutube { Confirm = i!=4 };
            using (var http=new HttpClient(server))
            {
                var job=Task.Run(()=>(Task<string>)Call(youtube,"Upload",http,"mock-video.mp4","Заголовок","описание #тест","один, два",plan,CancellationToken.None,(Action<int,string>)delegate {}));
                string url=job.GetAwaiter().GetResult();
                Check(url=="https://www.youtube.com/watch?v=DemoVideo123","URL from upload response");
                var status=(Dictionary<string,object>)server.Metadata["status"];
                var snippet=(Dictionary<string,object>)server.Metadata["snippet"];
                Check((string)snippet["title"]=="Заголовок" && (string)snippet["description"]=="описание #тест","Snippet preserved");
                Check((string)status["privacyStatus"]==new[]{"private","unlisted","public","private","private"}[i],"Visibility mode");
                Check(status.ContainsKey("publishAt")==timed,"Only scheduled uploads have a time");
                if(timed) Check((string)status["publishAt"]==TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(day.AddHours(18).AddMinutes(45),DateTimeKind.Unspecified),TimeZoneInfo.Local).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),"Local to UTC");
                Call(planType,"ShowResult",window,url,"Заголовок",plan);
                Check(result.Visibility==Visibility.Visible && ((TextBox)window.FindName("UploadedUrl")).Text==url,"Visible video URL");
                var copy=(Button)window.FindName("CopyUploadedUrl");
                copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Clipboard.GetText()==url && (string)copy.Content=="Скопировано","Windows clipboard");
                Check(!timed || schedule.Text.Contains(i==3 ? "18:45" : "не подтвердил"),"Server schedule acknowledgment");
            }
        }
        date.SelectedDate=day; clock.Text="25:10"; Reject(()=>Call(planType,"Read",window));
        date.SelectedDate=null; Reject(()=>Call(planType,"Read",window));
        Reject(()=>Call(planType,"Scheduled",DateTime.Today.AddDays(-1),"12:00",TimeZoneInfo.Utc));
        var eastern=TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        Reject(()=>Call(planType,"Scheduled",new DateTime(2030,3,10),"02:30",eastern));
        Reject(()=>Call(planType,"Scheduled",new DateTime(2030,11,3),"01:30",eastern));
        var alternate=Call(planType,"Scheduled",new DateTime(2030,1,1),"09:30",eastern);
        var payload=(Dictionary<string,object>)Call(planType,"Metadata",new object(),alternate);
        Check((string)((Dictionary<string,object>)payload["status"])["publishAt"]=="2030-01-01T14:30:00Z","Non-UTC timezone");
        GC.KeepAlive(timeout);
        Console.WriteLine("Passed Windows controls, clipboard, actual upload request and response path with mocked HTTP, three regular modes, scheduling, invalid inputs and DST.");
    }
}
