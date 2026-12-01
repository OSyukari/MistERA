using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

/// <summary>
/// GPU-accelerated layered sprite compositor for PortraitManager.CharaPortrait_ImageSprite.
/// Composites an ordered list of source texture regions onto a RenderTexture in premultiplied
/// Porter-Duff SrcOver space, unpremultiplies back to straight alpha, and transfers to a Texture2D.
/// All pixel coordinates use a top-left (0, 0) origin.
/// </summary>
public static class PortraitSpriteCompositor
{
    public struct DrawCommand
    {
        public Texture2D Texture;
        public Rect SrcPixels;   // top-left pixel rect; width/height <= 0 means full texture
        public Rect DstPixels;   // top-left pixel rect on canvas; width/height <= 0 means SrcPixels size
        public bool FlipX;
        public bool FlipY;
        public float Opacity;
    }

    static Material _compositeMat;

    static Material CompositeMaterial
    {
        get
        {
            if (_compositeMat == null)
            {
                var shader = Resources.Load<Shader>("Shaders/PortraitSpriteComposite");
                if (shader == null) shader = Shader.Find("Hidden/PortraitSpriteComposite");
                if (shader != null)
                {
                    _compositeMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                }
                else
                {
                    Debug.LogError("PortraitSpriteCompositor: shader 'Shaders/PortraitSpriteComposite' not found.");
                }
            }
            return _compositeMat;
        }
    }

