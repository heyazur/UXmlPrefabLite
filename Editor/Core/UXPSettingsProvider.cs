// UXPSettingsProvider.cs —— Project Settings 面板：编辑目录、默认字体和自定义组件。
// 配置存放在 ScriptableObject 资产里，随工程一起提交；没有资产时现场创建。

using System;
using UnityEditor;
using UnityEngine;
using L = Azur.UXP.UXPEditorText;

namespace Azur.UXP
{
    /// <summary>
    /// Project Settings 面板：在 Project Settings/UXML Prefab 下编辑目录、默认字体、自定义组件与多语言配置。
    /// 没有配置资产时给出创建入口，并展示内置默认目录。
    /// </summary>
    public static class UXPSettingsProvider
    {
        public const string ProviderPath = "Project/UXML Prefab";

        static UXPSettings s_cached;
        static SerializedObject s_serialized;

        [SettingsProvider]
        public static SettingsProvider CreateProvider()
        {
            return new SettingsProvider(ProviderPath, SettingsScope.Project)
            {
                label = "UXML Prefab",
                guiHandler = _ => Draw(),
                keywords = new[] { "xml", "ui", "prefab", "ugui", "生成", "字体", "目录", "language", "locale" },
            };
        }

        [MenuItem(UXPMenu.Settings, false, 1004)]
        static void OpenSettings()
        {
            SettingsService.OpenProjectSettings(ProviderPath);
        }

        static void Draw()
        {
            // 本面板自己绘制分区标题；[LHeader] 只服务配置资产的默认 Inspector。
            // 某些 Unity 版本会在 PropertyField 里把装饰器再画一次，这里统一抑制，
            // 避免 Project Settings 出现两条同名标题。
            LHeaderDrawer.Suppress = true;
            try
            {
                DrawPanel();
            }
            finally
            {
                LHeaderDrawer.Suppress = false;
            }
        }

