// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Coat;

public partial class MainWindow
{
    internal static int VerifyGpuProjectView(string output, bool axesOnly)
    {
        Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int exitCode = 1;
        app.Startup += async (_, _) =>
        {
            MainWindow? host = null;
            try
            {
                host = new MainWindow { TestMode = true, TestGpuViewport = true, Width = 1280, Height = 820, ShowInTaskbar = false };
                host.Shortcuts.AnimatedMenus = false;
                host.ShowPerspective();
                host.Show();
                var pane = host.EnsureBrushPane();
                if (axesOnly) await pane.CheckGpuWorldAxes(output);
                else await pane.CheckGpuProjectView(output);
                exitCode = 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(output, "error.txt"), ex.ToString()); }
            finally { host?.Close(); app.Shutdown(exitCode); }
        };
        return app.Run();
    }
}

internal sealed partial class Project3DPane
{
    internal async Task CheckGpuProjectView(string output)
    {
        string log = Path.Combine(output, "checks.txt");
        File.WriteAllText(log, "");
        void Check(bool success, string label)
        {
            File.AppendAllLines(log, [(success ? "PASS " : "FAIL ") + label]);
            if (!success) throw new InvalidOperationException(label);
        }

        var plan = new Plan();
        plan.MaterialImages = plan.MaterialImages.SetItem("gpu-checker", TextureFixture());
        var floor = BrushGeometry.Prism(new(0, -16, 0,
            [new(-128, -128), new(128, -128), new(128, 128), new(-128, 128)], Color: "#CE7851"), "floor");
        var other = BrushGeometry.Transform(floor, p => p + new B3(-3500, 0, 0), true) with { Id = "other" };
        plan.Brushes.AddRange([floor, other]);
        host.LoadDocument(plan, "");
        host.UpdateLayout();
        await Dispatcher.InvokeAsync(Refresh, DispatcherPriority.ApplicationIdle);
        var renderer = gpu ?? throw new InvalidOperationException(GpuFailure ?? "OpenGL unavailable");
        void View(B3 aim, double angle, double range)
        {
            target = aim.Point;
            azimuth = angle;
            elevation = .65;
            distance = range;
            UpdateCamera();
        }

        async Task<BitmapSource> Image(string? name = null)
        {
            var bmp = await renderer.CaptureForTest().WaitAsync(TimeSpan.FromSeconds(6));
            if (name != null)
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bmp));
                using var file = File.Create(Path.Combine(output, name + ".png"));
                png.Save(file);
            }
            return bmp;
        }
        byte[] Pixels(BitmapSource bmp)
        {
            var pixels = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
            bmp.CopyPixels(pixels, bmp.PixelWidth * 4, 0);
            return pixels;
        }
        bool Different(BitmapSource a, BitmapSource b) => !Pixels(a).AsSpan().SequenceEqual(Pixels(b));

        host.Shortcuts.Views.OrientationAxes = false;
        host.Shortcuts.Views.SurfaceGrid = false;
        ApplyViewPreferences();
        const double alongY = -Math.PI / 2;
        View(default, alongY, 460);
        host.Shortcuts.Views.Fxaa = true;
        var solid = await Image("solid");
        int filteredCalls = renderer.LastFrame.DrawCalls;
        host.Shortcuts.Views.Fxaa = false;
        ApplyViewPreferences();
        var aliased = await Image("unfiltered");
        Check(Different(solid, aliased) && renderer.LastFrame.DrawCalls == filteredCalls - 1 &&
            renderer.LastFrame.GeometryBytes == 0, "FXAA smooths edges in one pass without uploading geometry");
        host.Shortcuts.Views.Fxaa = true;
        ApplyViewPreferences();
        Check(!Different(solid, await Image()), "Re-enabling FXAA restores the filtered image");
        Check(renderer.Device?.Length > 0 && renderer.LastFrame.Zones == 1 && renderer.LastFrame.Triangles == 12,
            $"The GPU draws one visible 12-triangle brush ({renderer.LastFrame.Zones} zones, {renderer.LastFrame.Triangles} triangles)");
        var center = new Point(viewport.ActualWidth / 2, viewport.ActualHeight / 2);
        Check(Pick(center) is { Brush.Id: "floor", Side.Id: "top" }, "Picking matches the projected top face");
        var pixels = Pixels(solid);
        int middle = (solid.PixelWidth * (solid.PixelHeight / 2) + solid.PixelWidth / 2) * 4;
        Check(pixels[middle + 2] > pixels[middle] * 1.5, "Center pixel is the warm floor material");

        host.Shortcuts.Views.SurfaceGrid = true;
        host.Shortcuts.Views.SurfaceGridOpacity = 72;
        ApplyViewPreferences();
        var gridded = await Image("grid");
        Check(Different(solid, gridded) && renderer.LastFrame is { Triangles: 12, GeometryBytes: 0 },
            "The shader changes the image without extra triangles or geometry uploads");
        host.Shortcuts.Views.SurfaceGridOpacity = 20;
        ApplyViewPreferences();
        var faint = await Image();
        Check(Different(faint, gridded) && renderer.LastFrame.GeometryBytes == 0, "Opacity only changes shader state");

        View(new(-3500, 0, 0), alongY, 460);
        await Image();
        Check(Pick(center)?.Brush.Id == "other" && renderer.LastFrame.Zones == 1, "Picking and frustum agree after looking at the other zone");
        View(new(6000, 6000, 0), alongY, 460);
        await Image();
        Check(renderer.LastFrame is { Zones: 0, Triangles: 0, GeometryBytes: 0 }, "Empty view submits no zone geometry");
        View(default, alongY, 460);
        await Image();
        Check(renderer.LastFrame is { Zones: 1, Triangles: 12, GeometryBytes: 0 }, "Returning to a zone reuses its GPU buffers");

        Basis(out var forward, out var right, out var up);
        var frustum = new RenderCamera(Eye, forward, right, up, 1, 2000, .8, .45, false);
        var p = Eye + forward * 200 + right * 240;
        Check(frustum.Sees(new(p - new B3(110, 110, 32), p + new B3(110, 110, 32))),
            "A large brush overlapping the edge survives the frustum test");
        ToggleProjection();
        await Image();
        Check(Pick(center)?.Brush.Id == "floor" && renderer.LastFrame.Zones == 1, "Orthographic drawing and picking agree");
        ToggleProjection();
        View(default, alongY, 460);

        host.Shortcuts.Views.SurfaceGrid = false;
        ApplyViewPreferences();
        BrushDown(center, 1, ModifierKeys.Shift);
        BrushUp(center, ModifierKeys.Shift);
        Check(SurfaceSelection.Single().Key.Brush == "floor" && AssignMaterial("gpu-checker", null), "Shift-click selects the face for a material edit");
        Refresh();
        var tiled = await Image("texture");
        Check(Different(tiled, solid), "Texture appears on the selected face");
        var reference = SurfaceSelection.Single().Key;
        PreviewUVs(side => side.UV with { OffsetU = side.UV.OffsetU + 1 });
        var shifted = await Image("uv-preview");
        Check(Different(tiled, shifted) && FindSide(reference)?.UV.OffsetU != gpuUvPreview[reference].OffsetU,
            "UV preview updates the texture while leaving the document untouched");
        EndUvPreview();
        await Image();
        host.Undo();
        Refresh();
        Check(!Different(solid, await Image()), "Undo restores the original material");

        var activeFloor = host.Document.Brushes.Single(b => b.Id == "floor");
        proposals[activeFloor.Id] = [BrushGeometry.Transform(activeFloor, point => point + new B3(70, 0, 0), true)];
        DrawGhost();
        Check(!ReferenceEquals(activeFloor, proposals[activeFloor.Id].Single()) && Different(solid, await Image("transform-preview")),
            "Transform preview replaces the rendered surface while the brush is unchanged");
        proposals.Clear();
        DrawGhost();
        Check(!Different(solid, await Image()), "Cancelling the preview redraws the original brush");

        var before = renderScene.Zones.ToDictionary();
        host.Mutate(() =>
        {
            var brush = host.Document.Brushes[0];
            host.Document.Brushes[0] = BrushGeometry.Transform(brush, point => point + new B3(1600, 0, 0), true);
        });
        Refresh();
        var stationary = before.Single(p => p.Value.Entries[0].Brush.Id == "other");
        Check(ReferenceEquals(stationary.Value, renderScene.Zones[stationary.Key]) &&
            !renderScene.Zones.Keys.Contains(before.Single(p => p.Value.Entries[0].Brush.Id == "floor").Key),
            "Moving a brush between zones retains the unrelated zone and removes its old membership");
        await Image();
        Check(renderer.LastFrame.Triangles == 0, "Old location no longer submits geometry");
        host.Undo();
        Refresh();
        Check(!Different(solid, await Image()), "Undo restores the brush and its zone");
        // Let the inspector and document notifications queued by Undo settle.
        await Task.Delay(350);
        var rendered = renderer.Frames;
        await Task.Delay(350);
        Check(renderer.Frames == rendered, $"The OpenGL viewport stops rendering at rest ({renderer.Frames - rendered} new frames)");

        SolidBrush Box(string id, double nearX, double y, double halfWidth, double halfHeight, string color, double thickness = 32) =>
            BrushGeometry.Prism(new(0, -halfHeight, halfHeight,
                [new(nearX, y - halfWidth), new(nearX + thickness, y - halfWidth),
                 new(nearX + thickness, y + halfWidth), new(nearX, y + halfWidth)], Color: color), id);
        var wall = Box("wall", 1100, 0, 320, 320, "#A35425");
        var hidden = Box("hidden", 2300, 0, 72, 72, "#34BD66");
        var partial = Box("partial", 3100, 960, 120, 120, "#2542CF");
        plan = new Plan();
        plan.Brushes.AddRange([wall, hidden, partial]);
        host.LoadDocument(plan, "");
        Refresh();
        target = new B3(1100, 0, 0).Point;
        distance = 1100;
        azimuth = Math.PI;
        elevation = 0;
        UpdateCamera();

        var culled = await Image("occlusion");
        Check(renderer.LastFrame is { Zones: 2, Occluded: 1 }, $"A wall hides a full zone and retains a partially visible zone ({renderer.LastFrame})");
        Check(Pick(center)?.Brush.Id == "wall", "Picking still hits the opaque wall");
        renderer.DisableOcclusionForTest = true;
        Check(!Different(culled, await Image()) && renderer.LastFrame is { Zones: 3, Occluded: 0 },
            "Occlusion skips drawing without changing pixels");
        renderer.DisableOcclusionForTest = false;
        ToggleProjection();
        var ortho = await Image();
        Check(renderer.LastFrame.Occluded == 1, "The wall also hides the zone in orthographic view");
        renderer.DisableOcclusionForTest = true;
        Check(!Different(ortho, await Image()), "Orthographic occlusion preserves the image");
        renderer.DisableOcclusionForTest = false;
        ToggleProjection();

        host.Mutate(() => host.Document.Brushes.RemoveAll(brush => brush.Id == "wall"));
        Refresh();
        Check(Different(culled, await Image()) && renderer.LastFrame.Occluded == 0 &&
            Pick(center)?.Brush.Id == "hidden", "Removing a wall reveals the hidden brush immediately");
        host.Undo();
        Refresh();
        await Image();
        Check(renderer.LastFrame.Occluded == 1, "Undo makes the wall an occluder again");

        host.Mutate(() =>
        {
            host.Document.MaterialImages = host.Document.MaterialImages.SetItem("gpu-translucent", TextureFixture(96));
            int index = host.Document.Brushes.FindIndex(brush => brush.Id == "wall");
            host.Document.Brushes[index] = wall with
            {
                Sides = wall.Sides.Select(side => side with { UV = side.UV with { Material = "gpu-translucent" } }).ToList()
            };
        });
        Refresh();
        await Image();
        Check(renderer.LastFrame.Occluded == 0, "A translucent wall does not hide another zone");

        var interior = new Plan();
        interior.MaterialImages = plan.MaterialImages.SetItem("gpu-translucent", TextureFixture(96));
        interior.Brushes.Add(wall with
        {
            Sides = wall.Sides.Select(side => side with { UV = side.UV with { Material = "gpu-translucent" } }).ToList()
        });
        host.LoadDocument(interior, "");
        Refresh();
        target = new B3(1216, 0, 0).Point;
        distance = 100;
        azimuth = Math.PI;
        elevation = 0;
        UpdateCamera();
        var inside = await Image();
        Check(Pick(center) == null, "Picking ignores the invisible interior of a translucent brush");
        renderer.DisableBackfaceCullingForTest = true;
        Check(Different(inside, await Image()), "Even a translucent brush is one-sided from the interior");
        renderer.DisableBackfaceCullingForTest = false;

        var shared = new Plan();
        shared.Brushes.AddRange([
            Box("near", 360, 0, 120, 120, "#FC3210"),
            Box("occluded", 750, 0, 40, 40, "#10EE25"),
            Box("adjacent", 890, -490, 60, 60, "#1987F0")
        ]);
        host.LoadDocument(shared, "");
        Refresh();
        host.Shortcuts.Views.Fxaa = false;
        host.Shortcuts.Views.ShowTextures = false;
        host.Shortcuts.Views.OrientationAxes = false;
        ApplyViewPreferences();
        target = new B3(100, 0, 0).Point;
        distance = 100;
        azimuth = Math.PI;
        elevation = 0;
        UpdateCamera();
        var grouped = await Image("shared");
        Check(renderer.LastFrame is { Zones: 2, Triangles: 24, DrawCalls: 1 },
            $"A single draw covers two zones and skips a hidden brush within a visible zone ({renderer.LastFrame})");
        renderer.DisableOcclusionForTest = true;
        Check(!Different(grouped, await Image()) && renderer.LastFrame is { Triangles: 36, GeometryBytes: 0 },
            "Disabling brush occlusion restores the triangles without changing the image");
        var sharedPixels = Pixels(grouped);
        Check(Enumerable.Range(0, sharedPixels.Length / 4).Any(i => sharedPixels[4*i] > 175 &&
            sharedPixels[4*i] > 2 * sharedPixels[4*i+2]), "The second zone contributes its blue face");
        host.Shortcuts.Views.Fxaa = true;
        ApplyViewPreferences();

        var distant = new Plan();
        distant.Brushes.Add(Box("front", 12000, 0, 1000, 1000, "#FF4422", .125));
        // A separate solid with an actual air gap. Keep both in the same GPU zone.
        distant.Brushes.Add(Box("behind", 12000.25, 0, 1000, 1000, "#2244FF", .125));
        host.LoadDocument(distant, "");
        Refresh();
        host.Shortcuts.Views.ShowTextures = false;
        ApplyViewPreferences();
        target = new B3(100, 0, 0).Point;
        distance = 100;
        azimuth = Math.PI;
        elevation = 0;
        UpdateCamera();
        renderer.DisableOcclusionForTest = true;
        var precision = await Image("distant-reversed-depth");
        var depthPixels = Pixels(precision);
        int sample = (precision.PixelWidth * (precision.PixelHeight / 2) + precision.PixelWidth / 2) * 4;
        Check(renderer.UsesReversedDepth && depthPixels[sample + 2] > depthPixels[sample] * 2,
            $"32-bit reversed depth hides a surface behind a quarter-unit separation at 12,000 units ({renderer.UsesReversedDepth}, {renderer.DepthFallback}, red {depthPixels[sample + 2]}, blue {depthPixels[sample]})");
        renderer.DisableReversedDepthForTest = true;
        File.AppendAllLines(log, [$"Legacy depth differs on this fixture: {Different(precision, await Image("distant-legacy-depth"))}"]);
        renderer.DisableReversedDepthForTest = false;
        host.Width += 80;
        host.UpdateLayout();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var resized = await Image();
        Check(renderer.UsesReversedDepth && resized.PixelWidth > precision.PixelWidth,
            "The 32-bit depth buffer is recreated after a viewport resize");

        var clip = ClipFaceForOverlay([new(-1, -1, 0), new(10, -1, 0), new(10, 1, 0), new(-1, 1, 0)]);
        Check(clip.Count == 4 && clip.All(p => Project(p).HasValue), "The face highlight retains the visible part when its corners cross the near plane");
    }

    private static string TextureFixture(byte alpha = 255)
    {
        const int size = 8;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int pixel = 4 * (y * size + x);
            pixels[pixel] = (byte)(x < 4 ? 35 : 225);
            pixels[pixel + 1] = (byte)(y < 4 ? 70 : 235);
            pixels[pixel + 2] = 45;
            pixels[pixel + 3] = alpha;
        }
        var image = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var buffer = new MemoryStream();
        png.Save(buffer);
        return Convert.ToBase64String(buffer.ToArray());
    }
}
