// Coat — Epicteta Lupercal
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace Coat;

public partial class MainWindow
{
    internal static int RunProject3DBenchmark(string[] args)
    {
        if (args.Length != 3) return 2;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int exitCode = 1;
        string folder = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(folder);
        app.Startup += async (_, _) =>
        {
            MainWindow? host = null;
            Process? presentationReader = null;
            StreamWriter? capture = null;
            try
            {
                if (Environment.GetEnvironmentVariable("COAT_BENCH_ETW") == "1")
                {
                    capture = new StreamWriter(Path.Combine(folder, "present.csv"));
                    var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "third-party", "PresentMon", "PresentMon.exe"))
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    foreach (string arg in new[] { "--process_id", Environment.ProcessId.ToString(), "--session_name",
                        "CoatBench-" + Environment.ProcessId, "--output_stdout", "--no_console_stats", "--exclude_dropped",
                        "--no_track_input", "--qpc_time_ms", "--write_display_time", "--terminate_on_proc_exit" })
                        info.ArgumentList.Add(arg);
                    presentationReader = Process.Start(info);
                    // The monitor exits when this application exits.
                    var output = capture;
                    presentationReader?.BeginErrorReadLine();
                    if (presentationReader != null) _ = CopyPresentEvents(presentationReader.StandardOutput, output);
                }
                host = new MainWindow
                {
                    TestMode = true, Width = 1280, Height = 820, ShowInTaskbar = false,
                    ShowActivated = false, IsHitTestVisible = false
                };
                if (Environment.GetEnvironmentVariable("COAT_BENCH_MAXIMIZED") == "1")
                {
                    var area = SystemParameters.WorkArea;
                    host.Left = area.Left;
                    host.Top = area.Top;
                    host.Width = area.Width;
                    host.Height = area.Height;
                }
                host.TestGpuViewport = Environment.GetEnvironmentVariable("COAT_BENCH_RENDERER") != "wpf";
                host.Shortcuts.AnimatedMenus = false;
                host.Shortcuts.Views.OrientationAxes = true;
                host.ShowPerspective();
                host.Show();
                foreach (string path in args.Skip(1))
                {
                    host.OpenPath(path);
                    host.UpdateLayout();
                    await host.EnsureBrushPane().BenchmarkProject3D(folder, Path.GetFileNameWithoutExtension(path));
                }
                if (Environment.GetEnvironmentVariable("COAT_BENCH_OCCLUSION") == "1")
                    await host.EnsureBrushPane().BenchmarkClosedCorridor(folder);
                await Task.Delay(1500); // Allow late PresentMon events to reach the output stream.
                exitCode = 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(folder, "failure.txt"), ex.ToString()); }
            finally
            {
                host?.Close();
                capture?.Dispose();
                if (presentationReader is { HasExited: false })
                {
                    var stop = new ProcessStartInfo(presentationReader.StartInfo.FileName)
                    { UseShellExecute = false, CreateNoWindow = true };
                    foreach (string arg in new[] { "--session_name", "CoatBench-" + Environment.ProcessId, "--terminate_existing_session" })
                        stop.ArgumentList.Add(arg);
                    using var command = Process.Start(stop);
                }
                presentationReader?.Dispose();
                app.Shutdown(exitCode);
            }
        };
        return app.Run();
    }

    private static async Task CopyPresentEvents(StreamReader source, StreamWriter output)
    {
        try
        {
            while (await source.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                await output.WriteLineAsync(line).ConfigureAwait(false);
                await output.FlushAsync().ConfigureAwait(false);
            }
        }
        catch (ObjectDisposedException) { }
        catch (IOException) { }
    }
}

