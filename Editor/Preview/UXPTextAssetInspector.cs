// XML UI 资产的 Inspector：底部显示实时 UGUI 预览，XML 保存后自动重建。
// 只接管源目录（Settings.SourceFolder）内的 .xml；其它 TextAsset 保持只读文本视图，
// 不显示任何生成 / 校验入口，避免影响 json / csv / txt。可在工程设置里整体关闭接管。
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using L = Azur.UXP.UXPEditorText;

namespace Azur.UXP
{
    /// <summary>
    /// TextAsset 的自定义 Inspector：对源目录内的 .xml 资产显示实时 UGUI 预览、
    /// 生成与校验入口以及源文本；其它 TextAsset 保持原生只读文本视图。
    /// 接管行为可在工程设置里整体关闭。
    /// </summary>
    [CustomEditor(typeof(TextAsset))]
    [CanEditMultipleObjects]
    public sealed class UXPTextAssetInspector : Editor
    {
        const double FileCheckInterval = 0.4;
        const double RebuildDebounce = 0.25;

        UXPPreviewRenderer _renderer;
        UXPCompiler.PreviewBuildResult _build;
        string _assetPath;
        string _lastStamp;
        string _pendingStamp;
        string _error;
        string _schemaMessage;
        readonly List<string> _warnings = new List<string>();

        bool _dirty = true;
        double _dirtySince;
        double _nextFileCheck;
        Vector2 _sourceScroll;
        bool _showSource;
        bool _showWarnings = true;
        UXPBackground _background = UXPBackground.Checker;

        /// <summary>
        /// 只有源目录里的 .xml 才走预览；其它 TextAsset 保持默认只读视图。
        /// </summary>
        bool IsXml =>
            UXPSettings.Instance.EnableTextAssetInspector &&
            UXPWatcher.IsWatchedXml(_assetPath);

        void OnEnable()
        {
            _assetPath = AssetDatabase.GetAssetPath(target);
            _dirty = true;
            _dirtySince = 0d;
            _lastStamp = null;
            _pendingStamp = null;
            _nextFileCheck = 0d;
            EditorApplication.update += Tick;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            _build?.Dispose();
            _build = null;
            DisposeRenderer();
        }

        public override void OnInspectorGUI()
        {
            if (!IsXml)
            {
                // 非源目录资产（json / csv / txt / 其它 XML）保持原生的只读文本视图。
                DrawPlainTextAsset();
                return;
            }

            if (targets.Length > 1)
            {
                EditorGUILayout.HelpBox(L.T("ed.textasset.select-single-xml-file-preview-ui"), MessageType.Info);
                return;
            }

            CheckStamp();
            DrawXmlToolbar();
            DrawXmlStatus();
            DrawWarnings();
            DrawSourceFoldout();
        }

        void DrawXmlToolbar()
        {
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(_build == null && !string.IsNullOrEmpty(_error)))
            {
                if (GUILayout.Button(new GUIContent(L.T("ed.common.generate-prefab"), L.T("ed.textasset.build-save-prefab-xml")),
                        EditorStyles.miniButtonLeft))
                {
                    GeneratePrefab();
                }
            }

            if (GUILayout.Button(new GUIContent(L.T("ed.textasset.preview-window"), L.T("ed.textasset.open-dockable-xml-ui-preview-window")),
                    EditorStyles.miniButtonMid))
            {
                UXPPreviewWindow.Open(_assetPath);
            }

            if (GUILayout.Button(new GUIContent(L.T("ed.common.validate-xsd"), L.T("ed.textasset.validate-xsd-tooltip")),
                    EditorStyles.miniButtonMid))
            {
                ValidateSchema();
            }

            if (GUILayout.Button(new GUIContent(L.T("ed.common.refresh"), L.T("ed.textasset.rebuild-preview-immediately")),
                    EditorStyles.miniButtonRight))
            {
                ForceRebuild();
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(L.T("ed.common.background"), EditorStyles.miniLabel, GUILayout.Width(70f));
            _background = (UXPBackground)EditorGUILayout.EnumPopup(_background);
            if (_renderer != null)
            {
                _renderer.SetBackground(_background);
                Repaint();
            }

            EditorGUILayout.EndHorizontal();
        }

        void DrawXmlStatus()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            if (!string.IsNullOrEmpty(_error))
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }
            else if (_build != null)
            {
                EditorGUILayout.LabelField(
                    $"UI tree: {_build.NodeCount} node(s), {_build.ComponentCount} component(s), " +
                    $"{_build.AssetCount} asset(s)" + (_warnings.Count > 0 ? $", {_warnings.Count} warning(s)" : string.Empty),
                    EditorStyles.miniLabel);
            }
            else
            {
                EditorGUILayout.LabelField(L.T("ed.textasset.preview-being-prepared"), EditorStyles.miniLabel);
            }

