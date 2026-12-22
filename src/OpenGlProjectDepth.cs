// Coat — Epicteta Lupercal
using OpenTK.Graphics.OpenGL4;

namespace Coat;

internal sealed partial class OpenGlProject
{
    private int depthFramebuffer, floatDepth, depthHost, depthWidth, depthHeight;
    private bool depthFiltered;
    private bool clipControlSupported, reversedDepth;
    internal bool UsesReversedDepth => reversedDepth;
    internal string? DepthFallback { get; private set; }
    internal bool DisableReversedDepthForTest { get; set; }

    private static bool SupportsClipControl()
    {
        GL.GetInteger(GetPName.MajorVersion, out int major);
        GL.GetInteger(GetPName.MinorVersion, out int minor);
        if (major > 4 || major == 4 && minor >= 5) return true;
        GL.GetInteger(GetPName.NumExtensions, out int count);
        for (int i = 0; i < count; i++)
            if (GL.GetString(StringNameIndexed.Extensions, i) == "GL_ARB_clip_control") return true;
        return false;
    }

    private bool BindSceneTarget(int hostFramebuffer, bool filter)
    {
        if (!filter && hostFramebuffer == 0) return false;
        const FramebufferTarget target = FramebufferTarget.Framebuffer;
        if (depthHost == hostFramebuffer && depthWidth == frameWidth && depthHeight == frameHeight && filter == depthFiltered)
        {
            if (depthFramebuffer == 0) return false;
            GL.BindFramebuffer(target, depthFramebuffer);
            return true;
        }

        ReleasePreciseDepth();
        depthFiltered = filter;
        depthHost = hostFramebuffer;
        depthWidth = frameWidth;
        depthHeight = frameHeight;
        DepthFallback = null;
        int color, samples = 1;
        bool renderbuffer = false;
        if (filter)
        {
            // Render directly into the filter input, without a framebuffer copy or multisampling.
            color = CreateFilterTarget();
        }
        else
        {
            GL.GetFramebufferAttachmentParameter(target, FramebufferAttachment.ColorAttachment0,
                FramebufferParameterName.FramebufferAttachmentObjectType, out int type);
            renderbuffer = type == (int)RenderbufferTarget.Renderbuffer;
            if (!renderbuffer && type != (int)All.Texture)
            {
                DepthFallback = $"color attachment type {type}";
                return false;
            }
            GL.GetFramebufferAttachmentParameter(target, FramebufferAttachment.ColorAttachment0,
                FramebufferParameterName.FramebufferAttachmentObjectName, out color);
            GL.GetInteger(GetPName.Samples, out samples);
        }
        floatDepth = GL.GenRenderbuffer();
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, floatDepth);
        if (samples > 1)
            GL.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, samples,
                RenderbufferStorage.DepthComponent32f, frameWidth, frameHeight);
        else
            GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.DepthComponent32f, frameWidth, frameHeight);
        depthFramebuffer = GL.GenFramebuffer();
        GL.BindFramebuffer(target, depthFramebuffer);
        if (renderbuffer)
            GL.FramebufferRenderbuffer(target, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, color);
        else
            GL.FramebufferTexture(target, FramebufferAttachment.ColorAttachment0, color, 0);
        GL.FramebufferRenderbuffer(target, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, floatDepth);
        var status = GL.CheckFramebufferStatus(target);
        if (status != FramebufferErrorCode.FramebufferComplete)
        {
            DepthFallback = status.ToString();
            GL.BindFramebuffer(target, hostFramebuffer);
            ReleasePreciseDepth();
            return false;
        }
        return true;
    }

    private void ReleasePreciseDepth()
    {
        if (depthFramebuffer != 0) GL.DeleteFramebuffer(depthFramebuffer);
        if (floatDepth != 0) GL.DeleteRenderbuffer(floatDepth);
        if (filterColor != 0) GL.DeleteTexture(filterColor);
        depthFiltered = false;
        depthHost = -1;
        depthFramebuffer = floatDepth = filterColor = 0;
    }
}
