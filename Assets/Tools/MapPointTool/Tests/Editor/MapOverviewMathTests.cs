using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace BehindTheGear.Tools.MapPoints.Tests
{
    public sealed class MapOverviewMathTests
    {
        [Test]
        public void StepIndex_StopsAtBothEnds()
        {
            Assert.AreEqual(1, MapOverviewMath.StepIndex(0, 4, 1));
            Assert.AreEqual(3, MapOverviewMath.StepIndex(3, 4, 1), "마지막 단계에서 더 넘어가지 않아야 함");
            Assert.AreEqual(0, MapOverviewMath.StepIndex(0, 4, -1), "첫 단계에서 더 돌아가지 않아야 함");
            Assert.AreEqual(2, MapOverviewMath.StepIndex(3, 4, -1));
        }

        [Test]
        public void StepIndex_EntersOrderFromOutside_AndHandlesEmptyOrder()
        {
            Assert.AreEqual(0, MapOverviewMath.StepIndex(-1, 4, 1));
            Assert.AreEqual(3, MapOverviewMath.StepIndex(-1, 4, -1));
            Assert.AreEqual(-1, MapOverviewMath.StepIndex(0, 0, 1));
        }

        [Test]
        public void IndexOfMap_IsCaseInsensitive_AndMinusOneWhenMissing()
        {
            var names = new List<string> { "#1_Forest", "#2_Garbage" };
            Assert.AreEqual(1, MapOverviewMath.IndexOfMap(names, "#2_garbage"));
            Assert.AreEqual(-1, MapOverviewMath.IndexOfMap(names, "#9_Nowhere"));
            Assert.AreEqual(-1, MapOverviewMath.IndexOfMap(names, null));
        }

        [Test]
        public void LayerShortcut_IsAltPlusOneToSix_OnNumberRowAndKeypad()
        {
            for (var i = 0; i < MapOverviewMath.LayerCount; i++)
            {
                Assert.IsTrue(MapOverviewMath.TryGetLayerShortcut(KeyCode.Alpha1 + i, true, false, false, out var layer));
                Assert.AreEqual((MapOverviewLayer)i, layer);
                Assert.IsTrue(MapOverviewMath.TryGetLayerShortcut(KeyCode.Keypad1 + i, true, false, false, out layer));
                Assert.AreEqual((MapOverviewLayer)i, layer);
            }

            Assert.IsFalse(MapOverviewMath.TryGetLayerShortcut(KeyCode.Alpha7, true, false, false, out _));
            Assert.IsFalse(MapOverviewMath.TryGetLayerShortcut(KeyCode.Alpha1, true, true, false, out _), "Ctrl+Alt 조합은 쓰지 않음");
            Assert.IsFalse(MapOverviewMath.TryGetLayerShortcut(KeyCode.Alpha1, true, false, true, out _), "Shift+Alt 조합은 쓰지 않음");
        }

        [Test]
        public void LayerShortcut_DoesNotCollideWithExistingKeys()
        {
            // 기존 단축키는 모두 Alt 없이 누른다: 1~4(포인트 종류), Q, F, G, S, Del.
            foreach (var type in MapPointTypeInfo.All)
            {
                Assert.IsFalse(MapOverviewMath.TryGetLayerShortcut(MapPointTypeInfo.Shortcut(type), false, false, false, out _));
            }

            foreach (var key in new[] { KeyCode.Q, KeyCode.F, KeyCode.G, KeyCode.S, KeyCode.Delete, KeyCode.D, KeyCode.Z, KeyCode.Y })
            {
                Assert.IsFalse(MapOverviewMath.TryGetLayerShortcut(key, true, false, false, out _), key + " 는 레이어 단축키가 아니어야 함");
                Assert.IsFalse(MapOverviewMath.TryGetLayerShortcut(key, false, true, false, out _));
            }
        }

        [Test]
        public void LayerMask_TogglesOneLayerAtATime()
        {
            var mask = MapOverviewMath.AllLayersMask;
            mask = MapOverviewMath.ToggleLayer(mask, MapOverviewLayer.Collision);
            Assert.IsFalse(MapOverviewMath.IsLayerOn(mask, MapOverviewLayer.Collision));
            Assert.IsTrue(MapOverviewMath.IsLayerOn(mask, MapOverviewLayer.Background));
            Assert.IsTrue(MapOverviewMath.IsLayerOn(mask, MapOverviewLayer.PortalLinks));

            mask = MapOverviewMath.SetLayer(mask, MapOverviewLayer.Collision, true);
            Assert.AreEqual(MapOverviewMath.AllLayersMask, mask);
            Assert.AreEqual(0, MapOverviewMath.SetLayer(1, MapOverviewLayer.Background, false));
        }

        [Test]
        public void IsBackground_FollowsSortingLayerList()
        {
            var background = new List<string> { "BackGround", "Far" };
            Assert.IsTrue(MapOverviewMath.IsBackground("BackGround", background));
            Assert.IsTrue(MapOverviewMath.IsBackground("Far", background));
            Assert.IsFalse(MapOverviewMath.IsBackground("Near", background));
            Assert.IsFalse(MapOverviewMath.IsBackground("Default", background));
            Assert.IsFalse(MapOverviewMath.IsBackground("ForeGround", background));
            Assert.IsFalse(MapOverviewMath.IsBackground("Default", null));
        }

        [Test]
        public void StripShifts_PlacesMapsLeftToRight_WithGap_AndAlignsCenters()
        {
            var bounds = new List<Rect>
            {
                Rect.MinMaxRect(-10f, 0f, 10f, 10f),
                Rect.MinMaxRect(50f, 2f, 80f, 6f),
                Rect.MinMaxRect(-5f, -4f, 5f, 4f),
            };

            var shifts = MapOverviewMath.StripShifts(bounds, 4f);
            var first = MapOverviewMath.Shifted(bounds[0], shifts[0]);
            var second = MapOverviewMath.Shifted(bounds[1], shifts[1]);
            var third = MapOverviewMath.Shifted(bounds[2], shifts[2]);

            Assert.AreEqual(bounds[0], first, "첫 맵은 제자리");
            Assert.AreEqual(first.xMax + 4f, second.xMin, 1e-4f);
            Assert.AreEqual(second.xMax + 4f, third.xMin, 1e-4f);
            Assert.AreEqual(first.center.y, second.center.y, 1e-4f);
            Assert.AreEqual(first.center.y, third.center.y, 1e-4f);
            Assert.AreEqual(0, MapOverviewMath.StripShifts(new List<Rect>(), 4f).Length);
        }

        [Test]
        public void ScreenRect_Is16By9_AroundCenter()
        {
            var rect = MapOverviewMath.ScreenRect(new Vector2(3f, 1f), 9f);
            Assert.AreEqual(16f, rect.width, 1e-4f);
            Assert.AreEqual(9f, rect.height, 1e-4f);
            Assert.AreEqual(3f, rect.center.x, 1e-4f);
            Assert.AreEqual(1f, rect.center.y, 1e-4f);
        }

        [Test]
        public void ClampScreenCenterX_KeepsScreenInsideBounds()
        {
            var bounds = new Vector2(-26f, 26f);
            Assert.AreEqual(-18f, MapOverviewMath.ClampScreenCenterX(-100f, 8f, bounds), 1e-4f);
            Assert.AreEqual(18f, MapOverviewMath.ClampScreenCenterX(100f, 8f, bounds), 1e-4f);
            Assert.AreEqual(5f, MapOverviewMath.ClampScreenCenterX(5f, 8f, bounds), 1e-4f);
            Assert.AreEqual(1f, MapOverviewMath.ClampScreenCenterX(50f, 8f, new Vector2(0f, 2f)), 1e-4f, "범위가 화면보다 좁으면 범위 중앙");
        }

        [Test]
        public void PerspectiveViewHeight_MatchesProjectMainCamera()
        {
            // Forest/Market 씬의 Main Camera: FOV 20°, Z = -27.24 → 게임플레이 평면에서 약 9.6 unit.
            Assert.AreEqual(9.606f, MapOverviewMath.PerspectiveViewHeight(-27.24f, 20f), 0.01f);
        }

        [Test]
        public void PngFileName_IsNumberedInOrder_AndSafe()
        {
            Assert.AreEqual("01_#1_Forest.png", MapOverviewMath.PngFileName(0, "#1_Forest"));
            Assert.AreEqual("04_#5_Neighborhood.png", MapOverviewMath.PngFileName(3, "#5_Neighborhood"));
            Assert.AreEqual("02_a_b.png", MapOverviewMath.PngFileName(1, "a/b"));
            Assert.AreEqual("01_Map.png", MapOverviewMath.PngFileName(0, null));
        }

        [Test]
        public void DefaultOrder_HasFourMapsInStoryOrder_AndBackgroundRule()
        {
            var order = ScriptableObject.CreateInstance<LevelOverviewOrder>();
            try
            {
                order.ResetToDefaults();
                CollectionAssert.AreEqual(new[] { "#1_Forest", "#2_Garbage", "#3_Market", "#5_Neighborhood" }, order.MapNames());
                CollectionAssert.AreEqual(new[] { "BackGround", "Far" }, order.backgroundSortingLayers);
                Assert.IsNotNull(order.Find("#3_market"));
                Assert.IsNull(order.Find("#4_Missing"));
                Assert.IsFalse(order.Find("#5_Neighborhood").hasCameraBounds);
            }
            finally
            {
                Object.DestroyImmediate(order);
            }
        }
    }
}
