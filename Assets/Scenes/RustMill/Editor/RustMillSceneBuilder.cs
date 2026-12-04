using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds 녹슨 제재소 once (plan: Docs/RustMill_VoltScene_Plan.md §2, §4.2). Menu: Tools/Scenes/Build RustMill Scene.
///   1. Imports Assets/!Map/#8_RustMill/#8_L1..L5, #8_Flag (Tools/MapArt/rustmill_layers.py --install) like
///      #1_Layer*.png, and gives L2/L3 their light masks (_MaskTex) like #1_Layer2/3.
///   2. Copies Forest.unity to Assets/Scenes/RustMill/RustMill.unity, so the cameras, global lights, ground, UI canvases,
///      dialogue box and player setup are exactly the Forest's, and strips what belongs to the Forest story.
///   3. The scene's #1_Forest map is unpacked, re-skinned with the mill layers (+ the crimson flag cloth over L2) and
///      saved as Assets/!Map/#8_RustMill/#8_RustMill.prefab; the scene keeps an instance of it named #8_RustMill.
///   4. One Forest gang member becomes the hidden clone source for 볼트; the two lamps move to the crane and the mill
///      door; the Forest west portal light becomes the mill's west gate. Adds the scene to Build Settings.
/// Refuses if the scene exists. Forest.unity and #1_Forest.prefab are only read.
/// 2026-12-04: the art is now 강변 제재소 (노을) (Tools/MapArt/rustmill_riverside.py); Refresh places the sunset lights.
/// </summary>
public static class RustMillSceneBuilder
{
    private const string Forest = "Assets/Scenes/Main/Forest.unity";
    private const string LayerTemplate = "Assets/!Map/#1_Forest/#1_Layer1.png";
    private const string MaskTemplate = "Assets/!Map/#1_Forest/#1_Layer2_Mask.png";
    private const string NormalTemplate = "Assets/!Map/#1_Forest/#1_04_Normal.png";
    private const string ArtFolder = "Assets/!Map/#8_RustMill";
    private const string MapPrefab = ArtFolder + "/#8_RustMill.prefab";

    // Forest map prefab child sprite -> mill layer (FG = L1 front ... the scaled far Far = L5)
    private static readonly Dictionary<string, string> LayerFor = new()
    {
        { "#1_Layer1", "#8_L1" }, { "#1_Layer2", "#8_L2" }, { "#1_Layer3", "#8_L3" }, { "#1_Layer4", "#8_L4" }, { "#1_Layer5", "#8_L5" },
    };

    private static readonly string[] RemoveRoots =
    {
        "map", "///Selena", "One Way Platform (S+W to drop)", "#4_Forest", "@Lights (1)", "#6_Forest", "@Lights (2)",
        "#7_Forest", "@Lights (3)", "//HideOutEntrance",
    };
    private static readonly string[] RemoveInteractables =
        { "CutScen", "Quest Giver NPC - Shaking Dialogue", "Quest Item Spawn Point", "Portal to Main" };

