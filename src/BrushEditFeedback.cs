// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Media;

namespace Coat;

internal sealed partial class Project3DPane
{
    private readonly InteractionFeedbackLayer brushEditFeedback = new() { Insets = new Thickness(0) };
    private bool CanShowBrushEditWave => brushEditFeedback.CanPlay && host.Shortcuts.ConstructionFeedback;

    private BrushSide[] ChangedBrushFaces(IReadOnlyDictionary<string, List<SolidBrush>> replacements)
    {
        if (!CanShowBrushEditWave) return [];
        var faces = new List<BrushSide>();
        foreach (var previous in scene)
        {
            if (!replacements.TryGetValue(previous.Id, out var parts)) continue;
            var originalFaces = previous.Sides.ToDictionary(side => side.Id);
            foreach (var part in parts)
                foreach (var side in part.Sides)
                    if (part.Id != previous.Id || !originalFaces.TryGetValue(side.Id, out var original) ||
                        !side.Points.SequenceEqual(original.Points) || side.UV != original.UV ||
                        side.ContentFlags != original.ContentFlags || side.SurfaceFlags != original.SurfaceFlags ||
                        side.SurfaceValue != original.SurfaceValue)
                        faces.Add(side);
        }
        return faces.ToArray();
    }

    private void ShowBrushEditWave(IReadOnlyList<BrushSide> sides)
    {
        if (sides.Count == 0 || !CanShowBrushEditWave) return;

        var points = sides.SelectMany(side => side.Points).ToArray();
        var spans = Enumerable.Range(0, 3).Select(axis => (
            Axis: axis, Min: points.Min(p => p.At(axis)), Max: points.Max(p => p.At(axis)))).ToArray();
        var (axis, from, to) = spans.MaxBy(span => span.Max - span.Min);
        var project = host.Document;
        int revision = host.Canvas.ProjectSceneRevision;
        var crest = new Pen(host.ChromeBrush("#78DCC1"), 1.55);
        var tail = new Pen(host.ChromeBrush("#78DCC1"), 1.0);
        crest.Freeze();
        tail.Freeze();

        brushEditFeedback.Add(FeedbackCue.BrushEdit, 330,
            () => CanShowBrushEditWave && ReferenceEquals(project, host.Document) && revision == host.Canvas.ProjectSceneRevision,
            (dc, progress) =>
            {
                double trail = (to - from) * .12;
                double position = from + (to - from + trail) * progress;
                var eye = Eye;
                foreach (var side in sides)
                {
                    if (side.Normal.Dot(eye - side.Points[0]) <= 0) continue;
                    dc.PushOpacity(.68 * (1 - progress));
                    DrawWaveLine(dc, side, axis, position, crest);
                    dc.Pop();
                    dc.PushOpacity(.30 * (1 - progress));
                    DrawWaveLine(dc, side, axis, position - trail, tail);
                    dc.Pop();
                }
            });
    }

    private void DrawWaveLine(DrawingContext dc, BrushSide side, int axis, double position, Pen pen)
    {
        B3? first = null;
        for (int i = 0; i < side.Points.Count; i++)
        {
            var a = side.Points[i];
            var b = side.Points[(i + 1) % side.Points.Count];
            double before = a.At(axis) - position;
            double after = b.At(axis) - position;
            if ((before < 0) == (after < 0)) continue;
            var point = a + (b - a) * (before / (before - after));
            if (!first.HasValue) { first = point; continue; }
            if ((first.Value - point).Length < 1e-6) continue;
            if (Project(first.Value) is Point start && Project(point) is Point end)
                dc.DrawLine(pen, start, end);
            return;
        }
    }
}
