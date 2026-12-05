using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Runtime map geometry and authored portal-light anchors, without changing scene assets.</summary>
public sealed class StoryWorldMap
{
    public int Id;
    public Transform Root, Lights;
    public Vector2 Bounds;
    public float FloorTop, VerticalOffset;

    private GameObject generatedFloor;
    private Collider2D floor;
    private float expectedFloorCenter;

    public static List<StoryWorldMap> Discover(Scene scene)
    {
        var result = new List<StoryWorldMap>();
        if (!scene.IsValid() || !scene.isLoaded) return result;
        var roots = scene.GetRootGameObjects();
        foreach (var rootObject in roots)
        {
            Transform root = rootObject.transform;
            string name = root.name;
            int separator = name.IndexOf('_');
            if (!name.StartsWith("#", StringComparison.Ordinal) || separator <= 1
                || !int.TryParse(name.Substring(1, separator - 1), out int id)) continue;

            string mapName = name.Substring(separator + 1);
            if (!string.Equals(mapName, "Forest", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(mapName, "Garbage", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(mapName, "Market", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(mapName, "Neighborhood", StringComparison.OrdinalIgnoreCase)) continue;
            var map = new StoryWorldMap { Id = id, Root = root };
            map.Lights = root.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => t != root && IsLightGroup(t.name, mapName));
            // Player builds can enumerate root objects in a different order than the editor.
            // A standalone light group belongs to its named map, regardless of root order.
            if (map.Lights == null)
            {
                string groupName = name + "_Lamps";
                map.Lights = roots.Select(go => go.transform).FirstOrDefault(t =>
                    string.Equals(t.name.TrimStart('@'), groupName, StringComparison.OrdinalIgnoreCase));
            }
            if (map.Lights == null)
                map.Lights = roots.Select(go => go.transform).FirstOrDefault(t =>
                    string.Equals(t.name.TrimStart('@'), mapName + "_Lamps", StringComparison.OrdinalIgnoreCase));

            var artwork = root.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(r => r.sprite != null && r.bounds.size.x > 10f).ToArray();
            if (artwork.Length == 0)
            {
                Debug.LogWarning("[World Map] No large artwork bounds for " + name + ".", root);
                continue;
            }
            map.Bounds = new Vector2(artwork.Max(r => r.bounds.min.x), artwork.Min(r => r.bounds.max.x));
            if (map.Bounds.y <= map.Bounds.x)
            {
                Debug.LogWarning("[World Map] Artwork layers do not overlap in " + name + ".", root);
                continue;
            }
            float baseline = string.Equals(scene.name, "Forest", StringComparison.OrdinalIgnoreCase) ? .6f : .65f;
            map.VerticalOffset = root.position.y - baseline;
            map.expectedFloorCenter = -4.23f + map.VerticalOffset;
            map.FloorTop = map.expectedFloorCenter + .5f;
            result.Add(map);
        }
        return result.OrderBy(map => map.Id).ToList();
    }

    private static bool IsLightGroup(string name, string mapName)
    {
        name = name.TrimStart('@');
        return name.StartsWith("Lights", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, mapName + "_Lamps", StringComparison.OrdinalIgnoreCase);
    }

    public Transform GetMarker(string name, int direction, bool create)
    {
        if (Root == null) return null;
        Transform parent = Lights != null ? Lights : Root;
        var candidates = parent.GetComponentsInChildren<Transform>(true);
        // Garbage's authored exit was moved to the full map's left edge and renamed.
        // Keep the stable route/save key while using the artist's new light in both directions.
        var marker = Id == 2 && name == "Portal"
            ? candidates.FirstOrDefault(t => t.name == "Portal (1)") : null;
        if (marker == null) marker = candidates.FirstOrDefault(t => t.name == name);
        if (marker == null && create)
        {
            // Only the deliberately missing anchors may be synthesized. Never turn an
            // unrecognized/misnamed authored portal into a copy of another map's light.
            bool arrivalOnly = Id == 2 && name == "Network Arrival From Forest" && direction == 1;
            bool marketLeft = Id == 3 && name == "Network Portal Garbage" && direction == -1;
            bool forestCenter = Id == 6 && name == "Portal (2)" && direction == 0;
            if (!arrivalOnly && !marketLeft && !forestCenter)
                throw new InvalidOperationException("[World Map] Missing authored portal " + Id + ":" + name);
            Transform template = marketLeft ? GetMarker("Portal", 1, false) : null;
            float height = direction == 0 ? 1.5f : 4.3f;
            if (forestCenter)
            {
                // The requested new center door uses the existing Forest center-light style,
                // not the much wider edge beam. The copy belongs solely to map 6's lights.
                var forestFour = Discover(Root.gameObject.scene).FirstOrDefault(map => map.Id == 4);
                template = forestFour?.GetMarker("Portal (2)", 0, false);
                if (template == null)
                    throw new InvalidOperationException("[World Map] Forest 4 center light is required to create Forest 6 center.");
                height = template.position.y - forestFour.FloorTop;
            }
            if (template != null && HasPortalBehaviour(template))
                throw new InvalidOperationException("[World Map] Resolve light anchors before creating interactive portals.");
            GameObject instance;
            float z = template != null ? template.position.z : parent.position.z;
            if (template != null)
                instance = UnityEngine.Object.Instantiate(template.gameObject, parent, false);
            else
            {
                instance = new GameObject(name);
                instance.transform.SetParent(parent, false);
            }
            instance.name = name;
            marker = instance.transform;
            float x = direction < 0 ? Bounds.x + 1f : direction > 0 ? Bounds.y - 1f : (Bounds.x + Bounds.y) * .5f;
            marker.position = new Vector3(x, FloorTop + height, z);
            instance.SetActive(false);
        }
        // This one-way arrival anchor is not a usable return portal or a visible portal light.
        if (marker != null && name == "Network Arrival From Forest")
            foreach (var light in marker.GetComponentsInChildren<Light2D>(true)) light.enabled = false;
        return marker;
    }

    private static bool HasPortalBehaviour(Transform marker)
    {
        // Cloning an already-wired portal would also clone its callbacks and destination.
        return marker.GetComponentsInChildren<MonoBehaviour>(true).Any(component => component != null
            && (component is Interactable2D
                || component.GetType().Name.IndexOf("Portal", StringComparison.OrdinalIgnoreCase) >= 0));
    }

    public static bool IsPortalMarker(Transform candidate)
    {
        if (candidate == null || candidate.GetComponent<ScenePortal2D>() != null) return false;
        string name = candidate.name.TrimStart('/');
        return name == "Portal" || name.StartsWith("Portal (", StringComparison.Ordinal)
            || name.StartsWith("Network Portal ", StringComparison.Ordinal)
            || name == "Network Arrival From Forest";
    }

    public Transform[] GetPortalMarkers()
    {
        var markers = Root != null
            ? Root.GetComponentsInChildren<Transform>(true).Where(IsPortalMarker)
            : Enumerable.Empty<Transform>();
        if (Lights != null && Lights != Root)
            markers = markers.Concat(Lights.GetComponentsInChildren<Transform>(true).Where(IsPortalMarker));
        return markers.Distinct().ToArray();
    }

    public void SetActive(bool active)
    {
        // Map visibility never grants a portal. Story progress or the unlocked route list
        // explicitly enables its markers after the map has been selected.
        foreach (var marker in GetPortalMarkers()) marker.gameObject.SetActive(false);
        if (Root != null) Root.gameObject.SetActive(active);
        if (Lights != null && Lights != Root) Lights.gameObject.SetActive(active);
        if (generatedFloor != null) generatedFloor.SetActive(active);
    }

    public void EnsureFloor()
    {
        if (Root == null) return;
        if (floor != null)
        {
            FloorTop = ColliderBounds(floor).max.y;
            return;
        }
        int groundLayer = LayerMask.NameToLayer("Ground");
        floor = Root.gameObject.scene.GetRootGameObjects()
            .SelectMany(go => go.GetComponentsInChildren<Collider2D>(true))
            .Where(c => c.enabled && !c.isTrigger && c.gameObject.layer == groundLayer)
            .Select(c => new { Collider = c, Bounds = ColliderBounds(c) })
            .Where(entry => entry.Bounds.min.x <= Bounds.x + 1f && entry.Bounds.max.x >= Bounds.y - 1f
                && Mathf.Abs(entry.Bounds.center.y - expectedFloorCenter) < 2f)
            .OrderBy(entry => Mathf.Abs(entry.Bounds.center.y - expectedFloorCenter))
            .Select(entry => entry.Collider).FirstOrDefault();
        if (floor == null)
        {
            generatedFloor = new GameObject("World Map " + Id + " Ground", typeof(BoxCollider2D));
            SceneManager.MoveGameObjectToScene(generatedFloor, Root.gameObject.scene);
            if (groundLayer >= 0) generatedFloor.layer = groundLayer;
            const float height = 1.25f;
            generatedFloor.transform.position = new Vector3((Bounds.x + Bounds.y) * .5f,
                expectedFloorCenter + .5f - height * .5f, 0f);
            var box = generatedFloor.GetComponent<BoxCollider2D>();
            box.size = new Vector2(Bounds.y - Bounds.x + 6f, height);
            floor = box;
            generatedFloor.SetActive(Root.gameObject.activeInHierarchy);
        }
        if (generatedFloor == null && floor.name == "World Map " + Id + " Ground")
            generatedFloor = floor.gameObject;
        Physics2D.SyncTransforms();
        FloorTop = ColliderBounds(floor).max.y;
    }

    private static UnityEngine.Bounds ColliderBounds(Collider2D collider)
    {
        // Unity reports an empty bounds for inactive colliders; retain their authored box geometry.
        if (collider is BoxCollider2D box && !collider.gameObject.activeInHierarchy)
        {
            Vector2 half = box.size * .5f;
            var bounds = new UnityEngine.Bounds(box.transform.TransformPoint(box.offset - half), Vector3.zero);
            bounds.Encapsulate(box.transform.TransformPoint(box.offset + half));
            bounds.Encapsulate(box.transform.TransformPoint(box.offset + new Vector2(half.x, -half.y)));
            bounds.Encapsulate(box.transform.TransformPoint(box.offset + new Vector2(-half.x, half.y)));
            return bounds;
        }
        return collider.bounds;
    }
}