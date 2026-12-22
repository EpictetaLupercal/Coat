// Coat — Epicteta Lupercal
using OpenTK.Graphics.OpenGL4;

namespace Coat;

internal sealed partial class OpenGlProject
{
    private int filterColor, filterProgram, filterVao;

    private int CreateFilterTarget()
    {
        const TextureTarget target = TextureTarget.Texture2D;
        filterColor = GL.GenTexture();
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(target, filterColor);
        GL.TexParameter(target, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(target, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(target, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(target, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.TexImage2D(target, 0, PixelInternalFormat.Rgba8, frameWidth, frameHeight, 0,
            PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
        GL.BindTexture(target, 0);
        return filterColor;
    }

    private void FilterEdges()
    {
        if (filterProgram == 0)
        {
            filterProgram = CreateProgram(FilterVertex, FilterFragment);
            filterVao = GL.GenVertexArray();
        }
        GL.UseProgram(filterProgram);
        GL.BindVertexArray(filterVao);
        GL.BindTexture(TextureTarget.Texture2D, filterColor);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        GL.BindVertexArray(0);
        GL.UseProgram(0);
    }

    private const string FilterVertex = """
        #version 330 core
        void main() {
            vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);
            gl_Position = vec4(p * 2.0 - 1.0, 0.0, 1.0);
        }
        """;

    // Short-span FXAA. Flat regions and faint grid lines skip the two directional reads.
    private const string FilterFragment = """
        #version 330 core
        uniform sampler2D scene;
        out vec4 fragment;
        float luma(vec3 c) { return dot(c, vec3(.299, .587, .114)); }
        void main() {
            vec2 pixel = 1.0 / vec2(textureSize(scene, 0));
            vec2 p = gl_FragCoord.xy * pixel;
            fragment = texture(scene, p);
            float mid = luma(fragment.rgb);
            float a = luma(textureOffset(scene, p, ivec2(-1, 1)).rgb);
            float b = luma(textureOffset(scene, p, ivec2( 1, 1)).rgb);
            float c = luma(textureOffset(scene, p, ivec2(-1,-1)).rgb);
            float d = luma(textureOffset(scene, p, ivec2( 1,-1)).rgb);
            float lo = min(min(a,b), min(c,d));
            float hi = max(max(a,b), max(c,d));
            if (hi - lo < max(.045, hi * .15)) return;
            vec2 dir = vec2(c + d - a - b, b + d - a - c);
            float bias = max(.008, (a+b+c+d) * .03125);
            dir /= min(abs(dir.x),abs(dir.y)) + bias;
            vec2 stepUV = clamp(dir, vec2(-4), vec2(4)) * pixel / 6.0;
            vec3 aa = .5 * (textureLod(scene,p-stepUV,0.0).rgb + textureLod(scene,p+stepUV,0.0).rgb);
            if (mid >= lo - .02 && mid <= hi + .02) fragment.rgb = aa;
        }
        """;
}