    /// <summary>
    /// Composites all draw commands into a new straight-alpha Texture2D of size (canvasWidth, canvasHeight).
    /// Returns null if the canvas is invalid or the shader is unavailable.
    /// </summary>
    public static Texture2D Composite(int canvasWidth, int canvasHeight, IList<DrawCommand> commands, FilterMode filterMode = FilterMode.Bilinear)
    {
        if (canvasWidth <= 0 || canvasHeight <= 0 || commands == null || commands.Count == 0) return null;
        var mat = CompositeMaterial;
        if (mat == null) return null;

        var rtPremul = RenderTexture.GetTemporary(canvasWidth, canvasHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
        var rtFinal = RenderTexture.GetTemporary(canvasWidth, canvasHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
        var prevActive = RenderTexture.active;

        try
        {
            DrawPremultiplied(rtPremul, canvasWidth, canvasHeight, commands, mat);

            // Pass 1: unpremultiply into rtFinal
            bool canCopyTexture = (SystemInfo.copyTextureSupport & CopyTextureSupport.RTToTexture) != 0;
            mat.SetFloat("_FlipY", 0f);
            Graphics.Blit(rtPremul, rtFinal, mat, 1);

            Texture2D result;
            if (canCopyTexture)
            {
                result = new Texture2D(canvasWidth, canvasHeight, rtFinal.graphicsFormat, TextureCreationFlags.None);
                result.filterMode = filterMode;
                result.wrapMode = TextureWrapMode.Clamp;
                Graphics.CopyTexture(rtFinal, 0, 0, result, 0, 0);
            }
            else
            {
                result = new Texture2D(canvasWidth, canvasHeight, TextureFormat.RGBA32, false);
                result.filterMode = filterMode;
                result.wrapMode = TextureWrapMode.Clamp;
                RenderTexture.active = rtFinal;
                result.ReadPixels(new Rect(0, 0, canvasWidth, canvasHeight), 0, 0, false);
                result.Apply(false, false);
            }

            return result;
        }
        finally
        {
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rtPremul);
            RenderTexture.ReleaseTemporary(rtFinal);
        }
    }

    /// <summary>
    /// Composites the draw commands into an existing straight-alpha RenderTexture (its size is the canvas). Used by animated composites,
    /// which redraw every time a layer advances and show the RenderTexture directly (no Texture2D transfer). False if the shader is missing.
    /// </summary>
    public static bool CompositeInto(RenderTexture target, IList<DrawCommand> commands)
    {
        if (target == null || commands == null) return false;
        var mat = CompositeMaterial;
        if (mat == null) return false;

        var rtPremul = RenderTexture.GetTemporary(target.width, target.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
        var prevActive = RenderTexture.active;
        try
        {
            DrawPremultiplied(rtPremul, target.width, target.height, commands, mat);
            mat.SetFloat("_FlipY", 0f);
            Graphics.Blit(rtPremul, target, mat, 1);
            return true;
        }
        finally
        {
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rtPremul);
        }
    }

    /// <summary>Pass 0: renders each layer in z-order into rtPremul (premultiplied SrcOver).</summary>
    static void DrawPremultiplied(RenderTexture rtPremul, int canvasWidth, int canvasHeight, IList<DrawCommand> commands, Material mat)
    {
        RenderTexture.active = rtPremul;
        GL.Clear(true, true, Color.clear);

        GL.PushMatrix();
        GL.LoadPixelMatrix(0, canvasWidth, canvasHeight, 0);

        for (int i = 0; i < commands.Count; i++)
        {
            var cmd = commands[i];
            if (cmd.Texture == null || cmd.Opacity <= 0f) continue;

            float texW = cmd.Texture.width;
            float texH = cmd.Texture.height;
            if (texW <= 0f || texH <= 0f) continue;

            float sx = cmd.SrcPixels.x;
            float sy = cmd.SrcPixels.y;
            float sw = cmd.SrcPixels.width > 0f ? cmd.SrcPixels.width : texW;
            float sh = cmd.SrcPixels.height > 0f ? cmd.SrcPixels.height : texH;

            float dx = cmd.DstPixels.x;
            float dy = cmd.DstPixels.y;
            float dw = cmd.DstPixels.width > 0f ? cmd.DstPixels.width : sw;
            float dh = cmd.DstPixels.height > 0f ? cmd.DstPixels.height : sh;

            // Convert top-left source pixels to Unity's bottom-left UVs
            float u0 = sx / texW;
            float u1 = (sx + sw) / texW;
            float vTop = 1f - (sy / texH);
            float vBottom = 1f - ((sy + sh) / texH);

            if (cmd.FlipX) { float tmp = u0; u0 = u1; u1 = tmp; }
            if (cmd.FlipY) { float tmp = vTop; vTop = vBottom; vBottom = tmp; }

            mat.mainTexture = cmd.Texture;
            mat.SetFloat("_Alpha", Mathf.Clamp01(cmd.Opacity));
            mat.SetPass(0);

            GL.Begin(GL.QUADS);
            GL.TexCoord2(u0, vTop);    GL.Vertex3(dx,      dy,      0f);
            GL.TexCoord2(u1, vTop);    GL.Vertex3(dx + dw, dy,      0f);
            GL.TexCoord2(u1, vBottom); GL.Vertex3(dx + dw, dy + dh, 0f);
            GL.TexCoord2(u0, vBottom); GL.Vertex3(dx,      dy + dh, 0f);
            GL.End();
        }

        GL.PopMatrix();
    }

    /// <summary>
    /// Crops a top-left pixel sub-rectangle from a source Texture2D into a new independent Texture2D.
    /// Uses GPU compositing path so it works even on non-readable GPU-only textures (e.g. CopyTexture results).
    /// </summary>
    public static Texture2D CropTexture(Texture2D source, Rect topLeftCropPixels, FilterMode filterMode = FilterMode.Bilinear)
    {
        if (source == null || source.width <= 0 || source.height <= 0) return null;

        int x = Mathf.Clamp(Mathf.RoundToInt(topLeftCropPixels.x), 0, source.width - 1);
        int y = Mathf.Clamp(Mathf.RoundToInt(topLeftCropPixels.y), 0, source.height - 1);
        int w = Mathf.Clamp(Mathf.RoundToInt(topLeftCropPixels.width), 1, source.width - x);
        int h = Mathf.Clamp(Mathf.RoundToInt(topLeftCropPixels.height), 1, source.height - y);

        var cmd = new DrawCommand
        {
            Texture = source,
            SrcPixels = new Rect(x, y, w, h),
            DstPixels = new Rect(0, 0, w, h),
            FlipX = false,
            FlipY = false,
            Opacity = 1f
        };
        return Composite(w, h, new[] { cmd }, filterMode);
    }
}
