using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the gang lieutenant "볼트" (Resources/Monsters/GangLieutenant) from a gang monster already in the scene,
/// the same way WildcatFieldSpawner builds wildcats: clone under an inactive holder, apply the profile before Awake,
/// then release it into the scene. The lieutenant is an ordinary MonsterFollowController, so melee, grenades, daggers,
/// damage numbers, rewards and death all work as they do for the gang; MonsterRifleTactics adds the rifle.
/// Plan: Docs/GangLieutenantPlan.md.
/// </summary>
public static class GangLieutenantSpawner
{
    public const string ProfilePath = "Monsters/GangLieutenant";
    public const string ObjectName = "Gang Lieutenant";
    /// <summary>FieldMonsterState.kind for the lieutenant in field saves.</summary>
    public const string SaveKind = "GangLieutenant";
    /// <summary>Distance behind the gang member farthest from the player.</summary>
    private const float BehindGang = 4f;
    // PlayerMapBounds2D keeps the player inside -26.18..26.18 in Forest (same margin as WildcatFieldSpawner).
    private static readonly Vector2 ForestRange = new(-25.5f, 25.5f);

    public static bool IsLieutenant(MonsterFollowController monster) =>
        monster != null && monster.GetComponent<MonsterRifleTactics>() != null;

    /// <summary>
    /// Story placement: one lieutenant behind the gang, on the side away from the player. Returns null (and places
    /// nothing) when there is no gang or the profile is missing. The caller decides when his AI starts.
    /// </summary>
    public static MonsterFollowController SpawnBehindGang(MonsterFollowController[] gang, Transform player)
    {
        if (gang == null || player == null) return null;
        var source = gang.Where(m => m != null && m.CurrentHealth > 0).OrderByDescending(m => Mathf.Abs(m.transform.position.x - player.position.x)).FirstOrDefault();
        if (source == null) return null;
        float side = source.transform.position.x >= player.position.x ? 1f : -1f;
        float x = source.transform.position.x + side * BehindGang;
        if (x < ForestRange.x || x > ForestRange.y) x = source.transform.position.x - side * BehindGang * .5f;
        x = Mathf.Clamp(x, ForestRange.x, ForestRange.y);
        var lieutenant = Spawn(source, new Vector3(x, source.transform.position.y, 0f), player, false);
        if (lieutenant != null) Debug.Log($"[Lieutenant] Forest 갱단 뒤 x={x:0.0} 에 배치 (HP {lieutenant.CurrentHealth})");
        return lieutenant;
    }

    /// <summary>Head-and-shoulders crop used by the original main-branch Volt encounter.</summary>
    public static Sprite CreatePortrait(MonsterFollowController monster)
    {
        if (monster == null) return null;
        var animator = monster.GetComponent<Animator>();
        if (animator != null && animator.gameObject.activeInHierarchy)
        {
            animator.Play("Idle", 0, 0f);
            animator.Update(0f);
        }
        var renderer = monster.GetComponent<SpriteRenderer>();
        Sprite frame = renderer != null ? renderer.sprite : null;
        if (frame == null || !frame.name.Contains("Idle") || frame.rect.width < 50f || frame.rect.height < 29f) return null;
        var rect = new Rect(frame.rect.x + 26f, frame.rect.yMax - 29f, 24f, 24f);
        var portrait = Sprite.Create(frame.texture, rect, new Vector2(.5f, .5f), frame.pixelsPerUnit);
        portrait.name = "Volt Dialogue Face";
        portrait.hideFlags = HideFlags.HideAndDontSave;
        return portrait;
    }

    /// <summary>A living gang monster that can serve as the clone source (not a wildcat, not a test spawn).</summary>
    public static MonsterFollowController FindSource(Scene scene) => scene.GetRootGameObjects()
        .SelectMany(root => root.GetComponentsInChildren<MonsterFollowController>(false))
        .FirstOrDefault(m => !m.IsAmbientSpawn && !m.IsDevelopmentSpawn && m.CurrentHealth > 0 && m.name != ObjectName);

    /// <param name="development">Test spawn: no quest progress, no drops, not saved.</param>
    public static MonsterFollowController Spawn(MonsterFollowController source, Vector3 position, Transform player, bool development)
    {
        var profile = Resources.Load<MonsterProfile>(ProfilePath);
        if (profile == null)
        {
            Debug.LogWarning("[Lieutenant] Resources/" + ProfilePath + " 프로필이 없습니다. Tools/Monster/Build Gang Lieutenant Assets 를 실행하세요.");
            return null;
        }
        if (source == null) return null;

        var holder = new GameObject("Gang Lieutenant Build (inactive)");
        holder.SetActive(false);
        SceneManager.MoveGameObjectToScene(holder, source.gameObject.scene);
        try
        {
            var lieutenant = Object.Instantiate(source, position, Quaternion.identity, holder.transform);
            lieutenant.name = ObjectName;
            lieutenant.gameObject.SetActive(true);   // a restore may clone a gang copy that is already hidden
            // The source built these at runtime; the clone builds its own.
            foreach (Transform child in lieutenant.transform.Cast<Transform>().ToArray())
                if (child.name == "White Hit Flash" || child.name == "HP Bar") Object.DestroyImmediate(child.gameObject);
            lieutenant.ApplyProfile(profile);
            // Rifle: aimed shot + targeting snipe (MonsterRifleTactics registers itself with the controller in Awake).
            if (lieutenant.GetComponent<MonsterRifleTactics>() == null) lieutenant.gameObject.AddComponent<MonsterRifleTactics>();
            // Speech bubble with his face on the screen edge while he is off-screen (courtesy marker).
            if (lieutenant.GetComponent<OffscreenMonsterIndicator>() == null) lieutenant.gameObject.AddComponent<OffscreenMonsterIndicator>();
            lieutenant.transform.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(lieutenant.gameObject, source.gameObject.scene);
            if (development) lieutenant.MarkDevelopmentSpawn();
            lieutenant.BindPlayer(player);
            // HP scales with the player's current hit, like the Forest gang (x2): the lieutenant takes playerHitsToKill hits.
            var melee = player != null ? player.GetComponent<PlayerMeleeAttack>() : null;
            if (profile.playerHitsToKill > 0 && melee != null)
                lieutenant.ConfigureOpeningHealth(melee.ResolvedDamage, profile.playerHitsToKill);
            lieutenant.enabled = true;
            return lieutenant;
        }
        finally
        {
            Object.Destroy(holder);
        }
    }
}
