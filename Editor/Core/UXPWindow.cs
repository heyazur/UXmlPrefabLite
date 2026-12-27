// XML → Prefab 生成窗口：列出 Assets/ 下 .xml 并调用 UXPCompiler.Generate 生成。
// 工程窗口右键菜单（Assets/UXML Prefab）复用同一套生成逻辑。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using L = Azur.UXP.UXPEditorText;

namespace Azur.UXP
{
    using Debug = UnityEngine.Debug;
    using Object = UnityEngine.Object;

    /// <summary>
    /// XML → Prefab 生成窗口：列出 Assets/ 下的 .xml，支持搜索、过滤、预览与单个 / 批量生成。
    /// 工程窗口右键菜单 UXPContextMenu 复用同一套生成逻辑。
    /// </summary>
    public sealed class UXPWindow : EditorWindow
    {
        static string WindowTitle => L.T("ed.generate.window-title");
        const string SearchControlName = "UXP.Search";
        const float RowHeight = 24f;
        const float StatusWidth = 96f;
        const float IconWidth = 24f;

        static readonly Color SelectionBackground = new Color(0.24f, 0.49f, 0.90f, 0.35f);
        static readonly Color SelectionAccent = new Color(0.24f, 0.49f, 0.90f, 0.95f);
        static readonly Color HoverBackground = new Color(0.5f, 0.5f, 0.5f, 0.10f);
        static readonly Color SeparatorColor = new Color(0f, 0f, 0f, 0.12f);
        static readonly Color ErrorColor = new Color(0.95f, 0.35f, 0.28f);
        static readonly Color WarningColor = new Color(0.95f, 0.72f, 0.24f);
        static readonly Color SuccessColor = new Color(0.42f, 0.78f, 0.42f);

        readonly List<XmlItem> _items = new List<XmlItem>();

        string _search = string.Empty;
        string _selectedPath;
        Vector2 _listScroll;
        bool _showWatchedOnly;
        bool _showMissingOnly;
        bool _needsRefresh = true;

        Texture _xmlIcon;
        GUIStyle _nameStyle;
        GUIStyle _pathStyle;
        GUIStyle _statusStyle;
        GUIStyle _columnStyle;
        GUIStyle _columnStatusStyle;

        // 打开 / 生命周期

        public static void OpenWindow()
        {
            UXPWindow window = GetWindow<UXPWindow>();
            window.titleContent = new GUIContent(WindowTitle, window._xmlIcon);
            window.minSize = new Vector2(640f, 420f);
            window.Show();
            window.Focus();
            window.RefreshNow();
        }

        public static void RefreshOpenWindows()
        {
            UXPWindow[] windows = Resources.FindObjectsOfTypeAll<UXPWindow>();
            foreach (UXPWindow window in windows)
            {
                if (window == null)
                {
                    continue;
                }

                window.RefreshNow();
                window.Repaint();
            }
        }

        void OnEnable()
        {
            _xmlIcon = EditorGUIUtility.ObjectContent(null, typeof(TextAsset)).image;
            titleContent = new GUIContent(WindowTitle, _xmlIcon);
            minSize = new Vector2(640f, 420f);
            EditorApplication.projectChanged += OnProjectChanged;
            _needsRefresh = true;
        }

        void OnDisable()
        {
            EditorApplication.projectChanged -= OnProjectChanged;
        }

        /// <summary>
        /// 语言切换后标题也要跟着变；标题只在变化时重建，避免每帧分配。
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
            _needsRefresh = true;
            Repaint();
        }

        void OnProjectChanged()
        {
            _needsRefresh = true;
            Repaint();
        }

        void OnGUI()
        {
            EnsureStyles();
            RefreshWindowTitle();

            if (_needsRefresh)
            {
                RefreshNow();
            }

            List<XmlItem> visible = BuildVisibleItems();
            DrawHeader();
            DrawToolbar(visible);
            DrawList(visible);
            DrawDetails();
            DrawFooter();
            HandleKeyboard();
        }

        // 扫描 / 刷新

        public static List<string> CollectXmlAssets()
        {
            var paths = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                string[] guids = AssetDatabase.FindAssets("t:TextAsset", new[] { "Assets" });
                foreach (string guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (IsXmlAssetPath(path) && seen.Add(path))
                    {
                        paths.Add(path);
                    }
                }
            }
            catch (Exception e)
            {
                Log.Error($"failed to scan XML assets: {e.Message}");
            }