internal sealed partial class Project3DPane
{
    internal async Task BenchmarkProject3D(string folder, string map)
    {
        await Dispatcher.InvokeAsync(Refresh, DispatcherPriority.ApplicationIdle);
        if (host.TestGpuViewport && gpu == null) throw new InvalidOperationException(GpuFailure ?? "OpenGL viewport unavailable");
        if (gpu != null)
        {
            string? mode = Environment.GetEnvironmentVariable("COAT_BENCH_RENDERER");
            host.Shortcuts.Views.Fxaa = mode != "no-fxaa";
            gpu.LegacyGridForTest = mode == "geometry-grid";
            gpu.DisableFrustumForTest = mode is "geometry-grid" or "unculled";
            gpu.DisableDepthOrderForTest = mode == "baseline";
            gpu.DisableBackfaceCullingForTest = mode == "baseline";
            gpu.DisableOcclusionForTest = mode is "baseline" or "no-occlusion";
        }
        Frame();
        File.AppendAllLines(Path.Combine(folder, "renderer.txt"),
            [$"{map} | GPU: {gpu?.Device ?? "WPF"} | WPF tier {RenderCapability.Tier >> 16} | {viewport.ActualWidth:F0}x{viewport.ActualHeight:F0} DIP"]);
        var center = target;
        var home = distance;
        var mapBounds = gpu == null ? solids.Content?.Bounds ?? Rect3D.Empty : renderScene.Bounds?.Rect ?? Rect3D.Empty;
        double mapSpan = mapBounds.IsEmpty ? home : Math.Max(mapBounds.SizeX, mapBounds.SizeY);
        foreach (bool grid in new[] { false, true })
        {
            host.Shortcuts.Views.SurfaceGrid = grid;
            ApplyViewPreferences();
            for (int pass = 0; pass <= 1; pass++)
            {
                bool record = pass == 1;
                await TraceProjectMotion(folder, map, grid, center, home, mapSpan, record);
            }
        }
        if (gpu is { DisableFrustumForTest: false } renderer)
        {
            Frame();
            await renderer.CaptureForTest().WaitAsync(TimeSpan.FromSeconds(6));
            var toward = renderer.LastFrame;
            var position = Eye.Point;
            azimuth += Math.PI;
            elevation = -elevation;
            target = position - CameraOffset();
            UpdateCamera();
            await renderer.CaptureForTest().WaitAsync(TimeSpan.FromSeconds(6));
            File.AppendAllLines(Path.Combine(folder, "visibility.txt"),
                [$"{map} | toward: {toward} | away: {renderer.LastFrame}"]);
        }
        if (map == "Level Demo" && Environment.GetEnvironmentVariable("COAT_BENCH_LEVEL_ROUTE") == "1")
        {
            host.Shortcuts.Views.SurfaceGrid = true;
            ApplyViewPreferences();
            void Route(double t)
            {
                azimuth = Math.PI + Math.PI * 2 * t;
                elevation = .06 * Math.Sin(t * Math.PI * 2);
                distance = 32;
                var eye = new Point3D(-17200 + 24 * Math.Sin(t * Math.PI * 2), 1000, 0);
                target = eye - CameraOffset();
            }
            await TraceProjectMotion(folder, "Level Demo local turn", true, default, 0, 0, false, Route);
            await TraceProjectMotion(folder, "Level Demo local turn", true, default, 0, 0, true, Route);
        }
    }

