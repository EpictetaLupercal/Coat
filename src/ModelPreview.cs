// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Coat;

// A single batched mesh keeps previews independent of the number of exported brushes.
internal static class ModelPreview
{
    internal static MeshGeometry3D Geometry(ModelAsset asset, bool source)
    {
        var mesh = new MeshGeometry3D();
        if (source)
        {
            var input = asset.Mesh;
            // Do not smooth across the corners of a box.
            foreach (int i in input.Indices) mesh.Positions.Add(input.Vertices[i].Point);
        }
        else
        {
            foreach (var brush in asset.Parts)
            foreach (var side in brush.Sides)
            {
                int start = mesh.Positions.Count;
                foreach (var p in side.Points) mesh.Positions.Add(p.Point);
                for (int i = 2; i < side.Points.Count; i++)
                {
                    mesh.TriangleIndices.Add(start);
                    mesh.TriangleIndices.Add(start + i - 1);
                    mesh.TriangleIndices.Add(start + i);
                }
            }
        }
        mesh.Freeze();
        return mesh;
    }

    internal static BitmapSource Render(MeshGeometry3D mesh)
    {
        const int pixels = 336;
        var bounds = mesh.Bounds;
        var center = bounds.Location + new Vector3D(bounds.SizeX, bounds.SizeY, bounds.SizeZ) * .5;
        var eye = new Vector3D(1.05, -1.55, .94);
        eye.Normalize();
        var up = new Vector3D(0, 0, 1);
        var right = Vector3D.CrossProduct(up, eye);
        right.Normalize();
        up = Vector3D.CrossProduct(eye, right);
        double radius = 0;
        foreach (var point in mesh.Positions)
        {
            var v = point - center;
            radius = Math.Max(radius, Math.Max(Math.Abs(Vector3D.DotProduct(v, right)), Math.Abs(Vector3D.DotProduct(v, up))));
        }
        var clay = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(206, 220, 236)));
        var subject = new GeometryModel3D(mesh, clay) { BackMaterial = clay };
        var stage = new Viewport3D
        {
            Camera = new OrthographicCamera(center + eye * 450, -eye, up, Math.Max(1, radius * 2.38)),
            Children = { new ModelVisual3D { Content = new Model3DGroup
            {
                Children = {
                    new AmbientLight(Color.FromRgb(86, 90, 103)),
                    new DirectionalLight(Color.FromRgb(190, 188, 175), new Vector3D(.35, .58, -1)),
                    new DirectionalLight(Color.FromRgb(55, 93, 110), new Vector3D(-1, -.6, -.25)),
                    subject
                }
            } } }
        };
        stage.Measure(new Size(pixels, pixels));
        stage.Arrange(new Rect(0, 0, pixels, pixels));
        stage.UpdateLayout();
        var image = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        image.Render(stage);
        image.Freeze();
        return image;
    }
}