        static void DrawPanel()
        {
            // 界面语言放在最前面：没有配置文件时也要能切，否则第一眼是哪种语言就定死了。
            DrawEditorLanguage();
            EditorGUILayout.Space();

            UXPSettings asset = UXPSettings.FindAsset();
            if (asset == null)
            {
                EditorGUILayout.HelpBox(
                    L.T("ed.settings.no-settings-asset") + "\n" +
                    L.T("ed.settings.source-folder") + "  " + UXPSettings.DefaultSourceFolder + "\n" +
                    L.T("ed.settings.output-folder") + " " + UXPSettings.DefaultOutputFolder + "\n" +
                    L.T("ed.settings.art-folder") + " " + UXPSettings.DefaultArtFolder,
                    MessageType.Info);

                if (GUILayout.Button(L.T("ed.settings.create-settings-asset")))
                {
                    asset = UXPSettings.GetOrCreateAsset();
                    UXPSettings.Invalidate();
                }

                EditorGUILayout.Space();
            }

            if (asset == null)
            {
                DrawDefaultsPreview();
                return;
            }

            if (s_cached != asset)
            {
                s_cached = asset;
                s_serialized = new SerializedObject(asset);
            }

            s_serialized.Update();
            EditorGUI.BeginChangeCheck();

            EditorGUILayout.LabelField(L.T("ed.settings.section.folders"), EditorStyles.boldLabel);
            DrawFolderField(L.T("ed.settings.source-folder.label"), "sourceFolder", UXPSettings.DefaultSourceFolder);
            DrawFolderField(L.T("ed.settings.output-folder.label"), "outputFolder", UXPSettings.DefaultOutputFolder);
            DrawFolderField(L.T("ed.settings.art-folder.label"), "artFolder", UXPSettings.DefaultArtFolder);
            DrawFolderField(L.T("ed.settings.template-folder.label"), "templateFolder", UXPSettings.DefaultTemplateFolder);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(L.T("ed.settings.section.generation"), EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(s_serialized.FindProperty("autoGenerateOnSave"),
                new GUIContent(L.T("ed.settings.auto-generate-on-save.label"), L.T("ed.settings.off-generate-manually-menu-window")));
            EditorGUILayout.PropertyField(s_serialized.FindProperty("enableTextAssetInspector"),
                new GUIContent(L.T("ed.settings.text-asset-inspector.label"), L.T("ed.settings.off-source-xml-shows-read-only")));

            EditorGUILayout.PropertyField(s_serialized.FindProperty("defaultFont"),
                new GUIContent(L.T("ed.settings.default-font.label"), L.T("ed.settings.used-legacy-text-font-leave-empty")));

            Type tmpFontType = UXPComponentRegistry.FindType("TMPro.TMP_FontAsset");
            if (tmpFontType != null)
            {
                EditorGUILayout.PropertyField(s_serialized.FindProperty("defaultTmpFont"),
                    new GUIContent(L.T("ed.settings.default-tmp-font.label"), L.T("ed.settings.used-textmeshpro-font-leave-empty-tmp")));
            }
            else
            {
                EditorGUILayout.HelpBox(L.T("ed.settings.tmp-not-detected"), MessageType.None);
            }

            EditorGUILayout.Space();

            // 自定义组件白名单 / 多语言 / 批处理都是专业版能力；Lite 版只显示一段升级说明，
            // 避免出现“面板里有开关、实际不起作用”的假功能。
            if (UXPEdition.ProBuild)
            {
                EditorGUILayout.LabelField(L.T("ed.settings.section.custom-components"), EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(
                    L.T("ed.settings.custom-components-help"),
                    MessageType.None);
                EditorGUILayout.PropertyField(s_serialized.FindProperty("customComponents"), true);

                EditorGUILayout.Space();
                EditorGUILayout.LabelField(L.T("ed.settings.section.localization"), EditorStyles.boldLabel);
                DrawLanguageTableField();
                EditorGUILayout.PropertyField(s_serialized.FindProperty("language"),
                    new GUIContent(L.T("ed.settings.build-language.label"), L.T("ed.settings.build-language.tooltip")));

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(L.T("ed.settings.export-keys-csv")))
                    {
                        EditorApplication.ExecuteMenuItem(UXPMenu.LocalizationExport);
                    }

                    if (GUILayout.Button(L.T("ed.settings.validate-coverage")))
                    {
                        EditorApplication.ExecuteMenuItem(UXPMenu.LocalizationValidate);
                    }
                }

                EditorGUILayout.Space();
                EditorGUILayout.LabelField(L.T("ed.settings.section.prompts"), EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(L.T("ed.settings.prompt-config-help"), MessageType.None);
                DrawFolderField(L.T("ed.settings.prompt-config-folder.label"), "promptConfigFolder",
                    UXPSettings.DefaultPromptConfigFolder);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(L.T("ed.settings.export-prompt-config")))
                    {
                        EditorApplication.ExecuteMenuItem(UXPMenu.PromptExportConfig);
                    }

                    if (GUILayout.Button(L.T("ed.settings.open-prompt-config-folder")))
                    {
                        string promptFolder = asset.PromptConfigFolder;
                        if (UXPPaths.EnsureFolder(promptFolder))
                        {
                            Selection.activeObject = AssetDatabase.LoadAssetAtPath<DefaultAsset>(promptFolder);
                            EditorGUIUtility.PingObject(Selection.activeObject);
                        }
                        else
                        {
                            Log.Warn("cannot create the prompt config folder: " + promptFolder);
                        }
                    }
                }

                EditorGUILayout.Space();
                EditorGUILayout.LabelField(L.T("ed.settings.section.batch"), EditorStyles.boldLabel);
                EditorGUILayout.PropertyField(s_serialized.FindProperty("snapshotFolder"),
                    new GUIContent(L.T("ed.settings.snapshot-folder.label"), L.T("ed.settings.snapshot-folder.tooltip")));
            }
            else
            {
                EditorGUILayout.HelpBox(
                    string.Format(
                        L.T("ed.settings.trial-build-scope"),
                        UXPEdition.ProductName),
                    MessageType.Info);
            }

            if (EditorGUI.EndChangeCheck())
            {
                s_serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(asset);
                UXPSettings.Invalidate();
                s_cached = asset;
                s_serialized = new SerializedObject(asset);
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(L.T("ed.settings.reload-settings")))
                {
                    UXPSettings.Invalidate();
                    s_cached = null;
                }

                if (GUILayout.Button(L.T("ed.settings.open-source-folder")))
                {
                    string folder = asset.SourceFolder;
                    if (AssetDatabase.IsValidFolder(folder))
                    {
                        Selection.activeObject = AssetDatabase.LoadAssetAtPath<DefaultAsset>(folder);
                        EditorGUIUtility.PingObject(Selection.activeObject);
                    }
                }

