using System;
using System.IO;
using System.Linq;
using BehindTheGear.HideOut;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Authoring of the two facility room scenes that share BedRoomScene. Explicit menu items only; nothing runs on scene open.
//  - Tools > HideOut > Create Bed room     -> BedScene/BedScene.unity       (facility = Bed)
//  - Tools > HideOut > Create Potion room  -> PotionScene/PotionScene.unity (facility = Potions)
// Each scene gets the room controller, a camera, an input context, the spot where the hidden player is parked, the lit
// room sprite (<Scene>/Art, 320x180 pixel art with a normal map as secondary texture) and its 2D lights under "@Lights".
// Re-running keeps the scene GUID and every light that already exists (so lights tuned in the scene are not reset);
// it only refreshes references and import settings. The screen UI is built at runtime. Registers the scene in Build Settings.
public static class BedRoomSetup
{
    private const string Root = "Assets/Scenes/HideOutSystemScene";
    private const string SettingsPath = Root + "/Data/HideOutPrototype.asset";
    private const string PlayerPrefabPath = "Assets/Player/SavePlayerRig.prefab";
    private const float ArtPixelsPerUnit = 16f; // 320x180 art = 20x11.25 units; the room scales it to cover the camera

    private sealed class RoomSpec
    {
        public Facility facility;
        public string folder, scenePath, rootName, fresh, used, icon, legacyBackdrop;
        public Vector2 lampPixel;      // lamp position in the art, pixels from the top-left corner
        public Color lampColor;
        public float lampIntensity, lampRadius;
        public Vector2 fillPixel;      // soft second light (window / corridor), pixels from the top-left corner
        public Color fillColor;
        public float fillIntensity, fillRadius;
        public bool lampOutWhenUsed;
    }

    private static readonly RoomSpec Bed = new()
    {
        facility = Facility.Bed, folder = Root + "/BedScene", scenePath = BedRoomScene.ScenePath, rootName = "Bed Room",
        fresh = "BedRoom_Lit", used = "BedRoom_Saved", icon = "Assets/!UI/Base/Icons/Bed.png", legacyBackdrop = "BedroomBackdrop",
        // Boiler-room bed (candidate A, 12/03): the oil lamp on the crate flickers and goes out after saving; the barred
        // window gives a cold fill. The boiler glow is painted into the art.
        lampPixel = new Vector2(206.4f, 108.8f), lampColor = new Color(1f, .72f, .42f), lampIntensity = .5f, lampRadius = 4.5f, lampOutWhenUsed = true,
        fillPixel = new Vector2(174.4f, 22.4f), fillColor = new Color(.55f, .66f, .85f), fillIntensity = .3f, fillRadius = 7f,
    };
    private static readonly RoomSpec Potions = new()
    {
        facility = Facility.Potions, folder = Root + "/PotionScene", scenePath = BedRoomScene.PotionScenePath, rootName = "Potion Room",
        fresh = "PotionRoom_Stocked", used = "PotionRoom_Empty", icon = "Assets/!UI/Base/Icons/Potion.png",
        // Herb cabinet (candidate C, 12/03): the candle on the table; a dim cool fill from the upper left.
        lampPixel = new Vector2(182.4f, 88f), lampColor = new Color(1f, .7f, .4f), lampIntensity = .55f, lampRadius = 6f, lampOutWhenUsed = false,
        fillPixel = new Vector2(56f, 38.8f), fillColor = new Color(.52f, .62f, .74f), fillIntensity = .15f, fillRadius = 13f,
    };

    [MenuItem("Tools/HideOut/Create Bed room (explicit)")]
    public static void Create() => Build(Bed);

    [MenuItem("Tools/HideOut/Create Potion room (explicit)")]
    public static void CreatePotionRoom() => Build(Potions);

