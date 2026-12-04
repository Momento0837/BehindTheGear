using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Explicit field placement only; story map routing decides when and where wildcats are created.</summary>
public static class WildcatFieldSpawner
{
    public const string ProfilePath = "Monsters/Wildcat";
    private static Material maskedLightSafeMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetMaterial()
    {
        if (maskedLightSafeMaterial != null) Object.Destroy(maskedLightSafeMaterial);
        maskedLightSafeMaterial = null;
    }

    // These original main-branch sheets have no _MaskTex. Sprite-Lit defaults that texture to white,
    // which makes the strong mask-only rim lights illuminate the entire cat. Black is neutral for
    // those lights; ordinary ambient/local lights still use the unchanged Sprite-Lit shader.
    private static Material MaterialWithoutMaskOnlyLights(Material source)
    {
        if (source == null || !source.HasProperty("_MaskTex")) return source;
        if (maskedLightSafeMaterial == null)
        {
            maskedLightSafeMaterial = new Material(source)
            {
                name = "Wildcat Sprite Lit (neutral mask)",
                hideFlags = HideFlags.DontSave
            };
            maskedLightSafeMaterial.SetTexture("_MaskTex", Texture2D.blackTexture);
        }
        return maskedLightSafeMaterial;
    }

    public static MonsterFollowController SpawnAt(MonsterFollowController source, Vector3 position, Transform player)
    {
        var profile = Resources.Load<MonsterProfile>(ProfilePath);
        if (source == null || profile == null) return null;
        var holder = new GameObject("Wildcat Build (inactive)");
        holder.SetActive(false);
        SceneManager.MoveGameObjectToScene(holder, source.gameObject.scene);
        try
        {
            var cat = Object.Instantiate(source, position, Quaternion.identity, holder.transform);
            cat.name = "Wildcat";
            cat.gameObject.SetActive(true);
            foreach (Transform child in cat.transform.Cast<Transform>().ToArray())
                if (child.name == "White Hit Flash" || child.name == "HP Bar") Object.DestroyImmediate(child.gameObject);
            cat.ApplyProfile(profile);
            var renderer = cat.GetComponent<SpriteRenderer>();
            if (renderer != null) renderer.sharedMaterial = MaterialWithoutMaskOnlyLights(renderer.sharedMaterial);
            cat.transform.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(cat.gameObject, source.gameObject.scene);
            cat.MarkAmbientSpawn();
            cat.BindPlayer(player);
            cat.enabled = true;
            return cat;
        }
        finally { Object.Destroy(holder); }
    }
}
