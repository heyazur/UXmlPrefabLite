// 可选的编辑期 XSD 校验：只检查结构 + 已知属性/枚举，转换器仍是唯一真相。

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Schema;
using UnityEditor;
using UnityEngine;

namespace Azur.UXP
{
    /// <summary>
    /// 可选的编辑期 XSD 校验入口：只检查 XML 结构与已知属性/枚举，转换器仍是唯一真相。
    /// 负责定位随插件分发的 Schema、提供主动校验 API，并注册菜单与右键菜单的验证命令。
    /// </summary>
    public static class UXPSchema
    {
        /// <summary>
        /// XSD 文件名。Schema 随插件分发，位于本脚本所在目录的上一级。
        /// </summary>
        public const string SchemaFileName = "UXP.xsd";

        /// <summary>
        /// 兼容旧布局的路径；仅当插件内找不到 Schema 时作为兜底。
        /// </summary>
        public const string LegacySchemaAssetPath = "Assets/UI/" + SchemaFileName;

        public const string MenuPath = UXPMenu.ValidateSchema;
        public const string ContextMenuPath = UXPMenu.ContextValidate;

        const int MaxReportedMessages = 100;
        static string s_cachedAbsolutePath;

        /// <summary>
        /// 当前生效的 Schema 资产路径（用于日志 / 自验收展示）。
        /// </summary>
        public static string SchemaAssetPath
        {
            get
            {
                if (TryResolveSchemaAbsolutePath(out string absolute))
                {
                    return ToAssetPathOrAbsolute(absolute);
                }

                return LegacySchemaAssetPath;
            }
        }

        public static bool SchemaExists()
        {
            return TryResolveSchemaAbsolutePath(out _);
        }

