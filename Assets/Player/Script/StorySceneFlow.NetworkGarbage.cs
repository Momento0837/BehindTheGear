using System.Linq;
using UnityEngine;

public sealed partial class StorySceneFlow
{
    private Transform openingGarbagePortalLight;

    // The opening tutorial still ends inside the shortened area. Its light is a runtime
    // copy so the artist's full-map exit remains untouched for post-clinic visits.
    private Transform ResolveOpeningStoryPortalMarker(StoryWorldMap map)
    {
        var marker = map?.GetMarker("Portal", 0, false);
        if (map == null || map.Id != 2 || marker == null || marker.position.x >= GarbagePortalLeft)
            return marker;
        if (openingGarbagePortalLight == null)
        {
            var light = Instantiate(marker.gameObject, marker.parent, false);
            light.name = "Opening Garbage Portal Light";
            light.SetActive(false);
            openingGarbagePortalLight = light.transform;
            Vector3 position = marker.position;
            position.x = GarbagePortalLeft + .43f; // The tutorial's original authored exit: -7.57.
            openingGarbagePortalLight.position = position;
        }
        return openingGarbagePortalLight;
    }

    private void HidePostClinicGarbageTutorial()
    {
        if (openingGarbagePortalLight != null)
        {
            openingGarbagePortalLight.gameObject.SetActive(false);
            Destroy(openingGarbagePortalLight.gameObject);
            openingGarbagePortalLight = null;
        }
        if (worldMaps == null || !worldMaps.Any(map => map.Id == 2)) return;
        foreach (var point in InScene<Transform>().Where(candidate => candidate.name == "Interaction"))
        {
            if (NearestWorldMap(point.position)?.Id != 2) continue;
            // The pickup, its pulse lights and animated F are children of this root.
            point.gameObject.SetActive(false);
        }
    }
}
