using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace BehindTheGear.Tools.MapPoints
{
    /// <summary>
    /// 레벨 개요 모드: 단계 넘기기, 레이어 토글, 연결 보기, 리뷰 메모 핀, 단계별 PNG.
    /// 기존 포인트 편집 흐름은 MapPointEditorWindow.cs에 그대로 있고, 이 파일은 개요 모드에서만 동작한다.
    /// </summary>
    public sealed partial class MapPointEditorWindow
    {
        const string PrefPngFolder = "BehindTheGear.MapPointTool.PngFolder";
        const string ReviewNotesFolderName = "ReviewNotes";
        const string PinTextControlName = "MapPointTool.PinText";
        const float StripGap = 6f;
        const float PinRadius = 9f;
        const int PngSettleTicks = 4;
        const int PngStallLimit = 600;

        static readonly Color SolidColliderColor = new Color(0.35f, 0.95f, 0.45f, 0.95f);
        static readonly Color TriggerColliderColor = new Color(1f, 0.85f, 0.25f, 0.9f);
        static readonly Color CameraColor = new Color(1f, 0.45f, 0.85f, 0.95f);
        static readonly Color ScreenRectColor = new Color(1f, 1f, 1f, 0.9f);
        static readonly Color PortalColor = new Color(0.36f, 0.75f, 1f, 1f);
        static readonly Color PinColor = new Color(1f, 0.82f, 0.2f);

        // ── 직렬화 상태 ─────────────────────────────────────────────────────
        [SerializeField] bool _overviewMode;
        [SerializeField] int _layerMask = MapOverviewMath.AllLayersMask;
        [SerializeField] bool _stripView;
        [SerializeField] int _stripIndex;
        [SerializeField] bool _pinTool = true;
        [SerializeField] bool _showPins = true;
        [SerializeField] string _selectedPinId;

        // ── 런타임 캐시 ─────────────────────────────────────────────────────
        LevelOverviewOrder _order;
        readonly Dictionary<string, MapSceneSnapshot> _snapshots = new Dictionary<string, MapSceneSnapshot>();
        readonly Dictionary<string, MapOverviewData> _overviewData = new Dictionary<string, MapOverviewData>();
        List<MapOverviewData> _strip;
        Vector2[] _stripShifts;
        bool _pinMoved;
        bool _focusPinText;
        Rect _canvasScreenRect;
        int _paintSerial;
        bool _capturing;
        PngJob _pngJob;
        GUIStyle _tagStyle;

        sealed class PngJob
        {
            public readonly List<MapPreviewModel> models = new List<MapPreviewModel>();
            public readonly List<string> written = new List<string>();
            public string folder;
            public int index = -1;
            public int wait;
            public int stall;
            public int paintSerial;
            public MapPreviewModel savedModel;
            public Vector2 savedCenter;
            public float savedZoom;
            public bool savedStrip;
        }

        LevelOverviewOrder Order
        {
            get
            {
                if (_order == null)
                {
                    _order = LevelOverviewOrder.LoadOrCreate();
                }

                return _order;
            }
        }

        bool LayerOn(MapOverviewLayer layer)
        {
            return MapOverviewMath.IsLayerOn(_layerMask, layer);
        }

        // 순서 에셋을 Inspector에서 고치고 돌아오면 바로 반영되게 한다(씬 스냅숏은 파일이 바뀐 경우에만 다시 읽음).
        void OnFocus()
        {
            InvalidateOverview();
        }

        void InvalidateOverview()
        {
            _overviewData.Clear();
            _strip = null;
            _stripShifts = null;
        }

        // ════════════════════════════════════════════════════════════════════
        // 모드 · 단계 이동
        // ════════════════════════════════════════════════════════════════════

        void SetOverviewMode(bool on)
        {
            if (_overviewMode == on)
            {
                return;
            }

            _overviewMode = on;
            if (on)
            {
                // 개요 모드에서는 포인트를 찍지 않는다(좌클릭은 리뷰 메모 핀 전용).
                _tool = SelectTool;
            }
            else if (_stripView)
            {
                _stripView = false;
                _needsFrame = true;
            }

            Repaint();
        }

        void ToggleStripView()
        {
            if (!_overviewMode)
            {
                SetOverviewMode(true);
            }

            _stripView = !_stripView;
            _strip = null;
            _needsFrame = true;
            if (_stripView)
            {
                _stripIndex = Mathf.Max(0, MapOverviewMath.IndexOfMap(Order.MapNames(), _model != null ? _model.baseName : null));
            }

            Repaint();
        }

        string ResolveMapPath(string mapName)
        {
            foreach (var path in _mapList)
            {
                if (string.Equals(Path.GetFileNameWithoutExtension(path), mapName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return path;
                }
            }

            // 현재 목록 폴더 밖에 있는 맵도 순서에 넣을 수 있게 프로젝트 전체에서 한 번 더 찾는다.
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.Equals(Path.GetFileNameWithoutExtension(path), mapName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return path;
                }
            }

            return null;
        }

        void StepMap(int delta)
        {
            var names = Order.MapNames();
            if (names.Count == 0)
            {
                ShowNotification(new GUIContent("단계 순서가 비어 있습니다"), 1.5f);
                return;
            }

            if (_overviewMode && _stripView)
            {
                EnsureStrip();
                if (_strip.Count == 0)
                {
                    return;
                }

                _stripIndex = MapOverviewMath.StepIndex(Mathf.Clamp(_stripIndex, 0, _strip.Count - 1), _strip.Count, delta);
                FocusStripMap(_stripIndex);
                return;
            }

            var current = MapOverviewMath.IndexOfMap(names, _model != null ? _model.baseName : null);
            var next = MapOverviewMath.StepIndex(current, names.Count, delta);
            if (next == current)
            {
                ShowNotification(new GUIContent(delta > 0 ? "마지막 단계입니다" : "첫 단계입니다"), 1f);
                return;
            }

            OpenMapByName(names[next]);
        }

        void OpenMapByName(string mapName)
        {
            var path = ResolveMapPath(mapName);
            if (path == null)
            {
                ShowNotification(new GUIContent("'" + mapName + "' 프리팹을 찾지 못했습니다"), 2f);
                return;
            }

            // 내보내지 않은 포인트가 있으면 기존 확인 창이 그대로 뜬다.
            OpenMap(path);
        }

        // ════════════════════════════════════════════════════════════════════
        // 단축키
        // ════════════════════════════════════════════════════════════════════

        /// <summary>개요 모드 단축키를 먼저 처리한다. true면 기존 단축키 처리를 건너뛴다.</summary>
        bool HandleOverviewShortcuts(Event e)
        {
            var control = e.control || e.command;

            if (!control && !e.alt && (e.keyCode == KeyCode.PageDown || e.keyCode == KeyCode.PageUp))
            {
                StepMap(e.keyCode == KeyCode.PageDown ? 1 : -1);
                return UseKey(e);
            }

            if (!control && !e.alt && e.shift && e.keyCode == KeyCode.F)
            {
                ToggleStripView();
                return UseKey(e);
            }

            if (!_overviewMode)
            {
                return false;
            }

            if (MapOverviewMath.TryGetLayerShortcut(e.keyCode, e.alt, control, e.shift, out var layer))
            {
                _layerMask = MapOverviewMath.ToggleLayer(_layerMask, layer);
                return UseKey(e);
            }

            if (control)
            {
                // Ctrl+D(포인트 복제)는 개요 모드에서 막고, Ctrl+Z/Y는 Unity에 그대로 넘긴다.
                return e.keyCode == KeyCode.D && UseKey(e);
            }

            switch (e.keyCode)
            {
                case KeyCode.Q:
                    _pinTool = false;
                    return UseKey(e);
                case KeyCode.Escape:
                    _pinTool = false;
                    _selectedPinId = null;
                    return UseKey(e);
                case KeyCode.Delete:
                case KeyCode.Backspace:
                    DeleteSelectedPin();
                    return UseKey(e);
                case KeyCode.F:
                    if (_stripView)
                    {
                        FrameOverview();
                        return UseKey(e);
                    }

                    return false;
            }

            // 포인트 종류 키(1~4)는 개요 모드에서 동작하지 않게 막는다.
            foreach (var type in MapPointTypeInfo.All)
            {
                if (e.keyCode == MapPointTypeInfo.Shortcut(type) || e.keyCode == KeyCode.Keypad1 + (int)type)
                {
                    return UseKey(e);
                }
            }

            return false;
        }

        bool UseKey(Event e)
        {
            e.Use();
            Repaint();
            return true;
        }

        // ════════════════════════════════════════════════════════════════════
        // 데이터
        // ════════════════════════════════════════════════════════════════════

        MapSceneSnapshot GetSnapshot(SceneAsset scene)
        {
            if (scene == null)
            {
                return null;
            }

            var path = AssetDatabase.GetAssetPath(scene);
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            var stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0L;
            if (_snapshots.TryGetValue(path, out var cached) && cached.stamp == stamp)
            {
                return cached;
            }

            var snapshot = MapSceneSnapshot.Load(path);
            snapshot.stamp = stamp;
            _snapshots[path] = snapshot;
            return snapshot;
        }

        MapOverviewData GetData(MapPreviewModel model)
        {
            if (model == null)
            {
                return null;
            }

            if (_overviewData.TryGetValue(model.assetPath, out var cached) && cached.model == model)
            {
                return cached;
            }

            var order = Order;
            var entry = order.Find(model.baseName);
            var data = MapOverviewData.Build(
                model,
                entry,
                entry != null ? GetSnapshot(entry.referenceScene) : null,
                order.portalBottom,
                order.portalTop,
                order.screenHeightOverride);

            LoadNotes(data);
            LoadExportedPoints(data);
            _overviewData[model.assetPath] = data;
            return data;
        }

        /// <summary>…/MapPointTool/ReviewNotes — 이 창 스크립트가 있는 Editor 폴더의 상위를 툴 루트로 본다.</summary>
        string ReviewNotesFolder()
        {
            var scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            var editorFolder = string.IsNullOrEmpty(scriptPath) ? null : Path.GetDirectoryName(scriptPath);
            var root = string.IsNullOrEmpty(editorFolder) ? null : Path.GetDirectoryName(editorFolder);
            if (string.IsNullOrEmpty(root))
            {
                root = "Assets/Tools/MapPointTool";
            }

            return root.Replace('\\', '/') + "/" + ReviewNotesFolderName;
        }

        void LoadNotes(MapOverviewData data)
        {
            data.notesPath = MapReviewNoteStore.GetPath(ReviewNotesFolder(), data.model.baseName);
            if (!MapReviewNoteStore.TryLoad(data.notesPath, data.model.baseName, out data.notes, out data.notesError))
            {
                // 읽지 못한 파일은 덮어쓰지 않도록, 이 맵의 메모 편집을 막는다.
                data.notes = new MapReviewNoteFile { mapName = data.model.baseName };
            }
        }

        bool SaveNotes(MapOverviewData data)
        {
            if (data == null || data.notesError != null)
            {
                return false;
            }

            if (MapReviewNoteStore.TrySave(data.notesPath, data.notes, out var error))
            {
                return true;
            }

            SetStatus(error, MessageType.Error);
            ShowNotification(new GUIContent("메모 저장 실패"), 2f);
            return false;
        }

        void LoadExportedPoints(MapOverviewData data)
        {
            var versions = MapPointExporter.FindExistingVersions(data.model.folder, data.model.baseName);
            if (versions.Count == 0)
            {
                return;
            }

            var latest = versions[versions.Count - 1];
            if (MapPointExporter.TryLoadPoints(latest.assetPath, data.model.origin, out var points, out _))
            {
                data.exportedPoints = points;
                data.exportedVersion = latest.version;
            }
        }

        /// <summary>현재 편집 중인 맵은 편집 중인 포인트를, 그 밖에는 마지막으로 내보낸 버전의 포인트를 보여 준다.</summary>
        List<MapPointData> OverviewPoints(MapOverviewData data)
        {
            return data.model.assetPath == _mapPath && _points.Count > 0 ? _points : data.exportedPoints;
        }

        // ════════════════════════════════════════════════════════════════════
        // 연결 보기
        // ════════════════════════════════════════════════════════════════════

        void EnsureStrip()
        {
            if (_strip != null)
            {
                return;
            }

            _strip = new List<MapOverviewData>();
            var bounds = new List<Rect>();
            foreach (var name in Order.MapNames())
            {
                var path = ResolveMapPath(name);
                if (path == null)
                {
                    continue;
                }

                var model = _model != null && _model.assetPath == path ? _model : MapPreviewModel.Load(path, out _);
                if (model == null)
                {
                    continue;
                }

                _strip.Add(GetData(model));
                bounds.Add(model.worldBounds);
            }

            _stripShifts = MapOverviewMath.StripShifts(bounds, StripGap);
        }

        void FrameRect(Rect bounds)
        {
            var size = _canvasSize.x > 1f ? _canvasSize : new Vector2(position.width - LeftWidth - RightWidth, position.height - ToolbarHeight - StatusHeight);
            var zoomX = size.x / Mathf.Max(0.01f, bounds.width);
            var zoomY = size.y / Mathf.Max(0.01f, bounds.height);
            _zoom = Mathf.Clamp(Mathf.Min(zoomX, zoomY) * 0.9f, MinZoom, MaxZoom);
            _viewCenter = bounds.center;
            Repaint();
        }

        /// <summary>개요 모드의 '전체 보기'. 연결 보기면 모든 맵, 아니면 현재 맵과 표시 중인 포인트.</summary>
        void FrameOverview()
        {
            if (_stripView)
            {
                EnsureStrip();
                if (_strip.Count == 0)
                {
                    return;
                }

                var all = MapOverviewMath.Shifted(_strip[0].model.worldBounds, _stripShifts[0]);
                for (var i = 1; i < _strip.Count; i++)
                {
                    var next = MapOverviewMath.Shifted(_strip[i].model.worldBounds, _stripShifts[i]);
                    all = Rect.MinMaxRect(
                        Mathf.Min(all.xMin, next.xMin), Mathf.Min(all.yMin, next.yMin),
                        Mathf.Max(all.xMax, next.xMax), Mathf.Max(all.yMax, next.yMax));
                }

                FrameRect(all);
                return;
            }

            if (_model == null)
            {
                return;
            }

            var bounds = _model.worldBounds;
            foreach (var point in OverviewPoints(GetData(_model)))
            {
                var world = (Vector2)_model.origin + point.offset;
                bounds = Rect.MinMaxRect(
                    Mathf.Min(bounds.xMin, world.x), Mathf.Min(bounds.yMin, world.y),
                    Mathf.Max(bounds.xMax, world.x), Mathf.Max(bounds.yMax, world.y));
            }

            FrameRect(bounds);
        }

        void FocusStripMap(int index)
        {
            EnsureStrip();
            if (index < 0 || index >= _strip.Count)
            {
                return;
            }

            FrameRect(MapOverviewMath.Shifted(_strip[index].model.worldBounds, _stripShifts[index]));
        }

        // ════════════════════════════════════════════════════════════════════
        // 툴바 · 상태줄
        // ════════════════════════════════════════════════════════════════════

        void DrawModeToggle()
        {
            var mode = GUILayout.Toolbar(
                _overviewMode ? 1 : 0,
                new[]
                {
                    new GUIContent("포인트 편집", "스폰·포탈 위치를 찍고 내보내는 기존 모드"),
                    new GUIContent("레벨 개요", "맵을 단계 순서대로 넘겨 보며 검토하는 모드"),
                },
                EditorStyles.toolbarButton,
                GUILayout.Width(150f));
            SetOverviewMode(mode == 1);
            GUILayout.Space(6f);
        }

        void DrawOverviewToolbar()
        {
            var names = Order.MapNames();
            var index = _stripView
                ? Mathf.Clamp(_stripIndex, 0, Mathf.Max(0, names.Count - 1))
                : MapOverviewMath.IndexOfMap(names, _model != null ? _model.baseName : null);
            var label = names.Count == 0
                ? "순서 없음"
                : index < 0 ? "순서 밖 · 총 " + names.Count + "단계" : (index + 1) + " / " + names.Count + "  " + names[index];

            if (GUILayout.Button(new GUIContent("◀", "이전 단계 (PageUp)"), EditorStyles.toolbarButton, GUILayout.Width(24f)))
            {
                StepMap(-1);
            }

            GUILayout.Label(label, EditorStyles.miniLabel, GUILayout.MinWidth(96f));
            if (GUILayout.Button(new GUIContent("▶", "다음 단계 (PageDown)"), EditorStyles.toolbarButton, GUILayout.Width(24f)))
            {
                StepMap(1);
            }

            GUILayout.Space(6f);
            var strip = GUILayout.Toggle(_stripView, new GUIContent("이어 보기", "Shift+F — 순서대로 맵을 가로로 이어 보기"), EditorStyles.toolbarButton);
            if (strip != _stripView)
            {
                ToggleStripView();
            }

            using (new EditorGUI.DisabledScope(_stripView))
            {
                _pinTool = GUILayout.Toggle(_pinTool, new GUIContent("핀 찍기", "빈 곳을 클릭하면 리뷰 메모 핀을 추가 (Q: 끄기)"), EditorStyles.toolbarButton);
            }
        }

        string OverviewStatusText()
        {
            if (_stripView)
            {
                return "연결 보기(읽기 전용)   ◀ ▶ / PageUp·PageDown: 단계 이동   F: 전체 보기   Shift+F: 한 맵 보기로   Alt+1~6: 레이어";
            }

            if (_model != null && _mouseInCanvas)
            {
                var offset = ScreenToOffset(_mouseScreen);
                var world = MapPointMath.ToWorld(_model.origin, offset, 0f);
                return string.Format("편차 Δ({0:0.###}, {1:0.###})   →   좌표 ({2:0.###}, {3:0.###})      줌 {4:0}px/unit",
                    offset.x, offset.y, world.x, world.y, _zoom);
            }

            return "PageUp·PageDown: 단계 이동   Alt+1~6: 레이어   Shift+F: 이어 보기   좌클릭: 메모 핀   Del: 핀 삭제";
        }

        // ════════════════════════════════════════════════════════════════════
        // 캔버스 그리기
        // ════════════════════════════════════════════════════════════════════

        /// <summary>한 맵 보기의 개요 화면(GUI.BeginClip 안, Repaint에서만 호출).</summary>
        void DrawOverviewSingle(Rect local)
        {
            _canvasScreenRect = GUIUtility.GUIToScreenRect(local);
            _paintSerial++;

            if (_showGrid)
            {
                DrawGrid(local);
            }

            DrawOverviewMap(local, GetData(_model), Vector2.zero);
            DrawOriginAndBounds();
            DrawOverviewLegend(local);
        }

        void DrawStripCanvas(Rect rect)
        {
            GUI.BeginClip(rect);
            var local = new Rect(0f, 0f, rect.width, rect.height);
            _canvasSize = local.size;
            EnsureStrip();

            if (_needsFrame && _canvasSize.x > 1f)
            {
                _needsFrame = false;
                FrameOverview();
            }

            HandleCanvasInput(local);

            if (Event.current.type == EventType.Repaint)
            {
                if (_strip.Count == 0)
                {
                    GUI.Label(local, "순서 에셋에 있는 맵 프리팹을 찾지 못했습니다.", _hintStyle);
                }

                for (var i = 0; i < _strip.Count; i++)
                {
                    DrawOverviewMap(local, _strip[i], _stripShifts[i]);

                    var bounds = MapOverviewMath.Shifted(_strip[i].model.worldBounds, _stripShifts[i]);
                    var current = i == Mathf.Clamp(_stripIndex, 0, _strip.Count - 1);
                    DrawRectOutline(WorldRectToScreen(bounds), current ? Accent : new Color(1f, 1f, 1f, 0.22f));
                    DrawTag(WorldToScreen(new Vector2(bounds.center.x, bounds.yMax)) + new Vector2(0f, -20f),
                        (i + 1) + ". " + _strip[i].model.baseName, new Color(0f, 0f, 0f, 0.7f));
                }

                DrawOverviewLegend(local);
            }

            GUI.EndClip();
        }

        void DrawOverviewMap(Rect local, MapOverviewData data, Vector2 shift)
        {
            var background = LayerOn(MapOverviewLayer.Background);
            var terrain = LayerOn(MapOverviewLayer.Terrain);
            var backgroundLayers = Order.backgroundSortingLayers;
            DrawModelSprites(data.model, local, shift, item =>
                (MapOverviewMath.IsBackground(item.sortingLayerName, backgroundLayers) ? background : terrain) ? 1f : 0f);

            if (LayerOn(MapOverviewLayer.Collision))
            {
                foreach (var outline in data.colliders)
                {
                    var color = outline.isTrigger ? TriggerColliderColor : SolidColliderColor;
                    if (!outline.active)
                    {
                        color.a *= 0.35f;
                    }

                    DrawOutline(local, outline, shift, color);
                }
            }

            if (LayerOn(MapOverviewLayer.Camera))
            {
                DrawCameraLayer(data, shift);
            }

            if (LayerOn(MapOverviewLayer.PortalLinks))
            {
                DrawPortalLayer(data, shift);
            }

            if (LayerOn(MapOverviewLayer.Points))
            {
                foreach (var point in OverviewPoints(data))
                {
                    var screen = WorldToScreen((Vector2)data.model.origin + point.offset + shift);
                    DrawMarker(screen, point.type, false, 1f);
                    if (_showLabels)
                    {
                        DrawTag(screen + new Vector2(0f, PointRadius + 4f), point.name, new Color(0f, 0f, 0f, 0.6f));
                    }
                }
            }

            if (_showPins)
            {
                DrawPins(data, shift);
            }
        }

        void DrawOutline(Rect local, MapColliderOutline outline, Vector2 shift, Color color)
        {
            var points = outline.points;
            var count = outline.closed ? points.Length : points.Length - 1;
            var visible = Rect.MinMaxRect(-20f, -20f, local.width + 20f, local.height + 20f);
            for (var i = 0; i < count; i++)
            {
                var a = WorldToScreen(points[i] + shift);
                var b = WorldToScreen(points[(i + 1) % points.Length] + shift);
                if (Mathf.Max(a.x, b.x) < visible.xMin || Mathf.Min(a.x, b.x) > visible.xMax ||
                    Mathf.Max(a.y, b.y) < visible.yMin || Mathf.Min(a.y, b.y) > visible.yMax)
                {
                    continue;
                }

                DrawLine(a, b, color, 2f);
            }
        }

        void DrawCameraLayer(MapOverviewData data, Vector2 shift)
        {
            var bounds = data.model.worldBounds;
            var left = bounds.xMin;
            var right = bounds.xMax;

            if (data.hasCameraBounds)
            {
                left = data.cameraBounds.x;
                right = data.cameraBounds.y;
                var top = WorldToScreen(new Vector2(left, bounds.yMax) + shift);
                var bottom = WorldToScreen(new Vector2(right, bounds.yMin) + shift);
                EditorGUI.DrawRect(new Rect(top.x - 1f, top.y, 2f, bottom.y - top.y), CameraColor);
                EditorGUI.DrawRect(new Rect(bottom.x - 1f, top.y, 2f, bottom.y - top.y), CameraColor);
                EditorGUI.DrawRect(new Rect(top.x, top.y, bottom.x - top.x, bottom.y - top.y), new Color(CameraColor.r, CameraColor.g, CameraColor.b, 0.05f));
                DrawTag(new Vector2((top.x + bottom.x) * 0.5f, top.y + 4f),
                    string.Format("카메라 범위  {0:0.##} ~ {1:0.##} (씬 좌표)", left - data.sceneToTool.x, right - data.sceneToTool.x),
                    new Color(CameraColor.r * 0.4f, CameraColor.g * 0.4f, CameraColor.b * 0.4f, 0.85f));
            }

            // 16:9 화면 사각형: 한 맵 보기에서는 마우스를 따라다니고, 그 밖에는 범위의 왼쪽 끝에 둔다.
            var height = data.viewHeight;
            var halfWidth = height * MapOverviewMath.ScreenAspect * 0.5f;
            var center = new Vector2(left + halfWidth, bounds.center.y);
            if (!_stripView && !_capturing && _mouseInCanvas)
            {
                center = ScreenToWorld(_mouseScreen);
            }

            center.x = MapOverviewMath.ClampScreenCenterX(center.x, halfWidth, new Vector2(left, right));
            var screen = WorldRectToScreen(MapOverviewMath.Shifted(MapOverviewMath.ScreenRect(center, height), shift));
            DrawRectOutline(screen, ScreenRectColor);
            DrawRectOutline(new Rect(screen.x + 1f, screen.y + 1f, screen.width - 2f, screen.height - 2f), new Color(0f, 0f, 0f, 0.5f));
            DrawTag(new Vector2(screen.center.x, screen.yMax - 18f),
                string.Format("16:9 화면  {0:0.##} × {1:0.##} unit", height * MapOverviewMath.ScreenAspect, height), new Color(0f, 0f, 0f, 0.7f));
        }

        void DrawPortalLayer(MapOverviewData data, Vector2 shift)
        {
            foreach (var portal in data.scenePortals)
            {
                var color = PortalColor;
                if (!portal.active)
                {
                    color.a = 0.45f;
                }

                var screen = WorldRectToScreen(MapOverviewMath.Shifted(portal.area, shift));
                DrawRectOutline(screen, color);
                DrawTag(new Vector2(screen.center.x, screen.yMax + 2f),
                    "씬 포탈 → " + (string.IsNullOrEmpty(portal.destinationScene) ? "(목적지 없음)" : portal.destinationScene + " / " + portal.destinationSpawn),
                    new Color(0.05f, 0.15f, 0.3f, 0.85f));
            }

            foreach (var link in data.portalLinks)
            {
                var world = MapOverviewMath.Shifted(link.area, shift);
                var screen = WorldRectToScreen(world);
                EditorGUI.DrawRect(screen, new Color(PortalColor.r, PortalColor.g, PortalColor.b, 0.16f));
                DrawRectOutline(screen, PortalColor);
                DrawRectOutline(new Rect(screen.x + 1f, screen.y + 1f, screen.width - 2f, screen.height - 2f), PortalColor);
                DrawTag(new Vector2(screen.center.x, screen.y - 18f),
                    (string.IsNullOrEmpty(link.label) ? "포탈" : link.label) + " → " + (string.IsNullOrEmpty(link.destinationMap) ? "?" : link.destinationMap),
                    new Color(0.05f, 0.2f, 0.4f, 0.9f));

                if (_stripView && _strip != null)
                {
                    DrawPortalLinkLine(world, link.destinationMap);
                }
            }
        }

        /// <summary>연결 보기에서 포탈과 목적지 맵을 선으로 잇는다.</summary>
        void DrawPortalLinkLine(Rect portalWorld, string destinationMap)
        {
            for (var i = 0; i < _strip.Count; i++)
            {
                if (!string.Equals(_strip[i].model.baseName, destinationMap, System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var target = MapOverviewMath.Shifted(_strip[i].model.worldBounds, _stripShifts[i]);
                var targetX = target.center.x > portalWorld.center.x ? target.xMin : target.xMax;
                var from = WorldToScreen(portalWorld.center);
                var to = WorldToScreen(new Vector2(targetX, portalWorld.center.y));
                DrawLine(from, to, PortalColor, 2f);

                var direction = (to - from).normalized;
                var side = new Vector2(-direction.y, direction.x);
                DrawLine(to, to - direction * 10f + side * 5f, PortalColor, 2f);
                DrawLine(to, to - direction * 10f - side * 5f, PortalColor, 2f);
                return;
            }
        }

        void DrawPins(MapOverviewData data, Vector2 shift)
        {
            var previous = GUI.color;
            for (var i = 0; i < data.notes.pins.Count; i++)
            {
                var pin = data.notes.pins[i];
                var screen = WorldToScreen((Vector2)data.model.origin + pin.offset + shift);
                var selected = !_stripView && pin.id == _selectedPinId && data.model == _model;
                var radius = PinRadius + (selected ? 2f : 0f);

                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(new Rect(screen.x - radius - 2f, screen.y - radius - 1f, (radius + 2f) * 2f, (radius + 2f) * 2f), _discTexture);
                GUI.color = PinColor;
                GUI.DrawTexture(new Rect(screen.x - radius, screen.y - radius, radius * 2f, radius * 2f), _discTexture);
                if (selected)
                {
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(screen.x - radius - 4f, screen.y - radius - 4f, (radius + 4f) * 2f, (radius + 4f) * 2f), _ringTexture);
                }

                GUI.color = Color.black;
                GUI.Label(new Rect(screen.x - radius, screen.y - radius, radius * 2f, radius * 2f), (i + 1).ToString(), _glyphStyle);
                GUI.color = previous;

                if (_showLabels && !string.IsNullOrEmpty(pin.text))
                {
                    DrawTag(screen + new Vector2(0f, radius + 4f), FirstLine(pin.text, 28), new Color(0.25f, 0.2f, 0f, 0.85f));
                }
            }

            GUI.color = previous;
        }

        void DrawOverviewLegend(Rect local)
        {
            var rect = new Rect(local.width - 190f, 10f, 180f, 14f + MapOverviewMath.LayerCount * 16f);
            EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.45f));
            var y = rect.y + 7f;
            var previous = GUI.color;
            for (var i = 0; i < MapOverviewMath.LayerCount; i++)
            {
                var layer = (MapOverviewLayer)i;
                var on = LayerOn(layer);
                GUI.color = new Color(1f, 1f, 1f, on ? 1f : 0.4f);
                GUI.Label(new Rect(rect.x + 8f, y, rect.width - 12f, 16f),
                    (on ? "■ " : "□ ") + "Alt+" + (i + 1) + "  " + MapOverviewMath.LayerName(layer), _labelStyle);
                y += 16f;
            }

            GUI.color = previous;
        }

        // ── 그리기 도우미 ────────────────────────────────────────────────────

        Rect WorldRectToScreen(Rect world)
        {
            var min = WorldToScreen(new Vector2(world.xMin, world.yMax));
            var max = WorldToScreen(new Vector2(world.xMax, world.yMin));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>회전시킨 얇은 사각형으로 선을 그린다(GUI 클립 영역을 벗어나지 않음).</summary>
        static void DrawLine(Vector2 a, Vector2 b, Color color, float width)
        {
            var delta = b - a;
            var length = delta.magnitude;
            if (length < 0.5f)
            {
                return;
            }

            var previousMatrix = GUI.matrix;
            var previousColor = GUI.color;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, a);
            GUI.color = color;
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, length, width), EditorGUIUtility.whiteTexture);
            GUI.matrix = previousMatrix;
            GUI.color = previousColor;
        }

        /// <summary>위쪽 가운데를 기준으로 배경이 깔린 작은 글자표를 그린다.</summary>
        void DrawTag(Vector2 topCenter, string text, Color background)
        {
            if (_tagStyle == null)
            {
                _tagStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, 0) };
                _tagStyle.normal.textColor = new Color(0.95f, 0.95f, 0.95f);
            }

            var content = new GUIContent(text);
            var size = _tagStyle.CalcSize(content);
            var rect = new Rect(topCenter.x - size.x * 0.5f, topCenter.y, size.x, size.y);
            EditorGUI.DrawRect(new Rect(rect.x - 4f, rect.y, rect.width + 8f, rect.height), background);
            GUI.Label(rect, content, _tagStyle);
        }

        static string FirstLine(string text, int maxLength)
        {
            var line = (text ?? string.Empty).Split('\n')[0].Trim();
            return line.Length > maxLength ? line.Substring(0, maxLength) + "…" : line;
        }

        // ════════════════════════════════════════════════════════════════════
        // 리뷰 메모 핀
        // ════════════════════════════════════════════════════════════════════

        MapReviewPin SelectedPin(MapOverviewData data)
        {
            return data == null || string.IsNullOrEmpty(_selectedPinId) ? null : data.notes.pins.FirstOrDefault(p => p.id == _selectedPinId);
        }

        MapReviewPin HitPin(MapOverviewData data, Vector2 mouse)
        {
            for (var i = data.notes.pins.Count - 1; i >= 0; i--)
            {
                var screen = WorldToScreen((Vector2)data.model.origin + data.notes.pins[i].offset);
                if ((screen - mouse).sqrMagnitude <= (PinRadius + 4f) * (PinRadius + 4f))
                {
                    return data.notes.pins[i];
                }
            }

            return null;
        }

        /// <summary>개요 모드의 좌클릭: 핀 선택·드래그, 또는 빈 곳에 새 핀.</summary>
        void BeginPinInteraction(Vector2 mouse)
        {
            _drag = DragKind.None;
            _pinMoved = false;
            if (_stripView || _model == null || _pngJob != null)
            {
                return;
            }

            var data = GetData(_model);
            var hit = _showPins ? HitPin(data, mouse) : null;
            if (hit != null)
            {
                _selectedPinId = hit.id;
                GUI.FocusControl(null);
                if (data.notesError == null)
                {
                    _drag = DragKind.Pin;
                }

                return;
            }

            if (_pinTool && data.notesError == null)
            {
                var pin = new MapReviewPin(ScreenToOffset(mouse));
                data.notes.pins.Add(pin);
                _selectedPinId = pin.id;
                _showPins = true;
                _focusPinText = true;
                _drag = DragKind.Pin;
                SaveNotes(data);
                return;
            }

            _selectedPinId = null;
            GUI.FocusControl(null);
        }

        void DragPin(Vector2 mouse)
        {
            var pin = SelectedPin(GetData(_model));
            if (pin == null)
            {
                return;
            }

            pin.offset = ScreenToOffset(mouse);
            _pinMoved = true;
        }

        void EndPinDrag()
        {
            if (_pinMoved)
            {
                _pinMoved = false;
                SaveNotes(GetData(_model));
            }
        }

        void DeleteSelectedPin()
        {
            if (_model == null || _stripView)
            {
                return;
            }

            var data = GetData(_model);
            var pin = SelectedPin(data);
            if (pin == null || data.notesError != null)
            {
                return;
            }

            data.notes.pins.Remove(pin);
            _selectedPinId = null;
            SaveNotes(data);
        }

        void ShowPinContextMenu(Vector2 mouse)
        {
            if (_stripView || _model == null)
            {
                return;
            }

            var data = GetData(_model);
            var hit = _showPins ? HitPin(data, mouse) : null;
            var menu = new GenericMenu();
            if (hit != null && data.notesError == null)
            {
                _selectedPinId = hit.id;
                menu.AddItem(new GUIContent("핀 삭제  Del"), false, DeleteSelectedPin);
            }
            else if (data.notesError == null)
            {
                var offset = ScreenToOffset(mouse);
                menu.AddItem(new GUIContent("여기에 메모 핀 추가"), false, () =>
                {
                    var pin = new MapReviewPin(offset);
                    data.notes.pins.Add(pin);
                    _selectedPinId = pin.id;
                    _showPins = true;
                    _focusPinText = true;
                    SaveNotes(data);
                });
            }

            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("맵 전체 보기  F"), false, FrameOverview);
            menu.ShowAsContext();
        }

        // ════════════════════════════════════════════════════════════════════
        // 오른쪽 패널
        // ════════════════════════════════════════════════════════════════════

        void DrawOverviewPanel()
        {
            var order = Order;
            var names = order.MapNames();
            var currentIndex = _stripView
                ? Mathf.Clamp(_stripIndex, 0, Mathf.Max(0, names.Count - 1))
                : MapOverviewMath.IndexOfMap(names, _model != null ? _model.baseName : null);

            Section("단계 순서");
            for (var i = 0; i < names.Count; i++)
            {
                var row = EditorGUILayout.GetControlRect(false, 20f);
                if (i == currentIndex)
                {
                    EditorGUI.DrawRect(row, new Color(Accent.r, Accent.g, Accent.b, 0.25f));
                }

                if (GUI.Button(row, (i + 1) + ".  " + names[i], EditorStyles.label))
                {
                    if (_stripView)
                    {
                        _stripIndex = i;
                        FocusStripMap(i);
                    }
                    else
                    {
                        OpenMapByName(names[i]);
                    }
                }
            }

            GUILayout.Label("◀ ▶ 또는 PageUp / PageDown 으로 넘깁니다.", _miniGrayStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("순서·설정 에셋 열기", "LevelOverviewOrder 에셋을 Inspector에서 편집"), EditorStyles.miniButtonLeft))
            {
                Selection.activeObject = order;
                EditorGUIUtility.PingObject(order);
            }

            if (GUILayout.Button(new GUIContent("↻ 다시 읽기", "순서 에셋·씬·메모를 다시 읽습니다"), EditorStyles.miniButtonRight, GUILayout.Width(80f)))
            {
                _snapshots.Clear();
                InvalidateOverview();
            }

            GUILayout.EndHorizontal();

            Section("레이어");
            for (var i = 0; i < MapOverviewMath.LayerCount; i++)
            {
                var layer = (MapOverviewLayer)i;
                var on = EditorGUILayout.ToggleLeft(MapOverviewMath.LayerName(layer) + "    Alt+" + (i + 1), LayerOn(layer));
                _layerMask = MapOverviewMath.SetLayer(_layerMask, layer, on);
            }

            _showPins = EditorGUILayout.ToggleLeft("리뷰 메모 핀", _showPins);
            GUILayout.Label("배경 = Sorting Layer " + string.Join(", ", order.backgroundSortingLayers) + " / 나머지는 지형·발판", _miniGrayStyle);

            if (_model != null && !_stripView)
            {
                var data = GetData(_model);
                DrawOverviewInfoSection(data);
                DrawPinSection(data);
            }

            DrawPngSection(names.Count);

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                GUILayout.Space(4f);
                EditorGUILayout.HelpBox(_statusMessage, _statusType);
            }
        }

        void DrawOverviewInfoSection(MapOverviewData data)
        {
            Section("이 맵의 개요 정보");
            GUILayout.Label(data.model.baseName, _rowNameStyle);
            var scene = data.entry != null ? data.entry.referenceScene : null;
            EditorGUILayout.LabelField("참조 씬", scene != null ? scene.name : "없음");
            EditorGUILayout.LabelField("충돌 영역", data.colliders.Count + "개");
            EditorGUILayout.LabelField("포탈", "씬 " + data.scenePortals.Count + "개 · 설정 " + data.portalLinks.Count + "개");
            EditorGUILayout.LabelField("화면 높이", data.viewHeight.ToString("0.##") + " unit");

            var points = OverviewPoints(data);
            EditorGUILayout.LabelField("포인트", points == _points && _points.Count > 0
                ? "편집 중 " + _points.Count + "개"
                : data.exportedVersion > 0 ? "v" + data.exportedVersion + " · " + points.Count + "개" : "내보낸 버전 없음");

            foreach (var warning in data.warnings)
            {
                EditorGUILayout.HelpBox(warning, MessageType.Info);
            }

            GUILayout.Label("초록 = 막히는 충돌, 노랑 = 트리거, 흐린 선 = 꺼져 있는 오브젝트", _miniGrayStyle);
        }

        void DrawPinSection(MapOverviewData data)
        {
            Section("리뷰 메모 (" + data.notes.pins.Count + ")");
            if (data.notesError != null)
            {
                EditorGUILayout.HelpBox(data.notesError + "\n원본 파일을 보존하기 위해 이 맵의 메모 편집을 막았습니다.\n" + data.notesPath, MessageType.Error);
                return;
            }

            if (data.notes.pins.Count == 0)
            {
                GUILayout.Label("'핀 찍기'가 켜진 상태에서 맵의 빈 곳을 클릭하면 메모 핀이 생깁니다.", _miniGrayStyle);
            }

            for (var i = 0; i < data.notes.pins.Count; i++)
            {
                var pin = data.notes.pins[i];
                var row = EditorGUILayout.GetControlRect(false, 18f);
                if (pin.id == _selectedPinId)
                {
                    EditorGUI.DrawRect(row, new Color(PinColor.r, PinColor.g, PinColor.b, 0.22f));
                }

                var title = (i + 1) + ".  " + (string.IsNullOrEmpty(pin.text) ? "(메모 없음)" : FirstLine(pin.text, 30));
                if (GUI.Button(row, title, EditorStyles.label))
                {
                    _selectedPinId = pin.id;
                    GUI.FocusControl(null);
                    var screen = WorldToScreen((Vector2)_model.origin + pin.offset);
                    if (screen.x < 0f || screen.y < 0f || screen.x > _canvasSize.x || screen.y > _canvasSize.y)
                    {
                        _viewCenter = (Vector2)_model.origin + pin.offset;
                    }
                }
            }

            var selected = SelectedPin(data);
            if (selected != null)
            {
                GUILayout.Space(4f);
                GUI.SetNextControlName(PinTextControlName);
                EditorGUI.BeginChangeCheck();
                var text = EditorGUILayout.TextArea(selected.text, GUILayout.MinHeight(64f));
                if (EditorGUI.EndChangeCheck())
                {
                    selected.text = text;
                    SaveNotes(data);
                }

                if (_focusPinText && Event.current.type == EventType.Repaint)
                {
                    _focusPinText = false;
                    EditorGUI.FocusTextInControl(PinTextControlName);
                }

                GUILayout.BeginHorizontal();
                GUILayout.Label(selected.createdAt, _miniGrayStyle);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("핀 삭제", EditorStyles.miniButton, GUILayout.Width(60f)))
                {
                    DeleteSelectedPin();
                }

                GUILayout.EndHorizontal();
            }

            GUILayout.Label("바뀔 때마다 바로 저장됩니다(Ctrl+Z 대상 아님) → " + data.notesPath, _miniGrayStyle);
        }

        // ════════════════════════════════════════════════════════════════════
        // 단계별 PNG 내보내기
        // ════════════════════════════════════════════════════════════════════

        void DrawPngSection(int stepCount)
        {
            Section("단계별 PNG 내보내기");
            GUILayout.Label("지금 켜져 있는 레이어 그대로, 순서의 맵 " + stepCount + "개를 한 장씩 저장합니다. 화면에 보이는 캔버스를 그대로 찍으므로 창을 가리지 마세요.", _miniGrayStyle);

            using (new EditorGUI.DisabledScope(_pngJob != null || stepCount == 0))
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(new GUIContent("Temp에 내보내기", "프로젝트의 Temp/MapOverview 폴더")))
                {
                    StartPngExport(DefaultPngFolder());
                }

                if (GUILayout.Button("폴더 선택…"))
                {
                    var chosen = EditorUtility.OpenFolderPanel("PNG를 저장할 폴더", EditorPrefs.GetString(PrefPngFolder, DefaultPngFolder()), string.Empty);
                    if (!string.IsNullOrEmpty(chosen))
                    {
                        EditorPrefs.SetString(PrefPngFolder, chosen);
                        StartPngExport(chosen);
                    }
                }

                GUILayout.EndHorizontal();
            }

            if (_pngJob != null)
            {
                GUILayout.Label("내보내는 중… " + Mathf.Max(0, _pngJob.index) + " / " + _pngJob.models.Count, _miniGrayStyle);
            }
        }

        static string DefaultPngFolder()
        {
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.Combine(projectRoot, "Temp", "MapOverview").Replace('\\', '/');
        }

        void StartPngExport(string folder)
        {
            if (_pngJob != null)
            {
                return;
            }

            var job = new PngJob { folder = folder };
            foreach (var name in Order.MapNames())
            {
                var path = ResolveMapPath(name);
                var model = path == null ? null : _model != null && _model.assetPath == path ? _model : MapPreviewModel.Load(path, out _);
                if (model != null)
                {
                    job.models.Add(model);
                }
            }

            if (job.models.Count == 0)
            {
                SetStatus("내보낼 맵을 찾지 못했습니다. 순서 에셋의 맵 이름을 확인하세요.", MessageType.Warning);
                return;
            }

            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (IOException exception)
            {
                SetStatus("폴더를 만들지 못했습니다: " + exception.Message, MessageType.Error);
                return;
            }
            catch (System.UnauthorizedAccessException exception)
            {
                SetStatus("폴더를 만들지 못했습니다: " + exception.Message, MessageType.Error);
                return;
            }

            // 편집 중인 포인트(_points)와 열린 맵 경로(_mapPath)는 건드리지 않고, 화면에 그리는 모델만 잠시 바꾼다.
            job.savedModel = _model;
            job.savedCenter = _viewCenter;
            job.savedZoom = _zoom;
            job.savedStrip = _stripView;
            _pngJob = job;
            _capturing = true;
            _stripView = false;
            Focus();
            EditorApplication.update += PngTick;
            AdvancePng();
        }

        void AdvancePng()
        {
            var job = _pngJob;
            job.index++;
            if (job.index >= job.models.Count)
            {
                FinishPng(null);
                return;
            }

            _model = job.models[job.index];
            _needsFrame = true;
            job.paintSerial = _paintSerial;
            job.wait = PngSettleTicks;
            job.stall = 0;
            Repaint();
        }

        void PngTick()
        {
            var job = _pngJob;
            if (job == null)
            {
                EditorApplication.update -= PngTick;
                return;
            }

            // 새 맵이 실제로 그려질 때까지 기다린 뒤, 화면에 표시되도록 몇 틱 더 기다린다.
            if (_paintSerial == job.paintSerial)
            {
                Repaint();
                if (++job.stall > PngStallLimit)
                {
                    FinishPng("캔버스가 다시 그려지지 않아 중단했습니다. Map Point Tool 창이 화면에 보이는지 확인하세요.");
                }

                return;
            }

            if (job.wait-- > 0)
            {
                return;
            }

            var file = Path.Combine(job.folder, MapOverviewMath.PngFileName(job.index, _model.baseName)).Replace('\\', '/');
            if (!CaptureCanvas(file, out var error))
            {
                FinishPng(error);
                return;
            }

            job.written.Add(file);
            AdvancePng();
        }

        bool CaptureCanvas(string file, out string error)
        {
            error = null;
            var scale = EditorGUIUtility.pixelsPerPoint;
            var width = Mathf.RoundToInt(_canvasScreenRect.width * scale);
            var height = Mathf.RoundToInt(_canvasScreenRect.height * scale);
            if (width < 8 || height < 8)
            {
                error = "캔버스 크기를 알 수 없어 PNG를 만들지 못했습니다.";
                return false;
            }

            var pixels = InternalEditorUtility.ReadScreenPixel(_canvasScreenRect.position * scale, width, height);
            if (pixels == null || pixels.Length != width * height)
            {
                error = "화면을 읽지 못했습니다.";
                return false;
            }

            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                texture.SetPixels(pixels);
                texture.Apply();
                File.WriteAllBytes(file, texture.EncodeToPNG());
                return true;
            }
            catch (IOException exception)
            {
                error = "PNG를 저장하지 못했습니다: " + exception.Message;
                return false;
            }
            catch (System.UnauthorizedAccessException exception)
            {
                error = "PNG를 저장하지 못했습니다: " + exception.Message;
                return false;
            }
            finally
            {
                DestroyImmediate(texture);
            }
        }

        void FinishPng(string error)
        {
            var job = _pngJob;
            if (job == null)
            {
                return;
            }

            EditorApplication.update -= PngTick;
            _pngJob = null;
            _capturing = false;
            _model = job.savedModel;
            _viewCenter = job.savedCenter;
            _zoom = job.savedZoom;
            _stripView = job.savedStrip;
            _strip = null;

            if (error != null)
            {
                SetStatus("PNG 내보내기 중단(" + job.written.Count + "장 저장됨): " + error, MessageType.Error);
            }
            else
            {
                SetStatus("PNG " + job.written.Count + "장 저장 → " + job.folder, MessageType.Info);
                EditorUtility.RevealInFinder(job.written[job.written.Count - 1]);
            }

            Repaint();
        }

        /// <summary>창이 닫히거나 비활성화될 때 진행 중인 PNG 작업을 정리하고 화면 상태를 되돌린다.</summary>
        void CancelPngJob()
        {
            if (_pngJob != null)
            {
                FinishPng("창이 닫혀 중단했습니다.");
            }
        }
    }
}
