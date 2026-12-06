using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
class MediaFixture
{
    static int Main(string[] args)
    {
        if (!args.Any(a => a.EndsWith("startup-bad.mp4") || a.EndsWith("startup-ok.mp4"))) return 1;
        Thread.Sleep(650); // Ensure the asynchronous preview completes after returning to the UI.
        string root = AppDomain.CurrentDomain.BaseDirectory;
        if (args.Any(a => a.EndsWith("startup-bad.mp4"))) {
            File.WriteAllText(Path.Combine(root, "bad-called"), "1");
            return 1;
        }
        string output = args.Last();
        using (var bitmap = new Bitmap(64, 32)) bitmap.Save(output, ImageFormat.Png);
        File.WriteAllText(Path.Combine(root, "ok-called"), "1");
        return 0;
    }
}