    [MenuItem("Tools/Scenes/Build RustMill Scene")]
    public static void BuildMenu() => Debug.Log(Build());

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "[RustMill] Play Mode 에서는 만들 수 없습니다.";
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(RustMillScene.ScenePath) != null) return "[RustMill] 이미 있습니다: " + RustMillScene.ScenePath;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(MapPrefab) != null) return "[RustMill] 맵 프리팹이 이미 있습니다: " + MapPrefab;
        ImportArt();
        if (!AssetDatabase.CopyAsset(Forest, RustMillScene.ScenePath)) return "[RustMill] Forest 복사 실패";
        var scene = EditorSceneManager.OpenScene(RustMillScene.ScenePath, OpenSceneMode.Additive);
        try
        {
            var log = new List<string>();
            Strip(scene, log);
            Reskin(scene, log);
            Relight(scene, log);
            HideTemplate(scene, log);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) return "[RustMill] 저장 실패";
            AddToBuild(log);
            return "[RustMill] 완료: " + RustMillScene.ScenePath + "\n" + string.Join("\n", log);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    /// <summary>Re-applies the import settings after Tools/MapArt/rustmill_layers.py --install wrote new PNGs (the scene
    /// and the map prefab keep pointing at the same sprites), and moves the scene's lights to where the art has them.</summary>
    [MenuItem("Tools/Scenes/Refresh RustMill Art And Lights")]
    public static void RefreshMenu() => Debug.Log(Refresh());

    public static string Refresh()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "[RustMill] Play Mode 에서는 할 수 없습니다.";
        // The scene may already be open (it usually is while testing): work on it in place and leave it open.
        var open = SceneManager.GetSceneByPath(RustMillScene.ScenePath);
        bool wasOpen = open.IsValid() && open.isLoaded;
        if (wasOpen && open.isDirty) return "[RustMill] RustMill 씬에 저장하지 않은 변경이 있습니다. 먼저 저장(Ctrl+S)한 뒤 다시 실행하세요.";
        ImportArt();
        var scene = wasOpen ? open : EditorSceneManager.OpenScene(RustMillScene.ScenePath, OpenSceneMode.Additive);
        try
        {
            var log = new List<string>();
            Relight(scene, log);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) return "[RustMill] 저장 실패";
            return "[RustMill] 아트·조명 갱신\n" + string.Join("\n", log);
        }
        finally
        {
            if (!wasOpen) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void ImportArt()
    {
        AssetDatabase.Refresh();
        var template = (TextureImporter)AssetImporter.GetAtPath(LayerTemplate);
        var settings = new TextureImporterSettings();
        template.ReadTextureSettings(settings);
        foreach (var name in LayerFor.Values.Append("#8_Flag"))
        {
            string path = ArtFolder + "/" + name + ".png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null) throw new System.IO.FileNotFoundException(path);
            importer.SetTextureSettings(settings);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = template.spritePixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
        var maskTemplate = (TextureImporter)AssetImporter.GetAtPath(MaskTemplate);
        var maskSettings = new TextureImporterSettings();
        maskTemplate.ReadTextureSettings(maskSettings);
        var normalTemplate = (TextureImporter)AssetImporter.GetAtPath(NormalTemplate);
        var normalSettings = new TextureImporterSettings();
        normalTemplate.ReadTextureSettings(normalSettings);
        foreach (var layer in new[] { "#8_L2", "#8_L3" })   // the two layers the designer gives a mask and a normal map
        {
            string maskPath = ArtFolder + "/" + layer + "_Mask.png";
            var maskImporter = (TextureImporter)AssetImporter.GetAtPath(maskPath);
            if (maskImporter == null) throw new System.IO.FileNotFoundException(maskPath);
            maskImporter.SetTextureSettings(maskSettings);
            maskImporter.textureCompression = maskTemplate.textureCompression;
            maskImporter.SaveAndReimport();
            string normalPath = ArtFolder + "/" + layer + "_Normal.png";
            var normalImporter = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            if (normalImporter == null) throw new System.IO.FileNotFoundException(normalPath);
            normalImporter.SetTextureSettings(normalSettings);
            normalImporter.textureType = normalTemplate.textureType;
            normalImporter.sRGBTexture = normalTemplate.sRGBTexture;
            normalImporter.textureCompression = normalTemplate.textureCompression;
            normalImporter.SaveAndReimport();
            var importer = (TextureImporter)AssetImporter.GetAtPath(ArtFolder + "/" + layer + ".png");
            importer.secondarySpriteTextures = new[]
            {
                new SecondarySpriteTexture { name = "_MaskTex", texture = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath) },
                new SecondarySpriteTexture { name = "_NormalMap", texture = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) },
            };
            importer.SaveAndReimport();
        }
    }

    private static GameObject Root(Scene scene, string name) => scene.GetRootGameObjects().FirstOrDefault(go => go.name == name);

    private static void Strip(Scene scene, List<string> log)
    {
        foreach (var name in RemoveRoots)
        {
            var go = Root(scene, name);
            if (go == null) { log.Add("없음(건너뜀): " + name); continue; }
            Object.DestroyImmediate(go);
            log.Add("삭제: " + name);
        }
        var interactables = Root(scene, "Interactables");
        if (interactables == null) return;
        foreach (Transform child in interactables.transform.Cast<Transform>().ToArray())
            if (RemoveInteractables.Contains(child.name))
            {
                string name = child.name;
                Object.DestroyImmediate(child.gameObject);
                log.Add("삭제: Interactables/" + name);
            }
    }

    private static void Reskin(Scene scene, List<string> log)
    {
        var map = Root(scene, "#1_Forest");
        // Unpack: the mill map becomes its own prefab (not a variant of the Forest's), keeping the scene's sorting overrides.
        PrefabUtility.UnpackPrefabInstance(map, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        map.name = RustMillScene.MapRootName;
        SpriteRenderer near = null;
        foreach (var renderer in map.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (renderer.sprite == null || !LayerFor.TryGetValue(renderer.sprite.texture.name, out string layer)) continue;
            log.Add($"그림 교체: {renderer.name} {renderer.sprite.texture.name} -> {layer}");
            renderer.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFolder + "/" + layer + ".png");
            if (layer == "#8_L2") near = renderer;
        }
        // The Forest L2 shadow shape follows the Forest trees; the mill silhouettes would cast wrong shadows.
        foreach (var caster in map.GetComponentsInChildren<ShadowCaster2D>(true)) { caster.enabled = false; log.Add("그림자 끔: " + caster.name); }
        if (near != null)
        {
            // The one coloured piece: the gang flag's crimson cloth, exactly over the grey cloth drawn in L2.
            var flag = new GameObject("Flag (crimson cloth)");
            flag.transform.SetParent(near.transform, false);
            var cloth = flag.AddComponent<SpriteRenderer>();
            cloth.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtFolder + "/#8_Flag.png");
            cloth.sharedMaterial = near.sharedMaterial;
            cloth.sortingLayerID = near.sortingLayerID;
            cloth.sortingOrder = near.sortingOrder + 1;
            log.Add("깃발 천: " + near.name + " 위 (정렬 " + cloth.sortingOrder + ")");
        }
        PrefabUtility.SaveAsPrefabAssetAndConnect(map, MapPrefab, InteractionMode.AutomatedAction);
        log.Add("맵 프리팹: " + MapPrefab);
    }

    // ---------------------------------------------------------------- 강변 제재소 (노을) lighting
    // Art: Tools/MapArt/rustmill_riverside.py (approved candidate Docs/RustMill/v4_candidates O3_Riverside).
    // Colours are the starting point; tune them on the lights in the scene and copy the values back here.
    private static readonly Color SunsetSky = new(.55f, .42f, .68f);       // Global Light 2D_Back: L5 sky (dusk violet at the top)
    private static readonly Color SunsetFar = new(.20f, .12f, .11f);       // Global Light 2D_Far: L4 river, L3 mill silhouettes
    private static readonly Color SunsetNear = new(.14f, .09f, .08f);      // Global Light 2D_Near: L2 props and ground
    private static readonly Color SunColour = new(1f, .60f, .32f);          // the low sun (sky, river, mill) and its fill on L2
    private const float SunIntensity = 1.15f, SunRadius = 20f, SunFillIntensity = .55f;
    // Layer pixels of the riverside art (x from the left, row from the top, 576 x 108 layers).
    private static readonly Vector2 SunPx = new(296.5f, 64.5f);            // #8_L5
    private static readonly Vector2 WindowPx = new(448.5f, 64.5f);         // #8_L3 mill window
    private static readonly Vector2 DoorPx = new(488.5f, 80.5f);           // #8_L3 mill door
    private static readonly Vector2 GlowPx = new(470.5f, 40.5f);           // #8_L3 mill roof
    private static readonly Vector2 LanternPx = new(544.5f, 60.5f);        // #8_L2 lantern on its post

    /// <summary>World point of a pixel on one of the map's layers (each layer has its own depth and scale, so a light
    /// put there stays on that picture while the perspective camera moves).</summary>
    private static Vector3? LayerPoint(Scene scene, string layer, Vector2 px)
    {
        var map = Root(scene, RustMillScene.MapRootName);
        var renderer = map == null ? null : map.GetComponentsInChildren<SpriteRenderer>(true)
            .FirstOrDefault(r => r.sprite != null && r.sprite.texture.name == layer);
        if (renderer == null) return null;
        var sprite = renderer.sprite;
        var local = new Vector3((px.x - sprite.pivot.x) / sprite.pixelsPerUnit, (sprite.rect.height - px.y - sprite.pivot.y) / sprite.pixelsPerUnit, 0f);
        return renderer.transform.TransformPoint(local);
    }

    private static void SetLightType(Light2D light, int type, Light2D layersFrom)
    {
        var so = new SerializedObject(light);
        so.FindProperty("m_LightType").intValue = type;
        if (layersFrom != null)
        {
            var src = new SerializedObject(layersFrom).FindProperty("m_ApplyToSortingLayers");
            var dst = so.FindProperty("m_ApplyToSortingLayers");
            dst.arraySize = src.arraySize;
            for (int i = 0; i < src.arraySize; i++) dst.GetArrayElementAtIndex(i).intValue = src.GetArrayElementAtIndex(i).intValue;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Relight(Scene scene, List<string> log)
    {
        var lights = Root(scene, "@Lights");
        if (lights == null) { log.Add("@Lights 없음"); return; }
        Transform Find(params string[] names) => lights.transform.Cast<Transform>().FirstOrDefault(c => names.Contains(c.name));
        void Place(string[] names, string layer, Vector2 px, string rename)
        {
            var t = Find(names);
            if (t == null) { log.Add("조명 없음: " + names[0]); return; }
            var at = LayerPoint(scene, layer, px);
            if (at == null) { log.Add("레이어 없음: " + layer); return; }
            t.position = at.Value;
            t.name = rename;
            log.Add($"조명: {rename} ({at.Value.x:0.00}, {at.Value.y:0.00}, {at.Value.z:0.00}) <- {layer} px {px.x:0}, {px.y:0}");
        }
        // The lantern on its post at the east end (the Forest "Lamp" group: warm pool on every layer).
        Place(new[] { "Lamp" }, "#8_L2", LanternPx, "Lamp");
        Place(new[] { "Light (1)", "Crane Lamp", "Mill Window Light" }, "#8_L3", WindowPx, "Mill Window Light");
        Place(new[] { "Light (2)", "Mill Door Light" }, "#8_L3", DoorPx, "Mill Door Light");
        // The Forest #1 west portal light stays the mill's west gate (StoryWorldMap reads "Portal*" lights as markers).
        var gate = Find("Portal", RustMillScene.GateMarker);
        if (gate != null) { gate.position = new Vector3(-27.3f, .6f, gate.position.z); gate.name = RustMillScene.GateMarker; }
        var gateLight = gate != null ? gate.GetComponent<Light2D>() : null;
        if (gateLight == null) { log.Add("서쪽 포털 조명 없음: 노을 조명을 만들 수 없습니다"); return; }

        // A copy of the gate's light (background + far layers only) lifts the mill and the wheel out of the dark.
        Light2D Copy(string name)
        {
            var t = Find(name);
            if (t == null) { t = new GameObject(name).transform; t.SetParent(lights.transform, false); t.gameObject.AddComponent<Light2D>(); }
            var light = t.GetComponent<Light2D>();
            EditorUtility.CopySerialized(gateLight, light);
            return light;
        }
        var glow = Copy("Mill Glow");
        Place(new[] { "Mill Glow" }, "#8_L3", GlowPx, "Mill Glow");
        glow.intensity = 1.2f;

        // The low sun: sky, river and mill (the gate light's layers), drawn at the sun on the far sky layer.
        var sun = Copy("Sunset Sun");
        Place(new[] { "Sunset Sun" }, "#8_L5", SunPx, "Sunset Sun");
        sun.color = SunColour; sun.intensity = SunIntensity; sun.pointLightInnerRadius = 0f; sun.pointLightOuterRadius = SunRadius;

        var globals = Root(scene, "@Global Lights");
        Light2D Global(string name)
        {
            var t = globals == null ? null : globals.transform.Cast<Transform>().FirstOrDefault(c => c.name == name);
            var light = t != null ? t.GetComponent<Light2D>() : null;
            if (light == null) log.Add("전역 조명 없음: " + name);
            return light;
        }
        // The same sun, weaker, on the near layer only (props and the flag catch the evening light).
        var near = Global("Global Light 2D_Near");
        var fill = Copy("Sunset Fill");
        SetLightType(fill, 3, near);
        Place(new[] { "Sunset Fill" }, "#8_L5", SunPx, "Sunset Fill");
        fill.color = SunColour; fill.intensity = SunFillIntensity; fill.pointLightInnerRadius = 0f; fill.pointLightOuterRadius = SunRadius;

        void Tint(string name, Color colour)
        {
            var light = Global(name);
            if (light == null) return;
            light.color = colour;
            log.Add($"전역 조명: {name} = ({colour.r:0.00}, {colour.g:0.00}, {colour.b:0.00})");
        }
        Tint("Global Light 2D_Back", SunsetSky);
        Tint("Global Light 2D_Far", SunsetFar);
        Tint("Global Light 2D_Near", SunsetNear);
        log.Add("노을: Sunset Sun / Sunset Fill / Mill Glow");
    }

    private static void HideTemplate(Scene scene, List<string> log)
    {
        var gang = Root(scene, "///Monster_1");
        if (gang == null) { log.Add("갱단 원본 없음"); return; }
        var holder = new GameObject("Templates (inactive)");
        SceneManager.MoveGameObjectToScene(holder, scene);
        holder.SetActive(false);
        gang.name = "Gang Template (Volt clone source)";
        gang.transform.SetParent(holder.transform, true);
        log.Add("갱단 1명 -> Templates (inactive)/" + gang.name);
    }

    private static void AddToBuild(List<string> log)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == RustMillScene.ScenePath)) return;
        scenes.Add(new EditorBuildSettingsScene(RustMillScene.ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        log.Add("Build Settings 에 추가: " + RustMillScene.ScenePath);
    }
}
