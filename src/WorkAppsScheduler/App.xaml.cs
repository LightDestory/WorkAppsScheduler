using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WorkAppsScheduler
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Draw on the CPU: GPU rendering loads the graphics driver into the process (its shader compiler and
            // per-page textures), which took 120-200 MB instead of about 70 MB for this simple window
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

            // Hidden options, used for previews:  --theme=light|dark  --lang=en|it|...  --page=0..4  --height=px  --dialog=...  --screenshot=file.png
            string Arg(string name) => e.Args.Where(a => a.StartsWith("--" + name + "=", StringComparison.OrdinalIgnoreCase))
                                             .Select(a => a.Substring(name.Length + 3)).FirstOrDefault();
            Theme.ForcedMode = Arg("theme")?.ToLowerInvariant();
            string shot = Arg("screenshot");
            if (shot != null) Theme.DisableMica = true;
            Theme.Init();
            Loc.Init(Arg("lang")?.ToLowerInvariant());

            DispatcherUnhandledException += (s, ex) =>
            {
                MessageBox.Show(ex.Exception.Message, "Work Apps Scheduler", MessageBoxButton.OK, MessageBoxImage.Error);
                ex.Handled = true;
            };

            var w = new MainWindow();
            MainWindow = w;
            if (int.TryParse(Arg("page"), out int page)) w.ShowPage(page);
            if (int.TryParse(Arg("height"), out int height)) w.Height = height;
            if (shot != null)
            {
                w.ShowInTaskbar = false;
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = -10000; w.Top = 0;
                string dialog = Arg("dialog");
                w.ContentRendered += async (s, ev) =>
                {
                    if (dialog != null) w.DemoDialog(dialog);
                    await System.Threading.Tasks.Task.Delay(dialog != null ? 4000 : 1500); // let state and icons load
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    SaveScreenshot(w, shot);
                    Shutdown();
                };
            }
            w.Show();
        }

        static void SaveScreenshot(Window w, string file)
        {
            var root = (FrameworkElement)w.Content;
            double dpi = VisualTreeHelper.GetDpi(root).PixelsPerInchX;
            int width = (int)Math.Ceiling(root.ActualWidth * dpi / 96), height = (int)Math.Ceiling(root.ActualHeight * dpi / 96);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle((Brush)Current.Resources["WindowFallback"], null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            var bmp = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
            bmp.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(file)) enc.Save(fs);
        }
    }
}