                if (GUILayout.Button(L.T("ed.settings.open-settings-asset")))
                {
                    Selection.activeObject = asset;
                    EditorGUIUtility.PingObject(asset);
                }
            }
        }

        /// <summary>
        /// 界面语言：只影响插件 UI，保存在 EditorPrefs（按用户）。
        /// </summary>
        static void DrawEditorLanguage()
        {
            string[] options = { L.T("ed.settings.system"), "中文", "English" };
            UXPEditorLanguage mode = UXPEditorText.Mode;
            int picked = EditorGUILayout.Popup(
                new GUIContent(L.T("ed.settings.editor-language.label"), L.T("ed.settings.editor-language.tooltip")),
                (int)mode,
                options);
            if (picked != (int)mode)
            {
                UXPEditorText.Mode = (UXPEditorLanguage)picked;
            }
        }

        /// <summary>
        /// 语言表用对象选择：只接受 TextAsset（.csv 会被 Unity 导入成 TextAsset）。
        /// </summary>
        static void DrawLanguageTableField()
        {
            SerializedProperty property = s_serialized.FindProperty("languageTable");
            string current = property.stringValue;
            var asset = string.IsNullOrEmpty(current)
                ? null
                : AssetDatabase.LoadAssetAtPath<TextAsset>(current);

            var next = (TextAsset)EditorGUILayout.ObjectField(
                new GUIContent(L.T("ed.settings.language-table.label"), L.T("ed.settings.language-table.tooltip")),
                asset,
                typeof(TextAsset),
                false);

            string path = next == null ? string.Empty : AssetDatabase.GetAssetPath(next);
            if (string.Equals(path, current, StringComparison.Ordinal))
            {
                return;
            }

            if (!string.IsNullOrEmpty(path) &&
                !path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) &&
                !path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                Log.Warn($"language table must be a .csv file; ignoring '{path}'");
                return;
            }

            property.stringValue = path;
        }

        static void DrawFolderField(string label, string propertyName, string fallback)
        {
            SerializedProperty property = s_serialized.FindProperty(propertyName);
            string current = property.stringValue;
            string value = EditorGUILayout.TextField(label, current);
            if (string.Equals(value, current, StringComparison.Ordinal))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                property.stringValue = fallback;
                return;
            }

            // 非法输入不写入资产：保持原值，下一次重绘自动回退。
            if (UXPPaths.IsValidFolder(value, out string error))
            {
                property.stringValue = UXPPaths.NormalizeAssetPath(value);
            }
            else
            {
                Log.Warn($"{propertyName}: {error}");
            }
        }

        static void DrawDefaultsPreview()
        {
            EditorGUILayout.LabelField(L.T("ed.settings.builtin-defaults"), EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField(L.T("ed.settings.source-folder"), UXPSettings.DefaultSourceFolder);
                EditorGUILayout.TextField(L.T("ed.settings.output-folder"), UXPSettings.DefaultOutputFolder);
                EditorGUILayout.TextField(L.T("ed.settings.art-folder"), UXPSettings.DefaultArtFolder);
            }
        }
    }

    /// <summary>
    /// 自定义组件条目的绘制器：四行字段各自带本地化标签与悬停提示。
    /// 文本来自编辑器词表（ed.settings.custom-component.*），不读 [Tooltip] 的字面量。
    /// </summary>
    [CustomPropertyDrawer(typeof(UXPCustomComponent))]
    sealed class UXPCustomComponentDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            float line = EditorGUIUtility.singleLineHeight;
            float gap = EditorGUIUtility.standardVerticalSpacing;
            Rect rect = new Rect(position.x, position.y, position.width, line);

            DrawField(rect, property, "name",
                L.T("ed.settings.custom-component.name.label"), L.T("ed.settings.custom-component.name.tooltip"));
            rect.y += line + gap;
            DrawField(rect, property, "typeName",
                L.T("ed.settings.custom-component.type.label"), L.T("ed.settings.custom-component.type.tooltip"));
            rect.y += line + gap;
            DrawField(rect, property, "category",
                L.T("ed.settings.custom-component.category.label"), L.T("ed.settings.custom-component.category.tooltip"));
            rect.y += line + gap;
            DrawField(rect, property, "note",
                L.T("ed.settings.custom-component.note.label"), L.T("ed.settings.custom-component.note.tooltip"));

            EditorGUI.EndProperty();
        }

        static void DrawField(Rect rect, SerializedProperty property, string name, string label, string tooltip)
        {
            SerializedProperty field = property.FindPropertyRelative(name);
            if (field != null)
            {
                EditorGUI.PropertyField(rect, field, new GUIContent(label, tooltip));
            }
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float line = EditorGUIUtility.singleLineHeight;
            float gap = EditorGUIUtility.standardVerticalSpacing;
            return line * 4f + gap * 3f;
        }
    }
}
