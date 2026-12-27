// XML UI 预览窗口：左侧 XML 列表，中间离屏 UGUI 预览，可叠加线框与悬停节点信息；
// 渲染走 UXPCompiler.TryBuildPreview，只读，不写盘、不改场景。
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using L = Azur.UXP.UXPEditorText;

namespace Azur.UXP
{
    /// <summary>
    /// XML UI 只读预览窗口：左侧列出可预览的 XML，右侧离屏渲染 UGUI 预览，
    /// 支持背景与分辨率切换、线框叠加和悬停节点的 RectTransform 信息。
    /// 只读，不写盘、不改场景。
    /// </summary>
    public sealed class UXPPreviewWindow : EditorWindow
    {
        public const string MenuPath = UXPMenu.PreviewReadOnly;
        public static string WindowTitle => L.T("ed.preview.xml-ui-preview-read-only");

        const float SidebarWidth = 254f;
        const double FileCheckInterval = 0.35;
        const double RebuildDebounce = 0.3;

        static readonly string[] ResolutionLabels =
        {
            "ed.common.resolution-auto",
            "ed.common.resolution-1920x1080",
            "ed.common.resolution-tablet",
            "ed.common.resolution-2560x1440",
            "ed.common.resolution-1280x720",
            "ed.common.resolution-portrait-1080",
            "ed.common.resolution-portrait-720",
            "ed.common.resolution-1024x768",
            "ed.common.resolution-custom",
        };

        static readonly Vector2Int[] ResolutionSizes =
        {
            Vector2Int.zero,
            new Vector2Int(1920, 1080),
            new Vector2Int(2360, 1640),
            new Vector2Int(2560, 1440),
            new Vector2Int(1280, 720),
            new Vector2Int(1080, 1920),
            new Vector2Int(720, 1280),
            new Vector2Int(1024, 768),
            Vector2Int.zero,
        };

        const int CustomResolutionIndex = 8;

        readonly List<PreviewEntry> _entries = new List<PreviewEntry>();
        readonly List<string> _warnings = new List<string>();

        [SerializeField] string _selectedPath;
        [SerializeField] string _search = string.Empty;
        [SerializeField] bool _sourceOnly = true;
        [SerializeField] bool _followSelection = true;
        [SerializeField] bool _autoReload = true;
        [SerializeField] bool _wireframe;
        [SerializeField] bool _showWarnings = true;
        [SerializeField] UXPBackground _background = UXPBackground.Checker;
        [SerializeField] int _resolutionIndex;
        [SerializeField] int _customWidth = 1920;
        [SerializeField] int _customHeight = 1080;

        bool _needsAssetRefresh = true;
        bool _dirty = true;
        bool _showSource;
        double _dirtySince;
        double _nextFileCheck;
        string _lastStamp;
        string _pendingStamp;
        string _error;
        string _schemaMessage;
        int _autoWidth = 1920;
        int _autoHeight = 1080;
        int _lastBuildMs;

        Vector2 _listScroll;
        Vector2 _sourceScroll;
        Texture _xmlIcon;
        GUIStyle _fileNameStyle;
        GUIStyle _folderStyle;
        GUIStyle _statusStyle;
        GUIStyle _sidebarHeaderStyle;

        UXPPreviewRenderer _renderer;
        UXPCompiler.PreviewBuildResult _build;

        [MenuItem(MenuPath, false, 1001)]
        public static void OpenWindow()
        {
            Open(null);
        }

        public static void Open(string xmlPath)
        {
            UXPPreviewWindow window = GetWindow<UXPPreviewWindow>();
            window.titleContent = new GUIContent(WindowTitle, EditorGUIUtility.ObjectContent(null, typeof(TextAsset)).image);
            window.minSize = new Vector2(900f, 520f);
            window.Show();
            window.Focus();

            window.RefreshAssets();
            if (!string.IsNullOrEmpty(xmlPath))
            {
                window.SelectPath(xmlPath, false);
            }
            else
            {
                window.EnsureSelection();
            }

            window.Repaint();
        }

        void OnEnable()
        {
            titleContent = new GUIContent(WindowTitle, EditorGUIUtility.ObjectContent(null, typeof(TextAsset)).image);
            minSize = new Vector2(900f, 520f);
            _xmlIcon = EditorGUIUtility.ObjectContent(null, typeof(TextAsset)).image;

            EditorApplication.update += Tick;
            EditorApplication.projectChanged += OnProjectChanged;
            Selection.selectionChanged += OnSelectionChanged;
            wantsMouseMove = true;

            _resolutionIndex = Mathf.Clamp(_resolutionIndex, 0, ResolutionLabels.Length - 1);
            _customWidth = Mathf.Clamp(_customWidth, 16, 4096);
            _customHeight = Mathf.Clamp(_customHeight, 16, 4096);

            _dirty = true;
            _dirtySince = 0d;
            _lastStamp = null;
            _pendingStamp = null;
            _needsAssetRefresh = true;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            EditorApplication.projectChanged -= OnProjectChanged;
            Selection.selectionChanged -= OnSelectionChanged;

            _build?.Dispose();
            _build = null;
            DisposeRenderer();
        }

