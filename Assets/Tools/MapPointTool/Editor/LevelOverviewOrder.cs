using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BehindTheGear.Tools.MapPoints
{
    /// <summary>개요 화면에 그릴 포탈 연결 1개. 값은 참조 씬의 좌표(게임 코드에 적힌 숫자 그대로)로 적는다.</summary>
    [Serializable]
    public sealed class LevelOverviewPortal
    {
        public string label = "Portal";

        [Tooltip("포탈 영역의 왼쪽·오른쪽 X (참조 씬 좌표)")]
        public Vector2 horizontalRange;

        [Tooltip("이 포탈로 넘어가는 맵 이름 (예: #2_Garbage)")]
        public string destinationMap;
    }

    /// <summary>순서에 들어가는 맵 1개와, 프리팹에 들어 있지 않아 따로 적어 두는 개요용 값.</summary>
    [Serializable]
    public sealed class LevelOverviewEntry
    {
        [Tooltip("맵 프리팹 파일 이름 (확장자 제외)")]
        public string mapName;

        [Tooltip("이 맵이 실제로 놓여 있는 씬. 충돌 영역과 포탈을 여기서 읽는다(읽기 전용).")]
        public SceneAsset referenceScene;

        [Tooltip("켜면 아래 카메라 가로 범위를 개요 화면에 그린다.")]
        public bool hasCameraBounds;

        [Tooltip("카메라·플레이어 가로 범위의 왼쪽·오른쪽 X (참조 씬 좌표). 게임에서는 실행 중에 정해지는 값이라 여기에 따로 적는다.")]
        public Vector2 cameraHorizontalBounds;

        public List<LevelOverviewPortal> portals = new List<LevelOverviewPortal>();
    }

    /// <summary>
    /// 레벨 개요 모드의 에디터 전용 데이터: 단계(맵) 순서, 배경/지형 구분 기준, 맵별 개요 값.
    /// 에셋이 없으면 툴이 처음 쓸 때 이 스크립트 옆에 기본값으로 만든다.
    /// </summary>
    public sealed class LevelOverviewOrder : ScriptableObject
    {
        public const string AssetFileName = "LevelOverviewOrder.asset";
        public const float FallbackScreenHeight = 9.6f;

        public static readonly string[] DefaultMapNames = { "#1_Forest", "#2_Garbage", "#3_Market", "#5_Neighborhood" };
        public static readonly string[] DefaultBackgroundSortingLayers = { "BackGround", "Far" };

        [Tooltip("단계 순서. ◀ ▶ / PageUp · PageDown 으로 이 순서대로 넘긴다.")]
        public List<LevelOverviewEntry> maps = new List<LevelOverviewEntry>();

        [Tooltip("'배경' 레이어로 볼 Sorting Layer 이름. 여기에 없는 Sorting Layer는 모두 '지형·발판'으로 본다.")]
        public List<string> backgroundSortingLayers = new List<string>(DefaultBackgroundSortingLayers);

        [Tooltip("16:9 화면 사각형의 세로 높이(유닛). 0이면 참조 씬의 Main Camera에서 계산한다.")]
        public float screenHeightOverride;

        [Tooltip("포탈 영역의 아래·위 Y (참조 씬 좌표). ScenePortal2D.SetArea의 기본값과 같다.")]
        public float portalBottom = -4.5f;
        public float portalTop = 1.5f;

        public List<string> MapNames()
        {
            var names = new List<string>();
            foreach (var entry in maps)
            {
                if (entry != null && !string.IsNullOrEmpty(entry.mapName))
                {
                    names.Add(entry.mapName);
                }
            }

            return names;
        }

        public LevelOverviewEntry Find(string mapName)
        {
            foreach (var entry in maps)
            {
                if (entry != null && string.Equals(entry.mapName, mapName, StringComparison.OrdinalIgnoreCase))
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>
        /// 기본 순서와, 현재 게임 코드(StorySceneFlow)에 적혀 있는 범위 값을 채운다.
        /// 포탈의 목적지는 단계 순서를 따른 추정값이므로 에셋에서 확인·수정한다.
        /// </summary>
        public void ResetToDefaults()
        {
            var forestScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Main/Forest.unity");
            var marketScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Main/Market.unity");

            backgroundSortingLayers = new List<string>(DefaultBackgroundSortingLayers);
            maps = new List<LevelOverviewEntry>
            {
                new LevelOverviewEntry
                {
                    mapName = DefaultMapNames[0],
                    referenceScene = forestScene,
                    hasCameraBounds = true,
                    cameraHorizontalBounds = new Vector2(-26.18f, 26.18f),
                    portals = { new LevelOverviewPortal { label = "출구", horizontalRange = new Vector2(-26.5f, -20.5f), destinationMap = DefaultMapNames[1] } },
                },
                new LevelOverviewEntry
                {
                    mapName = DefaultMapNames[1],
                    referenceScene = marketScene,
                    hasCameraBounds = true,
                    cameraHorizontalBounds = new Vector2(-8f, 26.18f),
                    portals = { new LevelOverviewPortal { label = "출구", horizontalRange = new Vector2(-8f, -2f), destinationMap = DefaultMapNames[2] } },
                },
                new LevelOverviewEntry
                {
                    mapName = DefaultMapNames[2],
                    referenceScene = marketScene,
                    hasCameraBounds = true,
                    cameraHorizontalBounds = new Vector2(44.92f, 97.28f),
                    portals = { new LevelOverviewPortal { label = "출구", horizontalRange = new Vector2(91f, 97.6f), destinationMap = DefaultMapNames[3] } },
                },
                new LevelOverviewEntry
                {
                    // 이 맵의 범위는 게임이 실행 중에 그림 폭으로 계산하므로 기본값을 두지 않는다.
                    mapName = DefaultMapNames[3],
                    referenceScene = marketScene,
                    hasCameraBounds = false,
                },
            };
        }

        /// <summary>프로젝트에 있는 순서 에셋을 찾고, 없으면 이 스크립트 옆에 기본값으로 만든다.</summary>
        public static LevelOverviewOrder LoadOrCreate()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(LevelOverviewOrder)))
            {
                var found = AssetDatabase.LoadAssetAtPath<LevelOverviewOrder>(AssetDatabase.GUIDToAssetPath(guid));
                if (found != null)
                {
                    return found;
                }
            }

            var order = CreateInstance<LevelOverviewOrder>();
            order.ResetToDefaults();

            var scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(order));
            var folder = string.IsNullOrEmpty(scriptPath) ? null : (Path.GetDirectoryName(scriptPath) ?? string.Empty).Replace('\\', '/');
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder))
            {
                // 저장할 위치를 찾지 못하면 메모리에만 둔다(이번 세션 동안 기본값으로 동작).
                order.hideFlags = HideFlags.DontSave;
                return order;
            }

            AssetDatabase.CreateAsset(order, folder + "/" + AssetFileName);
            AssetDatabase.SaveAssets();
            return order;
        }
    }
}