        /// <summary>
        /// 定位随插件分发的 XSD：先按本脚本自身的资产路径推导（同时支持 Assets/ 与 Packages/），
        /// 找不到时退回旧的项目级路径。这样 drop-in 目录和 UPM 包都能自包含工作。
        /// </summary>
        public static bool TryResolveSchemaAbsolutePath(out string absolute)
        {
            if (!string.IsNullOrEmpty(s_cachedAbsolutePath) && File.Exists(s_cachedAbsolutePath))
            {
                absolute = s_cachedAbsolutePath;
                return true;
            }

            absolute = null;

            // 1. 插件内随包分发的 Schema（首选）。
            string[] guids = AssetDatabase.FindAssets("UXPSchema t:MonoScript");
            foreach (string guid in guids)
            {
                string scriptAsset = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(scriptAsset) ||
                    !scriptAsset.EndsWith("UXPSchema.cs", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string scriptDir = Path.GetDirectoryName(scriptAsset.Replace('/', Path.DirectorySeparatorChar));
                string schemaAsset = NormalizeAssetPath(
                    Path.Combine(scriptDir, "..", SchemaFileName).Replace('\\', '/'));

                if (schemaAsset.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
                {
                    global::UnityEditor.PackageManager.PackageInfo info =
                        global::UnityEditor.PackageManager.PackageInfo.FindForAssetPath(schemaAsset);
                    if (info != null && !string.IsNullOrEmpty(info.resolvedPath) &&
                        !string.IsNullOrEmpty(info.assetPath))
                    {
                        string packageRoot = info.assetPath.TrimEnd('/');
                        if (schemaAsset.StartsWith(packageRoot, StringComparison.OrdinalIgnoreCase))
                        {
                            string relative = schemaAsset.Substring(packageRoot.Length).TrimStart('/');
                            string candidate = Path.Combine(info.resolvedPath, relative.Replace('/', Path.DirectorySeparatorChar));
                            if (File.Exists(candidate))
                            {
                                absolute = Path.GetFullPath(candidate);
                                break;
                            }
                        }
                    }
                }
                else if (schemaAsset.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                {
                    string candidate = UXPUtility.ToAbsolutePath(schemaAsset);
                    if (File.Exists(candidate))
                    {
                        absolute = candidate;
                        break;
                    }
                }
            }

            // 2. 文件系统兜底（脚本尚未导入 AssetDatabase 时也能工作）。
            if (absolute == null)
            {
                string dropIn = Path.Combine(Application.dataPath, "Editor", "UXP", SchemaFileName);
                if (File.Exists(dropIn))
                {
                    absolute = Path.GetFullPath(dropIn);
                }
            }

            if (absolute == null)
            {
                string projectRoot = Directory.GetParent(Application.dataPath).FullName;
                foreach (string packagesDir in new[]
                         {
                             Path.Combine(projectRoot, "Packages"),
                             Path.Combine(projectRoot, "Library", "PackageCache"),
                         })
                {
                    if (!Directory.Exists(packagesDir))
                    {
                        continue;
                    }

                    foreach (string packageDir in Directory.GetDirectories(packagesDir))
                    {
                        string candidate = Path.Combine(packageDir, "Editor", SchemaFileName);
                        if (File.Exists(candidate))
                        {
                            absolute = Path.GetFullPath(candidate);
                            break;
                        }
                    }

                    if (absolute != null)
                    {
                        break;
                    }
                }
            }

            // 3. 旧布局兜底（第三方工程可能仍把 Schema 放在项目资源目录）。
            if (absolute == null)
            {
                string legacy = UXPUtility.ToAbsolutePath(LegacySchemaAssetPath);
                if (File.Exists(legacy))
                {
                    absolute = legacy;
                }
            }

            if (absolute != null)
            {
                s_cachedAbsolutePath = absolute;
            }

            return absolute != null;
        }

        /// <summary>
        /// 规范化资产路径中的 . / .. 段，供 Packages/ 与 Assets/ 统一处理。
        /// </summary>
        static string NormalizeAssetPath(string path)
        {
            string[] segments = (path ?? string.Empty).Split('/');
            var stack = new List<string>();
            foreach (string segment in segments)
            {
                if (string.IsNullOrEmpty(segment) || segment == ".")
                {
                    continue;
                }

                if (segment == "..")
                {
                    if (stack.Count > 0)
                    {
                        stack.RemoveAt(stack.Count - 1);
                    }

                    continue;
                }

                stack.Add(segment);
            }

            return string.Join("/", stack);
        }

        static string ToAssetPathOrAbsolute(string absolute)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string normalized = absolute.Replace('\\', '/');
            string root = projectRoot.Replace('\\', '/').TrimEnd('/');
            if (normalized.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
            {
                return normalized.Substring(root.Length + 1);
            }

            return normalized;
        }

        public static bool Validate(string xmlPath, out List<string> errors, out List<string> warnings)
        {
            errors = new List<string>();
            warnings = new List<string>();

            string relative = UXPCompiler.ToProjectRelative(xmlPath);
            if (relative == null)
            {
                errors.Add($"XML path is outside of the Unity project: {xmlPath}");
                return false;
            }

            string absolute = UXPUtility.ToAbsolutePath(relative);
            if (!File.Exists(absolute))
            {
                errors.Add($"XML file not found: {relative}");
                return false;
            }

            try
            {
                using (XmlReader reader = XmlReader.Create(absolute, CreateSettings(errors, warnings)))
                {
                    while (reader.Read())
                    {
                    }
                }
            }
            catch (Exception e)
            {
                errors.Add($"{relative}: {e.Message}");
            }

            return errors.Count == 0;
        }

        /// <summary>
        /// 校验 XML 文本，供自验收测试使用（不落盘）。
        /// </summary>
        public static bool ValidateText(string xml, out List<string> errors, out List<string> warnings)
        {
            errors = new List<string>();
            warnings = new List<string>();

            try
            {
                using (var stringReader = new StringReader(xml))
                using (XmlReader reader = XmlReader.Create(stringReader, CreateSettings(errors, warnings)))
                {
                    while (reader.Read())
                    {
                    }
                }
            }
            catch (Exception e)
            {
                errors.Add(e.Message);
            }

            return errors.Count == 0;
        }

        static XmlReaderSettings CreateSettings(List<string> errors, List<string> warnings)
        {
            var schemaSet = new XmlSchemaSet { XmlResolver = null };
            if (!TryResolveSchemaAbsolutePath(out string schemaAbsolute))
            {
                errors.Add($"XSD not found (searched plugin folder and legacy path {LegacySchemaAssetPath})");
            }
            else
            {
                using (var schemaReader = XmlReader.Create(
                           schemaAbsolute,
                           new XmlReaderSettings
                           {
                               DtdProcessing = DtdProcessing.Prohibit,
                               XmlResolver = null,
                           }))
                {
                    schemaSet.Add(null, schemaReader);
                }

                schemaSet.Compile();
            }

            var settings = new XmlReaderSettings
            {
                ValidationType = ValidationType.Schema,
                Schemas = schemaSet,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreWhitespace = true,
            };

            settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
            settings.ValidationEventHandler += (sender, args) =>
            {
                string message = $"{args.Exception.LineNumber}:{args.Exception.LinePosition}  {args.Message}";
                if (args.Severity == XmlSeverityType.Error)
                {
                    if (errors.Count < MaxReportedMessages)
                    {
                        errors.Add(message);
                    }
                }
                else if (warnings.Count < MaxReportedMessages)
                {
                    warnings.Add(message);
                }
            };

            return settings;
        }

        [MenuItem(MenuPath, false, 1002)]
        static void ValidateFromMenu()
        {
            List<string> paths = CollectSelectedOrAll();
            if (paths.Count == 0)
            {
                EditorUtility.DisplayDialog("XML Schema", "No .xml files found to validate.", "OK");
                return;
            }

            int failed = 0;
            int totalErrors = 0;
            int totalWarnings = 0;
            foreach (string path in paths)
            {
                if (!Validate(path, out List<string> errors, out List<string> warnings))
                {
                    failed++;
                    totalErrors += errors.Count;
                    foreach (string error in errors)
                    {
                        Log.Error($"XSD: {path}: {error}");
                    }
                }

                totalWarnings += warnings.Count;
                foreach (string warning in warnings)
                {
                    Log.Warn($"XSD: {path}: {warning}");
                }
            }

            string summary = $"Validated {paths.Count} XML file(s): {paths.Count - failed} passed, {failed} failed.";
            if (totalWarnings > 0)
            {
                summary += $"\nSchema warnings: {totalWarnings}.";
            }

            if (failed > 0)
            {
                Log.Error(summary);
            }
            else
            {
                Log.Info(summary);
            }

            EditorUtility.DisplayDialog("XML Schema", summary, "OK");
        }

        [MenuItem(ContextMenuPath, false, 32)]
        static void ValidateSelection()
        {
            var paths = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (UnityEngine.Object obj in Selection.objects)
            {
                string path = UXPUtility.GetAssetPath(obj);
                if (UXPUtility.IsPreviewablePath(path) && seen.Add(path))
                {
                    paths.Add(path);
                }
            }

            if (paths.Count == 0)
            {
                string activePath = UXPUtility.GetAssetPath(Selection.activeObject);
                if (UXPUtility.IsPreviewablePath(activePath))
                {
                    paths.Add(activePath);
                }
            }

            if (paths.Count == 0)
            {
                return;
            }

            int failed = 0;
            foreach (string path in paths)
            {
                if (!Validate(path, out List<string> errors, out List<string> warnings))
                {
                    failed++;
                    foreach (string error in errors)
                    {
                        Log.Error($"XSD: {path}: {error}");
                    }
                }

                foreach (string warning in warnings)
                {
                    Log.Warn($"XSD: {path}: {warning}");
                }
            }

            string summary = $"Validated {paths.Count} XML file(s): {paths.Count - failed} passed, {failed} failed.";
            EditorUtility.DisplayDialog("XML Schema", summary, "OK");
        }

        [MenuItem(ContextMenuPath, true, 32)]
        static bool ValidateSelectionEnabled()
        {
            foreach (UnityEngine.Object obj in Selection.objects)
            {
                if (UXPUtility.IsPreviewablePath(UXPUtility.GetAssetPath(obj)))
                {
                    return true;
                }
            }

            return UXPUtility.IsPreviewablePath(UXPUtility.GetAssetPath(Selection.activeObject));
        }

        static List<string> CollectSelectedOrAll()
        {
            var paths = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (UnityEngine.Object obj in Selection.objects)
            {
                string path = UXPUtility.GetAssetPath(obj);
                if (UXPUtility.IsPreviewablePath(path) && seen.Add(path))
                {
                    paths.Add(path);
                }
            }

            if (paths.Count == 0)
            {
                foreach (string path in UXPWindow.CollectXmlAssets())
                {
                    if (UXPWatcher.IsWatchedXml(path) && seen.Add(path))
                    {
                        paths.Add(path);
                    }
                }
            }

            paths.Sort(StringComparer.OrdinalIgnoreCase);
            return paths;
        }
    }
}
