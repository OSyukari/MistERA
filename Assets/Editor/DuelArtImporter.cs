using System;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

// Art source is a base64 PNG. Only the imported texture ships in Resources.
[ScriptedImporter(1, "duelart")]
public sealed class DuelArtImporter : ScriptedImporter
{
    public override void OnImportAsset(AssetImportContext context)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!texture.LoadImage(Convert.FromBase64String(File.ReadAllText(context.assetPath)), true))
            throw new InvalidDataException(context.assetPath);
        texture.name = Path.GetFileNameWithoutExtension(context.assetPath);
        texture.wrapMode = TextureWrapMode.Clamp;
        context.AddObjectToAsset("texture", texture);
        context.SetMainObject(texture);
    }
}