    private static void Build(RoomSpec spec)
    {
        if (Application.unityVersion != "6000.3.23f1" || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Requires edit mode in Unity 6000.3.23f1.");
        if (!AssetDatabase.IsValidFolder(spec.folder)) throw new InvalidOperationException("Folder not found: " + spec.folder);
        var settings = AssetDatabase.LoadAssetAtPath<HideOutSettings>(SettingsPath);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (settings == null || settings.font == null) throw new InvalidOperationException("HideOutSettings / font not found: " + SettingsPath);
        if (prefab == null) throw new InvalidOperationException("Player rig not found: " + PlayerPrefabPath);
        var fresh = ImportRoomArt(spec.folder + "/Art/" + spec.fresh);
        var used = ImportRoomArt(spec.folder + "/Art/" + spec.used);
        if (fresh == null) throw new InvalidOperationException("Room art not found: " + spec.folder + "/Art/" + spec.fresh + ".png");

        string path = spec.scenePath;
        var existing = SceneManager.GetSceneByPath(path);
        if (existing.IsValid() && existing.isDirty) throw new InvalidOperationException(path + " has unsaved edits; save or revert them first.");
        var previous = SceneManager.GetActiveScene();
        bool created = !File.Exists(path);
        bool opened = !existing.IsValid();
        var scene = existing.IsValid() ? existing
            : created ? EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive)
            : EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            SceneManager.SetActiveScene(scene);
            var room = scene.GetRootGameObjects().Select(x => x.GetComponent<BedRoomScene>()).SingleOrDefault(x => x != null);
            if (room == null) room = new GameObject(spec.rootName).AddComponent<BedRoomScene>(); // Root object: HideOutTravel looks at roots.
            room.facility = spec.facility;
            room.settings = settings;
            room.playerPrefab = prefab;
            if (spec.legacyBackdrop != null) room.backdrop = AssetDatabase.LoadAssetAtPath<Sprite>(spec.folder + "/Art/" + spec.legacyBackdrop + ".png");
            room.usedBackdrop = used;
            room.lampOutWhenUsed = spec.lampOutWhenUsed;
            room.facilityIcon = AssetDatabase.LoadAssetAtPath<Sprite>(spec.icon);

            if (room.roomCamera == null)
            {
                var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
                cameraObject.tag = "MainCamera";
                cameraObject.transform.SetParent(room.transform, false);
                room.roomCamera = cameraObject.GetComponent<Camera>();
            }
            var camera = room.roomCamera;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.orthographic = true; camera.orthographicSize = 5.2f; // Same framing as TreatmentScene.
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.045f, .055f, .065f);

