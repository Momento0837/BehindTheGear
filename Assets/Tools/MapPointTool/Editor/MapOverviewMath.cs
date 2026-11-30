using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace BehindTheGear.Tools.MapPoints
{
    /// <summary>레벨 개요 모드에서 켜고 끄는 레이어. 순서가 곧 단축키 번호(Alt+1~6)다.</summary>
    public enum MapOverviewLayer
    {
        Background = 0,
        Terrain = 1,
        Collision = 2,
        Points = 3,
        Camera = 4,
        PortalLinks = 5,
    }

    /// <summary>레벨 개요 모드의 순수 계산 모음. EditMode 테스트로 검증한다.</summary>
    public static class MapOverviewMath
    {
        public const int LayerCount = 6;
        public const int AllLayersMask = (1 << LayerCount) - 1;
        public const float ScreenAspect = 16f / 9f;

        static readonly string[] LayerNames =
        {
            "배경", "지형·발판", "충돌 영역", "포인트", "카메라 범위 · 16:9 화면", "포탈 연결",
        };

        public static string LayerName(MapOverviewLayer layer)
        {
            var index = (int)layer;
            return index >= 0 && index < LayerNames.Length ? LayerNames[index] : layer.ToString();
        }

        public static bool IsLayerOn(int mask, MapOverviewLayer layer)
        {
            return (mask & (1 << (int)layer)) != 0;
        }

        public static int SetLayer(int mask, MapOverviewLayer layer, bool on)
        {
            var bit = 1 << (int)layer;
            return on ? mask | bit : mask & ~bit;
        }

        public static int ToggleLayer(int mask, MapOverviewLayer layer)
        {
            return mask ^ (1 << (int)layer);
        }

        /// <summary>
        /// Alt+1~6(숫자열·키패드)만 레이어 단축키로 인정한다.
        /// Alt가 없는 1~4는 기존 포인트 종류 단축키이므로 여기서는 항상 false다.
        /// </summary>
        public static bool TryGetLayerShortcut(KeyCode key, bool alt, bool controlOrCommand, bool shift, out MapOverviewLayer layer)
        {
            layer = MapOverviewLayer.Background;
            if (!alt || controlOrCommand || shift)
            {
                return false;
            }

            int index;
            if (key >= KeyCode.Alpha1 && key < KeyCode.Alpha1 + LayerCount)
            {
                index = key - KeyCode.Alpha1;
            }
            else if (key >= KeyCode.Keypad1 && key < KeyCode.Keypad1 + LayerCount)
            {
                index = key - KeyCode.Keypad1;
            }
            else
            {
                return false;
            }

            layer = (MapOverviewLayer)index;
            return true;
        }

        /// <summary>
        /// 단계 이동. 양 끝에서는 멈춘다(돌아가지 않음).
        /// 현재 맵이 순서에 없으면(current &lt; 0) 앞으로는 첫 단계, 뒤로는 마지막 단계로 간다.
        /// </summary>
        public static int StepIndex(int current, int count, int delta)
        {
            if (count <= 0)
            {
                return -1;
            }

            if (current < 0)
            {
                return delta >= 0 ? 0 : count - 1;
            }

            return Mathf.Clamp(current + delta, 0, count - 1);
        }

        public static int IndexOfMap(IList<string> mapNames, string mapName)
        {
            if (mapNames == null || string.IsNullOrEmpty(mapName))
            {
                return -1;
            }

            for (var i = 0; i < mapNames.Count; i++)
            {
                if (string.Equals(mapNames[i], mapName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>이 Sorting Layer가 '배경' 묶음인지. 아니면 '지형·발판' 묶음이다.</summary>
        public static bool IsBackground(string sortingLayerName, IList<string> backgroundSortingLayers)
        {
            if (backgroundSortingLayers == null || sortingLayerName == null)
            {
                return false;
            }

            for (var i = 0; i < backgroundSortingLayers.Count; i++)
            {
                if (string.Equals(backgroundSortingLayers[i], sortingLayerName, System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 연결 보기: 각 맵을 순서대로 가로로 이어 붙이기 위한 이동량.
        /// 맵 사이는 gap만큼 띄우고, 세로는 첫 맵의 중심 높이에 맞춘다.
        /// </summary>
        public static Vector2[] StripShifts(IList<Rect> mapBounds, float gap)
        {
            var count = mapBounds == null ? 0 : mapBounds.Count;
            var shifts = new Vector2[count];
            if (count == 0)
            {
                return shifts;
            }

            var cursor = mapBounds[0].xMin;
            var centerY = mapBounds[0].center.y;
            for (var i = 0; i < count; i++)
            {
                shifts[i] = new Vector2(cursor - mapBounds[i].xMin, centerY - mapBounds[i].center.y);
                cursor += mapBounds[i].width + Mathf.Max(0f, gap);
            }

            return shifts;
        }

        public static Rect Shifted(Rect rect, Vector2 shift)
        {
            return new Rect(rect.position + shift, rect.size);
        }

        /// <summary>세로 높이(유닛)가 주어진 16:9 화면 사각형.</summary>
        public static Rect ScreenRect(Vector2 center, float height)
        {
            var size = new Vector2(height * ScreenAspect, height);
            return new Rect(center - size * 0.5f, size);
        }

        /// <summary>화면 사각형이 가로 범위를 벗어나지 않게 중심 X를 고정한다. 범위가 화면보다 좁으면 범위 중앙.</summary>
        public static float ClampScreenCenterX(float centerX, float halfWidth, Vector2 horizontalBounds)
        {
            var min = Mathf.Min(horizontalBounds.x, horizontalBounds.y);
            var max = Mathf.Max(horizontalBounds.x, horizontalBounds.y);
            if (max - min <= halfWidth * 2f)
            {
                return (min + max) * 0.5f;
            }

            return Mathf.Clamp(centerX, min + halfWidth, max - halfWidth);
        }

        /// <summary>원근 카메라가 distance만큼 떨어진 평면에서 보는 세로 높이.</summary>
        public static float PerspectiveViewHeight(float distance, float fieldOfViewDegrees)
        {
            return 2f * Mathf.Abs(distance) * Mathf.Tan(fieldOfViewDegrees * 0.5f * Mathf.Deg2Rad);
        }

        /// <summary>단계별 PNG 파일 이름. 예: 01_#1_Forest.png</summary>
        public static string PngFileName(int index, string mapName)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder();
            foreach (var character in mapName ?? string.Empty)
            {
                builder.Append(System.Array.IndexOf(invalid, character) >= 0 ? '_' : character);
            }

            if (builder.Length == 0)
            {
                builder.Append("Map");
            }

            return (index + 1).ToString("00", CultureInfo.InvariantCulture) + "_" + builder + ".png";
        }
    }
}
