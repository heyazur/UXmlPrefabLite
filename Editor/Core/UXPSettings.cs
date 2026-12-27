// UXPSettings.cs —— 工程级配置：目录、默认字体、自定义组件、多语言与批处理输出。
// 配置保存在 ScriptableObject 资产里，随工程提交；资产缺失时使用内置默认值，插件仍可独立工作。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Azur.UXP
{
    /// <summary>
    /// 工程自定义组件：把项目自己的 UI 脚本接入白名单。
    /// </summary>
    [Serializable]
    public sealed class UXPCustomComponent
    {
        [LTooltip("ed.settings.custom-component.name.tooltip")]
        public string name;

        [LTooltip("ed.settings.custom-component.type.tooltip")]
        public string typeName;

        [LTooltip("ed.settings.custom-component.category.tooltip")]
        public string category = "项目组件";

        [LTooltip("ed.settings.custom-component.note.tooltip")]
        public string note;
    }

    /// <summary>
    /// 工程配置。修改后立即生效（属性读取时归一化，不做缓存）。
    /// 通过 Project Settings/UXML Prefab 或菜单创建资产。
    /// </summary>
    public sealed class UXPSettings : ScriptableObject
    {
        public const string AssetFileName = "UXPSettings.asset";
        const string AssetNameFilter = "UXPSettings";
        /// <summary>
        /// 配置资产默认放在产品根目录（Lite / Pro 各自一份），避免写进别的安装目录。
        /// </summary>
        public static string DefaultAssetFolder => UXPEdition.PackageRoot;
        public const string DefaultSourceFolder = "Assets/UI/Source";
        public const string DefaultOutputFolder = "Assets/UI/Generated";
        public const string DefaultArtFolder = "Assets/UI/Art";
        public const string DefaultTemplateFolder = "Assets/UI/Templates";
        public const string DefaultPromptConfigFolder = "Assets/UI/Prompts";
        public const string DefaultSnapshotFolder = "Logs/UXP/Snapshots";

        static UXPSettings s_instance;

        [LHeader("ed.settings.section.folders")]
        [LTooltip("ed.settings.source-folder.tooltip")]
        [SerializeField] string sourceFolder = DefaultSourceFolder;

        [LTooltip("ed.settings.output-folder.tooltip")]
        [SerializeField] string outputFolder = DefaultOutputFolder;

        [LTooltip("ed.settings.art-folder.tooltip")]
        [SerializeField] string artFolder = DefaultArtFolder;

        [LTooltip("ed.settings.template-folder.tooltip")]
        [SerializeField] string templateFolder = DefaultTemplateFolder;

        [LHeader("ed.settings.section.generation")]
        [LTooltip("ed.settings.auto-generate-on-save.tooltip")]
        [SerializeField] bool autoGenerateOnSave = true;

        [LTooltip("ed.settings.text-asset-inspector.tooltip")]
        [SerializeField] bool enableTextAssetInspector = true;

        [LTooltip("ed.settings.default-font.tooltip")]
        [SerializeField] Font defaultFont;

        [LTooltip("ed.settings.default-tmp-font.tooltip")]
        [SerializeField] UnityEngine.Object defaultTmpFont;

        [LHeader("ed.settings.section.custom-components")]
        [LTooltip("ed.settings.custom-components.tooltip")]
        [SerializeField] List<UXPCustomComponent> customComponents =
            new List<UXPCustomComponent>();

        [LHeader("ed.settings.section.localization")]
        [LTooltip("ed.settings.language-table.tooltip")]
        [SerializeField] string languageTable = string.Empty;

        [LTooltip("ed.settings.build-language.tooltip")]
        [SerializeField] string language = "zh-Hans";

        [LHeader("ed.settings.section.prompts")]
        [LTooltip("ed.settings.prompt-config-folder.tooltip")]
        [SerializeField] string promptConfigFolder = DefaultPromptConfigFolder;

        [LHeader("ed.settings.section.batch-snapshots")]
        [LTooltip("ed.settings.snapshot-folder.tooltip")]
        [SerializeField] string snapshotFolder = DefaultSnapshotFolder;

        // 读取

        /// <summary>
        /// 当前生效的配置；没有资产时返回进程内默认实例（不写盘）。
        /// </summary>
        public static UXPSettings Instance
        {
            get
            {
                if (s_instance != null)
                {
                    return s_instance;
                }

                s_instance = FindAsset();
                if (s_instance == null)
                {
                    s_instance = CreateInstance<UXPSettings>();
                    s_instance.hideFlags = HideFlags.DontSave;
                }

                return s_instance;
            }
        }

        public static bool HasAsset => FindAsset() != null;

        public string SourceFolder => UXPPaths.NormalizeFolder(sourceFolder, DefaultSourceFolder);
        public string OutputFolder => UXPPaths.NormalizeFolder(outputFolder, DefaultOutputFolder);
        public string ArtFolder => UXPPaths.NormalizeFolder(artFolder, DefaultArtFolder);
        public string TemplateFolder => UXPPaths.NormalizeFolder(templateFolder, DefaultTemplateFolder);
        public string SnapshotFolder => string.IsNullOrWhiteSpace(snapshotFolder) ? DefaultSnapshotFolder : snapshotFolder.Trim();
        public bool AutoGenerateOnSave => autoGenerateOnSave;
        public bool EnableTextAssetInspector => enableTextAssetInspector;
        public Font DefaultFont => defaultFont != null ? defaultFont : UXPFonts.BuiltinFont;
        public UnityEngine.Object DefaultTmpFont => defaultTmpFont;
        public IReadOnlyList<UXPCustomComponent> CustomComponents => customComponents;
        public string LanguageTable => UXPPaths.NormalizeAssetPath(languageTable);
        public string Language => string.IsNullOrWhiteSpace(language) ? "zh-Hans" : language.Trim();
        public string PromptConfigFolder => UXPPaths.NormalizeFolder(promptConfigFolder, DefaultPromptConfigFolder);

        // 资产管理

        public static string DefaultAssetPath => DefaultAssetFolder + "/" + AssetFileName;

        public static UXPSettings FindAsset()
        {
            // 按资产名搜索而不是 "t:类型名"：类型过滤器对命名空间敏感，
            // 名字过滤则不受命名空间影响，多出来的脚本 / 预制体由 LoadAssetAtPath 过滤掉。
            string[] guids = AssetDatabase.FindAssets(AssetNameFilter);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<UXPSettings>(path);
                if (asset != null)
                {
                    return asset;
                }
            }

            return null;
        }

        /// <summary>
        /// 创建并保存配置资产；已存在时直接返回已有资产。
        /// </summary>
        public static UXPSettings GetOrCreateAsset()
        {
            UXPSettings existing = FindAsset();
            if (existing != null)
            {
                return existing;
            }

            UXPPaths.EnsureFolder(DefaultAssetFolder);
            var settings = CreateInstance<UXPSettings>();
            AssetDatabase.CreateAsset(settings, DefaultAssetPath);
            AssetDatabase.SaveAssets();
            s_instance = settings;
            return settings;
        }

        /// <summary>
        /// 编辑器内修改后调用，丢弃缓存，让下一次读取拿到新值。
        /// </summary>
        public static void Invalidate()
        {
            s_instance = null;
            UXPCompiler.ResetCaches();
            UXPFonts.ResetCache();
            UXPComponentRegistry.ReloadCustomComponents();
            // 组合模板目录只有专业版才有；用通知让扩展自己刷新缓存，核心不反向依赖。
            UXPFeatures.NotifySettingsChanged();
        }

        void OnValidate()
        {
            sourceFolder = UXPPaths.NormalizeFolder(sourceFolder, DefaultSourceFolder);
            outputFolder = UXPPaths.NormalizeFolder(outputFolder, DefaultOutputFolder);
            artFolder = UXPPaths.NormalizeFolder(artFolder, DefaultArtFolder);
            templateFolder = UXPPaths.NormalizeFolder(templateFolder, DefaultTemplateFolder);
            promptConfigFolder = UXPPaths.NormalizeFolder(promptConfigFolder, DefaultPromptConfigFolder);
            s_instance = this;
        }
    }

    /// <summary>
    /// 目录与路径归一化：所有目录都以 "Assets/..." 形式保存，避免 Windows 反斜杠混入资产路径。
    /// </summary>
    public static class UXPPaths
    {
        public static string NormalizeAssetPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string normalized = path.Trim().Replace('\\', '/');
            while (normalized.Contains("//"))
            {
                normalized = normalized.Replace("//", "/");
            }

            return normalized.TrimEnd('/');
        }

        /// <summary>
        /// 目录归一化；空值或非法路径回退到 fallback。
        /// </summary>
        public static string NormalizeFolder(string path, string fallback)
        {
            string normalized = NormalizeAssetPath(path);
            if (normalized.Length == 0 ||
                !normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                HasParentSegment(normalized))
            {
                return fallback;
            }

            return normalized;
        }

        /// <summary>
        /// 判断是否为合法的 Assets 内目录（用于设置面板校验）。
        /// </summary>
        public static bool IsValidFolder(string path, out string error)
        {
            error = null;
            string normalized = NormalizeAssetPath(path);

            if (normalized.Length == 0)
            {
                error = "folder is empty";
                return false;
            }

            if (!normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(normalized, "Assets", StringComparison.OrdinalIgnoreCase))
            {
                error = "folder must be inside the Assets/ folder";
                return false;
            }

            if (HasParentSegment(normalized))
            {
                error = "folder must not contain '..'";
                return false;
            }

            return true;
        }

        /// <summary>
        /// assetPath 是否等于 folder 或位于其子目录（均按目录段比较）。
        /// </summary>
        public static bool IsInside(string assetPath, string folder)
        {
            string path = NormalizeAssetPath(assetPath);
            string root = NormalizeAssetPath(folder);
            if (path.Length == 0 || root.Length == 0)
            {
                return false;
            }

            if (string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 确保目录存在；输入须为 Assets/ 路径。
        /// </summary>
        public static bool EnsureFolder(string assetFolder)
        {
            string normalized = NormalizeAssetPath(assetFolder);
            if (normalized.Length == 0 || string.Equals(normalized, "Assets", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (AssetDatabase.IsValidFolder(normalized))
            {
                return true;
            }

            string parent = Path.GetDirectoryName(normalized)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent) || !EnsureFolder(parent))
            {
                return false;
            }

            AssetDatabase.CreateFolder(parent, Path.GetFileName(normalized));
            return AssetDatabase.IsValidFolder(normalized);
        }

        static bool HasParentSegment(string path)
        {
            foreach (string segment in path.Split('/'))
            {
                if (string.Equals(segment, "..", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// 内置字体：优先工程配置，其次 Unity 内置 LegacyRuntime / Arial。
    /// </summary>
    public static class UXPFonts
    {
        static readonly string[] BuiltinFallbacks = { "LegacyRuntime.ttf", "Arial.ttf" };
        static Font s_builtin;
        static bool s_builtinResolved;

        public static Font BuiltinFont
        {
            get
            {
                if (s_builtinResolved)
                {
                    return s_builtin;
                }

                s_builtinResolved = true;
                foreach (string name in BuiltinFallbacks)
                {
                    try
                    {
                        s_builtin = Resources.GetBuiltinResource<Font>(name);
                        if (s_builtin != null)
                        {
                            return s_builtin;
                        }
                    }
                    catch (Exception)
                    {
                        // 旧版本 Unity 没有 LegacyRuntime.ttf，继续尝试 Arial.ttf。
                    }
                }

                Log.Warn($"failed to load the built-in font ({string.Join(" / ", BuiltinFallbacks)})");
                return null;
            }
        }

        /// <summary>
        /// 编辑器偏好改变后丢弃缓存（自验收用）。
        /// </summary>
        public static void ResetCache()
        {
            s_builtin = null;
            s_builtinResolved = false;
        }
    }
}
