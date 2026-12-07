using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Post-clinic encounters belong to a map, never to the entire Forest/Market scene.</summary>
public sealed partial class StorySceneFlow
{
    private static int networkRetryMap;
    public static bool PrepareNetworkDeathRetry(out string sceneName, out int mapId)
    {
        var flow = FindObjectsByType<StorySceneFlow>(FindObjectsSortMode.None).FirstOrDefault(f => f.worldMapId != 0);
        mapId = flow != null ? flow.worldMapId : 0;
        sceneName = StoryWorldNetwork.SceneName(mapId);
        if (mapId == 0) return false;
        networkRetryMap = mapId;
        pendingWorldTravel = null;
        return true;
    }

    public static bool NetworkDeathRetryReady(int mapId) => networkRetryMap == 0
        && FindObjectsByType<StorySceneFlow>(FindObjectsSortMode.None).Any(f => f.worldMapId == mapId);

    private MonsterFollowController networkBoss;
    private bool networkBossIntroductionStarted;
    private bool networkPrototypeComplete;

    // The final arena cannot be left during its introduction, fight or ending.
    private bool IsNetworkExitLocked(int mapId) => mapId == 7;

    private void PrepareNetworkEncounters()
    {
        var authored = InScene<MonsterFollowController>();
        var template = authored.FirstOrDefault();
        foreach (var actor in authored) actor.gameObject.SetActive(false);
        networkActors.Clear();
        if (!worldMaps.Any(map => map.Id == 4 || map.Id == 6 || map.Id == 7)) return;
        if (template == null)
        {
            Debug.LogError("[World Combat] Forest requires its authored GangB template.", this);
            return;
        }
        foreach (var map in worldMaps.Where(map => map.Id == 4 || map.Id == 6 || map.Id == 7))
        {
            float width = map.Bounds.y - map.Bounds.x;
            float margin = Mathf.Min(8f, width * .15f);
            float[] positions = map.Id == 7
                ? new[] { (map.Bounds.x + map.Bounds.y) * .5f }
                : new[] { map.Bounds.x + margin, (map.Bounds.x + map.Bounds.y) * .5f, map.Bounds.y - margin };
            for (int i = 0; i < positions.Length; i++)
            {
                Vector3 position = new(positions[i], map.FloorTop + 3f, 0f);
                MonsterFollowController actor;
                if (map.Id == 4) actor = WildcatFieldSpawner.SpawnAt(template, position, player.transform);
                else if (map.Id == 7) actor = GangLieutenantSpawner.Spawn(template, position, player.transform, false);
                else
                {
                    actor = Instantiate(template, position, Quaternion.identity);
                    SceneManager.MoveGameObjectToScene(actor.gameObject, gameObject.scene);
                    // A previously used story template may carry runtime flash children.
                    foreach (Transform child in actor.transform.Cast<Transform>().ToArray())
                        if (child.name == "White Hit Flash" || child.name == "HP Bar") DestroyImmediate(child.gameObject);
                    actor.gameObject.SetActive(true);
                    actor.ConfigureOpeningHealth(player.GetComponent<PlayerMeleeAttack>().ResolvedDamage);
                    actor.BindPlayer(player.transform);
                }
                if (actor == null) throw new System.InvalidOperationException("[World Combat] Failed to create encounter for map " + map.Id);
                actor.name = "Network " + map.Id + " " + (map.Id == 4 ? "Wildcat" : map.Id == 7 ? "Volt" : "GangB") + " " + (i + 1);
                actor.ConfigureLoot(sceneLoot);
                actor.enabled = true;
                PlaceNetworkMonsterOnGround(actor, map);
                networkActors.Add(actor.gameObject, map.Id);
                if (map.Id == 7)
                {
                    networkBoss = actor;
                    actor.Died += CompleteNetworkPrototype;
                    SetNetworkBossAi(false);
                }
                actor.gameObject.SetActive(false);
            }
        }
    }