        /// <summary>
        /// 语言切换后标题跟着变；只在文字变化时重建 GUIContent。
        /// </summary>
        void RefreshWindowTitle()
        {
            string wanted = WindowTitle;
            if (titleContent == null || !string.Equals(titleContent.text, wanted, StringComparison.Ordinal))
            {
                titleContent = new GUIContent(wanted, _xmlIcon);
            }
        }

        void OnFocus()
        {
            _needsAssetRefresh = true;
            Repaint();
        }

        void OnProjectChanged()
        {
            _needsAssetRefresh = true;
            Repaint();
        }

        void OnSelectionChanged()
        {
            if (!_followSelection)
            {
                return;
            }

            string path = UXPUtility.GetAssetPath(Selection.activeObject);
            if (UXPUtility.IsPreviewablePath(path) &&
                !string.Equals(path, _selectedPath, StringComparison.OrdinalIgnoreCase))
            {
                SelectPath(path, false);
            }
        }

        void OnGUI()
        {
            EnsureStyles();
            RefreshWindowTitle();

            if (_needsAssetRefresh)
            {
                RefreshAssets();
            }

            EnsureSelection();
            CheckStamp();

            DrawToolbar();

            EditorGUILayout.BeginHorizontal();
            DrawSidebar();
            DrawMainPanel();
            EditorGUILayout.EndHorizontal();

            DrawStatusBar();

            if (_wireframe && Event.current.type == EventType.MouseMove)
            {
                Repaint();
            }
        }

        void EnsureStyles()
        {
            if (_fileNameStyle != null)
            {
                return;
            }

            _xmlIcon = EditorGUIUtility.ObjectContent(null, typeof(TextAsset)).image;

            _fileNameStyle = new GUIStyle(EditorStyles.label)
            {
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
            };

            _folderStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
            };

            _statusStyle = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleRight,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
            };

