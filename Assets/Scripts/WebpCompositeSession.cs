using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using MistEra.Webp;

/// <summary>One layer of an animated composite, bottom to top. Either a pre-composited static run or one animated .webp piece.</summary>
public class AnimatedCompositeLayer
{
    /// <summary>Static run: canvas-size texture owned by the sprite cache (never destroyed here). Null for an animated layer.</summary>
    public Texture2D StaticTexture;
    /// <summary>Animated layer: .webp asset path (same lookup as scr_WebpPlayer.Play).</summary>
    public string WebpPath;
    /// <summary>Top-left pixel rects like PortraitSpriteCompositor.DrawCommand; zero size = full / source size.</summary>
    public Rect Src;
    public Rect Dst;
    public bool FlipX, FlipY;
    public float Opacity = 1f;
    public float Speed = 1f;
    /// <summary>Null or true = loop forever; false = play once.</summary>
    public bool? Loop;

    public bool IsAnimated => StaticTexture == null && !string.IsNullOrEmpty(WebpPath);
}

/// <summary>What CharaPortrait_ImageSprite hands to scr_WebpPlayer.PlayComposite.</summary>
public class AnimatedCompositeRecipe
{
    /// <summary>The composite key (scr_WebpPlayer.CurrentPath while it plays).</summary>
    public string Key;
    public int CanvasWidth, CanvasHeight;
    public FilterMode FilterMode = FilterMode.Bilinear;
    public readonly List<AnimatedCompositeLayer> Layers = new List<AnimatedCompositeLayer>();
}

/// <summary>
/// Plays an AnimatedCompositeRecipe (Docs/Assets/Plan_RpgMakerAnimConvert.md part C): each animated layer streams its own .webp
/// (WebpAnimSession, decoded on a worker thread, own clock and loop count, same timing rules as scr_WebpPlayer); whenever a layer shows
/// a new frame the stack is recomposited on the GPU into one RenderTexture (Texture). Main thread only, owned by scr_WebpPlayer.
/// </summary>
public sealed class WebpCompositeSession : IDisposable
{
    class AnimLayer
    {
        public AnimatedCompositeLayer Def;
        public Task<WebpAnimSession> Loading;
        public WebpAnimSession Session;
        public Task<(bool ok, WebpAnimSession.Frame frame)> Pending;
        public Texture2D Texture;
        public float Clock, FrameStart, FrameEnd;
        public bool Shown, Finished, Failed;
    }

    readonly AnimatedCompositeRecipe recipe;
    /// <summary>Parallel to recipe.Layers; null for static layers.</summary>
    readonly AnimLayer[] anim;
    readonly List<PortraitSpriteCompositor.DrawCommand> commands = new List<PortraitSpriteCompositor.DrawCommand>();
    RenderTexture target;
    bool dirty = true;

    public string Key => recipe.Key;
    public int Width => recipe.CanvasWidth;
    public int Height => recipe.CanvasHeight;
    /// <summary>Valid once Ready.</summary>
    public Texture Texture => target;
    /// <summary>Every animated layer has shown its first frame.</summary>
    public bool Ready { get; private set; }
    /// <summary>An animated layer could not be loaded or decoded before its first frame.</summary>
    public bool Failed { get; private set; }
    public string Error { get; private set; }

    /// <summary>
    /// previous: the composite being replaced. Its animated layers playing the same file at the same speed/loop are taken over, so they
    /// keep running instead of restarting when only other layers changed. The caller still disposes previous (taken layers excluded).
    /// </summary>
    public WebpCompositeSession(AnimatedCompositeRecipe recipe, WebpCompositeSession previous, Func<string, string> resolveFullPath)
    {
        this.recipe = recipe;
        anim = new AnimLayer[recipe.Layers.Count];
        for (int i = 0; i < recipe.Layers.Count; i++)
        {
            var def = recipe.Layers[i];
            if (!def.IsAnimated) continue;

            var taken = previous?.TakeLayer(def);
            if (taken != null)
            {
                taken.Def = def;
                anim[i] = taken;
                continue;
            }

            var layer = new AnimLayer { Def = def };
            anim[i] = layer;
            string fullPath = resolveFullPath(def.WebpPath);
            if (fullPath == null)
            {
                Fail($"cannot find webp asset [{def.WebpPath}]");
                layer.Failed = true;
                continue;
            }
            layer.Loading = Task.Run(() => WebpAnimSession.Open(fullPath));
        }
    }

    AnimLayer TakeLayer(AnimatedCompositeLayer def)
    {
        for (int i = 0; i < anim.Length; i++)
        {
            var layer = anim[i];
            if (layer == null || layer.Failed || layer.Session == null) continue;
            if (!string.Equals(layer.Def.WebpPath, def.WebpPath, StringComparison.OrdinalIgnoreCase)) continue;
            if (!Mathf.Approximately(layer.Def.Speed, def.Speed) || layer.Def.Loop != def.Loop) continue;
            anim[i] = null;
            return layer;
        }
        return null;
    }

    void Fail(string error)
    {
        if (Failed) return;
        Failed = true;
        Error = error;
    }

    /// <summary>Advances every animated layer by deltaMs (already scaled by the player's speed; 0 while paused).</summary>
    public void Tick(float deltaMs)
    {
        if (Failed) return;
        bool allShown = true;
        for (int i = 0; i < anim.Length; i++)
        {
            var layer = anim[i];
            if (layer == null) continue;
            TickLayer(layer, deltaMs);
            if (layer.Failed && !layer.Shown) Fail(Error ?? $"failed to play [{layer.Def.WebpPath}]");
            if (!layer.Shown) allShown = false;
        }
        if (!Failed && allShown && !Ready)
        {
            Ready = true;
            dirty = true;
        }
    }

