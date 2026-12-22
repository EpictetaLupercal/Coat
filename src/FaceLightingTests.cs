// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Coat;

public partial class MainWindow
{
    internal static void VerifyFaceLighting(string output)
    {
        Directory.CreateDirectory(output);
        const string material = "lighting_sample";
        var image = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null,
            new byte[] { 192, 160, 96, 255 }, 4);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var buffer = new MemoryStream();
        png.Save(buffer);
        var plan = new Plan();
        plan.MaterialImages = plan.MaterialImages.SetItem(material, Convert.ToBase64String(buffer.ToArray()));
        var box = BrushGeometry.Prism(new(0, 256, 384,
            [new(256,256), new(384,256), new(384,384), new(256,384)]), "lighting-box");
        for (int i = 0; i < box.Sides.Count; i++)
            box.Sides[i] = box.Sides[i] with { UV = box.Sides[i].UV with { Material = material } };
        plan.Brushes.Add(box);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new MainWindow { TestMode = true, Width = 1280, Height = 820, ShowInTaskbar = false };
        try
        {
            host.Shortcuts.AnimatedMenus = false;
            host.Shortcuts.Views.SurfaceGrid = false;
            host.Shortcuts.Views.OrientationAxes = false;
            host.Shortcuts.Views.ShowTextures = true;
            host.LoadDocument(plan, "");
            host.ShowPerspective();
            host.Show();
            InterfaceLayoutTests.Layout(host);
            host.EnsureBrushPane().CheckFaceLighting(output);
        }
        finally { host.Close(); app.Shutdown(); }
    }
}

internal sealed partial class Project3DPane
{
    internal void CheckFaceLighting(string output)
    {
        Refresh();
        target = new(320, 256, 320); // Centre of the negative-Y face, away from world axes.
        elevation = 0;
        double[] Sample(string name, double angle, double range)
        {
            azimuth = angle;
            distance = range;
            UpdateCamera();
            // RenderTargetBitmap retains the viewport's layout offset below the toolbars.
            var offset = VisualTreeHelper.GetOffset(viewport);
            int width = (int)Math.Ceiling(offset.X + viewport.ActualWidth);
            int height = (int)Math.Ceiling(offset.Y + viewport.ActualHeight);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(viewport);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(output, name + ".png"));
            encoder.Save(stream);
            byte[] pixels = new byte[36];
            int centerX = (int)(offset.X + viewport.ActualWidth / 2);
            int centerY = (int)(offset.Y + viewport.ActualHeight / 2);
            bitmap.CopyPixels(new Int32Rect(centerX - 1, centerY - 1, 3, 3), pixels, 12, 0);
            double[] reference = [192, 160, 96];
            return reference.Select((input, channel) =>
                Enumerable.Range(0, 9).Average(i => (double)pixels[4 * i + channel]) / input).ToArray();
        }

        var brighter = Sample("default-brightness", -.28, 850);
        host.Shortcuts.Views.SceneBrightness = 80;
        ApplyViewPreferences();
        var darker = Sample("reduced-brightness", -Math.PI / 2, 850);
        host.Shortcuts.Views.SceneBrightness = 100;
        ApplyViewPreferences();
        var front = Sample("front", -Math.PI / 2, 850);
        var grazing = Sample("grazing", -.28, 850);
        var far = Sample("grazing-far", -.28, 1450);
        ToggleProjection();
        var ortho = Sample("orthographic", -.28, 1450);
        string report = Path.Combine(output, "checks.txt");
        File.WriteAllLines(report, new[] { ("Default brightness", brighter), ("Reduced brightness", darker), ("Front", front), ("Grazing", grazing), ("Grazing at distance", far), ("Orthographic", ortho) }
            .Select(row => row.Item1 + " B/G/R gain: " + string.Join(", ", row.Item2.Select(x => x.ToString("F3")))));
        void Check(bool success, string label)
        {
            File.AppendAllLines(report, [(success ? "PASS " : "FAIL ") + label]);
            if (!success) throw new InvalidOperationException(label);
        }
        Check(brighter.All(x => x is >= .95 and <= .99), "Default scene lighting brightens oblique surfaces");
        Check(darker.All(x => x is >= .78 and <= .81), "Scene brightness can be reduced");
        Check(front.All(x => x is >= .96 and <= 1.025), "Frontal textured face preserves source colour");
        double expected = .75 + .25 * Math.Sin(.28);
        Check(grazing.All(x => Math.Abs(x - expected) <= .02), "Grazing textured face follows the angle of incidence");
        Check(far.Zip(grazing, (a, b) => Math.Abs(a - b)).All(delta => delta <= .035),
            "Changing camera distance preserves grazing-face brightness");
        Check(ortho.All(x => Math.Abs(x - expected) <= .02), "Orthographic projection retains face shading");

        host.Shortcuts.Views.SurfaceGrid = true;
        ApplyViewPreferences();
        byte GridAlpha() => ((SolidColorBrush)((EmissiveMaterial)((GeometryModel3D)faceGrid.Content).Material).Brush).Color.A;
        Check(GridAlpha() == 184, "Surface grid defaults to 72% opacity");
        host.Shortcuts.Views.SurfaceGridOpacity = 25;
        ApplyViewPreferences();
        Check(GridAlpha() == 64, "Changing grid opacity updates the generated surface grid");
        host.Shortcuts.Views.SurfaceGridOpacity = 0;
        ApplyViewPreferences();
        Check(faceGrid.Content == null, "Zero opacity suppresses the surface grid");
    }
}