    private static void PlaceNetworkMonsterOnGround(MonsterFollowController actor, StoryWorldMap map)
    {
        Physics2D.SyncTransforms();
        var physical = actor.GetComponentsInChildren<Collider2D>().Where(c => c.enabled && !c.isTrigger).ToArray();
        if (physical.Length == 0) throw new System.InvalidOperationException("[World Combat] Monster has no ground collider.");
        Vector3 position = actor.transform.position;
        position.y += map.FloorTop - physical.Min(c => c.bounds.min.y) + .01f;
        actor.transform.position = position;
        var body = actor.GetComponent<Rigidbody2D>();
        body.position = position;
        body.linearVelocity = Vector2.zero;
        Physics2D.SyncTransforms();
    }

    private void SetNetworkBossAi(bool active)
    {
        if (networkBoss == null) return;
        networkBoss.enabled = active;
        var rifle = networkBoss.GetComponent<MonsterRifleTactics>();
        if (rifle != null) rifle.enabled = active;
    }

    private void BeginNetworkEncounter(StoryWorldMap map)
    {
        if (map.Id != 7 || networkBoss == null || networkBossIntroductionStarted) return;
        networkBossIntroductionStarted = true;
        GameSoundService.PrepareForestMusic();
        StartCoroutine(IntroduceNetworkBoss());
    }

    private IEnumerator IntroduceNetworkBoss()
    {
        SetNetworkBossAi(false);
        var controls = player.GetComponent<PlayerControlLock>();
        // The portal must finish its walk-in and relinquish its lock before dialogue takes over.
        while (SceneFadeTransition.IsRunning || DeathFadeTransition.IsRunning || (controls != null && controls.IsLocked)) yield return null;
        if (networkPrototypeComplete) yield break;
        bool previousBusy = busy;
        busy = true;
        controls?.Acquire();
        ConversationDialogue presentation = null;
        Sprite portrait = null;
        var camera = Camera.main != null ? Camera.main.GetComponent<PlayerCameraFollow2D>() : null;
        try
        {
            player.GetComponent<InventoryUI>()?.CloseForStoryDialogue();
            camera?.BeginBossIntroduction(networkBoss.transform);
            while (camera != null && !camera.BossIntroductionPanComplete) yield return null;
            var source = InScene<ConversationDialogue>().FirstOrDefault();
            if (source == null) throw new System.InvalidOperationException("[World Combat] Dialogue template missing.");
            presentation = source.CreateTutorialPresentation(transform);
            presentation.transform.position = networkBoss.transform.position;
            presentation.BindPlayer(controls);
            portrait = GangLieutenantSpawner.CreatePortrait(networkBoss);
            presentation.SetSpeakerPortrait("???", portrait);
            presentation.SetSpeakerPortrait("볼트", portrait);
            const string voltReveal = "Dialogue/RustMill/rustmill_volt_reveal_2";
            foreach (string path in new[] { "Dialogue/RustMill/rustmill_volt_reveal_1", voltReveal })
            {
                var json = Resources.Load<TextAsset>(path);
                if (json == null) throw new System.InvalidOperationException("[World Combat] Missing dialogue: " + path);
                if (path == voltReveal) presentation.LineRevealStarted += GameSoundService.StartForestMusic;
                presentation.Play(json);
                while (presentation.IsPlaying) yield return null;
            }
            camera?.ReturnFromBossIntroduction();
            while (camera != null && !camera.BossIntroductionPanComplete) yield return null;
        }
        finally
        {
            camera?.EndBossIntroduction();
            if (presentation != null)
            {
                presentation.LineRevealStarted -= GameSoundService.StartForestMusic;
                Destroy(presentation.gameObject);
            }
            if (portrait != null) Destroy(portrait);
            controls?.Release();
            busy = previousBusy;
        }
        if (!networkPrototypeComplete) SetNetworkBossAi(true);
    }

    private void CompleteNetworkPrototype()
    {
        if (networkPrototypeComplete || worldMapId != 7) return;
        networkPrototypeComplete = true;
        busy = true;
        SetNetworkBossAi(false);
        foreach (var marker in worldMaps.Single(map => map.Id == 7).GetPortalMarkers()) marker.gameObject.SetActive(false);
        PrototypeCompletionScreen.Show(player);
    }
}