    void TickLayer(AnimLayer layer, float deltaMs)
    {
        if (layer.Loading != null)
        {
            if (!layer.Loading.IsCompleted) return;
            var loaded = layer.Loading;
            layer.Loading = null;
            if (loaded.Status != TaskStatus.RanToCompletion)
            {
                layer.Failed = true;
                Error = $"failed to load [{layer.Def.WebpPath}]: {loaded.Exception?.GetBaseException().Message}";
                return;
            }
            layer.Session = loaded.Result;
            layer.Texture = new Texture2D(layer.Session.Width, layer.Session.Height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = recipe.FilterMode,
                name = $"webp_layer_{System.IO.Path.GetFileNameWithoutExtension(layer.Def.WebpPath)}"
            };
            ScheduleDecode(layer);
        }

        if (layer.Session == null || layer.Finished) return;
        if (layer.Shown) layer.Clock += deltaMs * layer.Def.Speed;

        if (layer.Pending == null || !layer.Pending.IsCompleted) return;
        if (layer.Shown && layer.Clock < layer.FrameEnd) return;

        var decoded = layer.Pending;
        layer.Pending = null;
        if (decoded.Status != TaskStatus.RanToCompletion || !decoded.Result.ok)
        {
            // a broken frame after the first one freezes the layer on its last good frame
            layer.Finished = true;
            if (!layer.Shown)
            {
                layer.Failed = true;
                Error = $"decode error on [{layer.Def.WebpPath}]: {decoded.Exception?.GetBaseException().Message}";
            }
            return;
        }

        var frame = decoded.Result.frame;
        // the canvas pointer is valid until the next DecodeNext, which is only scheduled after this upload
        layer.Texture.LoadRawTextureData(frame.Pixels, layer.Session.ByteSize);
        layer.Texture.Apply(false);
        dirty = true;

        if (frame.Wrapped)
        {
            layer.Clock -= layer.FrameEnd;   // FrameEnd of the last frame = loop duration
            layer.FrameEnd = 0;
        }
        layer.FrameStart = layer.FrameEnd;
        layer.FrameEnd = frame.Timestamp;
        // decode fell behind: give this frame its full duration instead of fast-forwarding
        if (layer.Clock > layer.FrameEnd) layer.Clock = layer.FrameStart;
        layer.Shown = true;

        bool loopLayer = layer.Def.Loop ?? true;
        if (frame.IsLast && (!loopLayer || layer.Session.FrameCount <= 1)) layer.Finished = true;
        else ScheduleDecode(layer);
    }

    static void ScheduleDecode(AnimLayer layer)
    {
        var session = layer.Session;
        layer.Pending = Task.Run(() =>
        {
            bool ok = session.DecodeNext(out var frame);
            return (ok, frame);
        });
    }

    /// <summary>Recomposites into Texture when a layer changed since the last call. Call after Tick once Ready.</summary>
    public void Render()
    {
        if (!Ready || Failed || !dirty) return;
        dirty = false;

        if (target == null)
        {
            target = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
            {
                filterMode = recipe.FilterMode,
                wrapMode = TextureWrapMode.Clamp,
                name = "webp_composite"
            };
            target.Create();
        }

        commands.Clear();
        for (int i = 0; i < recipe.Layers.Count; i++)
        {
            var def = recipe.Layers[i];
            if (!def.IsAnimated)
            {
                if (def.StaticTexture == null) continue;
                commands.Add(new PortraitSpriteCompositor.DrawCommand
                {
                    Texture = def.StaticTexture,
                    SrcPixels = Rect.zero,
                    DstPixels = new Rect(0, 0, Width, Height),
                    Opacity = 1f
                });
                continue;
            }

            var layer = anim[i];
            if (layer?.Texture == null || !layer.Shown) continue;
            // libwebp rows are top-down: mirror the source rect vertically and flip, so top-left rects keep meaning the same pixels
            var src = def.Src;
            if (src.width > 0f && src.height > 0f) src.y = layer.Texture.height - src.y - src.height;
            commands.Add(new PortraitSpriteCompositor.DrawCommand
            {
                Texture = layer.Texture,
                SrcPixels = src,
                DstPixels = def.Dst,
                FlipX = def.FlipX,
                FlipY = !def.FlipY,
                Opacity = def.Opacity
            });
        }

        PortraitSpriteCompositor.CompositeInto(target, commands);
    }

    public void Dispose()
    {
        for (int i = 0; i < anim.Length; i++)
        {
            var layer = anim[i];
            if (layer == null) continue;
            anim[i] = null;
            if (layer.Loading != null)
            {
                var loading = layer.Loading;
                layer.Loading = null;
                loading.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose(); });
            }
            if (layer.Session != null)
            {
                var session = layer.Session;
                layer.Session = null;
                // never delete the native decoder while a worker is still decoding with it
                if (layer.Pending != null && !layer.Pending.IsCompleted) layer.Pending.ContinueWith(_ => session.Dispose());
                else session.Dispose();
            }
            layer.Pending = null;
            if (layer.Texture != null)
            {
                UnityEngine.Object.Destroy(layer.Texture);
                layer.Texture = null;
            }
        }
        if (target != null)
        {
            target.Release();
            UnityEngine.Object.Destroy(target);
            target = null;
        }
    }
}
