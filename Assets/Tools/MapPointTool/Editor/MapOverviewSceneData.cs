using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BehindTheGear.Tools.MapPoints
{
    /// <summary>Collider2D 1개의 외곽선(월드 좌표 점 목록).</summary>
    internal sealed class MapColliderOutline
    {
        public string name;
        public Vector2[] points;
        public bool closed;
        public bool isTrigger;
        public bool active;

        public Vector2 Center
        {
            get
            {
                var sum = Vector2.zero;
                foreach (var point in points)
                {
                    sum += point;
                }

                return points.Length > 0 ? sum / points.Length : sum;
            }
        }

        public Rect Bounds
        {
            get
            {
                if (points.Length == 0)
                {
                    return new Rect();
                }

                var min = points[0];
                var max = points[0];
                foreach (var point in points)
                {
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }

                return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
        }

        public MapColliderOutline Translated(Vector2 delta)
        {
            var moved = new Vector2[points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                moved[i] = points[i] + delta;
            }

            return new MapColliderOutline { name = name, points = moved, closed = closed, isTrigger = isTrigger, active = active };
        }
    }

    /// <summary>ScenePortal2D 1개: 영역과 저장되어 있는 목적지.</summary>
    internal sealed class MapScenePortal
    {
        public string name;
        public Rect area;
        public string destinationScene;
        public string destinationSpawn;
        public bool active;

        public MapScenePortal Translated(Vector2 delta)
        {
            return new MapScenePortal
            {
                name = name,
                area = new Rect(area.position + delta, area.size),
                destinationScene = destinationScene,
                destinationSpawn = destinationSpawn,
                active = active,
            };
        }
    }

    /// <summary>씬에 놓여 있는 프리팹 인스턴스 루트(맵이 씬의 어디에 있는지 찾는 데 쓴다).</summary>
    internal sealed class MapSceneInstance
    {
        public string prefabPath;
        public string name;
        public Vector3 position;
    }

    /// <summary>개요 화면에 그릴 포탈 연결(순서 에셋에 적어 둔 값, 툴 좌표로 변환됨).</summary>
    internal sealed class MapPortalLink
    {
        public string label;
        public Rect area;
        public string destinationMap;
    }

    /// <summary>
    /// 씬 1개를 읽기 전용으로 훑어 얻은 결과. 미리보기 씬으로 열었다가 바로 닫으므로
    /// 사용자가 열어 둔 씬과 Hierarchy는 바뀌지 않는다.
    /// </summary>
    internal sealed class MapSceneSnapshot
    {
        /// <summary>런타임 어셈블리를 참조하지 않기 위해 타입 이름으로 찾는다.</summary>
        public const string PortalTypeName = "ScenePortal2D";
        const string PortalDestinationSceneField = "destinationSceneName";
        const string PortalDestinationSpawnField = "destinationSpawnPointId";
        const int CircleSegments = 24;

        public string scenePath;
        public long stamp;
        public string error;
        public float viewHeight;
        public int unsupportedColliderCount;
        public readonly List<MapColliderOutline> colliders = new List<MapColliderOutline>();
        public readonly List<MapScenePortal> portals = new List<MapScenePortal>();
        public readonly List<MapSceneInstance> instances = new List<MapSceneInstance>();

        public static MapSceneSnapshot Load(string scenePath)
        {
            var snapshot = new MapSceneSnapshot { scenePath = scenePath };
            var scene = default(Scene);
            try
            {
                scene = EditorSceneManager.OpenPreviewScene(scenePath);
                snapshot.Collect(scene.GetRootGameObjects());
            }
            catch (Exception exception)
            {
                // 실패를 숨기지 않고 개요 패널에 그대로 보여 준다(충돌·포탈 레이어가 비는 이유).
                snapshot.error = "씬을 읽지 못했습니다(" + scenePath + "): " + exception.Message;
            }
            finally
            {
                if (scene.IsValid())
                {
                    EditorSceneManager.ClosePreviewScene(scene);
                }
            }

            return snapshot;
        }

        public void Collect(IEnumerable<GameObject> roots)
        {
            Camera mainCamera = null;
            foreach (var root in roots)
            {
                if (root == null)
                {
                    continue;
                }

                foreach (var collider in root.GetComponentsInChildren<Collider2D>(true))
                {
                    var outlines = BuildOutlines(collider);
                    if (outlines.Count == 0)
                    {
                        unsupportedColliderCount++;
                    }

                    colliders.AddRange(outlines);
                }

                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (behaviour != null && behaviour.GetType().Name == PortalTypeName)
                    {
                        portals.Add(BuildPortal(behaviour));
                    }
                }

                foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!PrefabUtility.IsAnyPrefabInstanceRoot(transform.gameObject))
                    {
                        continue;
                    }

                    instances.Add(new MapSceneInstance
                    {
                        prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(transform.gameObject),
                        name = transform.name,
                        position = transform.position,
                    });
                }

                foreach (var camera in root.GetComponentsInChildren<Camera>(true))
                {
                    if (!camera.CompareTag("MainCamera"))
                    {
                        continue;
                    }

                    if (mainCamera == null || camera.gameObject.activeInHierarchy && !mainCamera.gameObject.activeInHierarchy)
                    {
                        mainCamera = camera;
                    }
                }
            }

            if (mainCamera != null)
            {
                // 게임플레이 평면(Z = 0)에서 화면에 보이는 세로 높이.
                viewHeight = mainCamera.orthographic
                    ? mainCamera.orthographicSize * 2f
                    : MapOverviewMath.PerspectiveViewHeight(mainCamera.transform.position.z, mainCamera.fieldOfView);
            }
        }

        static MapScenePortal BuildPortal(MonoBehaviour behaviour)
        {
            var portal = new MapScenePortal
            {
                name = behaviour.name,
                active = behaviour.gameObject.activeInHierarchy && behaviour.enabled,
            };

            var serialized = new SerializedObject(behaviour);
            var scene = serialized.FindProperty(PortalDestinationSceneField);
            var spawn = serialized.FindProperty(PortalDestinationSpawnField);
            portal.destinationScene = scene != null ? scene.stringValue : null;
            portal.destinationSpawn = spawn != null ? spawn.stringValue : null;

            var collider = behaviour.GetComponent<Collider2D>();
            var outlines = collider != null ? BuildOutlines(collider) : null;
            if (outlines != null && outlines.Count > 0)
            {
                portal.area = outlines[0].Bounds;
            }
            else
            {
                var position = (Vector2)behaviour.transform.position;
                portal.area = new Rect(position - Vector2.one * 0.5f, Vector2.one);
            }

            return portal;
        }

        /// <summary>Collider2D의 모양을 월드 좌표 외곽선으로 바꾼다. 지원하지 않는 종류는 빈 목록.</summary>
        public static List<MapColliderOutline> BuildOutlines(Collider2D collider)
        {
            var result = new List<MapColliderOutline>();
            if (collider == null)
            {
                return result;
            }

            var transform = collider.transform;
            var offset = collider.offset;

            if (collider is BoxCollider2D box)
            {
                var half = box.size * 0.5f;
                Add(result, collider, true, new[]
                {
                    offset + new Vector2(-half.x, -half.y),
                    offset + new Vector2(half.x, -half.y),
                    offset + new Vector2(half.x, half.y),
                    offset + new Vector2(-half.x, half.y),
                });
            }
            else if (collider is CircleCollider2D circle)
            {
                var local = new Vector2[CircleSegments];
                for (var i = 0; i < CircleSegments; i++)
                {
                    var angle = i * Mathf.PI * 2f / CircleSegments;
                    local[i] = offset + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * circle.radius;
                }

                Add(result, collider, true, local);
            }
            else if (collider is CapsuleCollider2D capsule)
            {
                // 캡슐은 감싸는 사각형으로 근사한다(개요 확인용).
                var half = capsule.size * 0.5f;
                Add(result, collider, true, new[]
                {
                    offset + new Vector2(-half.x, -half.y),
                    offset + new Vector2(half.x, -half.y),
                    offset + new Vector2(half.x, half.y),
                    offset + new Vector2(-half.x, half.y),
                });
            }
            else if (collider is PolygonCollider2D polygon)
            {
                for (var i = 0; i < polygon.pathCount; i++)
                {
                    Add(result, collider, true, WithOffset(polygon.GetPath(i), offset));
                }
            }
            else if (collider is EdgeCollider2D edge)
            {
                Add(result, collider, false, WithOffset(edge.points, offset));
            }
            else if (collider is CompositeCollider2D composite)
            {
                var path = new List<Vector2>();
                for (var i = 0; i < composite.pathCount; i++)
                {
                    path.Clear();
                    composite.GetPath(i, path);
                    Add(result, collider, true, WithOffset(path.ToArray(), offset));
                }
            }

            return result;

            void Add(List<MapColliderOutline> list, Collider2D source, bool closed, Vector2[] localPoints)
            {
                if (localPoints == null || localPoints.Length < 2)
                {
                    return;
                }

                var world = new Vector2[localPoints.Length];
                for (var i = 0; i < localPoints.Length; i++)
                {
                    world[i] = transform.TransformPoint(localPoints[i]);
                }

                list.Add(new MapColliderOutline
                {
                    name = source.name,
                    points = world,
                    closed = closed,
                    isTrigger = source.isTrigger,
                    active = source.enabled && source.gameObject.activeInHierarchy,
                });
            }
        }

        static Vector2[] WithOffset(Vector2[] points, Vector2 offset)
        {
            if (points == null)
            {
                return null;
            }

            var result = new Vector2[points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                result[i] = points[i] + offset;
            }

            return result;
        }
    }

    /// <summary>
    /// 맵 1개를 개요 화면에 그리는 데 필요한 것들을 툴 좌표(맵 프리팹 기준)로 모은 결과.
    /// 프리팹 원본과 씬은 읽기만 한다.
    /// </summary>
    internal sealed class MapOverviewData
    {
        public MapPreviewModel model;
        public LevelOverviewEntry entry;
        public MapSceneSnapshot snapshot;

        /// <summary>참조 씬 좌표 + sceneToTool = 툴 좌표.</summary>
        public Vector2 sceneToTool;
        public bool instanceFound;

        public readonly List<MapColliderOutline> colliders = new List<MapColliderOutline>();
        public readonly List<MapScenePortal> scenePortals = new List<MapScenePortal>();
        public readonly List<MapPortalLink> portalLinks = new List<MapPortalLink>();
        public readonly List<string> warnings = new List<string>();

        public bool hasCameraBounds;
        public Vector2 cameraBounds;
        public float viewHeight;

        // 아래는 창이 채운다.
        public MapReviewNoteFile notes;
        public string notesPath;
        public string notesError;
        public List<MapPointData> exportedPoints = new List<MapPointData>();
        public int exportedVersion;

        public static MapOverviewData Build(
            MapPreviewModel model,
            LevelOverviewEntry entry,
            MapSceneSnapshot snapshot,
            float portalBottom,
            float portalTop,
            float screenHeightOverride)
        {
            var data = new MapOverviewData { model = model, entry = entry, snapshot = snapshot };

            // 1) 맵 프리팹 안에 직접 들어 있는 콜라이더·포탈(좌표 변환 없음).
            if (model.prefab != null)
            {
                var own = new MapSceneSnapshot();
                own.Collect(new[] { model.prefab });
                data.colliders.AddRange(own.colliders);
                data.scenePortals.AddRange(own.portals);
            }

            // 2) 참조 씬에서, 이 맵이 차지하는 가로 범위 안에 있는 것만 가져온다.
            if (entry == null)
            {
                data.warnings.Add("순서 에셋에 이 맵 항목이 없습니다. 충돌·카메라·포탈 정보는 프리팹에 들어 있는 것만 표시합니다.");
            }
            else if (snapshot == null)
            {
                data.warnings.Add("참조 씬이 지정되지 않았습니다. 순서 에셋에서 이 맵의 참조 씬을 지정하세요.");
            }
            else if (!string.IsNullOrEmpty(snapshot.error))
            {
                data.warnings.Add(snapshot.error);
            }
            else
            {
                var instance = FindInstance(snapshot, model);
                if (instance == null)
                {
                    data.warnings.Add("참조 씬에서 이 맵 프리팹을 찾지 못해 씬의 충돌 영역·포탈을 표시하지 않습니다.");
                }
                else
                {
                    data.instanceFound = true;
                    data.sceneToTool = (Vector2)model.origin - (Vector2)instance.position;

                    var left = model.worldBounds.xMin - data.sceneToTool.x;
                    var right = model.worldBounds.xMax - data.sceneToTool.x;
                    foreach (var collider in snapshot.colliders)
                    {
                        var x = collider.Center.x;
                        if (x >= left && x <= right)
                        {
                            data.colliders.Add(collider.Translated(data.sceneToTool));
                        }
                    }

                    foreach (var portal in snapshot.portals)
                    {
                        var x = portal.area.center.x;
                        if (x >= left && x <= right)
                        {
                            data.scenePortals.Add(portal.Translated(data.sceneToTool));
                        }
                    }
                }
            }

            // 3) 순서 에셋에 적어 둔 값(참조 씬 좌표)을 툴 좌표로 옮긴다.
            if (entry != null)
            {
                if (entry.hasCameraBounds)
                {
                    data.hasCameraBounds = true;
                    var a = entry.cameraHorizontalBounds.x + data.sceneToTool.x;
                    var b = entry.cameraHorizontalBounds.y + data.sceneToTool.x;
                    data.cameraBounds = new Vector2(Mathf.Min(a, b), Mathf.Max(a, b));
                }
                else
                {
                    data.warnings.Add("카메라 가로 범위가 설정되지 않았습니다(순서 에셋의 Has Camera Bounds). 16:9 화면 사각형만 표시합니다.");
                }

                if (entry.portals != null)
                {
                    foreach (var portal in entry.portals)
                    {
                        if (portal == null)
                        {
                            continue;
                        }

                        data.portalLinks.Add(new MapPortalLink
                        {
                            label = portal.label,
                            destinationMap = portal.destinationMap,
                            area = Rect.MinMaxRect(
                                Mathf.Min(portal.horizontalRange.x, portal.horizontalRange.y) + data.sceneToTool.x,
                                Mathf.Min(portalBottom, portalTop) + data.sceneToTool.y,
                                Mathf.Max(portal.horizontalRange.x, portal.horizontalRange.y) + data.sceneToTool.x,
                                Mathf.Max(portalBottom, portalTop) + data.sceneToTool.y),
                        });
                    }
                }
            }

            data.viewHeight = screenHeightOverride > 0f
                ? screenHeightOverride
                : snapshot != null && snapshot.viewHeight > 0f ? snapshot.viewHeight : LevelOverviewOrder.FallbackScreenHeight;

            return data;
        }

        /// <summary>같은 프리팹이 씬에 여러 번 놓여 있으면 이름이 맵 이름과 같은 것을 우선한다.</summary>
        static MapSceneInstance FindInstance(MapSceneSnapshot snapshot, MapPreviewModel model)
        {
            MapSceneInstance first = null;
            foreach (var instance in snapshot.instances)
            {
                if (instance.prefabPath != model.assetPath)
                {
                    continue;
                }

                if (instance.name == model.baseName)
                {
                    return instance;
                }

                if (first == null)
                {
                    first = instance;
                }
            }

            return first;
        }
    }
}