            _sidebarHeaderStyle = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(4, 0, 2, 2),
            };
        }

        void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            if (GUILayout.Button(new GUIContent(L.T("ed.common.refresh"), L.T("ed.preview.rescan-xml-assets-rebuild-preview")),
                    EditorStyles.toolbarButton, GUILayout.Width(60f)))
            {
                RefreshAssets();
                ForceRebuild();
            }

            GUILayout.Space(6f);
            GUILayout.Label(L.T("ed.common.resolution"), EditorStyles.miniLabel, GUILayout.Width(62f));
            int previousResolution = _resolutionIndex;
            _resolutionIndex = EditorGUILayout.Popup(
                _resolutionIndex,
                L.ResolveAll(ResolutionLabels),
                EditorStyles.toolbarPopup,
                GUILayout.Width(178f));
            if (_resolutionIndex != previousResolution)
            {
                OnResolutionChanged();
            }

            if (_resolutionIndex == CustomResolutionIndex)
            {
                int width = Mathf.Clamp(EditorGUILayout.IntField(_customWidth, EditorStyles.toolbarTextField, GUILayout.Width(54f)), 16, 4096);
                GUILayout.Label("x", EditorStyles.miniLabel, GUILayout.Width(10f));
                int height = Mathf.Clamp(EditorGUILayout.IntField(_customHeight, EditorStyles.toolbarTextField, GUILayout.Width(54f)), 16, 4096);
                if (width != _customWidth || height != _customHeight)
                {
                    _customWidth = width;
                    _customHeight = height;
                    ApplyResolution();
                }
            }

            GUILayout.Space(4f);
            GUILayout.Label("BG", EditorStyles.miniLabel, GUILayout.Width(18f));
            UXPBackground background = (UXPBackground)EditorGUILayout.EnumPopup(
                _background,
                EditorStyles.toolbarPopup,
                GUILayout.Width(74f));
            if (background != _background)
            {
                _background = background;
                if (_renderer != null)
                {
                    _renderer.SetBackground(_background);
                    _renderer.Render();
                }

                Repaint();
            }

            _wireframe = GUILayout.Toggle(
                _wireframe,
                new GUIContent(L.T("ed.common.wireframe"), L.T("ed.preview.draw-recttransform-outlines-show-hovered-node")),
                EditorStyles.toolbarButton,
                GUILayout.Width(74f));

            _autoReload = GUILayout.Toggle(
                _autoReload,
                new GUIContent(L.T("ed.common.auto"), L.T("ed.preview.rebuild-preview-xml-saved")),
                EditorStyles.toolbarButton,
                GUILayout.Width(48f));

            _followSelection = GUILayout.Toggle(
                _followSelection,
                new GUIContent(L.T("ed.preview.follow"), L.T("ed.preview.follow-project-window-selection")),
                EditorStyles.toolbarButton,
                GUILayout.Width(54f));

            GUILayout.Space(6f);
            L.DrawLanguagePopup(GUILayout.Width(88f));

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(new GUIContent(L.T("ed.common.validate-xsd"), L.T("ed.preview.validate-xsd-tooltip")),
                    EditorStyles.toolbarButton, GUILayout.Width(84f)))
            {
                ValidateSelectedSchema();
            }

            EditorGUILayout.EndHorizontal();
        }

        void DrawSidebar()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(SidebarWidth));

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            GUI.SetNextControlName("UXPPreview.Search");
            string search = GUILayout.TextField(
                _search ?? string.Empty,
                EditorStyles.toolbarSearchField,
                GUILayout.ExpandWidth(true));
            if (!string.Equals(search, _search, StringComparison.Ordinal))
            {
                _search = search;
                Repaint();
            }

            if (GUILayout.Button("x", EditorStyles.toolbarButton, GUILayout.Width(20f)))
            {
                _search = string.Empty;
                GUI.FocusControl(null);
                Repaint();
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            _sourceOnly = GUILayout.Toggle(
                _sourceOnly,
                new GUIContent(L.T("ed.common.source-only"),
                    L.T("ed.common.only-where-saving-auto-generates", UXPWatcher.SourceFolder)),
                EditorStyles.miniButton,
                GUILayout.Width(84f));

            GUILayout.FlexibleSpace();
            GUILayout.Label($"{_entries.Count}", EditorStyles.miniLabel, GUILayout.Width(30f));
            EditorGUILayout.EndHorizontal();

            _listScroll = EditorGUILayout.BeginScrollView(
                _listScroll,
                GUILayout.ExpandHeight(true));

            List<PreviewEntry> visible = BuildVisibleEntries();
            if (visible.Count == 0)
            {
                EditorGUILayout.Space(8f);
                EditorGUILayout.HelpBox(
                    _entries.Count == 0
                        ? L.T("ed.preview.no-xml-assets",
                            UXPWatcher.SourceFolder)
                        : L.T("ed.preview.xml-matches-current-search-filter"),
                    MessageType.Info);
            }
            else
            {
                foreach (PreviewEntry entry in visible)
                {
                    Rect row = GUILayoutUtility.GetRect(1f, 42f, GUILayout.ExpandWidth(true));
                    DrawSidebarRow(row, entry);
                }
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        void DrawSidebarRow(Rect row, PreviewEntry entry)
        {
            Event current = Event.current;
            bool selected = string.Equals(entry.Path, _selectedPath, StringComparison.OrdinalIgnoreCase);
            bool hovered = row.Contains(current.mousePosition);

            if (current.type == EventType.Repaint)
            {
                if (selected)
                {
                    EditorGUI.DrawRect(row, new Color(0.24f, 0.49f, 0.90f, 0.35f));
                    EditorGUI.DrawRect(new Rect(row.x, row.y, 3f, row.height), new Color(0.24f, 0.49f, 0.90f, 0.95f));
                }
                else if (hovered)
                {
                    EditorGUI.DrawRect(row, new Color(0.5f, 0.5f, 0.5f, 0.10f));
                }

                if (_xmlIcon != null)
                {
                    GUI.DrawTexture(
                        new Rect(row.x + 8f, row.y + 6f, 16f, 16f),
                        _xmlIcon,
                        ScaleMode.ScaleToFit);
                }

                var nameRect = new Rect(row.x + 30f, row.y + 4f, row.width - 76f, 18f);
                var folderRect = new Rect(row.x + 30f, row.y + 21f, row.width - 76f, 16f);
                GUI.Label(nameRect, entry.FileName, _fileNameStyle);
                GUI.Label(folderRect, entry.FolderLabel, _folderStyle);

                Color oldColor = GUI.color;
                GUI.color = StatusColor(entry);
                GUI.Label(new Rect(row.xMax - 46f, row.y + 4f, 42f, 18f), entry.ShortStatus, _statusStyle);
                GUI.color = oldColor;

                EditorGUI.DrawRect(new Rect(row.x, row.yMax - 1f, row.width, 1f), new Color(0f, 0f, 0f, 0.12f));
            }

            if (current.type == EventType.MouseDown && current.button == 0 && row.Contains(current.mousePosition))
            {
                SelectPath(entry.Path);
                current.Use();
            }
            else if (current.type == EventType.ContextClick && row.Contains(current.mousePosition))
            {
                ShowEntryContextMenu(entry);
                current.Use();
            }
        }

        void ShowEntryContextMenu(PreviewEntry entry)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent(L.T("ed.preview.menu-preview")), false, () => SelectPath(entry.Path));
            menu.AddItem(new GUIContent(L.T("ed.common.generate-prefab")), false, () => GeneratePrefab(entry.Path));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent(L.T("ed.common.ping-xml")), false, () => PingAsset(entry.Path));

            if (!string.IsNullOrEmpty(entry.OutputPath) && entry.PrefabExists)
            {
                menu.AddItem(new GUIContent(L.T("ed.common.ping-prefab")), false, () => PingAsset(entry.OutputPath));
                menu.AddItem(new GUIContent(L.T("ed.common.open-prefab")), false, () => OpenPrefab(entry.OutputPath));
            }
            else
            {
                menu.AddDisabledItem(new GUIContent(L.T("ed.common.prefab-not-generated")));
            }

            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent(L.T("ed.preview.copy-xml-path")), false,
                () => EditorGUIUtility.systemCopyBuffer = entry.Path);
            menu.ShowAsContext();
        }

        void DrawMainPanel()
        {
            EditorGUILayout.BeginVertical();
            DrawMainToolbar();
            DrawInfoPanel();

            Rect area = GUILayoutUtility.GetRect(
                1f,
                1f,
                GUILayout.ExpandWidth(true),
                GUILayout.ExpandHeight(true));
            DrawPreviewArea(area);

            EditorGUILayout.EndVertical();
        }

        void DrawMainToolbar()
        {
            PreviewEntry entry = CurrentEntry;

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            string title = entry == null ? L.T("ed.common.no-xml-selected") : entry.FileName;
            GUILayout.Label(title, EditorStyles.boldLabel, GUILayout.Width(150f));

            if (entry != null)
            {
                Color oldColor = GUI.color;
                GUI.color = StatusColor(entry);
                GUILayout.Label(entry.Status, EditorStyles.miniBoldLabel, GUILayout.Width(86f));
                GUI.color = oldColor;

                if (_build != null)
                {
                    GUILayout.Label(
                        $"{_renderer?.Width ?? 0} x {_renderer?.Height ?? 0}   " + L.T("ed.preview.nodes", _build.NodeCount),
                        EditorStyles.miniLabel,
                        GUILayout.Width(150f));
                }
            }

            GUILayout.FlexibleSpace();

            if (entry != null)
            {
                if (GUILayout.Button(new GUIContent(L.T("ed.preview.generate"), L.T("ed.preview.build-save-prefab")),
                        EditorStyles.toolbarButton, GUILayout.Width(64f)))
                {
                    GeneratePrefab(_selectedPath);
                }

                using (new EditorGUI.DisabledScope(!entry.PrefabExists))
                {
                    if (GUILayout.Button(new GUIContent(L.T("ed.common.open-prefab"), L.T("ed.preview.open-generated-prefab")),
                            EditorStyles.toolbarButton, GUILayout.Width(80f)))
                    {
                        OpenPrefab(entry.OutputPath);
                    }
                }

                if (GUILayout.Button(new GUIContent(L.T("ed.common.ping-xml"), L.T("ed.preview.select-xml-project-window")),
                        EditorStyles.toolbarButton, GUILayout.Width(44f)))
                {
                    PingAsset(_selectedPath);
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        void DrawPreviewArea(Rect area)
        {
            if (area.width <= 4f || area.height <= 4f)
            {
                return;
            }

            UXPUtility.DrawBackground(area, _background);

            if (_renderer == null || _renderer.Texture == null)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    string message = string.IsNullOrEmpty(_error)
                        ? L.T("ed.preview.select-xml-file-preview", UXPWatcher.SourceFolder)
                        : _error;
                    EditorGUI.HelpBox(
                        new Rect(area.x + 12f, area.y + 12f, area.width - 24f, 42f),
                        message,
                        string.IsNullOrEmpty(_error) ? MessageType.Info : MessageType.Error);
                }

                return;
            }

            Rect display = UXPUtility.FitRect(area, _renderer.Width, _renderer.Height);
            UXPUtility.DrawPreviewTexture(display, _renderer.Texture);

            if (Event.current.type == EventType.Repaint)
            {
                DrawPreviewBadge(display);
                if (_wireframe)
                {
                    DrawWireframe(display);
                    DrawWireframeLegend(display);
                }

                if (!string.IsNullOrEmpty(_error))
                {
                    EditorGUI.HelpBox(
                        new Rect(area.x + 12f, area.yMax - 52f, area.width - 24f, 40f),
                        _error,
                        MessageType.Error);
                }
            }

            HandleDragAndDrop(area);
        }

        void DrawPreviewBadge(Rect display)
        {
            string text = $"{_renderer.Width} x {_renderer.Height}";
            if (_build != null)
            {
                text += $"   nodes {_build.NodeCount}   assets {_build.AssetCount}";
            }

            if (_lastBuildMs > 0)
            {
                text += $"   {_lastBuildMs} ms";
            }

            var style = new GUIStyle(EditorStyles.miniLabel)
            {
                normal = { textColor = new Color(1f, 1f, 1f, 0.92f) },
                padding = new RectOffset(8, 8, 2, 2),
            };

            Vector2 size = style.CalcSize(new GUIContent(text));
            var box = new Rect(
                display.x + 8f,
                display.y + 8f,
                Mathf.Min(size.x + 4f, display.width - 16f),
                Mathf.Min(20f, display.height - 16f));
            EditorGUI.DrawRect(box, new Color(0f, 0f, 0f, 0.58f));
            GUI.Label(box, text, style);
        }

        void DrawWireframe(Rect display)
        {
            GameObject content = _renderer == null ? null : _renderer.ContentInstance;
            if (content == null)
            {
                return;
            }

            Event current = Event.current;
            Vector2 mouse = current.mousePosition;
            RectTransform hovered = null;
            float hoveredArea = float.MaxValue;
            Rect hoveredGuiRect = default;

            RectTransform[] rects = content.GetComponentsInChildren<RectTransform>(true);
            Handles.BeginGUI();
            Color oldHandleColor = Handles.color;

            foreach (RectTransform rect in rects)
            {
                if (rect == null ||
                    !_renderer.TryProjectRect(rect, display, out Rect guiRect, out Vector2[] points) ||
                    guiRect.width < 1f || guiRect.height < 1f)
                {
                    continue;
                }

                Color color = WireframeColor(rect);
                Handles.color = new Color(color.r, color.g, color.b, 0.85f);
                Handles.DrawAAPolyLine(1.25f, ToClosedPoints(points));

                float area = guiRect.width * guiRect.height;
                if (display.Contains(mouse) && guiRect.Contains(mouse) && area < hoveredArea)
                {
                    hovered = rect;
                    hoveredArea = area;
                    hoveredGuiRect = guiRect;
                }
            }

            if (hovered != null)
            {
                Color color = WireframeColor(hovered);
                Handles.color = Color.white;
                if (_renderer.TryProjectRect(hovered, display, out _, out Vector2[] hoveredPoints))
                {
                    Handles.DrawAAPolyLine(2.25f, ToClosedPoints(hoveredPoints));
                }

                EditorGUI.DrawRect(hoveredGuiRect, new Color(color.r, color.g, color.b, 0.10f));
                DrawHoveredRectLabel(hovered, hoveredGuiRect, display);
            }

            Handles.color = oldHandleColor;
            Handles.EndGUI();
        }

        void DrawHoveredRectLabel(RectTransform rect, Rect guiRect, Rect display)
        {
            string text = UXPUtility.DescribeRect(rect);
            var style = new GUIStyle(EditorStyles.miniLabel)
            {
                wordWrap = false,
                normal = { textColor = Color.white },
                padding = new RectOffset(7, 7, 4, 4),
            };

            Vector2 size = style.CalcSize(new GUIContent(text));
            const float padding = 14f;
            float x = Mathf.Min(guiRect.x + 12f, display.xMax - size.x - padding);
            float y = Mathf.Min(guiRect.y + 12f, display.yMax - size.y - padding);
            x = Mathf.Max(display.x + 4f, x);
            y = Mathf.Max(display.y + 4f, y);

            var box = new Rect(x, y, size.x + 6f, size.y + 6f);
            EditorGUI.DrawRect(box, new Color(0.06f, 0.06f, 0.07f, 0.94f));
            UXPUtility.DrawBorder(box, new Color(1f, 1f, 1f, 0.22f));
            GUI.Label(box, text, style);
        }

        void DrawWireframeLegend(Rect display)
        {
            float width = 280f;
            var box = new Rect(display.xMax - width - 8f, display.yMax - 24f, width, 18f);
            EditorGUI.DrawRect(box, new Color(0f, 0f, 0f, 0.45f));

            float offset = box.x + 8f;
            DrawLegendItem(new Rect(offset, box.y + 4f, 10f, 10f), new Color(0.42f, 0.90f, 0.52f), "Text");
            DrawLegendItem(new Rect(offset + 62f, box.y + 4f, 10f, 10f), new Color(1f, 0.66f, 0.28f), "Image");
            DrawLegendItem(new Rect(offset + 128f, box.y + 4f, 10f, 10f), new Color(1f, 0.35f, 0.80f), "Button");
            DrawLegendItem(new Rect(offset + 198f, box.y + 4f, 10f, 10f), new Color(0.36f, 0.82f, 1f), "Container");
        }

        static void DrawLegendItem(Rect swatch, Color color, string label)
        {
            EditorGUI.DrawRect(swatch, color);
            GUI.Label(
                new Rect(swatch.xMax + 3f, swatch.y - 3f, 50f, 16f),
                label,
                EditorStyles.miniLabel);
        }

        static Vector3[] ToClosedPoints(Vector2[] points)
        {
            if (points == null || points.Length < 4)
            {
                return Array.Empty<Vector3>();
            }

            return new[]
            {
                new Vector3(points[0].x, points[0].y, 0f),
                new Vector3(points[1].x, points[1].y, 0f),
                new Vector3(points[2].x, points[2].y, 0f),
                new Vector3(points[3].x, points[3].y, 0f),
                new Vector3(points[0].x, points[0].y, 0f),
            };
        }

        static Color WireframeColor(RectTransform rect)
        {
            if (rect.GetComponent<UnityEngine.UI.Button>() != null)
            {
                return new Color(1f, 0.35f, 0.80f);
            }

            if (rect.GetComponent<UnityEngine.UI.Text>() != null)
            {
                return new Color(0.42f, 0.90f, 0.52f);
            }

            if (rect.GetComponent<UnityEngine.UI.Image>() != null)
            {
                return new Color(1f, 0.66f, 0.28f);
            }

            return new Color(0.36f, 0.82f, 1f);
        }

        void DrawInfoPanel()
        {
            if (!string.IsNullOrEmpty(_error))
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }
            else if (_build != null)
            {
                if (_warnings.Count > 0)
                {
                    _showWarnings = EditorGUILayout.Foldout(
                        _showWarnings,
                        L.T("ed.preview.warnings", _warnings.Count),
                        true);
                    if (_showWarnings)
                    {
                        int shown = Mathf.Min(_warnings.Count, 4);
                        for (int i = 0; i < shown; i++)
                        {
                            EditorGUILayout.HelpBox(_warnings[i], MessageType.Warning);
                        }

                        if (_warnings.Count > shown)
                        {
                            EditorGUILayout.LabelField(
                                L.T("ed.preview.more-warning-console-build", _warnings.Count - shown),
                                EditorStyles.miniLabel);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(_schemaMessage))
                {
                    EditorGUILayout.HelpBox(
                        _schemaMessage,
                        _schemaMessage.StartsWith("XSD OK", StringComparison.Ordinal)
                            ? MessageType.Info
                            : MessageType.Warning);
                }
            }

            if (_showSource)
            {
                TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(_selectedPath);
                if (asset != null)
                {
                    _sourceScroll = EditorGUILayout.BeginScrollView(
                        _sourceScroll,
                        GUILayout.MinHeight(90f),
                        GUILayout.MaxHeight(220f));
                    using (new EditorGUI.DisabledScope(true))
                    {
                        EditorGUILayout.TextArea(asset.text, EditorStyles.textArea);
                    }

                    EditorGUILayout.EndScrollView();
                }
            }
        }

        void DrawStatusBar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            GUILayout.Label(_selectedPath ?? L.T("ed.common.no-xml-selected"), EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();

            _showSource = GUILayout.Toggle(
                _showSource,
                new GUIContent(L.T("ed.preview.source"), L.T("ed.preview.show-xml-source-below-preview")),
                EditorStyles.toolbarButton,
                GUILayout.Width(54f));

            GUILayout.Label(
                _autoReload ? L.T("ed.preview.auto-reload") : L.T("ed.preview.manual-reload"),
                EditorStyles.miniLabel,
                GUILayout.Width(76f));

            if (_build != null)
            {
                GUILayout.Label(
                    $"components {_build.ComponentCount}   assets {_build.AssetCount}",
                    EditorStyles.miniLabel,
                    GUILayout.Width(170f));
            }

            EditorGUILayout.EndHorizontal();
        }

        void HandleDragAndDrop(Rect area)
        {
            Event current = Event.current;
            if (current.type != EventType.DragUpdated && current.type != EventType.DragPerform)
            {
                return;
            }

            if (!area.Contains(current.mousePosition))
            {
                return;
            }

            string path = FindDraggedXmlPath();
            if (string.IsNullOrEmpty(path))
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                return;
            }

            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                SelectPath(path);
                current.Use();
            }
        }

        static string FindDraggedXmlPath()
        {
            foreach (UnityEngine.Object obj in DragAndDrop.objectReferences)
            {
                string path = AssetDatabase.GetAssetPath(obj);
                if (UXPUtility.IsPreviewablePath(path))
                {
                    return path;
                }
            }

            return null;
        }

        void RefreshAssets()
        {
            string previous = _selectedPath;
            _entries.Clear();

            foreach (string path in UXPWindow.CollectXmlAssets())
            {
                _entries.Add(PreviewEntry.Create(path));
            }

            bool found = false;
            if (!string.IsNullOrEmpty(previous))
            {
                foreach (PreviewEntry entry in _entries)
                {
                    if (string.Equals(entry.Path, previous, StringComparison.OrdinalIgnoreCase))
                    {
                        found = true;
                        break;
                    }
                }
            }

            if (!found)
            {
                _selectedPath = null;
            }

            _needsAssetRefresh = false;
            Repaint();
        }

        void EnsureSelection()
        {
            if (!string.IsNullOrEmpty(_selectedPath) && File.Exists(UXPUtility.ToAbsolutePath(_selectedPath)))
            {
                return;
            }

            string selectionPath = UXPUtility.GetAssetPath(Selection.activeObject);
            if (UXPUtility.IsPreviewablePath(selectionPath))
            {
                SelectPath(selectionPath, false);
                return;
            }

            foreach (PreviewEntry entry in _entries)
            {
                if (!_sourceOnly || entry.Watched)
                {
                    SelectPath(entry.Path, false);
                    return;
                }
            }

            if (_entries.Count > 0)
            {
                SelectPath(_entries[0].Path, false);
            }
        }

        void SelectPath(string path, bool syncProjectSelection = true)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            path = path.Trim().Replace('\\', '/');
            bool changed = !string.Equals(path, _selectedPath, StringComparison.OrdinalIgnoreCase);
            _selectedPath = path;

            if (changed)
            {
                _lastStamp = null;
                _pendingStamp = null;
                _dirty = true;
                _dirtySince = 0d;
                _error = null;
                _schemaMessage = null;
                _warnings.Clear();
                _build?.Dispose();
                _build = null;
                RebuildPreview();
            }

            if (syncProjectSelection)
            {
                TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (asset != null && Selection.activeObject != asset)
                {
                    Selection.activeObject = asset;
                }
            }

            Repaint();
        }

        PreviewEntry CurrentEntry
        {
            get
            {
                if (string.IsNullOrEmpty(_selectedPath))
                {
                    return null;
                }

                foreach (PreviewEntry entry in _entries)
                {
                    if (string.Equals(entry.Path, _selectedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        return entry;
                    }
                }

                return null;
            }
        }

        List<PreviewEntry> BuildVisibleEntries()
        {
            string search = (_search ?? string.Empty).Trim();
            var result = new List<PreviewEntry>();
            foreach (PreviewEntry entry in _entries)
            {
                if (_sourceOnly && !entry.Watched)
                {
                    continue;
                }

                if (search.Length > 0 &&
                    entry.Path.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                result.Add(entry);
            }

            return result;
        }

        static Color StatusColor(PreviewEntry entry)
        {
            if (!string.IsNullOrEmpty(entry.OutputError))
            {
                return new Color(0.95f, 0.35f, 0.28f);
            }

            if (!entry.PrefabExists)
            {
                return new Color(0.95f, 0.72f, 0.24f);
            }

            return entry.OutOfDate
                ? new Color(0.95f, 0.72f, 0.24f)
                : new Color(0.42f, 0.78f, 0.42f);
        }

        void Tick()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            if (_renderer != null && _renderer.SceneChanged)
            {
                DisposeRenderer();
                _dirty = true;
                _dirtySince = 0d;
                RebuildPreview();
                Repaint();
                return;
            }

            if (_needsAssetRefresh)
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (_autoReload)
            {
                if (now >= _nextFileCheck)
                {
                    _nextFileCheck = now + FileCheckInterval;
                    CheckStamp();
                }

                if (_dirty && _dirtySince > 0d && now - _dirtySince >= RebuildDebounce)
                {
                    RebuildPreview();
                    Repaint();
                }
            }
        }

        void CheckStamp()
        {
            if (!_autoReload || string.IsNullOrEmpty(_selectedPath))
            {
                return;
            }

            string stamp = UXPUtility.GetFileStamp(_selectedPath);
            if (stamp == _lastStamp || stamp == _pendingStamp)
            {
                return;
            }

            _pendingStamp = stamp;
            _dirty = true;
            _dirtySince = EditorApplication.timeSinceStartup;
        }

        void ForceRebuild()
        {
            _lastStamp = null;
            _pendingStamp = null;
            _dirty = true;
            _dirtySince = 0d;
            RebuildPreview();
            Repaint();
        }

        void RebuildPreview()
        {
            if (string.IsNullOrEmpty(_selectedPath))
            {
                return;
            }

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            if (!File.Exists(UXPUtility.ToAbsolutePath(_selectedPath)))
            {
                _error = $"Source XML not found: {_selectedPath}";
                _lastStamp = UXPUtility.GetFileStamp(_selectedPath);
                _pendingStamp = null;
                _dirty = false;
                return;
            }

            double start = EditorApplication.timeSinceStartup;
            string stamp = UXPUtility.GetFileStamp(_selectedPath);

            if (!UXPBuilder.TryBuildPreview(_selectedPath, out UXPCompiler.PreviewBuildResult result, out string error))
            {
                _error = error;
                _lastStamp = stamp;
                _pendingStamp = null;
                _dirty = false;
                return;
            }

            UXPUtility.ChooseResolution(
                result.Root,
                4096,
                out _autoWidth,
                out _autoHeight);

            GetTargetResolution(out int width, out int height);
            GameObject instance = result.TakeRoot();
            try
            {
                if (_renderer == null || _renderer.Width != width || _renderer.Height != height)
                {
                    DisposeRenderer();
                    _renderer = new UXPPreviewRenderer(width, height, _background);
                }
                else
                {
                    _renderer.SetBackground(_background);
                }

                _renderer.SetContent(instance);
                _renderer.Render();
            }
            catch (Exception e)
            {
                if (instance != null)
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }

                result.Dispose();
                _error = $"Failed to render preview: {e.Message}";
                _lastStamp = stamp;
                _pendingStamp = null;
                _dirty = false;
                return;
            }

            _build?.Dispose();
            _build = result;
            _warnings.Clear();
            _warnings.AddRange(result.Warnings);
            _error = null;
            _lastStamp = stamp;
            _pendingStamp = null;
            _dirty = false;
            _lastBuildMs = Mathf.Max(0, Mathf.RoundToInt((float)((EditorApplication.timeSinceStartup - start) * 1000d)));

            PreviewEntry entry = CurrentEntry;
            if (entry != null)
            {
                entry.PrefabExists = File.Exists(UXPUtility.ToAbsolutePath(result.PrefabPath));
            }
        }

        void OnResolutionChanged()
        {
            if (_resolutionIndex == CustomResolutionIndex)
            {
                GetTargetResolution(out int width, out int height);
                _customWidth = width;
                _customHeight = height;
            }

            ApplyResolution();
        }

        void ApplyResolution()
        {
            if (_renderer == null)
            {
                RebuildPreview();
                Repaint();
                return;
            }

            GetTargetResolution(out int width, out int height);
            _renderer.SetResolution(width, height);
            _renderer.Render();
            Repaint();
        }

        void GetTargetResolution(out int width, out int height)
        {
            if (_resolutionIndex <= 0)
            {
                width = _autoWidth;
                height = _autoHeight;
            }
            else if (_resolutionIndex >= CustomResolutionIndex || _resolutionIndex >= ResolutionSizes.Length)
            {
                width = _customWidth;
                height = _customHeight;
            }
            else
            {
                Vector2Int size = ResolutionSizes[_resolutionIndex];
                width = size.x;
                height = size.y;
            }

            width = Mathf.Clamp(width, 16, 4096);
            height = Mathf.Clamp(height, 16, 4096);
        }

        void DisposeRenderer()
        {
            if (_renderer == null)
            {
                return;
            }

            _renderer.Dispose();
            _renderer = null;
        }

        void GeneratePrefab(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            int generated = UXPWindow.GenerateMany(new List<string> { path }, "XML to Prefab");
            _needsAssetRefresh = true;
            _lastStamp = null;
            _pendingStamp = null;
            _dirty = true;
            _dirtySince = 0d;

            if (generated > 0 && UXPCompiler.TryGetPrefabPath(path, out string prefabPath, out _))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab != null)
                {
                    EditorGUIUtility.PingObject(prefab);
                }
            }

            Repaint();
        }

        void ValidateSelectedSchema()
        {
            if (string.IsNullOrEmpty(_selectedPath))
            {
                return;
            }

            if (UXPSchema.Validate(_selectedPath, out List<string> errors, out List<string> warnings))
            {
                _schemaMessage = $"XSD OK: {_selectedPath}" +
                                 (warnings.Count > 0
                                     ? L.T("ed.common.schema-warning", warnings.Count)
                                     : string.Empty);
                Log.Info($"XSD OK: {_selectedPath}" + (warnings.Count > 0 ? $" ({warnings.Count} schema warning(s))" : string.Empty));
            }
            else
            {
                _schemaMessage = L.T("ed.common.xsd-failed-error-see-console-details", errors.Count);
                foreach (string error in errors)
                {
                    Log.Error($"XSD: {error}");
                }
            }

            foreach (string warning in warnings)
            {
                Log.Warn($"XSD: {warning}");
            }

            Repaint();
        }

        static void PingAsset(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath);
            if (asset != null)
            {
                EditorGUIUtility.PingObject(asset);
            }
        }

        static void OpenPrefab(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab != null)
            {
                AssetDatabase.OpenAsset(prefab);
            }
        }

        sealed class PreviewEntry
        {
            public string Path;
            public string FileName;
            public string Folder;
            public string OutputPath;
            public string OutputError;
            public bool Watched;
            public bool PrefabExists;
            public bool OutOfDate;

            public string FolderLabel
            {
                get
                {
                    if (string.IsNullOrEmpty(Folder))
                    {
                        return string.Empty;
                    }

                    const string assets = "Assets/";
                    return Folder.StartsWith(assets, StringComparison.Ordinal)
                        ? Folder.Substring(assets.Length)
                        : Folder;
                }
            }

            public string Status
            {
                get
                {
                    if (!string.IsNullOrEmpty(OutputError))
                    {
                        return L.T("ed.preview.invalid-xml");
                    }

                    if (!PrefabExists)
                    {
                        return L.T("ed.preview.not-generated");
                    }

                    return OutOfDate ? L.T("ed.preview.out-of-date") : L.T("ed.preview.up-to-date");
                }
            }

            public string ShortStatus
            {
                get
                {
                    if (!string.IsNullOrEmpty(OutputError))
                    {
                        return "ERR";
                    }

                    if (!PrefabExists)
                    {
                        return "NEW";
                    }

                    return OutOfDate ? "OLD" : "OK";
                }
            }

            public static PreviewEntry Create(string path)
            {
                var entry = new PreviewEntry
                {
                    Path = path,
                    FileName = System.IO.Path.GetFileName(path),
                    Folder = (System.IO.Path.GetDirectoryName(path) ?? string.Empty).Replace('\\', '/'),
                    Watched = UXPWatcher.IsWatchedXml(path),
                };

                if (UXPCompiler.TryGetPrefabPath(path, out string outputPath, out string error))
                {
                    entry.OutputPath = outputPath;
                    string absolute = UXPUtility.ToAbsolutePath(outputPath);
                    entry.PrefabExists = File.Exists(absolute);
                    if (entry.PrefabExists)
                    {
                        DateTime xmlTime = UXPUtility.GetFileWriteTimeUtc(path);
                        DateTime prefabTime = File.GetLastWriteTimeUtc(absolute);
                        entry.OutOfDate = xmlTime > prefabTime.AddSeconds(1);
                    }
                }
                else
                {
                    entry.OutputError = string.IsNullOrEmpty(error) ? "Invalid XML definition." : error;
                }

                return entry;
            }
        }
    }

    /// <summary>
    /// Project 窗口右键菜单入口：对选中的 XML 资产打开只读预览窗口。
    /// </summary>
    public static class UXPPreviewContextMenu
    {
        public const string MenuPath = UXPMenu.ContextPreview;

        [MenuItem(MenuPath, false, 31)]
        static void PreviewFromSelection()
        {
            string path = null;
            foreach (UnityEngine.Object obj in Selection.objects)
            {
                string candidate = AssetDatabase.GetAssetPath(obj);
                if (UXPUtility.IsPreviewablePath(candidate))
                {
                    path = candidate;
                    break;
                }
            }

            if (string.IsNullOrEmpty(path))
            {
                string candidate = AssetDatabase.GetAssetPath(Selection.activeObject);
                if (UXPUtility.IsPreviewablePath(candidate))
                {
                    path = candidate;
                }
            }

            if (!string.IsNullOrEmpty(path))
            {
                UXPPreviewWindow.Open(path);
            }
        }

        [MenuItem(MenuPath, true, 31)]
        static bool ValidatePreviewFromSelection()
        {
            foreach (UnityEngine.Object obj in Selection.objects)
            {
                if (UXPUtility.IsPreviewablePath(AssetDatabase.GetAssetPath(obj)))
                {
                    return true;
                }
            }

            string activePath = AssetDatabase.GetAssetPath(Selection.activeObject);
            return UXPUtility.IsPreviewablePath(activePath);
        }
    }
}