    private async Task TraceProjectMotion(string folder, string map, bool grid, Point3D center, double home, double span, bool record,
        Action<double>? route = null)
    {
        const double seconds = 4;
        var source = host.Document;
        var intervals = new List<double>();
        var stats = new List<OpenGlProject.FrameStats>();
        int seenFrame = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(8) };
        var done = new TaskCompletionSource();
        var started = Stopwatch.GetTimestamp();
        long latest = 0;
        void ObserveFrame(object? _, EventArgs args)
        {
            if (args is not RenderingEventArgs frame || latest == frame.RenderingTime.Ticks) return;
            if (latest != 0) intervals.Add(TimeSpan.FromTicks(frame.RenderingTime.Ticks - latest).TotalMilliseconds);
            latest = frame.RenderingTime.Ticks;
            if (gpu is { } renderer && renderer.Frames != seenFrame)
            {
                stats.Add(renderer.LastFrame);
                seenFrame = renderer.Frames;
            }
        }
        void Move(object? _, EventArgs args)
        {
            double elapsed = Stopwatch.GetElapsedTime(started).TotalSeconds;
            if (elapsed >= seconds) { timer.Stop(); done.TrySetResult(); return; }
            double t = elapsed / seconds;
            if (route != null) route(t);
            else
            {
                azimuth = -.8 + 2 * Math.PI * t;
                elevation = .30 + .18 * Math.Cos(t * Math.PI * 2);
                distance = home * (.42 + .33 * Math.Cos(t * Math.PI * 2));
                target = center + new Vector3D(span * .60 * Math.Sin(Math.PI * 2 * t), span * .18 * Math.Sin(Math.PI * 4 * t), 0);
            }
            UpdateCamera();
        }
        if (record) CompositionTarget.Rendering += ObserveFrame;
        timer.Tick += Move;
        timer.Start();
        try { await done.Task.WaitAsync(TimeSpan.FromSeconds(25)); }
        finally
        {
            timer.Stop();
            if (record) CompositionTarget.Rendering -= ObserveFrame;
        }
        var ended = Stopwatch.GetTimestamp();
        if (!ReferenceEquals(source, host.Document) || objects.Count > 0 || surfaces.Count > 0)
            throw new InvalidOperationException("The benchmark document or selection changed during a recorded motion");
        if (!record) return;
        intervals.Sort();
        double P(double p) => intervals.Count > 0 ? intervals[Math.Clamp((int)Math.Ceiling(p * intervals.Count) - 1, 0, intervals.Count - 1)] : 0;
        string line = FormattableString.Invariant($"{map},{grid},{started * 1000.0 / Stopwatch.Frequency:F3},{ended * 1000.0 / Stopwatch.Frequency:F3},{intervals.Count},{P(.5):F3},{P(.95):F3},{P(.99):F3}");
        if (gpu != null && stats.Count == 0) throw new InvalidOperationException("The OpenGL viewport did not render frames");
        if (GpuFailure != null) throw new InvalidOperationException(GpuFailure);
        line += stats.Count == 0 ? ",,,,,," : FormattableString.Invariant($",{stats.Average(s => s.Zones):F1},{stats.Average(s => s.Triangles):F1},{stats.Average(s => s.DrawCalls):F1},{stats.Sum(s => s.GeometryBytes)},{stats.Sum(s => s.TextureBytes)},{stats.Average(s => s.Occluded):F1}");
        string log = Path.Combine(folder, "timings.csv");
        if (!File.Exists(log)) File.WriteAllText(log, "map,grid,qpcStartMs,qpcEndMs,callbacks,medianMs,p95Ms,p99Ms,zonesMean,trianglesMean,drawCallsMean,geometryBytes,textureBytes,occludedMean\n");
        File.AppendAllLines(log, [line]);
    }

    internal async Task BenchmarkClosedCorridor(string folder)
    {
        var plan = new Plan();
        void Box(double x, double y, double z, double w, double d, double h, string? id = null)
        {
            var outline = new List<V2> { new(x,y), new(x+w,y), new(x+w,y+d), new(x,y+d) };
            plan.Brushes.Add(BrushGeometry.Prism(new(0,z,z+h,outline,Color:"#899CAD"), id ?? $"b{plan.Brushes.Count}"));
        }
        Box(-128, -128, -16, 512, 256, 16);
        Box(-128, -128, 192, 512, 256, 16);
        Box(-128, -144, 0, 512, 16, 192);
        Box(-128, 128, 0, 512, 16, 192);
        Box(352, -128, 0, 32, 256, 192, "end-wall");
        for (int x = 0; x < 36; x++)
            for (int y = -14; y < 14; y++)
                Box(512 + x * 88, y * 88, 0, 64, 64, 96 + (x+y+28)%4*24);
        host.LoadDocument(plan, "");
        host.Shortcuts.Views.SurfaceGrid = true;
        ApplyViewPreferences();
        await Dispatcher.InvokeAsync(Refresh, DispatcherPriority.ApplicationIdle);
        for (int state = 0; state < 2; state++)
        {
            if (state == 1)
            {
                plan.Brushes.RemoveAll(b => b.Id == "end-wall");
                host.Canvas.RefreshGeometry();
                Refresh();
            }
            void Route(double t)
            {
                azimuth = Math.PI + .20 * Math.Sin(t * Math.PI * 2);
                elevation = .05 * Math.Sin(t * Math.PI * 4);
                distance = 32;
                var eye = new Point3D(40 + 60 * Math.Sin(t * Math.PI * 2), 25 * Math.Sin(t * Math.PI * 2), 96);
                target = eye - CameraOffset();
            }
            string label = state == 0 ? "Closed corridor" : "Open view beyond corridor";
            await TraceProjectMotion(folder, label, true, default, 0, 0, false, Route);
            await TraceProjectMotion(folder, label, true, default, 0, 0, true, Route);
        }
    }
}
