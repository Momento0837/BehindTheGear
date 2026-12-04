using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// #6 숲 (Forest 씬의 맵 재사용, 첫 포레스트와 다른 구역): 거주구역(#5) 동쪽 포털로 들어오면 동쪽 끝, 제재소 입구 쪽에
/// 살쾡이 10마리가 몰려 있고 그 앞에 갱단 2명이 서 있다. 모두 쓰러뜨려야 #6 동쪽의 녹슨 제재소 포털이 열린다
/// (GuardRustMillEntry). 씬 파일은 바꾸지 않고, 이 맵에 처음 들어올 때 씬의 갱단 몬스터를 복제해 만든다.
/// 한 번 길을 연 뒤(세션) 또는 볼트를 만난 뒤에는 다시 만들지 않는다: 제재소에서 돌아올 때는 조용하다.
/// 필드 저장에는 들어가지 않는다(IsAmbientSpawn), 들어올 때마다 새로 배치된다.
/// </summary>
public sealed partial class StorySceneFlow
{
    // Internal: the development scene shortcuts work out the EXP of this fight from them (StoryCheckpoint).
    internal const int ForestSixWildcats = 10, ForestSixGang = 2;
    /// <summary>Forest #1's gang (the scene's monster plus two copies, see Forest()).</summary>
    internal const int ForestOneGang = 3;
    private const float ForestSixPackFromEast = 4f, ForestSixPackSpread = 9f; // wildcats: east edge - 4 .. - 13
    private const float ForestSixGangFromEast = 16f, ForestSixGangGap = 2.2f; // gang a little west of the pack
    private const int ForestSixGangHits = 2; // plain player hits per gang member, like the opening gang

    private bool forestSixPackSpawned;

    // Dying in #6 starts #6 again at its west entrance (the way in from #5), with a fresh pack if the way to the mill
    // was not opened yet. Without this the Forest death restart replays the opening story.
    private const string ForestSixRetryMarker = "Portal (1)";
    private static int retryWorldMap;

    /// <summary>Called by the death restart: true when the player died in #6, with the scene to reload.</summary>
    public static bool TryBeginWorldMapRetry(out string scene)
    {
        scene = null;
        var active = SceneManager.GetActiveScene();
        var flow = FindObjectsByType<StorySceneFlow>(FindObjectsSortMode.None)
            .FirstOrDefault(f => f.gameObject.scene == active && f.worldMapId == RustMillScene.EntryMap);
        if (flow == null) return false;
        retryWorldMap = flow.worldMapId;
        scene = StoryWorldNetwork.SceneName(retryWorldMap);
        return true;
    }

    private static int ConsumeWorldMapRetry(string sceneName)
    {
        int map = retryWorldMap;
        if (map == 0 || StoryWorldNetwork.SceneName(map) != sceneName) return 0;
        retryWorldMap = 0;
        return map;
    }

    private void ReviveForWorldMapRetry()
    {
        player.GetComponent<PlayerSpriteFacing>()?.FaceAttack(1);
        player.GetComponent<PlayerHealth>()?.ReviveAfterSceneRestart();
        // Lifts the death screen slowly (not in one frame), on the player so a scene-flow restart cannot cut it.
        player.StartCoroutine(DeathFadeTransition.RevealCheckpointSlowly(.8f));
    }

    private void EnsureForestSixPack()
    {
        if (forestSixPackSpawned || worldMapId != RustMillScene.EntryMap || player == null) return;
        forestSixPackSpawned = true;
        if (rustMillEntryOpened || ForestVoltEncounter.Engaged || ForestVoltEncounter.Defeated) return;
        var map = worldMaps?.FirstOrDefault(m => m.Id == RustMillScene.EntryMap);
        // Template: the scene's own gang monster (inactive after the opening), never a wildcat clone or 볼트.
        var template = InScene<MonsterFollowController>().FirstOrDefault(m => !m.IsAmbientSpawn && !m.IsDevelopmentSpawn
            && !GangLieutenantSpawner.IsLieutenant(m));
        if (map == null || template == null)
        {
            Debug.LogWarning("[#6 숲] 몬스터를 배치하지 못했습니다 (맵 또는 갱단 원본 없음).", this);
            return;
        }
        var wildcat = Resources.Load<MonsterProfile>(WildcatFieldSpawner.ProfilePath);
        int damage = player.GetComponent<PlayerMeleeAttack>() is PlayerMeleeAttack melee ? melee.ResolvedDamage : 10;
        float east = map.Bounds.y, y = map.FloorTop + 1.5f;

        var holder = new GameObject("#6 Pack Build (inactive)");
        holder.SetActive(false);
        SceneManager.MoveGameObjectToScene(holder, gameObject.scene);
        var made = new List<MonsterFollowController>();
        try
        {
            if (wildcat != null)
                for (int i = 0; i < ForestSixWildcats; i++)
                {
                    // Spread evenly over the east end with a little jitter, so they come as a crowd.
                    float x = east - ForestSixPackFromEast - ForestSixPackSpread * (i + Random.Range(.1f, .9f)) / ForestSixWildcats;
                    var cat = Clone(template, holder.transform, new Vector3(x, y, 0f), "#6 Wildcat " + (i + 1));
                    cat.ApplyProfile(wildcat, 1f + Random.Range(-wildcat.speedJitter, wildcat.speedJitter));
                    made.Add(cat);
                }
            else Debug.LogWarning("[#6 숲] Resources/" + WildcatFieldSpawner.ProfilePath + " 이 없어 살쾡이를 빼고 배치합니다.", this);
            for (int i = 0; i < ForestSixGang; i++)
            {
                var gang = Clone(template, holder.transform,
                    new Vector3(east - ForestSixGangFromEast - i * ForestSixGangGap, y, 0f), "#6 Gang " + (i + 1));
                made.Add(gang);
            }
        }
        finally
        {
            foreach (var monster in made)
            {
                monster.transform.SetParent(null, true);
                SceneManager.MoveGameObjectToScene(monster.gameObject, gameObject.scene);
            }
            Destroy(holder);
        }
        foreach (var monster in made)
        {
            monster.gameObject.SetActive(true); // Awake runs here, after the profile
            if (monster.name.StartsWith("#6 Gang")) monster.ConfigureOpeningHealth(damage, ForestSixGangHits);
            monster.MarkAmbientSpawn();
            monster.BindPlayer(player.transform);
            monster.ConfigureLoot(sceneLoot);
            monster.enabled = true;
            networkActors[monster.gameObject] = RustMillScene.EntryMap; // shown with #6, counted by GuardRustMillEntry
        }
        Debug.Log("[#6 숲] 살쾡이 " + made.Count(m => m.name.StartsWith("#6 Wildcat")) + "마리, 갱단 "
            + made.Count(m => m.name.StartsWith("#6 Gang")) + "명 배치 (제재소 포털은 모두 쓰러뜨리면 열림)", this);
    }

    private static MonsterFollowController Clone(MonsterFollowController template, Transform holder, Vector3 at, string name)
    {
        var clone = Instantiate(template, at, Quaternion.identity, holder);
        clone.name = name;
        clone.gameObject.SetActive(true); // still inactive in hierarchy under the holder
        // The template built its hit flash / HP bar at runtime; each clone builds its own.
        foreach (Transform child in clone.transform.Cast<Transform>().ToArray())
            if (child.name == "White Hit Flash" || child.name == "HP Bar") DestroyImmediate(child.gameObject);
        return clone;
    }
}
