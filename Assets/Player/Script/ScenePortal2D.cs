using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Rendering.Universal;

/// <summary>Loads a destination scene when the player presses W on this portal.</summary>
[RequireComponent(typeof(Interactable2D))]
public sealed class ScenePortal2D : MonoBehaviour
{
    [SerializeField] private string destinationSceneName = "Main";
    [SerializeField] private string destinationSpawnPointId = "FromDemoRightPortal";
    [SerializeField] private bool glowFacesRight = true;
    public bool GlowFacesRight => glowFacesRight;
    private readonly List<GameObject> authoredLights = new();
    private WorldPortalHint portalHint;
    private bool presentationReady;
    private bool scopedNetworkPortal;
    private bool hasAuthoredLightBinding;
    private Transform authoredMapRoot;
    public bool IsNetworkPortal => scopedNetworkPortal;
    public WorldPortalHint WorldHint => portalHint;
    public bool CanShowWorldHint => presentationReady && isActiveAndEnabled && IsOnVisibleMap
        && GetComponent<Collider2D>()?.enabled == true && GetComponent<Interactable2D>().isActiveAndEnabled;

    public void BindAuthoredLight(Transform marker, Transform mapRoot)
    {
        foreach (var light in authoredLights) if (light != null) light.SetActive(false);
        authoredLights.Clear();
        hasAuthoredLightBinding = true;
        authoredMapRoot = mapRoot;
        if (marker != null) authoredLights.Add(marker.gameObject);
        if (presentationReady) SyncLights();
    }

    public void ConfigureNetworkPortal(int direction, Transform mapRoot)
    {
        scopedNetworkPortal = true;
        authoredMapRoot = mapRoot;
        glowFacesRight = direction <= 0;
    }
    private bool IsOnVisibleMap => !scopedNetworkPortal
        || authoredMapRoot != null && authoredMapRoot.gameObject.activeInHierarchy;

    public bool ContainsPlayer(GameObject actor)
    {
        var area = GetComponent<Collider2D>();
        var body = actor != null ? actor.GetComponent<Collider2D>() : null;
        var interaction = GetComponent<Interactable2D>();
        if (!isActiveAndEnabled || !IsOnVisibleMap || area == null || !area.enabled || body == null
            || !body.enabled || !body.gameObject.activeInHierarchy
            || interaction == null || !interaction.isActiveAndEnabled) return false;
        // Lights can be authored at any depth. 2D interaction must ignore inherited Z (including
        // sub-pixel floating-point residuals), just like the Physics2D trigger itself does.
        var a = area.bounds; var b = body.bounds;
        return a.min.x <= b.max.x && a.max.x >= b.min.x && a.min.y <= b.max.y && a.max.y >= b.min.y;
    }
    public static ScenePortal2D FindInRange(GameObject actor)
    {
        ScenePortal2D nearest = null; float distance = float.MaxValue;
        foreach (var portal in FindObjectsByType<ScenePortal2D>(FindObjectsSortMode.None))
            if (portal.ContainsPlayer(actor))
            {
                float d = (portal.transform.position - actor.transform.position).sqrMagnitude;
                if (d < distance) { nearest = portal; distance = d; }
            }
        return nearest;
    }
    public int ExitDirection => glowFacesRight ? -1 : 1;

