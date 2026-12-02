using UnityEditor;
using UnityEngine;

/// <summary>The authored inventory prefab is the only inventory view. Inspecting or entering
/// Edit mode must never recreate the retired canvas or force a full-screen preview open.</summary>
[CustomEditor(typeof(InventoryUI))]
public sealed class InventoryUIEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var ui = (InventoryUI)target;
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Uses the authored Inventory_Canvas prefab. Root names may include // or be renamed. No legacy canvas is generated.", MessageType.Info);
        var canvas = InventoryCanvasAdapter.FindDesignedCanvas(ui);
        using (new EditorGUI.DisabledScope(canvas == null))
            if (GUILayout.Button("Select Authored Inventory Canvas"))
            {
                Selection.activeGameObject = canvas.gameObject;
                Tools.current = Tool.Rect;
            }
        if (GUILayout.Button("Open Inventory Canvas Prefab"))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/!UI/Inventory/Inventory_Canvas.prefab");
            if (prefab != null) AssetDatabase.OpenAsset(prefab);
        }
    }
}