            paths.Sort(StringComparer.OrdinalIgnoreCase);
            return paths;
        }

        public static bool IsXmlAssetPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string normalized = path.Trim().Replace('\\', '/');
            if (!normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                !normalized.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string fileName = Path.GetFileName(normalized);
            if (string.IsNullOrEmpty(fileName) ||
                fileName.StartsWith("~$", StringComparison.Ordinal) ||
                fileName.StartsWith(".", StringComparison.Ordinal))
            {
                return false;
            }

            return File.Exists(ToAbsolutePath(normalized));
        }

        void RefreshNow()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            _needsRefresh = false;
            string previousSelection = _selectedPath;

            _items.Clear();
            foreach (string path in CollectXmlAssets())
            {
                _items.Add(XmlItem.Create(path));
            }

            bool stillExists = false;
            if (!string.IsNullOrEmpty(previousSelection))
            {
                foreach (XmlItem item in _items)
                {
                    if (string.Equals(item.AssetPath, previousSelection, StringComparison.OrdinalIgnoreCase))
                    {
                        stillExists = true;
                        break;
                    }
                }
            }

            if (!stillExists)
            {
                _selectedPath = _items.Count > 0 ? _items[0].AssetPath : null;
            }

            Repaint();
        }

        List<XmlItem> BuildVisibleItems()
        {
            string search = (_search ?? string.Empty).Trim();
            var result = new List<XmlItem>();
            foreach (XmlItem item in _items)
            {
                if (_showWatchedOnly && !item.Watched)
                {
                    continue;
                }

                if (_showMissingOnly && item.PrefabExists)
                {
                    continue;
                }

                if (search.Length > 0 &&
                    item.AssetPath.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                result.Add(item);
            }

            return result;
        }

        // 绘制：标题 / 工具栏 / 列表 / 详情 / 底栏

        void DrawHeader()
        {
            EditorGUILayout.HelpBox(
                "All .xml files under Assets/ are listed. Select one and click Generate Selected. " +
                $"Files under {UXPWatcher.SourceFolder} also regenerate automatically when saved.",
                MessageType.None);
        }

        void DrawToolbar(List<XmlItem> visible)
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            if (GUILayout.Button(new GUIContent(L.T("ed.common.refresh"), L.T("ed.generate.rescan-assets-xml-files")),
                    EditorStyles.toolbarButton, GUILayout.Width(62f)))
            {
                RefreshNow();
            }

            GUILayout.Label("XML", EditorStyles.miniBoldLabel, GUILayout.Width(26f));
            GUI.SetNextControlName(SearchControlName);
            string search = GUILayout.TextField(
                _search ?? string.Empty,
                EditorStyles.toolbarSearchField,
                GUILayout.MinWidth(140f),
                GUILayout.ExpandWidth(true));
            if (!string.Equals(search, _search, StringComparison.Ordinal))
            {
                _search = search;
                Repaint();
            }

            if (GUILayout.Button(L.T("ed.generate.clear"), EditorStyles.toolbarButton, GUILayout.Width(44f)))
            {
                _search = string.Empty;
                GUI.FocusControl(null);
                Repaint();
            }

            _showWatchedOnly = GUILayout.Toggle(
                _showWatchedOnly,
                new GUIContent(L.T("ed.common.source-only"),
                    L.T("ed.common.only-where-saving-auto-generates", UXPWatcher.SourceFolder)),
                EditorStyles.toolbarButton,
                GUILayout.Width(84f));

            _showMissingOnly = GUILayout.Toggle(
                _showMissingOnly,
                new GUIContent(L.T("ed.generate.missing-prefab"), L.T("ed.generate.only-xml-files-without-generated-prefab")),
                EditorStyles.toolbarButton,
                GUILayout.Width(104f));

            GUILayout.Label($"{visible.Count}/{_items.Count}", EditorStyles.miniLabel, GUILayout.Width(50f));
            GUILayout.Space(4f);
            L.DrawLanguagePopup(GUILayout.Width(88f));
            EditorGUILayout.EndHorizontal();
        }

        void DrawList(List<XmlItem> visible)
        {
            DrawColumnHeader();

            _listScroll = EditorGUILayout.BeginScrollView(
                _listScroll,
                GUILayout.MinHeight(150f),
                GUILayout.ExpandHeight(true));

            if (visible.Count == 0)
            {
                EditorGUILayout.Space(8f);
                EditorGUILayout.HelpBox(
                    _items.Count == 0
                        ? $"No .xml files found under Assets/. Create one under {UXPWatcher.SourceFolder}/."
                        : "No XML file matches the current search / filter.",
                    MessageType.Info);
            }
            else
            {
                foreach (XmlItem item in visible)
                {
                    Rect row = GUILayoutUtility.GetRect(1f, RowHeight, GUILayout.ExpandWidth(true));
                    DrawRow(row, item);
                }
            }

            EditorGUILayout.EndScrollView();
        }

        void DrawColumnHeader()
        {
            Rect header = GUILayoutUtility.GetRect(1f, 16f, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            EditorGUI.DrawRect(header, new Color(0f, 0f, 0f, EditorGUIUtility.isProSkin ? 0.20f : 0.06f));
            GetColumnRects(header, out Rect nameRect, out Rect outputRect, out Rect statusRect);
            GUI.Label(nameRect, "XML FILE", _columnStyle);
            if (outputRect.width > 40f)
            {
                GUI.Label(outputRect, "OUTPUT PREFAB", _columnStyle);
            }

            GUI.Label(statusRect, "STATUS", _columnStatusStyle);
        }

        void DrawRow(Rect row, XmlItem item)
        {
            Event current = Event.current;
            bool selected = string.Equals(_selectedPath, item.AssetPath, StringComparison.OrdinalIgnoreCase);
            bool hovered = row.Contains(current.mousePosition);

            if (current.type == EventType.Repaint)
            {
                if (selected)
                {
                    EditorGUI.DrawRect(row, SelectionBackground);
                    EditorGUI.DrawRect(new Rect(row.x, row.y, 3f, row.height), SelectionAccent);
                }
                else if (hovered)
                {
                    EditorGUI.DrawRect(row, HoverBackground);
                }

                GetColumnRects(row, out Rect nameRect, out Rect outputRect, out Rect statusRect);

                Rect iconRect = new Rect(
                    row.x + 5f,
                    row.y + (row.height - 16f) * 0.5f,
                    16f,
                    16f);
                if (_xmlIcon != null)
                {
                    GUI.DrawTexture(iconRect, _xmlIcon, ScaleMode.ScaleToFit);
                }

                GUI.Label(nameRect, new GUIContent(item.FileName, BuildRowTooltip(item)), _nameStyle);

                if (outputRect.width > 40f)
                {
                    string outputText = item.OutputValid ? item.OutputPath : "<invalid XML>";
                    string outputTooltip = item.OutputValid ? item.OutputPath : item.OutputError;
                    GUI.Label(outputRect, new GUIContent(outputText, outputTooltip), _pathStyle);
                }

                Color oldColor = GUI.color;
                GUI.color = StatusColor(item);
                GUI.Label(statusRect, new GUIContent(item.Status, item.StatusTooltip), _statusStyle);
                GUI.color = oldColor;

                EditorGUI.DrawRect(new Rect(row.x, row.yMax - 1f, row.width, 1f), SeparatorColor);
            }

            if (current.type == EventType.MouseDown &&
                current.button == 0 &&
                row.Contains(current.mousePosition))
            {
                _selectedPath = item.AssetPath;
                if (GUI.GetNameOfFocusedControl() == SearchControlName)
                {
                    GUI.FocusControl(null);
                }

                if (current.clickCount == 2)
                {
                    GenerateItems(new List<string> { item.AssetPath });
                }

                current.Use();
                Repaint();
            }
            else if (current.type == EventType.ContextClick &&
                     row.Contains(current.mousePosition))
            {
                _selectedPath = item.AssetPath;
                ShowRowContextMenu(item);
                current.Use();
            }
        }

        void DrawDetails()
        {
            XmlItem item = SelectedItem;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            if (item == null)
            {
                EditorGUILayout.LabelField(L.T("ed.generate.select-xml-file-see-output-status"), EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
                return;
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(item.FileName, EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (item.Watched)
            {
                GUILayout.Label(
                    new GUIContent("AUTO", L.T("ed.generate.saving-xml-automatically-regenerates-prefab")),
                    EditorStyles.miniBoldLabel,
                    GUILayout.Width(40f));
            }

            Color oldColor = GUI.color;
            GUI.color = StatusColor(item);
            GUILayout.Label(item.Status, _statusStyle, GUILayout.Width(StatusWidth));
            GUI.color = oldColor;
            EditorGUILayout.EndHorizontal();

            DrawPathRow("XML", item.AssetPath, () => PingAsset(item.AssetPath));

            if (!item.OutputValid)
            {
                EditorGUILayout.HelpBox(item.OutputError, MessageType.Error);
            }
            else
            {
                DrawPathRow("Prefab", item.OutputPath, () => PingAsset(item.OutputPath));

                if (!item.PrefabExists)
                {
                    EditorGUILayout.HelpBox(L.T("ed.generate.prefab-not-generated-yet"), MessageType.Warning);
                }
                else if (item.IsOutOfDate)
                {
                    EditorGUILayout.HelpBox(
                        "The XML is newer than the prefab. Generate it again to apply the changes.",
                        MessageType.Warning);
                }
                else
                {
                    EditorGUILayout.HelpBox(L.T("ed.generate.prefab-up-to-date"), MessageType.Info);
                }
            }

            EditorGUILayout.EndVertical();
        }

        void DrawPathRow(string label, string path, Action ping)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, GUILayout.Width(44f));
            EditorGUILayout.SelectableLabel(
                path,
                EditorStyles.textField,
                GUILayout.Height(18f),
                GUILayout.ExpandWidth(true));
            if (GUILayout.Button(new GUIContent(L.T("ed.generate.ping"), L.T("ed.generate.select-asset-project-window")),
                    EditorStyles.miniButton, GUILayout.Width(42f)))
            {
                ping?.Invoke();
            }

            EditorGUILayout.EndHorizontal();
        }

        void DrawFooter()
        {
            XmlItem selected = SelectedItem;
            int validCount = CountValidItems();

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            if (GUILayout.Button(
                    new GUIContent(L.T("ed.generate.browse-xml"), L.T("ed.generate.select-xml-file-disk")),
                    EditorStyles.toolbarButton,
                    GUILayout.Width(98f)))
            {
                BrowseForXml();
            }

            GUILayout.Label(L.T("ed.generate.file-count", _items.Count), EditorStyles.miniLabel, GUILayout.Width(64f));
            GUILayout.FlexibleSpace();

            using (new EditorGUI.DisabledScope(selected == null))
            {
                if (GUILayout.Button(
                        new GUIContent(L.T("ed.generate.preview-ui"), L.T("ed.generate.open-live-xml-ui-preview-window")),
                        EditorStyles.toolbarButton,
                        GUILayout.Width(78f)))
                {
                    UXPPreviewWindow.Open(selected.AssetPath);
                }
            }

            using (new EditorGUI.DisabledScope(selected == null || !selected.OutputValid))
            {
                if (GUILayout.Button(
                        new GUIContent(L.T("ed.generate.generate-selected"), L.T("ed.generate.generate-prefab-selected-xml")),
                        EditorStyles.toolbarButton,
                        GUILayout.Width(126f)))
                {
                    GenerateSelected();
                }
            }

            using (new EditorGUI.DisabledScope(validCount == 0))
            {
                if (GUILayout.Button(
                        new GUIContent(L.T("ed.generate.generate-all-count", validCount), L.T("ed.generate.generate-all-valid-xml-files")),
                        EditorStyles.toolbarButton,
                        GUILayout.Width(122f)))
                {
                    GenerateAll();
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        // 生成

        /// <summary>
        /// 批量生成，返回成功数量；单个失败不影响其他文件。
        /// </summary>
        public static int GenerateMany(IList<string> paths, string progressTitle = "XML to Prefab")
        {
            var unique = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (paths != null)
            {
                foreach (string raw in paths)
                {
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }

                    string path = raw.Trim().Replace('\\', '/');
                    if (seen.Add(path))
                    {
                        unique.Add(path);
                    }
                }
            }

            if (unique.Count == 0)
            {
                return 0;
            }

            bool showProgress = unique.Count > 1;
            string title = string.IsNullOrEmpty(progressTitle) ? "XML to Prefab" : progressTitle;
            int succeeded = 0;
            int failed = 0;
            int processed = 0;
            bool cancelled = false;
            string lastPrefabPath = null;

            try
            {
                for (int i = 0; i < unique.Count; i++)
                {
                    if (showProgress &&
                        EditorUtility.DisplayCancelableProgressBar(
                            title,
                            $"{i + 1}/{unique.Count}  {unique[i]}",
                            (i + 1f) / unique.Count))
                    {
                        cancelled = true;
                        break;
                    }

                    bool ok;
                    try
                    {
                        ok = UXPBuilder.Build(unique[i]);
                    }
                    catch (Exception e)
                    {
                        ok = false;
                        Log.Error($"unexpected failure while generating '{unique[i]}': {e}");
                    }

                    processed++;
                    if (ok)
                    {
                        succeeded++;
                        if (UXPCompiler.TryGetPrefabPath(unique[i], out string prefabPath, out _))
                        {
                            lastPrefabPath = prefabPath;
                        }
                    }
                    else
                    {
                        failed++;
                    }
                }
            }
            finally
            {
                if (showProgress)
                {
                    EditorUtility.ClearProgressBar();
                }
            }

            if (!string.IsNullOrEmpty(lastPrefabPath))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(lastPrefabPath);
                if (prefab != null)
                {
                    EditorGUIUtility.PingObject(prefab);
                }
            }

            if (cancelled)
            {
                Log.Warn($"manual generation cancelled; " + $"{unique.Count - processed} of {unique.Count} XML file(s) were not processed.");
            }
            else if (failed > 0)
            {
                Log.Warn($"{failed} of {unique.Count} XML file(s) failed " + "during manual generation. Other files were still processed.");
            }
            else if (unique.Count > 1)
            {
                Log.Info($"Generated {succeeded} prefab(s) from {unique.Count} XML file(s).");
            }

            return succeeded;
        }

        void GenerateSelected()
        {
            XmlItem item = SelectedItem;
            if (item == null || !item.OutputValid)
            {
                return;
            }

            GenerateItems(new List<string> { item.AssetPath });
        }

        void GenerateAll()
        {
            int validCount = CountValidItems();
            if (validCount == 0)
            {
                return;
            }

            if (validCount > 1 &&
                !EditorUtility.DisplayDialog(
                    L.T("ed.generate.generate-all-prefabs"),
                    L.T("ed.generate.generate-prefab-all-valid-xml-assets", validCount),
                    L.T("ed.generate.generate-all"),
                    L.T("ed.common.cancel")))
            {
                return;
            }

            var paths = new List<string>(validCount);
            foreach (XmlItem item in _items)
            {
                if (item.OutputValid)
                {
                    paths.Add(item.AssetPath);
                }
            }

            GenerateItems(paths);
        }

        void GenerateItems(List<string> paths)
        {
            if (paths == null || paths.Count == 0)
            {
                return;
            }

            int succeeded = GenerateMany(paths, "XML to Prefab");
            RefreshNow();
            if (succeeded > 0)
            {
                ShowNotification(new GUIContent(L.T("ed.generate.generated-prefab", succeeded)));
            }
        }

        int CountValidItems()
        {
            int count = 0;
            foreach (XmlItem item in _items)
            {
                if (item.OutputValid)
                {
                    count++;
                }
            }

            return count;
        }

        // 行操作 / 文件选择

        void ShowRowContextMenu(XmlItem item)
        {
            var menu = new GenericMenu();
            menu.AddItem(
                new GUIContent(L.T("ed.generate.preview-ui")),
                false,
                () => UXPPreviewWindow.Open(item.AssetPath));
            menu.AddItem(
                new GUIContent(L.T("ed.common.generate-prefab")),
                false,
                () => GenerateItems(new List<string> { item.AssetPath }));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent(L.T("ed.common.ping-xml")), false, () => PingAsset(item.AssetPath));

            if (item.OutputValid && item.PrefabExists)
            {
                menu.AddItem(new GUIContent(L.T("ed.common.ping-prefab")), false, () => PingAsset(item.OutputPath));
                menu.AddItem(new GUIContent(L.T("ed.common.open-prefab")), false, () => OpenPrefab(item.OutputPath));
            }
            else
            {
                menu.AddDisabledItem(new GUIContent(L.T("ed.common.prefab-not-generated")));
            }

            menu.ShowAsContext();
        }

        void BrowseForXml()
        {
            string startFolder = ToAbsolutePath(UXPWatcher.SourceFolder);
            if (!Directory.Exists(startFolder))
            {
                startFolder = Application.dataPath;
            }

            string absolute = EditorUtility.OpenFilePanel("Select XML UI definition", startFolder, "xml");
            if (string.IsNullOrEmpty(absolute))
            {
                return;
            }

            string relative = UXPCompiler.ToProjectRelative(absolute);
            if (relative == null)
            {
                EditorUtility.DisplayDialog(
                    WindowTitle,
                    "The selected XML is outside of the Unity project.",
                    "OK");
                return;
            }

            if (!relative.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog(WindowTitle, L.T("ed.generate.please-select-xml-file"), "OK");
                return;
            }

            if (!File.Exists(absolute))
            {
                EditorUtility.DisplayDialog(WindowTitle, L.T("ed.generate.selected-xml-file-gone"), "OK");
                return;
            }

            string assetPath = relative.Replace('\\', '/');
            if (AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath) == null)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            }

            _search = string.Empty;
            _selectedPath = assetPath;
            RefreshNow();
            Repaint();
        }

        static void PingAsset(string assetPath)
        {
            Object asset = AssetDatabase.LoadAssetAtPath<Object>(assetPath);
            if (asset != null)
            {
                EditorGUIUtility.PingObject(asset);
            }
        }

        static void OpenPrefab(string assetPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab != null)
            {
                AssetDatabase.OpenAsset(prefab);
            }
        }

        // 键盘 / 样式 / 列布局

        void HandleKeyboard()
        {
            Event current = Event.current;
            if (current.type != EventType.KeyDown)
            {
                return;
            }

            if (current.keyCode == KeyCode.F5)
            {
                RefreshNow();
                current.Use();
                return;
            }

            bool searchFocused = string.Equals(
                GUI.GetNameOfFocusedControl(),
                SearchControlName,
                StringComparison.Ordinal);

            if (!searchFocused &&
                (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter) &&
                SelectedItem != null)
            {
                GenerateSelected();
                current.Use();
            }
        }

        void EnsureStyles()
        {
            if (_nameStyle != null)
            {
                return;
            }

            _nameStyle = new GUIStyle(EditorStyles.label)
            {
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
            };

            _pathStyle = new GUIStyle(EditorStyles.miniLabel)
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

            _columnStyle = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
            };

            _columnStatusStyle = new GUIStyle(_columnStyle)
            {
                alignment = TextAnchor.MiddleRight,
            };
        }

        static void GetColumnRects(
            Rect row,
            out Rect nameRect,
            out Rect outputRect,
            out Rect statusRect)
        {
            float nameWidth = Mathf.Clamp(row.width * 0.32f, 150f, 300f);
            nameRect = new Rect(row.x + IconWidth, row.y, nameWidth, row.height);
            statusRect = new Rect(row.xMax - StatusWidth - 4f, row.y, StatusWidth, row.height);

            float outputX = nameRect.xMax + 8f;
            float outputWidth = Mathf.Max(0f, statusRect.x - outputX - 8f);
            outputRect = new Rect(outputX, row.y, outputWidth, row.height);
        }

        static Color StatusColor(XmlItem item)
        {
            if (!item.OutputValid)
            {
                return ErrorColor;
            }

            if (!item.PrefabExists || item.IsOutOfDate)
            {
                return WarningColor;
            }

            return SuccessColor;
        }

        static string BuildRowTooltip(XmlItem item)
        {
            string tooltip = item.AssetPath;
            if (item.OutputValid)
            {
                tooltip += "\n-> " + item.OutputPath;
            }
            else
            {
                tooltip += "\n" + item.OutputError;
            }

            tooltip += "\n" + item.StatusTooltip;
            if (item.Watched)
            {
                tooltip += $"\nAuto-generates on save ({UXPWatcher.SourceFolder}).";
            }

            return tooltip;
        }

        // 选中项 / 路径工具

        XmlItem SelectedItem
        {
            get
            {
                if (string.IsNullOrEmpty(_selectedPath))
                {
                    return null;
                }

                foreach (XmlItem item in _items)
                {
                    if (string.Equals(item.AssetPath, _selectedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        return item;
                    }
                }

                return null;
            }
        }

        static string ToAbsolutePath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return string.Empty;
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.Combine(projectRoot, assetPath.Replace('/', Path.DirectorySeparatorChar));
        }

        static DateTime GetWriteTimeUtc(string absolutePath)
        {
            try
            {
                return File.Exists(absolutePath) ? File.GetLastWriteTimeUtc(absolutePath) : DateTime.MinValue;
            }
            catch (Exception)
            {
                return DateTime.MinValue;
            }
        }

        static string FormatTime(DateTime utc)
        {
            return utc == DateTime.MinValue
                ? "unknown"
                : utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        }

        // 列表数据

        sealed class XmlItem
        {
            public string AssetPath;
            public string FileName;
            public bool Watched;
            public string OutputPath;
            public string OutputError;
            public bool PrefabExists;
            public DateTime XmlWriteTimeUtc;
            public DateTime PrefabWriteTimeUtc;

            public bool OutputValid =>
                string.IsNullOrEmpty(OutputError) && !string.IsNullOrEmpty(OutputPath);

            public bool IsOutOfDate =>
                PrefabExists && XmlWriteTimeUtc != DateTime.MinValue &&
                XmlWriteTimeUtc > PrefabWriteTimeUtc.AddSeconds(1);

            public string Status
            {
                get
                {
                    if (!OutputValid)
                    {
                        return "Invalid XML";
                    }

                    if (!PrefabExists)
                    {
                        return "Not generated";
                    }

                    return IsOutOfDate ? "Out of date" : "Up to date";
                }
            }

            public string StatusTooltip
            {
                get
                {
                    if (!OutputValid)
                    {
                        return string.IsNullOrEmpty(OutputError) ? "Invalid XML definition." : OutputError;
                    }

                    if (!PrefabExists)
                    {
                        return "Prefab does not exist yet: " + OutputPath;
                    }

                    if (IsOutOfDate)
                    {
                        return $"XML modified {FormatTime(XmlWriteTimeUtc)}, " +
                               $"prefab modified {FormatTime(PrefabWriteTimeUtc)}.";
                    }

                    return L.T("ed.generate.prefab-up-to-date");
                }
            }

            public static XmlItem Create(string assetPath)
            {
                var item = new XmlItem
                {
                    AssetPath = assetPath,
                    FileName = Path.GetFileName(assetPath),
                    Watched = UXPWatcher.IsWatchedXml(assetPath),
                    XmlWriteTimeUtc = GetWriteTimeUtc(ToAbsolutePath(assetPath)),
                };

                try
                {
                    if (UXPCompiler.TryGetPrefabPath(assetPath, out string prefabPath, out string error))
                    {
                        item.OutputPath = prefabPath;
                        string absolutePrefab = ToAbsolutePath(prefabPath);
                        item.PrefabExists = File.Exists(absolutePrefab);
                        if (item.PrefabExists)
                        {
                            item.PrefabWriteTimeUtc = GetWriteTimeUtc(absolutePrefab);
                        }
                    }
                    else
                    {
                        item.OutputError = string.IsNullOrEmpty(error)
                            ? "Unable to resolve the output prefab path."
                            : error;
                    }
                }
                catch (Exception e)
                {
                    item.OutputError = "Failed to inspect XML: " + e.Message;
                }

                return item;
            }
        }
    }

    // 工程窗口右键菜单入口：选中一个或多个 XML 后调用 GenerateMany。

    /// <summary>
    /// 工程窗口右键菜单入口：把当前选中的一个或多个 XML 交给生成窗口批量编译成 Prefab。
    /// 菜单项只在选中项里存在有效 XML 时可用。
    /// </summary>
    public static class UXPContextMenu
    {
        public const string MenuPath = UXPMenu.ContextGenerate;

        [MenuItem(MenuPath, false, 30)]
        static void GenerateFromSelection()
        {
            List<string> paths = GetSelectedXmlPaths();
            if (paths.Count == 0)
            {
                return;
            }

            UXPWindow.GenerateMany(paths, "XML to Prefab");
            UXPWindow.RefreshOpenWindows();
        }

        [MenuItem(MenuPath, true, 30)]
        static bool ValidateGenerateFromSelection()
        {
            return CanGenerateFromSelection();
        }

        public static bool CanGenerateFromSelection()
        {
            return GetSelectedXmlPaths().Count > 0;
        }

        public static List<string> GetSelectedXmlPaths()
        {
            var paths = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string guid in Selection.assetGUIDs)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (UXPWindow.IsXmlAssetPath(path) && seen.Add(path))
                {
                    paths.Add(path);
                }
            }

            // 通过脚本选中时 assetGUIDs 可能为空，兜底读取 activeObject。
            if (paths.Count == 0 && Selection.activeObject != null)
            {
                string path = AssetDatabase.GetAssetPath(Selection.activeObject);
                if (UXPWindow.IsXmlAssetPath(path) && seen.Add(path))
                {
                    paths.Add(path);
                }
            }

            paths.Sort(StringComparer.OrdinalIgnoreCase);
            return paths;
        }
    }
}