    private void Awake()
    {
        GetComponent<Interactable2D>().AllowFromEitherSide = true;
        if (scopedNetworkPortal || hasAuthoredLightBinding) return;
        // Include inactive authored lights, but never create or alter their lighting settings.
        foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var candidate in root.GetComponentsInChildren<Transform>(true))
                if (candidate.name == "Portal" && candidate.gameObject != gameObject
                    && candidate.GetComponentInChildren<Light2D>(true) != null)
                {
                    authoredLights.Add(candidate.gameObject);
                    candidate.gameObject.SetActive(false);
                }
    }

    private void OnEnable() => StartCoroutine(ShowPresentation());
    private IEnumerator ShowPresentation()
    {
        // Story startup first chooses the map and whether its portal has been unlocked.
        yield return null;
        if (!IsOnVisibleMap) yield break;
        presentationReady = true;
        SyncLights();
        var player = FindFirstObjectByType<PlayerMovement2D>();
        while (player == null) { yield return null; player = FindFirstObjectByType<PlayerMovement2D>(); }
        EnsureWorldHint(player);
    }
    public void EnsureWorldHint(PlayerMovement2D player)
    {
        if (player == null || !CanShowWorldHint) return;
        if (portalHint == null)
        {
            var prefab = Resources.Load<GameObject>("ControlHints/Portal_W_Tutorial");
            if (prefab == null) { Debug.LogError("[Portal] Missing Portal_W_Tutorial prefab.", this); return; }
            var visual = Instantiate(prefab, transform, false);
            portalHint = visual.GetComponent<WorldPortalHint>();
        }
        portalHint?.Bind(this, player);
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        presentationReady = false;
        foreach (var light in authoredLights) if (light != null) light.SetActive(false);
        if (portalHint != null)
        {
            portalHint.gameObject.SetActive(false);
            Destroy(portalHint.gameObject); portalHint = null;
        }
    }
    private void SyncLights()
    {
        var collider = GetComponent<Collider2D>();
        var bounds = collider != null ? collider.bounds : new Bounds(transform.position, Vector3.one);
        foreach (var light in authoredLights)
        {
            if (light == null) continue;
            // Story maps bind one marker explicitly; proximity must not illuminate a different map.
            // Keep the old distance fallback for standalone demo portals without a story map.
            Vector2 point = light.transform.position;
            bool nearby = hasAuthoredLightBinding || Vector2.Distance(point, bounds.ClosestPoint(light.transform.position)) <= 6f;
            bool mapVisible = !hasAuthoredLightBinding || authoredMapRoot != null && authoredMapRoot.gameObject.activeInHierarchy;
            light.SetActive(presentationReady && isActiveAndEnabled && mapVisible && nearby);
        }
    }
    public void CompleteHint()
    {
        // A used portal is still discoverable on the next visit; only its departure hides the prompt.
        portalHint?.HideForTravel();
    }

    public void SetArea(float left, float right, float bottom = -4.5f, float top = 1.5f, bool lightFacesRight = true)
    {
        glowFacesRight = lightFacesRight;
        transform.position = new Vector3((left + right) * .5f, (bottom + top) * .5f, transform.position.z);
        var box = GetComponent<BoxCollider2D>();
        var sprite = GetComponent<SpriteRenderer>();
        if (box == null || sprite == null || sprite.sprite == null) return;
        Vector2 size = sprite.sprite.bounds.size;
        Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        transform.localScale = new Vector3((right - left) / size.x / Mathf.Abs(parentScale.x),
            (top - bottom) / size.y / Mathf.Abs(parentScale.y), 1f);
        box.offset = sprite.sprite.bounds.center;
        box.size = size;
        box.isTrigger = true;
        GetComponent<Interactable2D>().AllowFromEitherSide = true;
        if (presentationReady) SyncLights();
    }

    public void Travel(GameObject interactor)
    {
        if (interactor == null) return;
        PersistentPlayer2D player = interactor.GetComponent<PersistentPlayer2D>();
        if (player == null)
        {
            Debug.LogError("[Portal] The interacting player needs PersistentPlayer2D.", this);
            return;
        }

        CompleteHint();
        var movement = interactor.GetComponent<PlayerMovement2D>();
        if (movement != null) movement.StartCoroutine(PortalDeparture.Travel(movement, this, () => TravelAfterDeparture(player)));
        else player.TravelTo(destinationSceneName, destinationSpawnPointId);
    }
    private IEnumerator TravelAfterDeparture(PersistentPlayer2D player)
    {
        if (!player.TravelTo(destinationSceneName, destinationSpawnPointId, animatePortalArrival: true)) yield break;
        while (SceneFadeTransition.IsRunning) yield return null;
        yield return player.CompletePortalArrival();
    }
}
