// Coat — Epicteta Lupercal
using System.Windows;
using System.Windows.Media;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Coat;

internal sealed partial class OpenGlProject
{
    private int axesProgram, axesVao, axesViewport, axesWidth;
    private readonly int[] axisEndpoints = new int[6], axisInks = new int[3];

    private void DrawWorldAxes(Project3DPane.GpuFrameData frame, int width, int height)
    {
        if (!frame.Axes) return;
        if (axesProgram == 0)
        {
            axesProgram = CreateProgram(AxesVertexShader, AxesFragmentShader);
            axesVao = GL.GenVertexArray();
            axesViewport = GL.GetUniformLocation(axesProgram, "viewportSize");
            axesWidth = GL.GetUniformLocation(axesProgram, "halfWidth");
            for (int i = 0; i < axisEndpoints.Length; i++)
                axisEndpoints[i] = GL.GetUniformLocation(axesProgram, $"endpoints[{i}]");
            for (int i = 0; i < axisInks.Length; i++)
                axisInks[i] = GL.GetUniformLocation(axesProgram, $"inks[{i}]");
        }

        GL.UseProgram(axesProgram);
        int count = 0;
        var size = new Size(width, height);
        for (int axis = 0; axis < frame.AxisColors.Length; axis++)
        {
            if (pane.GetWorldAxisSegment(axis, size) is not { } span ||
                (span.End - span.Start).LengthSquared < .25) continue;

            // Clip in double precision before sending the endpoints to OpenGL. Very
            // long world-space lines lose precision at the near plane during rotation.
            GL.Uniform3(axisEndpoints[count * 2], ScreenDepth(span.Start, span.StartDepth));
            GL.Uniform3(axisEndpoints[count * 2 + 1], ScreenDepth(span.End, span.EndDepth));
            GL.Uniform4(axisInks[count], ToVector(frame.AxisColors[axis]));
            count++;
        }

        if (count > 0)
        {
            GL.Uniform2(axesViewport, (float)width, (float)height);
            GL.Uniform1(axesWidth, 1.25f * (float)VisualTreeHelper.GetDpi(Surface).DpiScaleX);
            GL.BindVertexArray(axesVao);
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
            GL.ColorMask(true, true, true, false);
            GL.DepthMask(false);
            GL.DrawArrays(PrimitiveType.Triangles, 0, count * 6);
            GL.DepthMask(true);
            GL.ColorMask(true, true, true, true);
            GL.Disable(EnableCap.Blend);
            drawCalls++;
        }
        GL.UseProgram(program);
        boundMesh = null;

        Vector3 ScreenDepth(Point screen, double depth)
        {
            var c = frame.Camera;
            double range = c.Far - c.Near;
            double z = c.Orthographic
                ? 2 * (depth - c.Near) / range - 1
                : (c.Far + c.Near - 2 * c.Far * c.Near / depth) / range;
            if (reversedDepth) z = c.Near * (c.Far / depth - 1) / range;
            return new((float)(screen.X * 2 / width - 1), (float)(1 - screen.Y * 2 / height),
                (float)Math.Clamp(z, reversedDepth ? 0 : -1, 1));
        }
    }

    private const string AxesVertexShader = """
        #version 330 core
        uniform vec3 endpoints[6];
        uniform vec4 inks[3];
        uniform vec2 viewportSize;
        uniform float halfWidth;
        out float across;
        flat out vec4 color;

        void main() {
            int axis = gl_VertexID / 6;
            int corner = gl_VertexID % 6;
            vec3 start = endpoints[axis * 2];
            vec3 end = endpoints[axis * 2 + 1];
            vec3 point = corner == 2 || corner >= 4 ? end : start;
            vec2 along = normalize((end.xy - start.xy) * viewportSize);
            vec2 normal = vec2(-along.y, along.x);
            across = corner == 1 || corner == 2 || corner == 4 ? 1.0 : -1.0;
            point.xy += normal * across * halfWidth * 2.0 / viewportSize;
            gl_Position = vec4(point, 1.0);
            color = inks[axis];
        }
        """;

    private const string AxesFragmentShader = """
        #version 330 core
        in float across;
        flat in vec4 color;
        out vec4 fragment;
        void main() {
            fragment = vec4(color.rgb, color.a * (1.0 - smoothstep(.24, 1.0, abs(across))));
        }
        """;
}
