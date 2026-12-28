using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Handler = PortraitManager.CharaPortrait_ImageSprite;
using Variant = PortraitManager.CharaPortrait_ImageSprite.SpriteLayerVariant;

public static class PortraitLayerChecks
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Body = "checks/body.png", Coat = "checks/coat.png", Alternate = "checks/alternate.png";

    public static void Run()
    {
        Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType,
            "Portrait pixel checks require a graphics device.");
        var previous = scr_System_CentralControl.current;
        var root = new GameObject("Portrait layer checks", typeof(Canvas));
        root.SetActive(false);
        var cache = root.AddComponent<scr_System_CentralControl>();
        try
        {
            scr_System_CentralControl.current = cache;
            Seed(cache, Body, Color.blue);
            Seed(cache, Coat, Color.green);
            Seed(cache, Alternate, Color.red);
            CheckDraws(root.transform, Flat(), "flat");
            CheckDraws(root.transform, Tree(), "tree");
        }
        finally
        {
            scr_System_CentralControl.current = previous;
            foreach (var sprite in ((Dictionary<string, Sprite>)typeof(scr_System_CentralControl)
                         .GetField("texSprites", Hidden).GetValue(cache)).Values)
                Object.DestroyImmediate(sprite);
            foreach (var texture in ((Dictionary<string, Texture2D>)typeof(scr_System_CentralControl)
                         .GetField("textures", Hidden).GetValue(cache)).Values)
                Object.DestroyImmediate(texture);
            Object.DestroyImmediate(root);
        }
    }

    static void Seed(scr_System_CentralControl cache, string name, Color color)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        texture.SetPixels(new[] { color, color, color, color });
        texture.Apply();
        var trim = AssetsLoader.CompositeSourceTrim.Untrimmed(texture);
        cache.CacheTexture("imgsprite_src:" + name, texture, ref trim);
    }

    static Handler Flat() => new Handler
    {
        canvas_width = 4, canvas_height = 4,
        layers =
        {
            new Handler.SpriteLayer { variants = { new Variant { image = Body, dst = new[] { 0, 0, 4, 4 } } } },
            new Handler.SpriteLayer
            {
                tagsMatch = { "sprite_clothed" },
                variants =
                {
                    new Variant { image = Alternate, tagsMatch = { "alternate" } },
                    new Variant { image = Coat }
                }
            },
            new Handler.SpriteLayer
            {
                overlay_anchor = PortraitOverlayAnchor.TopRight,
                variants =
                {
                    new Variant { image = Alternate, tagsMatch = { "badge_red" } },
                    new Variant { image = Coat, tagsMatch = { "badge_green" } }
                }
            }
        }
    };

    static Handler Tree() => new Handler
    {
        canvas_width = 4, canvas_height = 4,
        // Use independent cache keys so both config formats exercise the compositor.
        filter_mode = Handler.SpriteFilterMode.point,
        tree = new ImageSpriteTreeNode
        {
            children = new List<ImageSpriteTreeNode>
            {
                // Deliberately declared before the body. Z sorting must put this on top.
                new ImageSpriteTreeNode
                {
                    z = 1, type = ImageSpriteGroupType.or,
                    equip = new List<ImageSpriteEquipSelector>
                    {
                        new ImageSpriteEquipSelector
                        {
                            slots = new List<BodyPartEquipSlot> { BodyPartEquipSlot.Torso },
                            layers = new List<BodyEquipLayer> { BodyEquipLayer.Inner }, visible = true
                        }
                    },
                    children = new List<ImageSpriteTreeNode>
                    {
                        new ImageSpriteTreeNode { image = Alternate, tagsMatch = new List<string> { "alternate" } },
                        new ImageSpriteTreeNode { image = Coat }
                    }
                },
                new ImageSpriteTreeNode { image = Body, dst = new[] { 0, 0, 4, 4 } },
                new ImageSpriteTreeNode { image = Alternate, tagsMatch = new List<string> { "badge_red" },
                    overlay_anchor = PortraitOverlayAnchor.TopRight },
                new ImageSpriteTreeNode { image = Coat, tagsMatch = new List<string> { "badge_green" },
                    overlay_anchor = PortraitOverlayAnchor.TopRight }
            }
        }
    };

    static void CheckDraws(Transform parent, Handler handler, string mode)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scenes/GameLoop/CharPortraitBox.prefab");
        var box = Object.Instantiate(prefab, parent, false).GetComponent<scr_CharPortraitBox>();
        box.isCurrentTargetBox = box.isCurrentTargetEXBox = false;
        typeof(scr_CharPortraitBox).GetMethod("Awake", Hidden).Invoke(box, null);
        var overlays = (List<Image>)typeof(scr_CharPortraitBox).GetField("_spriteOverlays", Hidden).GetValue(box);
        var resolve = typeof(Handler).GetMethod("PortraitPath", Hidden, null,
            new[] { typeof(List<string>), typeof(scr_CharPortraitBox) }, null);
        var icon = typeof(Handler).GetMethod("IconPath", Hidden, null, new[] { typeof(List<string>) }, null);

        string Draw(Color topLeft, Color? badge, params string[] context)
        {
            var tags = new List<string>(context);
            string label = mode + " " + string.Join(" ", context);
            string key = (string)resolve.Invoke(handler, new object[] { tags, box });
            Assert.IsNotEmpty(key, label);
            string baseKey = (string)icon.Invoke(handler, new object[] { tags });
            Drain(handler.DrawPortrait(box, key));
            Assert.AreEqual(key, box.currentPortrait, label);
            Assert.IsTrue(scr_System_CentralControl.current.GetSprite(baseKey, out var sprite), label);
            Assert.AreSame(sprite, box.picture.sprite, label);
            var pixels = ReadPixels(sprite.texture);
            Assert.AreEqual(16, pixels.Length, label);
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    Assert.AreEqual(x < 2 && y >= 2 ? topLeft : Color.blue, pixels[y * 4 + x], $"{label} ({x},{y})");
            Assert.AreEqual(badge.HasValue ? 1 : 0, overlays.FindAll(o => o.gameObject.activeSelf).Count, label);
            if (badge.HasValue)
            {
                Assert.AreEqual(Vector2.one, overlays[0].rectTransform.anchorMin, label);
                Assert.AreEqual(badge.Value, ReadPixels(overlays[0].sprite.texture)[0], label);
            }
            else Assert.AreEqual(baseKey, key, label);
            return key;
        }

        string dressed = Draw(Color.green, null, "portrait_card_clothed");
        var original = box.picture.sprite;
        string red = Draw(Color.green, Color.red, "badge_red");
        string green = Draw(Color.green, Color.green, "badge_green");
        Assert.AreNotEqual(red, green, mode);
        Assert.AreSame(original, box.picture.sprite, mode);
        Assert.AreEqual(dressed, Draw(Color.green, null), mode);
        Assert.AreNotEqual(dressed, Draw(Color.red, null, "alternate"), mode);
        Assert.AreNotEqual(dressed, Draw(Color.blue, null, "portrait_card_naked"), mode);
        Assert.AreEqual(dressed, Draw(Color.green, null), mode);
    }

    // Sources are already cached, so the production draw may only yield nested routines.
    static void Drain(IEnumerator routine)
    {
        while (routine.MoveNext())
        {
            Assert.IsInstanceOf<IEnumerator>(routine.Current, "Unexpected asynchronous portrait load");
            Drain((IEnumerator)routine.Current);
        }
    }

    // Graphics.CopyTexture can leave the CPU copy stale. Read back the actual GPU result.
    static Color[] ReadPixels(Texture2D source)
    {
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(source.width, source.height);
        var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
        try
        {
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
            return copy.GetPixels();
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(copy);
        }
    }
}