            if (!string.IsNullOrEmpty(_build?.PrefabPath))
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Prefab", EditorStyles.miniLabel, GUILayout.Width(44f));
                EditorGUILayout.SelectableLabel(
                    _build.PrefabPath,
                    EditorStyles.textField,
                    GUILayout.Height(17f),
                    GUILayout.ExpandWidth(true));
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.LabelField(GetPrefabStatusText(), EditorStyles.miniLabel);
            }

            if (!string.IsNullOrEmpty(_schemaMessage))
            {
                EditorGUILayout.HelpBox(_schemaMessage, _schemaMessage.StartsWith("XSD OK", StringComparison.Ordinal)
                    ? MessageType.Info
                    : MessageType.Warning);
            }

            EditorGUILayout.EndVertical();
        }

        void DrawWarnings()
        {
            if (_warnings.Count == 0)
            {
                return;
            }

            _showWarnings = EditorGUILayout.Foldout(
                _showWarnings,
                $"Warnings ({_warnings.Count})",
                true);
            if (!_showWarnings)
            {
                return;
            }

            EditorGUI.indentLevel++;
            foreach (string warning in _warnings)
            {
                EditorGUILayout.HelpBox(warning, MessageType.Warning);
            }

            EditorGUI.indentLevel--;
        }

        void DrawSourceFoldout()
        {
            _showSource = EditorGUILayout.Foldout(_showSource, "XML Source", true);
            if (!_showSource)
            {
                return;
            }

            TextAsset asset = target as TextAsset;
            string text = asset == null ? string.Empty : asset.text;

            _sourceScroll = EditorGUILayout.BeginScrollView(
                _sourceScroll,
                GUILayout.MinHeight(140f),
                GUILayout.MaxHeight(480f),
                GUILayout.ExpandHeight(true));
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextArea(text, EditorStyles.textArea, GUILayout.ExpandHeight(true));
            }

            EditorGUILayout.EndScrollView();
        }

        void DrawPlainTextAsset()
        {
            TextAsset asset = target as TextAsset;
            if (asset == null)
            {
                return;
            }

            EditorGUILayout.LabelField("Text Asset", EditorStyles.boldLabel);
            _sourceScroll = EditorGUILayout.BeginScrollView(
                _sourceScroll,
                GUILayout.MinHeight(120f),
                GUILayout.ExpandHeight(true));
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextArea(asset.text, EditorStyles.textArea, GUILayout.ExpandHeight(true));
            }

            EditorGUILayout.EndScrollView();
        }

        public override bool HasPreviewGUI()
        {
            return targets.Length == 1 && IsXml;
        }

        public override GUIContent GetPreviewTitle()
        {
            return new GUIContent("UI Preview");
        }

        public override void OnPreviewSettings()
        {
            if (GUILayout.Button(new GUIContent(L.T("ed.common.refresh"), L.T("ed.textasset.rebuild-preview-immediately")),
                    EditorStyles.toolbarButton, GUILayout.Width(58f)))
            {
                ForceRebuild();
            }

            if (GUILayout.Button(new GUIContent(L.T("ed.textasset.window"), L.T("ed.textasset.open-dockable-preview-window")),
                    EditorStyles.toolbarButton, GUILayout.Width(54f)))
            {
                UXPPreviewWindow.Open(_assetPath);
            }
        }

        public override void OnPreviewGUI(Rect r, GUIStyle background)
        {
            if (Event.current.type == EventType.Repaint && IsXml)
            {
                CheckStamp();
                if (_dirty && CanRebuildNow())
                {
                    RebuildPreview();
                }
            }

            DrawCustomPreview(r);
        }

        void DrawCustomPreview(Rect r)
        {
            if (r.width <= 4f || r.height <= 4f)
            {
                return;
            }

            UXPUtility.DrawBackground(r, _background);

            if (_renderer == null || _renderer.Texture == null)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    EditorGUI.HelpBox(
                        new Rect(r.x + 6f, r.y + 6f, r.width - 12f, 36f),
                        string.IsNullOrEmpty(_error) ? "Preparing preview..." : _error,
                        string.IsNullOrEmpty(_error) ? MessageType.Info : MessageType.Error);
                }

                return;
            }

            Rect display = UXPUtility.FitRect(r, _renderer.Width, _renderer.Height);
            UXPUtility.DrawPreviewTexture(display, _renderer.Texture);

            if (Event.current.type == EventType.Repaint)
            {
                DrawPreviewBadge(display, new Rect(r.x + 6f, r.y + 6f, r.width - 12f, 18f));

                if (!string.IsNullOrEmpty(_error))
                {
                    EditorGUI.HelpBox(
                        new Rect(r.x + 6f, r.yMax - 42f, r.width - 12f, 36f),
                        _error,
                        MessageType.Error);
                }
            }
        }

        void DrawPreviewBadge(Rect display, Rect badgeRect)
        {
            string text = $"{_renderer.Width} x {_renderer.Height}";
            if (_build != null)
            {
                text += $"   {_build.NodeCount} nodes";
            }

            var style = new GUIStyle(EditorStyles.miniLabel)
            {
                normal = { textColor = new Color(1f, 1f, 1f, 0.92f) },
                padding = new RectOffset(6, 6, 1, 1),
            };

            Vector2 size = style.CalcSize(new GUIContent(text));
            var box = new Rect(
                display.x + 4f,
                display.y + 4f,
                Mathf.Min(size.x + 4f, display.width - 8f),
                Mathf.Min(18f, display.height - 8f));
            EditorGUI.DrawRect(box, new Color(0f, 0f, 0f, 0.55f));
            GUI.Label(box, text, style);
        }

        void Tick()
        {
            if (!IsXml || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            if (_renderer != null && _renderer.SceneChanged)
            {
                DisposeRenderer();
                _lastStamp = null;
                _pendingStamp = null;
                _dirty = true;
                _dirtySince = 0d;
                RebuildPreview();
                Repaint();
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (now < _nextFileCheck)
            {
                return;
            }

            _nextFileCheck = now + FileCheckInterval;
            CheckStamp();

            if (_dirty)
            {
                Repaint();
            }
        }

        void CheckStamp()
        {
            if (!IsXml)
            {
                return;
            }

            string stamp = UXPUtility.GetFileStamp(_assetPath);
            if (stamp == _lastStamp || stamp == _pendingStamp)
            {
                return;
            }

            _pendingStamp = stamp;
            _dirty = true;
            _dirtySince = EditorApplication.timeSinceStartup;
        }

        bool CanRebuildNow()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return false;
            }

            return _dirtySince <= 0d ||
                   EditorApplication.timeSinceStartup - _dirtySince >= RebuildDebounce;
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
            if (!IsXml)
            {
                return;
            }

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            string stamp = UXPUtility.GetFileStamp(_assetPath);

            if (!File.Exists(UXPUtility.ToAbsolutePath(_assetPath)))
            {
                _error = $"Source XML not found: {_assetPath}";
                _lastStamp = stamp;
                _pendingStamp = null;
                _dirty = false;
                EnsureFallbackRenderer();
                return;
            }

            if (!UXPBuilder.TryBuildPreview(_assetPath, out UXPCompiler.PreviewBuildResult result, out string error))
            {
                _error = error;
                _lastStamp = stamp;
                _pendingStamp = null;
                _dirty = false;
                EnsureFallbackRenderer();
                return;
            }

            UXPUtility.ChooseResolution(result.Root, UXPUtility.InspectorPreviewDimension, out int width, out int height);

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
        }

        void EnsureFallbackRenderer()
        {
            if (_renderer != null)
            {
                return;
            }

            _renderer = new UXPPreviewRenderer(960, 540, _background);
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

        void GeneratePrefab()
        {
            int generated = UXPWindow.GenerateMany(new List<string> { _assetPath }, "XML to Prefab");
            if (generated > 0 && _build != null && !string.IsNullOrEmpty(_build.PrefabPath))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(_build.PrefabPath);
                if (prefab != null)
                {
                    EditorGUIUtility.PingObject(prefab);
                }
            }

            _lastStamp = null;
            _pendingStamp = null;
            _dirty = true;
            _dirtySince = 0d;
            Repaint();
        }

        void ValidateSchema()
        {
            if (UXPSchema.Validate(_assetPath, out List<string> errors, out List<string> warnings))
            {
                _schemaMessage = $"XSD OK: {_assetPath}" +
                                 (warnings.Count > 0
                                     ? L.T("ed.common.schema-warning", warnings.Count)
                                     : string.Empty);
                Log.Info($"XSD OK: {_assetPath}" + (warnings.Count > 0 ? $" ({warnings.Count} schema warning(s))" : string.Empty));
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

        string GetPrefabStatusText()
        {
            if (_build == null || string.IsNullOrEmpty(_build.PrefabPath))
            {
                return "Prefab: unknown";
            }

            string absolute = UXPUtility.ToAbsolutePath(_build.PrefabPath);
            if (!File.Exists(absolute))
            {
                return "Prefab: not generated yet";
            }

            DateTime xmlTime = UXPUtility.GetFileWriteTimeUtc(_assetPath);
            DateTime prefabTime = File.GetLastWriteTimeUtc(absolute);
            return xmlTime > prefabTime.AddSeconds(1)
                ? "Prefab: out of date"
                : "Prefab: up to date";
        }
    }
}