            if (room.inputContext == null)
            {
                var events = new GameObject(spec.rootName + " input context", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(room.transform, false);
                room.inputContext = events;
            }
            if (room.bedSpot == null)
            {
                room.bedSpot = new GameObject("Player Spot").transform;
                room.bedSpot.SetParent(room.transform, false);
                room.bedSpot.gameObject.AddComponent<SceneSpawnPoint2D>();
            }
            room.bedSpot.position = new Vector3(0f, -.85f, 0f);

            BuildLitRoom(room, spec, fresh, camera);

            EditorUtility.SetDirty(room);
            CheckReferences(scene, room);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, path)) throw new InvalidOperationException("Could not save " + path);

            var list = EditorBuildSettings.scenes.ToList();
            if (!list.Any(x => x.path == path)) list.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
            AssetDatabase.SaveAssets(); // Persist the Build Settings scene list to disk.
            Debug.Log($"[BedRoomSetup] {Path.GetFileName(path)} {(created ? "created" : "refreshed")} and registered in Build Settings.");
        }
        finally
        {
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    // Lit room: the art as a world sprite (Sprite-Lit, with its normal map) and three 2D lights. The art already carries
    // its painted light (Garbage-style), so the global light is neutral white; the lamp adds a flickering warm pool on
    // top through the normal map, and a soft cool fill comes from the other side.
    private static void BuildLitRoom(BedRoomScene room, RoomSpec spec, Sprite fresh, Camera camera)
    {
        if (room.litBackdrop == null)
        {
            var art = new GameObject("Room backdrop (lit)", typeof(SpriteRenderer));
            art.transform.SetParent(room.transform, false);
            room.litBackdrop = art.GetComponent<SpriteRenderer>();
        }
        var backdrop = room.litBackdrop;
        backdrop.sprite = fresh;
        backdrop.sortingLayerName = "Default"; backdrop.sortingOrder = 0;
        backdrop.transform.position = Vector3.zero;
        float cover = Mathf.Max(camera.orthographicSize * 2f * (16f / 9f) / fresh.bounds.size.x, camera.orthographicSize * 2f / fresh.bounds.size.y);
        backdrop.transform.localScale = new Vector3(cover, cover, 1f); // 16:9; BedRoomScene re-fits it to the real aspect

        var lights = backdrop.transform.Find("@Lights");
        if (lights == null)
        {
            lights = new GameObject("@Lights").transform;
            lights.SetParent(backdrop.transform, false); // children of the art: they keep their place when it is re-fitted
        }
        int[] layers = { SortingLayer.NameToID("Default") };
        // Art pixels (top-left origin) -> the sprite's local units (centre origin).
        Vector3 Local(Vector2 pixel) => new((pixel.x - fresh.rect.width * .5f) / ArtPixelsPerUnit, (fresh.rect.height * .5f - pixel.y) / ArtPixelsPerUnit, 0f);

        if (lights.Find("Global Light 2D") == null)
        {
            var light = NewLight(lights, "Global Light 2D", Light2D.LightType.Global, layers);
            light.color = Color.white; light.intensity = 1f;
        }
        var lampTransform = lights.Find("Lamp");
        if (lampTransform == null)
        {
            var lamp = NewLight(lights, "Lamp", Light2D.LightType.Point, layers);
            lamp.transform.localPosition = Local(spec.lampPixel);
            lamp.color = spec.lampColor; lamp.intensity = spec.lampIntensity;
            lamp.pointLightInnerRadius = .3f; lamp.pointLightOuterRadius = spec.lampRadius;
            lamp.falloffIntensity = .62f;
            UseNormalMap(lamp, 1.2f);
            lampTransform = lamp.transform;
        }
        room.lampLight = lampTransform.GetComponent<Light2D>();
        if (lights.Find("Fill") == null)
        {
            var fill = NewLight(lights, "Fill", Light2D.LightType.Point, layers);
            fill.transform.localPosition = Local(spec.fillPixel);
            fill.color = spec.fillColor; fill.intensity = spec.fillIntensity;
            fill.pointLightInnerRadius = 1f; fill.pointLightOuterRadius = spec.fillRadius;
            fill.falloffIntensity = .5f;
            UseNormalMap(fill, 2.5f);
        }
    }

    private static Light2D NewLight(Transform parent, string name, Light2D.LightType type, int[] layers)
    {
        var light = new GameObject(name, typeof(Light2D)).GetComponent<Light2D>();
        light.transform.SetParent(parent, false);
        light.lightType = type;
        light.targetSortingLayers = layers;
        light.shadowsEnabled = false;
        return light;
    }

    // Light2D.normalMapQuality / normalMapDistance have no public setter.
    private static void UseNormalMap(Light2D light, float distance)
    {
        var serialized = new SerializedObject(light);
        serialized.FindProperty("m_NormalMapQuality").intValue = (int)Light2D.NormalMapQuality.Accurate;
        serialized.FindProperty("m_NormalMapDistance").floatValue = distance;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    // <name>.png: point-filtered sprite, no compression / mipmaps, 16 px per unit, with <name>_Normal.png as its
    // "_NormalMap" secondary texture (what Sprite-Lit and the 2D lights read).
    private static Sprite ImportRoomArt(string pathWithoutExtension)
    {
        string artPath = pathWithoutExtension + ".png", normalPath = pathWithoutExtension + "_Normal.png";
        if (AssetImporter.GetAtPath(artPath) is not TextureImporter importer) return null;
        if (AssetImporter.GetAtPath(normalPath) is TextureImporter normalImporter
            && (normalImporter.textureType != TextureImporterType.NormalMap || normalImporter.filterMode != FilterMode.Point
                || normalImporter.mipmapEnabled || normalImporter.textureCompression != TextureImporterCompression.Uncompressed))
        {
            normalImporter.textureType = TextureImporterType.NormalMap;
            normalImporter.filterMode = FilterMode.Point;
            normalImporter.mipmapEnabled = false;
            normalImporter.textureCompression = TextureImporterCompression.Uncompressed;
            normalImporter.SaveAndReimport();
        }
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        bool hasNormal = importer.secondarySpriteTextures.Any(x => x.name == "_NormalMap" && x.texture == normal);
        bool changed = importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single
            || importer.filterMode != FilterMode.Point || importer.mipmapEnabled
            || importer.textureCompression != TextureImporterCompression.Uncompressed
            || !Mathf.Approximately(importer.spritePixelsPerUnit, ArtPixelsPerUnit) || normal != null && !hasNormal;
        if (changed)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.spritePixelsPerUnit = ArtPixelsPerUnit;
            if (normal != null) importer.secondarySpriteTextures = new[] { new SecondarySpriteTexture { name = "_NormalMap", texture = normal } };
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(artPath);
    }

    private static void CheckReferences(Scene scene, BedRoomScene room)
    {
        if (room.settings == null || room.playerPrefab == null || room.roomCamera == null || room.inputContext == null || room.bedSpot == null
            || room.litBackdrop == null || room.lampLight == null)
            throw new InvalidOperationException("Missing room references.");
        var roots = scene.GetRootGameObjects();
        if (roots.SelectMany(x => x.GetComponentsInChildren<PlayerInventory>(true)).Any())
            throw new InvalidOperationException("A pre-spawned player must not be in a facility room scene.");
        if (roots.SelectMany(x => x.GetComponentsInChildren<Camera>(true)).Count() != 1)
            throw new InvalidOperationException("A facility room must have exactly one camera.");
        if (roots.SelectMany(x => x.GetComponentsInChildren<EventSystem>(true)).Count() != 1)
            throw new InvalidOperationException("A facility room must have exactly one input context.");
    }
}
