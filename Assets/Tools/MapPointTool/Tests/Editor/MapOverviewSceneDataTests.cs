using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BehindTheGear.Tools.MapPoints.Tests
{
    /// <summary>
    /// 충돌 외곽선 계산과, 씬 좌표 → 툴 좌표 변환을 검증한다.
    /// 전용 임시 폴더만 사용하고 끝나면 폴더째 삭제한다(프로젝트 맵·씬은 건드리지 않음).
    /// </summary>
    public sealed class MapOverviewSceneDataTests
    {
        const string TempFolder = "Assets/__MapPointToolOverviewTests__";
        const string MapPath = TempFolder + "/OverviewMap.prefab";

        static readonly Vector3 RootPosition = new Vector3(10f, 2f, -9.2f);

        [SetUp]
        public void SetUp()
        {
            if (AssetDatabase.IsValidFolder(TempFolder))
            {
                AssetDatabase.DeleteAsset(TempFolder);
            }

            AssetDatabase.CreateFolder("Assets", "__MapPointToolOverviewTests__");

            // 스프라이트가 없는 맵: 영역은 루트 ± 5 로 잡힌다(X 5 ~ 15).
            var root = new GameObject("OverviewMap");
            try
            {
                root.transform.position = RootPosition;
                PrefabUtility.SaveAsPrefabAsset(root, MapPath, out var saved);
                Assert.IsTrue(saved, "테스트용 맵 프리팹 저장 실패");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(TempFolder);
        }

        static MapColliderOutline Box(string name, float centerX, float centerY, float halfWidth, float halfHeight, bool trigger = false)
        {
            return new MapColliderOutline
            {
                name = name,
                closed = true,
                isTrigger = trigger,
                active = true,
                points = new[]
                {
                    new Vector2(centerX - halfWidth, centerY - halfHeight),
                    new Vector2(centerX + halfWidth, centerY - halfHeight),
                    new Vector2(centerX + halfWidth, centerY + halfHeight),
                    new Vector2(centerX - halfWidth, centerY + halfHeight),
                },
            };
        }

        [Test]
        public void BoxOutline_FollowsTransformOffsetAndSize()
        {
            var go = new GameObject("Ground", typeof(BoxCollider2D));
            try
            {
                go.transform.position = new Vector3(3f, -4f, 0f);
                go.transform.localScale = new Vector3(2f, 1f, 1f);
                var box = go.GetComponent<BoxCollider2D>();
                box.size = new Vector2(20f, 1f);
                box.offset = new Vector2(1f, 0f);
                box.isTrigger = true;

                var outlines = MapSceneSnapshot.BuildOutlines(box);
                Assert.AreEqual(1, outlines.Count);
                var outline = outlines[0];
                Assert.IsTrue(outline.closed);
                Assert.IsTrue(outline.isTrigger);
                Assert.AreEqual(4, outline.points.Length);

                // 중심 = 위치 + 오프셋 × 스케일 = (3 + 1×2, -4), 크기 = (20×2, 1)
                var bounds = outline.Bounds;
                Assert.AreEqual(5f, bounds.center.x, 1e-4f);
                Assert.AreEqual(-4f, bounds.center.y, 1e-4f);
                Assert.AreEqual(40f, bounds.width, 1e-4f);
                Assert.AreEqual(1f, bounds.height, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void EdgeOutline_IsOpen_AndCircleIsClosedAroundCenter()
        {
            var go = new GameObject("Shapes", typeof(EdgeCollider2D), typeof(CircleCollider2D));
            try
            {
                go.transform.position = new Vector3(1f, 1f, 0f);
                go.GetComponent<EdgeCollider2D>().points = new[] { new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(4f, 2f) };
                go.GetComponent<CircleCollider2D>().radius = 2f;

                var edge = MapSceneSnapshot.BuildOutlines(go.GetComponent<EdgeCollider2D>()).Single();
                Assert.IsFalse(edge.closed);
                Assert.AreEqual(3, edge.points.Length);
                Assert.AreEqual(5f, edge.points[1].x, 1e-4f);

                var circle = MapSceneSnapshot.BuildOutlines(go.GetComponent<CircleCollider2D>()).Single();
                Assert.IsTrue(circle.closed);
                Assert.AreEqual(4f, circle.Bounds.width, 0.05f);
                Assert.AreEqual(1f, circle.Center.x, 1e-3f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Build_KeepsOnlyCollidersInsideThisMap_AndMovesThemToToolCoordinates()
        {
            var model = MapPreviewModel.Load(MapPath, out var error);
            Assert.IsNull(error);

            // 씬에서는 이 맵이 (100, 0)에 놓여 있다 → 씬 좌표에 (-90, +2)를 더하면 툴 좌표.
            var snapshot = new MapSceneSnapshot { viewHeight = 9.6f };
            snapshot.instances.Add(new MapSceneInstance { prefabPath = MapPath, name = "OverviewMap", position = new Vector3(100f, 0f, -9.2f) });
            snapshot.colliders.Add(Box("Ground", 100f, -4f, 3f, 0.5f));
            snapshot.colliders.Add(Box("OtherMapGround", 200f, -4f, 3f, 0.5f));
            snapshot.portals.Add(new MapScenePortal { name = "Portal", area = new Rect(102f, -3f, 1f, 2f), destinationScene = "Main", destinationSpawn = "A", active = true });
            snapshot.portals.Add(new MapScenePortal { name = "FarPortal", area = new Rect(300f, -3f, 1f, 2f), active = true });

            var entry = new LevelOverviewEntry
            {
                mapName = "OverviewMap",
                hasCameraBounds = true,
                cameraHorizontalBounds = new Vector2(104f, 96f),
                portals = { new LevelOverviewPortal { label = "출구", horizontalRange = new Vector2(96f, 98f), destinationMap = "NextMap" } },
            };

            var data = MapOverviewData.Build(model, entry, snapshot, -4.5f, 1.5f, 0f);

            Assert.IsTrue(data.instanceFound);
            Assert.AreEqual(-90f, data.sceneToTool.x, 1e-4f);
            Assert.AreEqual(2f, data.sceneToTool.y, 1e-4f);

            Assert.AreEqual(1, data.colliders.Count, "다른 맵 구간의 콜라이더는 빠져야 함");
            Assert.AreEqual("Ground", data.colliders[0].name);
            Assert.AreEqual(10f, data.colliders[0].Center.x, 1e-4f);
            Assert.AreEqual(-2f, data.colliders[0].Center.y, 1e-4f);

            Assert.AreEqual(1, data.scenePortals.Count);
            Assert.AreEqual(12.5f, data.scenePortals[0].area.center.x, 1e-4f);
            Assert.AreEqual("Main", data.scenePortals[0].destinationScene);

            Assert.IsTrue(data.hasCameraBounds);
            Assert.AreEqual(6f, data.cameraBounds.x, 1e-4f, "왼쪽·오른쪽이 뒤집혀 있어도 정렬되어야 함");
            Assert.AreEqual(14f, data.cameraBounds.y, 1e-4f);

            Assert.AreEqual(1, data.portalLinks.Count);
            Assert.AreEqual("NextMap", data.portalLinks[0].destinationMap);
            Assert.AreEqual(6f, data.portalLinks[0].area.xMin, 1e-4f);
            Assert.AreEqual(8f, data.portalLinks[0].area.xMax, 1e-4f);
            Assert.AreEqual(-2.5f, data.portalLinks[0].area.yMin, 1e-4f);
            Assert.AreEqual(3.5f, data.portalLinks[0].area.yMax, 1e-4f);

            Assert.AreEqual(9.6f, data.viewHeight, 1e-4f);
            Assert.AreEqual(12f, MapOverviewData.Build(model, entry, snapshot, -4.5f, 1.5f, 12f).viewHeight, 1e-4f, "직접 지정한 화면 높이가 우선");
        }

        [Test]
        public void Build_ShowsNoSceneColliders_AndWarns_WhenMapIsNotInReferenceScene()
        {
            var model = MapPreviewModel.Load(MapPath, out _);
            var snapshot = new MapSceneSnapshot();
            snapshot.colliders.Add(Box("Ground", 10f, -4f, 3f, 0.5f));

            var data = MapOverviewData.Build(model, new LevelOverviewEntry { mapName = "OverviewMap" }, snapshot, -4.5f, 1.5f, 0f);

            Assert.IsFalse(data.instanceFound);
            Assert.AreEqual(0, data.colliders.Count, "맵 위치를 모르면 씬 콜라이더를 잘못된 자리에 그리지 않음");
            Assert.IsFalse(data.hasCameraBounds);
            Assert.GreaterOrEqual(data.warnings.Count, 2);
            Assert.AreEqual(LevelOverviewOrder.FallbackScreenHeight, data.viewHeight, 1e-4f);
        }

        [Test]
        public void Build_WorksWithoutOrderEntry()
        {
            var model = MapPreviewModel.Load(MapPath, out _);
            var data = MapOverviewData.Build(model, null, null, -4.5f, 1.5f, 0f);

            Assert.AreEqual(0, data.colliders.Count);
            Assert.AreEqual(0, data.portalLinks.Count);
            Assert.AreEqual(1, data.warnings.Count);
        }

        [Test]
        public void Build_PrefersSceneInstanceNamedLikeTheMap()
        {
            var model = MapPreviewModel.Load(MapPath, out _);
            var snapshot = new MapSceneSnapshot();
            snapshot.instances.Add(new MapSceneInstance { prefabPath = MapPath, name = "OverviewMap_Copy", position = new Vector3(500f, 0f, 0f) });
            snapshot.instances.Add(new MapSceneInstance { prefabPath = MapPath, name = "OverviewMap", position = new Vector3(0f, 0f, 0f) });

            var data = MapOverviewData.Build(model, new LevelOverviewEntry { mapName = "OverviewMap" }, snapshot, -4.5f, 1.5f, 0f);
            Assert.AreEqual(10f, data.sceneToTool.x, 1e-4f);
        }
    }
}
