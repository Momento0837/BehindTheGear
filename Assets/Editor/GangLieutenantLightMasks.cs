using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Gives 볼트's sprite sheets a light mask (_MaskTex), like the player's (Player/.../Mask/64px_Mask_*.png): without one
/// the scene's masked Freeform / portal lights lit his whole body and he glared white next to 이든.
/// Masks: Tools/GangLieutenantArt/lieutenant_masks.py -> Mask/ beside each sheet. Menu: Tools/Monster/Apply Gang
/// Lieutenant Light Masks. Only the sheets' secondary-texture entry and the masks' import settings change.
/// </summary>
public static class GangLieutenantLightMasks
{
    private const string MaskTemplate = "Assets/!Animation/Player/SpriteSheet/Non_Cloak/64px_Upscale/Mask/64px_Mask_Idle.png";
    private static readonly string[] Sheets =
    {
        "Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_Aim.png",
        "Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_Attack.png",
        "Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_Damaged.png",
        "Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_Dead.png",
        "Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_Fire.png",
        "Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_Guard.png",
        "Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_Idle.png",
        "Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_Reload.png",
        "Assets/!Animation/GangLieutenant/SpriteSheet/GangLieutenant_Walk.png",
        "Assets/Resources/Monsters/GangLieutenantFx/GangLieutenant_Holster.png",
        "Assets/Resources/Monsters/GangLieutenantFx/GangLieutenant_Shield.png",   // phase 2 props (lieutenant_phase_fx.py)
        "Assets/Resources/Monsters/GangLieutenantFx/GangLieutenant_Cover.png",
        "Assets/Resources/Monsters/GangLieutenantFx/GangLieutenant_LogPile.png",
        "Assets/Resources/Monsters/GangLieutenantFx/GangLieutenant_Log.png",
    };

    [MenuItem("Tools/Monster/Apply Gang Lieutenant Light Masks")]
    public static void ApplyMenu() => Debug.Log(Apply());

    public static string Apply()
    {
        AssetDatabase.Refresh();
        var template = (TextureImporter)AssetImporter.GetAtPath(MaskTemplate);
        var settings = new TextureImporterSettings();
        template.ReadTextureSettings(settings);
        int done = 0;
        foreach (string sheet in Sheets)
        {
            string maskPath = Path.GetDirectoryName(sheet).Replace('\\', '/') + "/Mask/" + Path.GetFileNameWithoutExtension(sheet) + "_Mask.png";
            var maskImporter = (TextureImporter)AssetImporter.GetAtPath(maskPath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(sheet);
            if (maskImporter == null || importer == null) return "[Volt mask] 없음: " + (maskImporter == null ? maskPath : sheet);
            maskImporter.SetTextureSettings(settings);
            maskImporter.textureType = template.textureType;
            maskImporter.textureCompression = template.textureCompression;
            maskImporter.SaveAndReimport();
            importer.secondarySpriteTextures = new[]
            {
                new SecondarySpriteTexture { name = "_MaskTex", texture = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath) },
            };
            importer.SaveAndReimport();
            done++;
        }
        return "[Volt mask] 시트 " + done + "장에 _MaskTex 연결";
    }
}
