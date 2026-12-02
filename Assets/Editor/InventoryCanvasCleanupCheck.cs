#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in cleanup of the open scene copy after removing retired views from saved assets.
[InitializeOnLoad]
public static class InventoryCanvasCleanupCheck
{
    private const string Folder = "Logs/Validation/InventoryCanvasCleanup";
    static InventoryCanvasCleanupCheck() => EditorApplication.update += Poll;
    private static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
            || !File.Exists(Folder + "/request")) return;
        File.Delete(Folder + "/request");
        var report = new StringBuilder("Unity " + Application.unityVersion + "\n");
        try
        {
            foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (EditorUtility.IsPersistent(canvas) || EditorSceneManager.IsPreviewScene(canvas.gameObject.scene)
                    || canvas.name.TrimStart('/') != "Inventory Canvas") continue;
                var old = canvas.transform;
                var scene = canvas.gameObject.scene;
                foreach (var ui in scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<InventoryUI>(true)))
                {
                    Undo.RecordObject(ui, "Remove retired inventory canvas references");
                    var serialized = new SerializedObject(ui);
                    var property = serialized.GetIterator();
                    while (property.Next(true))
                    {
                        if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                        var component = property.objectReferenceValue as Component;
                        var go = property.objectReferenceValue as GameObject;
                        var target = component != null ? component.transform : go != null ? go.transform : null;
                        if (target != null && (target == old || target.IsChildOf(old))) property.objectReferenceValue = null;
                    }
                    serialized.ApplyModifiedProperties();
                }
                Undo.DestroyObjectImmediate(canvas.gameObject);
                EditorSceneManager.MarkSceneDirty(scene);
                report.AppendLine("REMOVED retired view from open scene " + scene.path + "; Undo available; scene not saved");
            }
            foreach (string path in new[] { "Assets/Scenes/Main/Forest.unity", "Assets/Scenes/Main/Market.unity", "Assets/Player/SavePlayerRig.prefab" })
            {
                string source = File.ReadAllText(path);
                Require(!source.Contains("  m_Name: Inventory Canvas\n") && !source.Contains("  m_Name: Inventory Canvas\r\n"), "No retired view: " + path);
                Require(source.Contains("d8b31ada86f66f5488a1184b67575b0c"), "Authored prefab instance preserved: " + path);
                report.AppendLine("PASS retired view removed and authored view retained: " + path);
            }
            foreach (string path in new[] { "Assets/Scenes/Main/Forest.unity", "Assets/Scenes/Main/Market.unity" })
            {
                var preview = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    var all = preview.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<Canvas>(true)).ToArray();
                    var designed = all.Where(InventoryCanvasAdapter.IsDesignedCanvas).ToArray();
                    Require(designed.Length == 1, "Exactly one designed view: " + path);
                    var root = designed[0].transform;
                    string before = root.name;
                    root.name = "//Renamed Inventory Check";
                    Require(InventoryCanvasAdapter.IsDesignedCanvas(designed[0]), "View binding independent of root name");
                    root.name = before;
                    int slots = root.Find("BG/Inventory/Inventory/Viewport/Content").GetComponentsInChildren<UnityEngine.UI.Image>(true)
                        .Count(image => image.name.EndsWith("Slot", StringComparison.Ordinal));
                    Require(slots == 35, "35 authored slots remain: " + path + " actual=" + slots);
                    Require(all.All(canvas => canvas.name.TrimStart('/') != "Inventory Canvas"), "No legacy canvas in imported scene");
                    report.AppendLine("PASS imported " + path + ": one name-independent view, 35 authored slots, no legacy view");
                }
                finally { EditorSceneManager.ClosePreviewScene(preview); }
            }
            report.AppendLine("RESULT: PASS");
        }
        catch (Exception e) { report.AppendLine("FAIL " + e); report.AppendLine("RESULT: FAIL"); }
        File.WriteAllText(Folder + "/result.txt", report.ToString());
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
#endif
