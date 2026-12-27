// UXPCompiler.cs —— 把 XML 定义确定性地转换为 UGUI Prefab。
// 三阶段构建：建树 → 挂组件/补默认 → 写属性；任一步校验失败都不覆盖已有 Prefab。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Xml;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Azur.UXP
{
    using Debug = UnityEngine.Debug;
    using Object = UnityEngine.Object;

    /// <summary>
    /// 转换器入口：把 XML 定义的 UGUI 界面确定性地转换成 Prefab。
    /// 构建分三阶段（建树 → 挂组件与补默认 → 写属性），任一阶段校验失败都不会覆盖磁盘上已有的 Prefab。
    /// </summary>
    public static class UXPCompiler
    {
        /// <summary>
        /// 兼容旧代码的前缀别名；新代码直接调用 <see cref="Log"/>，不用再拼前缀。
        /// </summary>
        public const string LogPrefix = Log.Prefix;
        public const string MenuPath = UXPMenu.GenerateWindow;

        /// <summary>
        /// 默认输出目录；由工程配置决定，未配置时用 Assets/UI/Generated。
        /// </summary>
        public static string DefaultOutputFolder => UXPSettings.Instance.OutputFolder;

        const string PrefabTag = "Prefab";
        const string NodeTag = "Node";
        const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;

        static object s_tmpDefaultFontAsset;
        static bool s_tmpDefaultFontResolved;

        [MenuItem(MenuPath, false, 1000)]
        public static void GenerateFromMenu()
        {
            UXPWindow.OpenWindow();
        }

        /// <summary>
        /// 将单个 XML 编译为 Prefab；失败只输出 Error，不修改磁盘上已有 Prefab。
        /// </summary>
        public static bool Generate(string xmlPath)
        {
            var stopwatch = Stopwatch.StartNew();

            if (!TryOpenXml(xmlPath, out string relativeXml, out XmlDocument document, out string openError))
            {
                Log.Error(openError);
                return false;
            }

            GameObject tempRoot = null;
            try
            {
                if (!TryBuildRoot(
                        document,
                        relativeXml,
                        true,
                        out tempRoot,
                        out PrefabDefinition definition,
                        out BuildStats stats,
                        out _,
                        out _,
                        out string buildError))
                {
                    Log.Error(buildError);
                    return false;
                }

                string outputFolder = Path.GetDirectoryName(definition.OutputPath);
                outputFolder = outputFolder == null ? string.Empty : outputFolder.Replace('\\', '/');
                if (!EnsureFolder(outputFolder, relativeXml))
                {
                    return false;
                }

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempRoot, definition.OutputPath, out bool saved);
                if (!saved || savedPrefab == null)
                {
                    Log.Error($"failed to save prefab '{definition.OutputPath}' (xml: {relativeXml})");
                    return false;
                }

                stopwatch.Stop();
                Log.Info(
                    $"Generated '{definition.OutputPath}' from '{relativeXml}' in {stopwatch.ElapsedMilliseconds} ms " +
                    $"(nodes: {stats.Nodes}, components: {stats.Components}, properties: {stats.Properties}, " +
                    $"assets: {stats.Assets}, defaults: {stats.Defaults}, warnings: {stats.Warnings})");
                return true;
            }
            catch (Exception e)
            {
                Log.Error($"unexpected failure while building '{relativeXml}': {e}");
                return false;
            }
            finally
            {
                // 临时对象不能残留在当前场景。
                if (tempRoot != null)
                {
                    Object.DestroyImmediate(tempRoot);
                }
            }
        }

        /// <summary>
        /// 只构建、不落盘；返回的 Root 位于当前 Scene，调用方用完后需 Dispose。
        /// </summary>
        public static bool TryBuildPreview(string xmlPath, out PreviewBuildResult result, out string error)
        {
            result = null;

            if (!TryOpenXml(xmlPath, out string relativeXml, out XmlDocument document, out error))
            {
                return false;
            }

            return TryBuildPreviewFromDocument(document, relativeXml, out result, out error);
        }

        /// <summary>
        /// 复用已解析的文档；预览须带 PreserveWhitespace，元素身份才能与回写器对应。
        /// </summary>
        public static bool TryBuildPreviewFromDocument(
            XmlDocument document,
            string xmlPath,
            out PreviewBuildResult result,
            out string error)
        {
            result = null;
            error = null;

            string relative = ToProjectRelative(xmlPath);
            if (relative == null)
            {
                error = $"XML path is outside of the Unity project: {xmlPath}";
                return false;
            }

            if (!relative.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                error = $"source file is not an .xml file: {relative}";
                return false;
            }

            if (document == null)
            {
                error = $"XML document is null: {relative}";
                return false;
            }

            if (!TryBuildRoot(
                    document,
                    relative,
                    false,
                    out GameObject root,
                    out PrefabDefinition definition,
                    out BuildStats stats,
                    out Dictionary<GameObject, XmlElement> nodeElements,
                    out HashSet<XmlElement> foreignElements,
                    out error))
            {
                return false;
            }

            result = new PreviewBuildResult(root, relative, definition.OutputPath, stats, nodeElements, foreignElements);
            return true;
        }

        static bool TryOpenXml(
            string xmlPath,
            out string relativeXml,
            out XmlDocument document,
            out string error)
        {
            relativeXml = null;
            document = null;
            error = null;

            string relative = ToProjectRelative(xmlPath);
            if (relative == null)
            {
                error = $"XML path is outside of the Unity project: {xmlPath}";
                return false;
            }

            if (!relative.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                error = $"source file is not an .xml file: {relative}";
                return false;
            }

            string absolute = ToAbsolutePath(relative);
            if (!File.Exists(absolute))
            {
                error = $"source XML not found: {relative}";
                return false;
            }

            try
            {
                document = LoadDocument(absolute);
            }
            catch (Exception e)
            {
                error = $"failed to parse XML '{relative}': {e.Message}";
                return false;
            }

            relativeXml = relative;
            return true;
        }

        static bool TryBuildRoot(
            XmlDocument document,
            string relativeXml,
            bool logWarnings,
            out GameObject root,
            out PrefabDefinition definition,
            out BuildStats stats,
            out Dictionary<GameObject, XmlElement> nodeElements,
            out HashSet<XmlElement> foreignElements,
            out string error)
        {
            root = null;
            definition = null;
            nodeElements = null;
            foreignElements = null;
            stats = new BuildStats { LogWarnings = logWarnings };

            // 专业版：先展开模板（Include / 变量 / 样式），构建只读展开副本，主文档元素身份保持不变。
            // Lite 版没有构建扩展，直接拿原文档进三阶段构建。
            XmlDocument buildDocument = document;
            IUXPTemplateMapping templateMapping = null;
            IUXPBuildExtension extension = UXPFeatures.Extension;
            if (extension != null)
            {
                if (!extension.TryExpandTemplate(
                        document,
                        relativeXml,
                        out buildDocument,
                        out templateMapping,
                        out IReadOnlyList<string> expandWarnings,
                        out string expandError))
                {
                    error = $"{expandError} (xml: {relativeXml})";
                    return false;
                }

                if (expandWarnings != null)
                {
                    foreach (string warning in expandWarnings)
                    {
                        Log.Warn(stats, warning);
                    }
                }

                // 多语言：把 textKey 按当前语言列展开到 text，同样只改副本。
                IReadOnlyList<string> localizationWarnings = extension.ApplyLocalization(
                    buildDocument,
                    UXPSettings.Instance.LanguageTable,
                    UXPSettings.Instance.Language);
                if (localizationWarnings != null)
                {
                    foreach (string warning in localizationWarnings)
                    {
                        Log.Warn(stats, warning);
                    }
                }
            }

            if (!TryReadDefinition(buildDocument, relativeXml, stats, out definition, out error))
            {
                error = $"{error} (xml: {relativeXml})";
                return false;
            }

            var nodes = new List<NodeBuild>();
            try
            {
                // 阶段一：建树。
                root = BuildTree(definition, nodes, relativeXml, stats);

                // 阶段二：挂组件与默认补全。
                MountComponents(nodes, relativeXml, stats);
                ApplyDefaults(nodes, stats);

                // 阶段三：写属性，再补齐跨节点引用与常用组件自动绑定。
                ApplyProperties(nodes, relativeXml, stats, root);
                ApplyAutoWiring(nodes, stats);

                // 仅收录有源 <Node> 的节点；多顶层合成的容器不在表内。
                var map = new Dictionary<GameObject, XmlElement>(nodes.Count);
                var foreign = new HashSet<XmlElement>();
                foreach (NodeBuild node in nodes)
                {
                    if (node.GameObject != null && node.Element != null)
                    {
                        // 映射回主文档元素，双向编辑器才能按原文精确回写。
                        // Lite 没有模板阶段，node.Element 就在主文档里。
                        XmlElement original = templateMapping != null
                            ? templateMapping.GetOriginal(node.Element)
                            : node.Element;
                        map[node.GameObject] = original;
                        if (templateMapping != null && templateMapping.IsForeign(original))
                        {
                            foreign.Add(original);
                        }
                    }
                }

                nodeElements = map;
                foreignElements = foreign;
                return true;
            }
            catch (Exception e)
            {
                error = $"unexpected failure while building '{relativeXml}': {e}";
                DestroyNodes(nodes, root);
                root = null;
                return false;
            }
        }

        static void DestroyNodes(List<NodeBuild> nodes, GameObject root)
        {
            if (root != null)
            {
                Object.DestroyImmediate(root);
            }

            foreach (NodeBuild node in nodes)
            {
                if (node != null && node.GameObject != null)
                {
                    Object.DestroyImmediate(node.GameObject);
                }
            }
        }

        /// <summary>
        /// 内存构建结果；转移 Root 所有权时调用 TakeRoot，避免重复销毁。
        /// </summary>
        public sealed class PreviewBuildResult : IDisposable
        {
            readonly List<string> _warnings;
            readonly Dictionary<GameObject, XmlElement> _nodeElements;
            readonly HashSet<XmlElement> _foreignElements;

            internal PreviewBuildResult(
                GameObject root,
                string xmlPath,
                string prefabPath,
                BuildStats stats,
                Dictionary<GameObject, XmlElement> nodeElements,
                HashSet<XmlElement> foreignElements)
            {
                Root = root;
                XmlPath = xmlPath;
                PrefabPath = prefabPath;
                NodeCount = stats.Nodes;
                ComponentCount = stats.Components;
                PropertyCount = stats.Properties;
                AssetCount = stats.Assets;
                DefaultCount = stats.Defaults;
                _warnings = new List<string>(stats.WarningMessages);
                _nodeElements = nodeElements ?? new Dictionary<GameObject, XmlElement>();
                _foreignElements = foreignElements ?? new HashSet<XmlElement>();
            }

            public GameObject Root { get; private set; }

            public string XmlPath { get; }

            public string PrefabPath { get; }

            public int NodeCount { get; }

            public int ComponentCount { get; }

            public int PropertyCount { get; }

            public int AssetCount { get; }

            public int DefaultCount { get; }

            public IReadOnlyList<string> Warnings => _warnings;

            /// <summary>
            /// 节点到源 &lt;Node&gt; 元素的双向索引；合成容器不在表内。
            /// </summary>
            public IReadOnlyDictionary<GameObject, XmlElement> NodeElements => _nodeElements;

            /// <summary>
            /// 查找节点对应的 &lt;Node&gt; 元素；合成容器返回 false。
            /// </summary>
            public bool TryGetNodeElement(GameObject node, out XmlElement element)
            {
                element = null;
                return node != null && _nodeElements.TryGetValue(node, out element);
            }

            /// <summary>
            /// 元素是否来自 &lt;Include&gt; 引入的其它文件（不可在主文档中编辑）。
            /// </summary>
            public bool IsForeign(XmlElement element)
            {
                return element != null && _foreignElements.Contains(element);
            }

            /// <summary>
            /// 把 Root 的所有权交给调用方，本结果不再负责销毁。
            /// </summary>
            public GameObject TakeRoot()
            {
                GameObject root = Root;
                Root = null;
                return root;
            }

            public void Dispose()
            {
                if (Root == null)
                {
                    return;
                }

                Object.DestroyImmediate(Root);
                Root = null;
            }
        }

        /// <summary>
        /// 只解析根节点并计算 Prefab 路径，不建对象、不写盘。
        /// </summary>
        public static bool TryGetPrefabPath(string xmlPath, out string prefabPath, out string error)
        {
            prefabPath = null;

            if (!TryOpenXml(xmlPath, out string relativeXml, out XmlDocument document, out error))
            {
                return false;
            }

            // 路径里可能用了 $变量；展开失败时退回原文，至少能给出可读的路径。
            IUXPBuildExtension extension = UXPFeatures.Extension;
            if (extension != null &&
                extension.TryExpandTemplate(document, relativeXml, out XmlDocument expanded, out _, out _, out _))
            {
                document = expanded;
            }

            return TryReadPrefabPath(document, relativeXml, out prefabPath, out error);
        }

        static bool TryReadPrefabPath(
            XmlDocument document,
            string relativeXml,
            out string prefabPath,
            out string error)
        {
            prefabPath = null;
            error = null;

            XmlElement root = document.DocumentElement;
            if (root == null)
            {
                error = "XML document has no root element";
                return false;
            }

            if (!string.Equals(root.Name, PrefabTag, StringComparison.OrdinalIgnoreCase))
            {
                error = $"root element must be <{PrefabTag}> but found <{root.Name}> (xml: {relativeXml})";
                return false;
            }

            bool hasNode = false;
            foreach (XmlNode child in root.ChildNodes)
            {
                if (child is XmlElement element && IsNodeElement(element))
                {
                    hasNode = true;
                    break;
                }
            }

            if (!hasNode)
            {
                error = $"<{PrefabTag}> must contain at least one <{NodeTag}> child (xml: {relativeXml})";
                return false;
            }

            string outputPath = GetAttribute(root, "path");
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                string name = GetAttribute(root, "name");
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = Path.GetFileNameWithoutExtension(relativeXml);
                }

                outputPath = $"{DefaultOutputFolder}/{SanitizeFileName(name)}.prefab";
            }

            outputPath = NormalizeAssetPath(outputPath);
            if (!IsValidOutputPath(outputPath, out string pathError))
            {
                error = $"invalid output path '{outputPath}': {pathError}";
                return false;
            }

            prefabPath = outputPath;
            return true;
        }

        sealed class PrefabDefinition
        {
            public XmlElement Root;
            public readonly List<XmlElement> TopNodes = new List<XmlElement>();
            public string PrefabName;
            public string OutputPath;
        }

        static XmlDocument LoadDocument(string absolutePath)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreWhitespace = true,
            };

            var document = new XmlDocument { PreserveWhitespace = false };
            using (XmlReader reader = XmlReader.Create(absolutePath, settings))
            {
                document.Load(reader);
            }
            return document;
        }

        static bool TryReadDefinition(
            XmlDocument document,
            string relativeXml,
            BuildStats stats,
            out PrefabDefinition definition,
            out string error)
        {
            definition = null;
            error = null;

            XmlElement root = document.DocumentElement;
            if (root == null)
            {
                error = "XML document has no root element";
                return false;
            }

            if (!string.Equals(root.Name, PrefabTag, StringComparison.OrdinalIgnoreCase))
            {
                error = $"root element must be <{PrefabTag}> but found <{root.Name}>";
                return false;
            }

            foreach (XmlAttribute attribute in root.Attributes)
            {
                // xmlns / xsi 仅是 schema 提示，不是转换器属性，不产生 Warning。
                if (IsSchemaHintAttribute(attribute))
                {
                    continue;
                }

                if (!IsOneOf(attribute.Name, "name", "path"))
                {
                    Log.Warn(stats, $"unknown <{PrefabTag}> attribute '{attribute.Name}'; ignored (xml: {relativeXml})");
                }
            }

            var topNodes = new List<XmlElement>();
            foreach (XmlNode child in root.ChildNodes)
            {
                if (!(child is XmlElement element))
                {
                    continue;
                }

                if (IsNodeElement(element))
                {
                    topNodes.Add(element);
                }
                else
                {
                    Log.Warn(stats, $"ignoring unexpected element <{element.Name}> under <{PrefabTag}> (xml: {relativeXml})");
                }
            }

            if (topNodes.Count == 0)
            {
                error = $"<{PrefabTag}> must contain at least one <{NodeTag}> child";
                return false;
            }

            string outputPath = GetAttribute(root, "path");
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                string name = GetAttribute(root, "name");
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = Path.GetFileNameWithoutExtension(relativeXml);
                }

                outputPath = $"{DefaultOutputFolder}/{SanitizeFileName(name)}.prefab";
                Log.Warn(stats, $"<{PrefabTag}> is missing 'path'; falling back to '{outputPath}' (xml: {relativeXml})");
            }

            outputPath = NormalizeAssetPath(outputPath);
            if (!IsValidOutputPath(outputPath, out string pathError))
            {
                error = $"invalid output path '{outputPath}': {pathError}";
                return false;
            }

            definition = new PrefabDefinition
            {
                Root = root,
                PrefabName = GetAttribute(root, "name"),
                OutputPath = outputPath,
            };
            definition.TopNodes.AddRange(topNodes);
            return true;
        }

        static bool IsValidOutputPath(string path, out string error)
        {
            error = null;

            if (string.IsNullOrWhiteSpace(path))
            {
                error = "path is empty";
                return false;
            }

            if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                error = "path must be inside the project's Assets folder";
                return false;
            }

            if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                error = "path must end with '.prefab'";
                return false;
            }

            // "Assets/A/B/../../X.prefab" 归一化后仍在工程内，但语义上是在跳出声明目录；
            // 这类写法只会让输出位置变得不可预期，直接拒绝（@ref: 里的 ".." 是另一套解析，不受影响）。
            foreach (string segment in path.Split('/'))
            {
                if (segment == "..")
                {
                    error = "path must not contain '..' segments";
                    return false;
                }
            }

            if (!IsInsideProject(path))
            {
                error = "path escapes the project's Assets folder";
                return false;
            }

            string directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory))
            {
                error = "path has no folder";
                return false;
            }

            string fileName = Path.GetFileName(path);
            if (string.IsNullOrEmpty(fileName) ||
                string.Equals(fileName, ".prefab", StringComparison.OrdinalIgnoreCase))
            {
                error = "path has no file name";
                return false;
            }

            if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                error = "file name contains invalid characters";
                return false;
            }

            return true;
        }

        sealed class NodeBuild
        {
            public XmlElement Element;
            public GameObject GameObject;

            /// <summary>
            /// &lt;Node id="..."&gt; 声明的引用锚点；未声明时为空。
            /// </summary>
            public string Id;

            public readonly List<Type> ComponentTypes = new List<Type>();
            public readonly List<ComponentBinding> Bindings = new List<ComponentBinding>();
        }

        sealed class ComponentBinding
        {
            public XmlElement Element;
            public Type Type;
        }

        internal sealed class BuildStats
        {
            public int Nodes;
            public int Components;
            public int Properties;
            public int Assets;
            public int Defaults;
            public int Warnings;
            public bool LogWarnings = true;
            public readonly List<string> WarningMessages = new List<string>();
        }

        static GameObject BuildTree(PrefabDefinition definition, List<NodeBuild> nodes, string xmlPath, BuildStats stats)
        {
            if (definition.TopNodes.Count == 1)
            {
                return BuildNode(definition.TopNodes[0], null, nodes, xmlPath, stats);
            }

            // 多个顶层 <Node> 时，需要一个容器作为 Prefab 根，避免丢失层级。
            string containerName = string.IsNullOrWhiteSpace(definition.PrefabName) ? "PrefabRoot" : definition.PrefabName;
            var container = new GameObject(containerName, typeof(RectTransform));
            foreach (XmlElement topNode in definition.TopNodes)
            {
                BuildNode(topNode, container.transform, nodes, xmlPath, stats);
            }

            return container;
        }

        static GameObject BuildNode(
            XmlElement element,
            Transform parent,
            List<NodeBuild> nodes,
            string xmlPath,
            BuildStats stats)
        {
            string prefabRef = GetAttribute(element, "prefab");
            if (!string.IsNullOrWhiteSpace(prefabRef))
            {
                return BuildPrefabNode(element, prefabRef, parent, nodes, xmlPath, stats);
            }

            string name = GetAttribute(element, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                name = NodeTag;
            }

            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null)
            {
                // 必须先 SetParent 再写 RectTransform 属性，否则 Unity 会重算局部坐标。
                go.transform.SetParent(parent, false);
            }

            var node = new NodeBuild { Element = element, GameObject = go };
            AssignNodeId(node, nodes, xmlPath, stats);
            nodes.Add(node);
            stats.Nodes++;

            ApplyNodeAttributes(go, element, name, xmlPath, stats);

            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (!IsOneOf(attribute.Name, "name", "id", "type", "tag", "hideFlags", "active", "layer", "prefab", "style"))
                {
                    Log.Warn(stats, $"unknown <{NodeTag}> attribute '{attribute.Name}' on node '{name}'; ignored (xml: {xmlPath})");
                }
            }

            var siblingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (XmlNode child in element.ChildNodes)
            {
                if (child is XmlElement childElement && IsNodeElement(childElement))
                {
                    string childName = GetAttribute(childElement, "name");
                    if (string.IsNullOrWhiteSpace(childName))
                    {
                        childName = NodeTag;
                    }

                    // 重名兄弟节点会让 Unity 生成不稳定的 Prefab fileID，跨次生成 YAML 不一致。
                    if (!siblingNames.Add(childName))
                    {
                        Log.Warn(stats,
                            $"duplicate sibling node name '{childName}' under '{name}'; " +
                            $"Unity may assign unstable prefab fileIDs, keep sibling names unique (xml: {xmlPath})");
                    }

                    BuildNode(childElement, go.transform, nodes, xmlPath, stats);
                }
            }

            return go;
        }

        /// <summary>
        /// 读取 &lt;Node id&gt;：只接受字母数字 / 下划线 / 连字符，且全文档唯一。
        /// </summary>
        static void AssignNodeId(NodeBuild node, List<NodeBuild> nodes, string xmlPath, BuildStats stats)
        {
            string raw = GetAttribute(node.Element, "id");
            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            string id = raw.Trim();
            foreach (char character in id)
            {
                if (!char.IsLetterOrDigit(character) && character != '_' && character != '-')
                {
                    Log.Warn(stats,
                        $"invalid node id '{id}' on '{node.GameObject.name}'; " +
                        $"use letters, digits, '_' or '-' only (xml: {xmlPath})");
                    return;
                }
            }

            foreach (NodeBuild existing in nodes)
            {
                if (string.Equals(existing.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Warn(stats,
                        $"duplicate node id '{id}' on '{node.GameObject.name}'; " +
                        $"@ref:#{id} resolves to the first one (xml: {xmlPath})");
                    return;
                }
            }

            node.Id = id;
        }

        /// <summary>
        /// 用现成 Prefab 作为子节点（<c>&lt;Node prefab="@Assets/.../X.prefab"&gt;</c>）。
        /// 只接受节点级属性；不支持再挂组件或子节点，需要改结构请编辑源 Prefab。
        /// </summary>
        static GameObject BuildPrefabNode(
            XmlElement element,
            string prefabRef,
            Transform parent,
            List<NodeBuild> nodes,
            string xmlPath,
            BuildStats stats)
        {
            string name = GetAttribute(element, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                name = NodeTag;
            }

            string assetPath = NormalizeAssetPath(prefabRef.TrimStart().TrimStart('@'));
            GameObject prefab = null;
            if (assetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) && IsInsideProject(assetPath))
            {
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            }

            if (prefab == null)
            {
                Log.Warn(stats,
                    $"nested prefab '{prefabRef}' was not found on node '{name}'; " +
                    $"an empty placeholder is used instead (xml: {xmlPath})");
                return CreatePlaceholderNode(element, name, parent, nodes, xmlPath, stats);
            }

            var instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (instance == null)
            {
                Log.Warn(stats,
                    $"failed to instantiate nested prefab '{assetPath}' on node '{name}'; " +
                    $"an empty placeholder is used instead (xml: {xmlPath})");
                return CreatePlaceholderNode(element, name, parent, nodes, xmlPath, stats);
            }

            if (parent != null)
            {
                instance.transform.SetParent(parent, false);
            }

            if (!string.IsNullOrWhiteSpace(GetAttribute(element, "name")))
            {
                instance.name = name;
            }

            var node = new NodeBuild { Element = element, GameObject = instance };
            AssignNodeId(node, nodes, xmlPath, stats);
            nodes.Add(node);
            stats.Nodes++;

            ApplyNodeAttributes(instance, element, instance.name, xmlPath, stats);

            foreach (XmlNode child in element.ChildNodes)
            {
                if (child is XmlElement childElement)
                {
                    Log.Warn(stats,
                        $"nested prefab node '{instance.name}' ignores <{childElement.Name}>; " +
                        $"edit the source prefab instead (xml: {xmlPath})");
                }
            }

            return instance;
        }

        static GameObject CreatePlaceholderNode(
            XmlElement element,
            string name,
            Transform parent,
            List<NodeBuild> nodes,
            string xmlPath,
            BuildStats stats)
        {
            var placeholder = new GameObject(name, typeof(RectTransform));
            if (parent != null)
            {
                placeholder.transform.SetParent(parent, false);
            }

            var node = new NodeBuild { Element = element, GameObject = placeholder };
            AssignNodeId(node, nodes, xmlPath, stats);
            nodes.Add(node);
            stats.Nodes++;
            ApplyNodeAttributes(placeholder, element, name, xmlPath, stats);
            return placeholder;
        }

        /// <summary>
        /// 应用节点级 tag / active / layer / hideFlags；非法值只警告，不中断构建。
        /// </summary>
        static void ApplyNodeAttributes(GameObject go, XmlElement element, string name, string xmlPath, BuildStats stats)
        {
            string tag = GetAttribute(element, "tag");
            if (!string.IsNullOrWhiteSpace(tag))
            {
                // 直接赋值未定义标签只会得到一条 Unity 日志，先按 Tag Manager 校验再写。
                if (Array.IndexOf(UnityEditorInternal.InternalEditorUtility.tags, tag) < 0)
                {
                    Log.Warn(stats, $"unknown tag '{tag}' on node '{name}'; left Untagged (xml: {xmlPath})");
                }
                else
                {
                    go.tag = tag;
                }
            }

            string activeRaw = GetAttribute(element, "active");
            if (!string.IsNullOrWhiteSpace(activeRaw))
            {
                if (TryParseBool(activeRaw, out bool active))
                {
                    go.SetActive(active);
                }
                else
                {
                    Log.Warn(stats,
                        $"invalid active '{activeRaw}' on node '{name}'; expected true/false/1/0, node stays active (xml: {xmlPath})");
                }
            }

            string layerRaw = GetAttribute(element, "layer");
            if (!string.IsNullOrWhiteSpace(layerRaw))
            {
                if (TryParseLayer(layerRaw, out int layer))
                {
                    go.layer = layer;
                }
                else
                {
                    Log.Warn(stats, $"unknown layer '{layerRaw}' on node '{name}'; keep layer {go.layer} (xml: {xmlPath})");
                }
            }

            string hideFlagsRaw = GetAttribute(element, "hideFlags");
            if (string.IsNullOrWhiteSpace(hideFlagsRaw))
            {
                return;
            }

            if (!Enum.TryParse(hideFlagsRaw, true, out HideFlags flags))
            {
                Log.Warn(stats,
                    $"invalid hideFlags '{hideFlagsRaw}' on node '{name}'; expected HideFlags names such as None / DontSave (xml: {xmlPath})");
                return;
            }

            go.hideFlags = flags;
            if ((flags & HideFlags.HideInHierarchy) != 0)
            {
                Log.Warn(stats,
                    $"hideFlags '{hideFlagsRaw}' on node '{name}' hides it from the hierarchy; the generated prefab may skip it (xml: {xmlPath})");
            }
        }

        static bool TryParseBool(string raw, out bool value)
        {
            value = false;
            string text = raw?.Trim();
            if (bool.TryParse(text, out value))
            {
                return true;
            }

            if (text == "1")
            {
                value = true;
                return true;
            }

            if (text == "0")
            {
                value = false;
                return true;
            }

            return false;
        }

        static bool TryParseLayer(string raw, out int layer)
        {
            layer = 0;
            string text = raw?.Trim();
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int numeric))
            {
                if (numeric >= 0 && numeric <= 31)
                {
                    layer = numeric;
                    return true;
                }

                return false;
            }

            layer = LayerMask.NameToLayer(text);
            return layer >= 0;
        }

        static void MountComponents(List<NodeBuild> nodes, string xmlPath, BuildStats stats)
        {
            foreach (NodeBuild node in nodes)
            {
                PrepareNode(node, xmlPath, stats);
            }

            foreach (NodeBuild node in nodes)
            {
                foreach (Type componentType in node.ComponentTypes)
                {
                    if (componentType == typeof(RectTransform))
                    {
                        continue; // GameObject 创建时已带 RectTransform。
                    }

                    if (node.GameObject.GetComponent(componentType) != null)
                    {
                        continue; // 去重：Text/Image 会自动附加 CanvasRenderer 等依赖组件。
                    }

                    if (HasConflictingComponent(node.GameObject, componentType, out string existingComponent))
                    {
                        Log.Warn(stats,
                            $"cannot add component '{componentType.Name}' to node '{node.GameObject.name}': " +
                            $"component '{existingComponent}' is already present and disallows duplicates; " +
                            $"skipped (xml: {xmlPath})");
                        continue;
                    }

                    try
                    {
                        Component added = node.GameObject.AddComponent(componentType);
                        if (added == null)
                        {
                            Log.Warn(stats,
                                $"Unity refused to add component '{componentType.Name}' to node '{node.GameObject.name}' " +
                                $"(a conflicting component is already present, e.g. Text and Image cannot coexist); " +
                                $"skipped (xml: {xmlPath})");
                            continue;
                        }

                        stats.Components++;
                    }
                    catch (Exception e)
                    {
                        Log.Warn(stats,
                            $"failed to add component '{componentType.Name}' to node '{node.GameObject.name}': {e.Message} (xml: {xmlPath})");
                    }
                }
            }
        }

        static bool HasConflictingComponent(GameObject go, Type componentType, out string existingComponent)
        {
            existingComponent = null;

            // Graphic 带 [DisallowMultipleComponent]，Image 与 Text 不能挂在同一节点。
            foreach (Type current in EnumerateComponentBaseTypes(componentType))
            {
                if (current.GetCustomAttributes(typeof(DisallowMultipleComponent), false).Length == 0)
                {
                    continue;
                }

                foreach (Component existing in go.GetComponents<Component>())
                {
                    if (existing == null || !current.IsAssignableFrom(existing.GetType()))
                    {
                        continue;
                    }

                    existingComponent = existing.GetType().Name;
                    return true;
                }
            }

            return false;
        }

        static IEnumerable<Type> EnumerateComponentBaseTypes(Type type)
        {
            for (Type current = type;
                 current != null && current != typeof(Component) && current != typeof(object);
                 current = current.BaseType)
            {
                yield return current;
            }
        }

        static void PrepareNode(NodeBuild node, string xmlPath, BuildStats stats)
        {
            node.ComponentTypes.Add(typeof(RectTransform));

            string typeList = GetAttribute(node.Element, "type");
            if (!string.IsNullOrWhiteSpace(typeList))
            {
                foreach (string rawToken in typeList.Split(','))
                {
                    string token = rawToken.Trim();
                    if (token.Length == 0)
                    {
                        continue;
                    }

                    Type type = ResolveComponentType(token);
                    if (type == null)
                    {
                        WarnUnknownComponent(node, token, xmlPath, stats);
                        continue;
                    }

                    AddComponentType(node, type);
                }
            }

            // 组件元素也隐含挂载该组件（如只写 <Image/> 不写 type）。
            foreach (XmlNode child in node.Element.ChildNodes)
            {
                if (!(child is XmlElement element) || IsNodeElement(element))
                {
                    continue;
                }

                Type type = ResolveComponentType(element.Name);
                if (type == null)
                {
                    WarnUnknownComponent(node, element.Name, xmlPath, stats);
                    continue;
                }

                AddComponentType(node, type);
                node.Bindings.Add(new ComponentBinding { Element = element, Type = type });
            }
        }

        static void AddComponentType(NodeBuild node, Type type)
        {
            if (node.ComponentTypes.Contains(type))
            {
                return;
            }

            node.ComponentTypes.Add(type);

            // 兼容组件弱提示：只写 Info 日志（不占 Warning 额度），检查器里也会显示同样提示。
            string hint = UXPComponentRegistry.GetUpgradeHint(type);
            if (!string.IsNullOrEmpty(hint))
            {
                Log.Note($"node '{node.GameObject.name}' uses legacy component '{type.Name}'; {hint}");
            }
        }

        static void WarnUnknownComponent(NodeBuild node, string token, string xmlPath, BuildStats stats)
        {
            if (UXPComponentRegistry.TryResolveInfo(token, out UXPComponentInfo info))
            {
                Log.Warn(stats,
                    $"component '{token}' on node '{node.GameObject.name}' is optional and not available " +
                    $"({info.Note}); install the required package (TextMeshPro) or drop it; skipped (xml: {xmlPath})");
                return;
            }

            // Lite 版遇到专业版专属组件时给升级提示，而不是笼统的“不在白名单”。
            if (UXPEdition.IsProOnlyComponent(token))
            {
                Log.Warn(stats, $"node '{node.GameObject.name}': {UXPEdition.ProOnlyMessage(token)} (xml: {xmlPath})");
                return;
            }

            Log.Warn(stats,
                $"component type '{token}' on node '{node.GameObject.name}' is not in the recommended whitelist; " +
                $"skipped (xml: {xmlPath})");
        }

        static void ApplyDefaults(List<NodeBuild> nodes, BuildStats stats)
        {
            foreach (NodeBuild node in nodes)
            {
                // Button.targetGraphic 由 ApplyAutoWiring 统一处理（显式配置优先）。
                var text = node.GameObject.GetComponent<Text>();
                if (text != null && text.font == null)
                {
                    if (!HasAttribute(FindBindingElement(node, typeof(Text)), "font"))
                    {
                        Font font = GetDefaultFont();
                        if (font != null)
                        {
                            text.font = font;
                            stats.Defaults++;
                        }
                    }
                }

                ApplyTmpDefaultFont(node, stats);
            }
        }

        static void ApplyTmpDefaultFont(NodeBuild node, BuildStats stats)
        {
            foreach (Type type in node.ComponentTypes)
            {
                if (!IsTmpTextType(type))
                {
                    continue;
                }

                Component component = node.GameObject.GetComponent(type);
                if (component == null)
                {
                    continue;
                }

                PropertyInfo fontProperty = type.GetProperty("font", PublicInstance);
                if (fontProperty == null || !fontProperty.CanWrite)
                {
                    continue;
                }

                if (fontProperty.GetValue(component, null) != null)
                {
                    continue;
                }

                if (HasAttribute(FindBindingElement(node, type), "font"))
                {
                    continue;
                }

                object fontAsset = GetTmpDefaultFontAsset();
                if (fontAsset == null)
                {
                    continue;
                }

                try
                {
                    fontProperty.SetValue(component, fontAsset, null);
                    stats.Defaults++;
                }
                catch (Exception e)
                {
                    Log.Warn(stats, $"failed to assign default TMP font on node '{node.GameObject.name}': {e.Message}");
                }
            }
        }

        static XmlElement FindBindingElement(NodeBuild node, Type type)
        {
            foreach (ComponentBinding binding in node.Bindings)
            {
                if (binding.Type == type)
                {
                    return binding.Element;
                }
            }

            return null;
        }

        static Font GetDefaultFont()
        {
            return UXPSettings.Instance.DefaultFont;
        }

        static object GetTmpDefaultFontAsset()
        {
            object configured = UXPSettings.Instance.DefaultTmpFont;
            if (configured != null)
            {
                return configured;
            }

            if (s_tmpDefaultFontResolved)
            {
                return s_tmpDefaultFontAsset;
            }

            s_tmpDefaultFontResolved = true;
            Type settingsType = UXPComponentRegistry.FindType("TMPro.TMP_Settings");
            if (settingsType == null)
            {
                return null;
            }

            PropertyInfo defaultFontProperty =
                settingsType.GetProperty("defaultFontAsset", BindingFlags.Public | BindingFlags.Static);
            if (defaultFontProperty == null)
            {
                return null;
            }

            try
            {
                s_tmpDefaultFontAsset = defaultFontProperty.GetValue(null, null);
            }
            catch (Exception)
            {
                s_tmpDefaultFontAsset = null;
            }

            return s_tmpDefaultFontAsset;
        }

        static void ApplyProperties(List<NodeBuild> nodes, string xmlPath, BuildStats stats, GameObject root)
        {
            foreach (NodeBuild node in nodes)
            {
                foreach (ComponentBinding binding in node.Bindings)
                {
                    Component component = node.GameObject.GetComponent(binding.Type);
                    if (component == null)
                    {
                        continue;
                    }

                    foreach (XmlAttribute attribute in binding.Element.Attributes)
                    {
                        // textKey 是构建期元数据（已由本地化阶段展开成 text），不是组件成员。
                        if (string.Equals(
                                attribute.Name,
                                UXPFeatures.TextKeyAttribute,
                                StringComparison.Ordinal))
                        {
                            continue;
                        }

                        ApplyAttribute(node, component, attribute, xmlPath, stats, nodes, root);
                    }
                }
            }
        }

        static void ApplyAttribute(
            NodeBuild node,
            Component component,
            XmlAttribute attribute,
            string xmlPath,
            BuildStats stats,
            List<NodeBuild> nodes,
            GameObject root)
        {
            Type componentType = component.GetType();
            if (!TryResolveMemberPath(componentType, attribute.Name, out List<MemberInfo> members, out Type valueType, out _))
            {
                Log.Warn(stats,
                    $"component '{componentType.Name}' on node '{node.GameObject.name}' has no writable member " +
                    $"'{attribute.Name}'; ignored (xml: {xmlPath})");
                return;
            }

            MemberInfo member = members[members.Count - 1];
            bool nested = members.Count > 1;
            string raw = attribute.Value ?? string.Empty;

            // @ref:#id / @ref:/Root/Child / @ref:../Sibling / 旧式 @ref:节点名 在全部节点建好后统一解析。
            if (IsNodeReference(raw))
            {
                if (nested)
                {
                    Log.Warn(stats,
                        $"'{attribute.Name}' is a nested member path; @ref is only supported on direct members " +
                        $"(node: '{node.GameObject.name}', xml: {xmlPath})");
                    return;
                }

                if (!TryResolveNodeReference(raw, nodes, node, root, stats, out GameObject target))
                {
                    Log.Warn(stats,
                        $"'{attribute.Name}' on component '{componentType.Name}' references unknown node '{raw}'; " +
                        $"left empty (node: '{node.GameObject.name}', xml: {xmlPath})");
                    return;
                }

                if (!TryAssignNodeReference(component, member, valueType, target, out string referenceError))
                {
                    Log.Warn(stats,
                        $"cannot set '{attribute.Name}' on component '{componentType.Name}': {referenceError}; " +
                        $"ignored (node: '{node.GameObject.name}', xml: {xmlPath})");
                    return;
                }

                stats.Properties++;
                return;
            }

            if (IsAssetReference(raw))
            {
                if (nested || !typeof(Object).IsAssignableFrom(valueType))
                {
                    Log.Warn(stats,
                        $"property '{attribute.Name}' on component '{componentType.Name}' does not accept an asset " +
                        $"reference; ignored (node: '{node.GameObject.name}', xml: {xmlPath})");
                    return;
                }

                Object asset = LoadAsset(raw, valueType, out string assetError);
                if (asset == null)
                {
                    Log.Warn(stats,
                        $"{assetError}; '{attribute.Name}' on component '{componentType.Name}' left empty " +
                        $"(node: '{node.GameObject.name}', xml: {xmlPath})");
                    SetMemberValue(component, member, null);
                    return;
                }

                SetMemberValue(component, member, asset);
                stats.Assets++;
                stats.Properties++;
                return;
            }

            if (!TryConvertValue(raw, valueType, out object value, out string conversionError))
            {
                Log.Warn(stats,
                    $"cannot set '{attribute.Name}' on component '{componentType.Name}': {conversionError} " +
                    $"(node: '{node.GameObject.name}', xml: {xmlPath})");
                return;
            }

            if (!TrySetMemberPath(component, members, 0, value, out string setError))
            {
                Log.Warn(stats,
                    $"failed to assign '{attribute.Name}' on component '{componentType.Name}': {setError}; " +
                    $"ignored (node: '{node.GameObject.name}', xml: {xmlPath})");
                return;
            }

            stats.Properties++;
        }

        /// <summary>
        /// 解析点号路径（如 colors.highlighted）为可写成员链。
        /// </summary>
        static bool TryResolveMemberPath(
            Type type,
            string path,
            out List<MemberInfo> members,
            out Type valueType,
            out string error)
        {
            members = new List<MemberInfo>();
            valueType = null;
            error = null;

            if (string.IsNullOrWhiteSpace(path))
            {
                error = "member name is empty";
                return false;
            }

            Type current = type;
            foreach (string rawSegment in path.Split('.'))
            {
                string segment = rawSegment.Trim();
                if (segment.Length == 0 ||
                    !TryFindWritableMember(current, segment, out MemberInfo member, out Type memberType))
                {
                    error = $"'{segment}' is not a writable member of {current.Name}";
                    members.Clear();
                    return false;
                }

                members.Add(member);
                current = memberType;
            }

            valueType = current;
            return true;
        }

        /// <summary>
        /// 写成员链；结构体逐层回写，保证 colors.highlighted 这类值类型嵌套生效。
        /// </summary>
        static bool TrySetMemberPath(object target, List<MemberInfo> members, int index, object value, out string error)
        {
            error = null;
            MemberInfo member = members[index];

            if (index == members.Count - 1)
            {
                return TrySetMember(target, member, value, out error);
            }

            object child;
            try
            {
                child = ReadMember(target, member);
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }

            if (child == null)
            {
                error = $"'{member.Name}' is null";
                return false;
            }

            if (!TrySetMemberPath(child, members, index + 1, value, out error))
            {
                return false;
            }

            // 值类型（struct）是副本，必须把修改后的副本写回父级。
            return TrySetMember(target, member, child, out error);
        }

        static object ReadMember(object target, MemberInfo member)
        {
            return member is PropertyInfo property
                ? property.GetValue(target, null)
                : ((FieldInfo)member).GetValue(target);
        }

        static bool TrySetMember(object target, MemberInfo member, object value, out string error)
        {
            error = null;
            try
            {
                if (member is PropertyInfo property)
                {
                    property.SetValue(target, value, null);
                }
                else if (member is FieldInfo field)
                {
                    field.SetValue(target, value);
                }

                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        // 跨节点引用与自动绑定

        /// <summary>
        /// 属性值是否写成 @ref:节点名 形式的跨节点引用。
        /// </summary>
        static bool IsNodeReference(string raw)
        {
            return raw != null && raw.TrimStart().StartsWith("@ref:", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 解析 @ref: 引用。支持四种写法：
        /// <c>@ref:#id</c>（推荐）、<c>@ref:/Root/Child</c>（从 Prefab 根开始）、
        /// <c>@ref:../Sibling</c>（相对当前节点）、<c>@ref:节点名/子节点</c>（旧式全局查找）。
        /// </summary>
        static bool TryResolveNodeReference(
            string raw,
            List<NodeBuild> nodes,
            NodeBuild current,
            GameObject root,
            BuildStats stats,
            out GameObject target)
        {
            target = null;
            if (nodes == null || raw == null)
            {
                return false;
            }

            string path = raw.TrimStart().Substring(5).Trim();
            if (path.Length == 0)
            {
                return false;
            }

            if (path[0] == '#')
            {
                string id = path.Substring(1).Trim();
                if (id.Length == 0)
                {
                    return false;
                }

                foreach (NodeBuild node in nodes)
                {
                    if (node?.GameObject != null &&
                        string.Equals(node.Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        target = node.GameObject;
                        return true;
                    }
                }

                return false;
            }

            if (path[0] == '/')
            {
                return TryResolveAbsoluteReference(path, root, out target);
            }

            if (path == "." || path == ".." ||
                path.StartsWith("./", StringComparison.Ordinal) ||
                path.StartsWith("../", StringComparison.Ordinal))
            {
                return TryResolveRelativeReference(path, current, root, out target);
            }

            return TryResolveNameReference(path, nodes, stats, out target);
        }

        static bool TryResolveAbsoluteReference(string path, GameObject root, out GameObject target)
        {
            target = null;
            if (root == null)
            {
                return false;
            }

            string[] segments = path.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            Transform current = root.transform;
            int index = 0;

            // "/Root/Child" 与 "/Child" 都接受：首段与根同名时跳过。
            if (segments.Length > 0 &&
                string.Equals(segments[0].Trim(), current.name, StringComparison.OrdinalIgnoreCase))
            {
                index = 1;
            }

            for (; index < segments.Length; index++)
            {
                current = FindChildByName(current, segments[index].Trim());
                if (current == null)
                {
                    return false;
                }
            }

            target = current.gameObject;
            return true;
        }

        static bool TryResolveRelativeReference(string path, NodeBuild current, GameObject root, out GameObject target)
        {
            target = null;
            if (current?.GameObject == null)
            {
                return false;
            }

            Transform transform = current.GameObject.transform;
            foreach (string rawSegment in path.Split('/'))
            {
                string segment = rawSegment.Trim();
                if (segment.Length == 0 || segment == ".")
                {
                    continue;
                }

                if (segment == "..")
                {
                    // 不能越过 Prefab 根。
                    if (root != null && transform == root.transform)
                    {
                        return false;
                    }

                    transform = transform.parent;
                    if (transform == null)
                    {
                        return false;
                    }

                    continue;
                }

                transform = FindChildByName(transform, segment);
                if (transform == null)
                {
                    return false;
                }
            }

            target = transform.gameObject;
            return true;
        }

        static bool TryResolveNameReference(string path, List<NodeBuild> nodes, BuildStats stats, out GameObject target)
        {
            target = null;
            string[] segments = path.Split('/');
            GameObject first = null;
            int matches = 0;

            foreach (NodeBuild node in nodes)
            {
                if (node?.GameObject == null)
                {
                    continue;
                }

                if (!string.Equals(node.GameObject.name, segments[0].Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Transform current = node.GameObject.transform;
                bool matched = true;
                for (int i = 1; i < segments.Length; i++)
                {
                    current = FindChildByName(current, segments[i].Trim());
                    if (current == null)
                    {
                        matched = false;
                        break;
                    }
                }

                if (!matched)
                {
                    continue;
                }

                matches++;
                if (first == null)
                {
                    first = current.gameObject;
                }
            }

            if (matches == 0)
            {
                return false;
            }

            if (matches > 1 && stats != null && stats.LogWarnings)
            {
                Log.Warn($"@ref:{path} matched {matches} nodes; using the first one. " + "Prefer @ref:#id or an absolute / relative path.");
            }

            target = first;
            return true;
        }

        static Transform FindChildByName(Transform parent, string name)
        {
            if (parent == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (Transform child in parent)
            {
                if (string.Equals(child.name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }
            }

            return null;
        }

        static bool TryAssignNodeReference(
            Component component,
            MemberInfo member,
            Type valueType,
            GameObject target,
            out string error)
        {
            error = null;
            object value;

            if (valueType == typeof(GameObject))
            {
                value = target;
            }
            else if (typeof(Component).IsAssignableFrom(valueType))
            {
                value = target.GetComponent(valueType);
                if (value == null)
                {
                    error = $"node '{target.name}' has no {valueType.Name} component";
                    return false;
                }
            }
            else
            {
                error = $"property type {valueType.Name} does not accept node references";
                return false;
            }

            try
            {
                if (member is PropertyInfo property)
                {
                    property.SetValue(component, value, null);
                }
                else if (member is FieldInfo field)
                {
                    field.SetValue(component, value);
                }

                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        /// <summary>
        /// 补齐 ScrollRect / Toggle / Slider / Scrollbar / Dropdown / InputField 的常用引用；
        /// 只在 XML 未显式配置且属性为空时填充。
        /// </summary>
        static void ApplyAutoWiring(List<NodeBuild> nodes, BuildStats stats)
        {
            foreach (NodeBuild node in nodes)
            {
                WireButton(node, stats);
                WireToggle(node, stats);
                WireSlider(node, stats);
                WireScrollbar(node, stats);
                WireScrollRect(node, stats);
                WireDropdown(node, stats, "TMPro.TMP_Dropdown");
                WireDropdown(node, stats, "Dropdown");
                WireInputField(node, stats, "TMPro.TMP_InputField");
                WireInputField(node, stats, "InputField");
            }
        }

        static Component GetComponentByName(NodeBuild node, string typeName)
        {
            Type type = UXPComponentRegistry.ResolveComponentType(typeName) ??
                        UXPComponentRegistry.FindType(typeName);
            return type == null || node?.GameObject == null ? null : node.GameObject.GetComponent(type);
        }

        static void WireButton(NodeBuild node, BuildStats stats)
        {
            var button = GetComponentByName(node, "Button") as Button;
            if (button == null || button.targetGraphic != null)
            {
                return;
            }

            if (HasExplicitMember(node, typeof(Button), "targetGraphic"))
            {
                return;
            }

            var image = node.GameObject.GetComponent<Image>();
            if (image != null)
            {
                button.targetGraphic = image;
                stats.Defaults++;
            }
        }

        static void WireToggle(NodeBuild node, BuildStats stats)
        {
            var toggle = GetComponentByName(node, "Toggle") as Toggle;
            if (toggle == null)
            {
                return;
            }

            if (toggle.targetGraphic == null && !HasExplicitMember(node, typeof(Toggle), "targetGraphic"))
            {
                var image = node.GameObject.GetComponent<Image>();
                if (image != null)
                {
                    toggle.targetGraphic = image;
                    stats.Defaults++;
                }
            }

            if (toggle.graphic == null && !HasExplicitMember(node, typeof(Toggle), "graphic"))
            {
                // 约定：勾选标记子节点命名为 Checkmark。
                GameObject checkmark = FindDescendant(node.GameObject, "Checkmark", "Check", "On");
                if (checkmark != null && checkmark.GetComponent<Graphic>() != null)
                {
                    toggle.graphic = checkmark.GetComponent<Graphic>();
                    stats.Defaults++;
                }
            }
        }

        static void WireSlider(NodeBuild node, BuildStats stats)
        {
            var slider = GetComponentByName(node, "Slider") as Slider;
            if (slider == null)
            {
                return;
            }

            if (slider.fillRect == null && !HasExplicitMember(node, typeof(Slider), "fillRect"))
            {
                GameObject fill = FindDescendant(node.GameObject, "Fill", "Fill Area");
                if (fill != null)
                {
                    slider.fillRect = fill.GetComponent<RectTransform>();
                    stats.Defaults++;
                }
            }

            if (slider.handleRect == null && !HasExplicitMember(node, typeof(Slider), "handleRect"))
            {
                GameObject handle = FindDescendant(node.GameObject, "Handle", "Handle Slide Area");
                if (handle != null)
                {
                    slider.handleRect = handle.GetComponent<RectTransform>();
                    stats.Defaults++;
                }
            }
        }

        static void WireScrollbar(NodeBuild node, BuildStats stats)
        {
            var scrollbar = GetComponentByName(node, "Scrollbar") as Scrollbar;
            if (scrollbar == null || scrollbar.handleRect != null ||
                HasExplicitMember(node, typeof(Scrollbar), "handleRect"))
            {
                return;
            }

            GameObject handle = FindDescendant(node.GameObject, "Handle", "Handle Slide Area");
            if (handle != null)
            {
                scrollbar.handleRect = handle.GetComponent<RectTransform>();
                stats.Defaults++;
            }
        }

        static void WireScrollRect(NodeBuild node, BuildStats stats)
        {
            var scrollRect = GetComponentByName(node, "ScrollRect") as ScrollRect;
            if (scrollRect == null)
            {
                return;
            }

            if (scrollRect.viewport == null && !HasExplicitMember(node, typeof(ScrollRect), "viewport"))
            {
                GameObject viewport = FindDescendant(node.GameObject, "Viewport");
                if (viewport == null)
                {
                    // 兜底：第一个带 RectMask2D / Mask 的子节点，其次第一个子节点。
                    for (int i = 0; i < node.GameObject.transform.childCount; i++)
                    {
                        GameObject child = node.GameObject.transform.GetChild(i).gameObject;
                        if (child.GetComponent<RectMask2D>() != null || child.GetComponent<Mask>() != null)
                        {
                            viewport = child;
                            break;
                        }
                    }

                    if (viewport == null && node.GameObject.transform.childCount > 0)
                    {
                        viewport = node.GameObject.transform.GetChild(0).gameObject;
                    }
                }

                if (viewport != null && viewport.GetComponent<RectTransform>() != null)
                {
                    scrollRect.viewport = viewport.GetComponent<RectTransform>();
                    stats.Defaults++;
                }
            }

            if (scrollRect.content == null && !HasExplicitMember(node, typeof(ScrollRect), "content"))
            {
                RectTransform viewportRect = scrollRect.viewport;
                GameObject content = null;
                if (viewportRect != null)
                {
                    content = FindDescendant(viewportRect.gameObject, "Content");
                    if (content == null && viewportRect.childCount > 0)
                    {
                        content = viewportRect.GetChild(0).gameObject;
                    }
                }
                else
                {
                    content = FindDescendant(node.GameObject, "Content");
                }

                if (content != null && content.GetComponent<RectTransform>() != null)
                {
                    scrollRect.content = content.GetComponent<RectTransform>();
                    stats.Defaults++;
                }
            }
        }

        static void WireDropdown(NodeBuild node, BuildStats stats, string typeName)
        {
            Component dropdown = GetComponentByName(node, typeName);
            if (dropdown == null)
            {
                return;
            }

            Type type = dropdown.GetType();
            TryWireProperty(dropdown, type, "template", () => FindDescendant(node.GameObject, "Template"), stats, typeName);
            TryWireProperty(dropdown, type, "captionText", () => FindDescendant(node.GameObject, "Label"), stats, typeName);
            TryWireProperty(dropdown, type, "itemText", () => FindDescendant(node.GameObject, "Item Label", "Item"), stats, typeName);
        }

        static void WireInputField(NodeBuild node, BuildStats stats, string typeName)
        {
            Component inputField = GetComponentByName(node, typeName);
            if (inputField == null)
            {
                return;
            }

            Type type = inputField.GetType();
            TryWireProperty(inputField, type, "textViewport", () => FindDescendant(node.GameObject, "Text Area"), stats, typeName);
            TryWireProperty(inputField, type, "textComponent", () => FindChildWithText(node.GameObject), stats, typeName);
        }

        static void TryWireProperty(
            Component component,
            Type type,
            string memberName,
            Func<GameObject> targetProvider,
            BuildStats stats,
            string typeLabel)
        {
            if (!TryFindWritableMember(type, memberName, out MemberInfo member, out Type valueType))
            {
                return;
            }

            object current;
            try
            {
                current = member is PropertyInfo property ? property.GetValue(component, null) : ((FieldInfo)member).GetValue(component);
            }
            catch (Exception)
            {
                return;
            }

            if (current != null)
            {
                return;
            }

            GameObject target = targetProvider();
            if (target == null)
            {
                return;
            }

            if (TryAssignNodeReference(component, member, valueType, target, out _))
            {
                stats.Defaults++;
            }
            else if (stats.LogWarnings)
            {
                Log.Warn($"failed to auto-bind {typeLabel}.{memberName} (node '{target.name}' has an incompatible type)");
            }
        }

        /// <summary>
        /// 找到第一个挂载 Legacy Text 或 TMP 文本子组件的子节点。
        /// </summary>
        static GameObject FindChildWithText(GameObject root)
        {
            if (root == null)
            {
                return null;
            }

            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || child.gameObject == root)
                {
                    continue;
                }

                if (child.GetComponent<Text>() != null)
                {
                    return child.gameObject;
                }

                Type tmpType = UXPComponentRegistry.FindType("TMPro.TMP_Text");
                if (tmpType != null && child.GetComponent(tmpType) != null)
                {
                    return child.gameObject;
                }
            }

            return null;
        }

        static GameObject FindDescendant(GameObject root, params string[] names)
        {
            if (root == null || names == null || names.Length == 0)
            {
                return null;
            }

            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || child.gameObject == root)
                {
                    continue;
                }

                foreach (string name in names)
                {
                    if (string.Equals(child.name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return child.gameObject;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// XML 是否显式写过某个组件的成员（显式配置优先级高于自动绑定）。
        /// </summary>
        static bool HasExplicitMember(NodeBuild node, Type type, string memberName)
        {
            return HasAttribute(FindBindingElement(node, type), memberName);
        }

        static bool TryFindWritableMember(Type type, string memberName, out MemberInfo member, out Type valueType)
        {
            member = null;
            valueType = null;
            PropertyInfo looseProperty = null;

            foreach (PropertyInfo property in type.GetProperties(PublicInstance))
            {
                if (!property.CanWrite || property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                if (string.Equals(property.Name, memberName, StringComparison.Ordinal))
                {
                    member = property;
                    valueType = property.PropertyType;
                    return true;
                }

                if (looseProperty == null &&
                    string.Equals(property.Name, memberName, StringComparison.OrdinalIgnoreCase))
                {
                    looseProperty = property;
                }
            }

            if (looseProperty != null)
            {
                member = looseProperty;
                valueType = looseProperty.PropertyType;
                return true;
            }

            FieldInfo looseField = null;
            foreach (FieldInfo field in type.GetFields(PublicInstance))
            {
                if (field.IsInitOnly || field.IsLiteral)
                {
                    continue;
                }

                if (string.Equals(field.Name, memberName, StringComparison.Ordinal))
                {
                    member = field;
                    valueType = field.FieldType;
                    return true;
                }

                if (looseField == null &&
                    string.Equals(field.Name, memberName, StringComparison.OrdinalIgnoreCase))
                {
                    looseField = field;
                }
            }

            if (looseField != null)
            {
                member = looseField;
                valueType = looseField.FieldType;
                return true;
            }

            return false;
        }

        static void SetMemberValue(Component component, MemberInfo member, object value)
        {
            try
            {
                if (member is PropertyInfo property)
                {
                    property.SetValue(component, value, null);
                }
                else if (member is FieldInfo field)
                {
                    field.SetValue(component, value);
                }
            }
            catch (Exception e)
            {
                Log.Warn($"failed to assign '{member.Name}' on component '{component.GetType().Name}': {e.Message}");
            }
        }

        /// <summary>
        /// 把 XML 属性文本解析成指定类型的值（检查器与编译器共用同一套规则）。
        /// </summary>
        /// <summary>
        /// 把 XML 属性文本解析成指定类型的值（检查器与编译器共用同一套规则）。
        /// </summary>
        public static bool TryConvertValue(string raw, Type targetType, out object value, out string error)
        {
            return UXPValueConverters.TryConvert(raw, targetType, out value, out error);
        }

        static bool IsAssetReference(string raw)
        {
            return raw != null && raw.TrimStart().StartsWith("@", StringComparison.Ordinal);
        }

        static Object LoadAsset(string raw, Type targetType, out string error)
        {
            error = null;
            string assetPath = NormalizeAssetPath(raw.TrimStart().Substring(1));

            if (!assetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                !IsInsideProject(assetPath))
            {
                error = $"asset reference must be inside Assets/: '{raw}'";
                return null;
            }

            Object asset = AssetDatabase.LoadAssetAtPath(assetPath, targetType);

            // 纹理以 Sprite 子资源形式存在时，LoadAssetAtPath 可能拿不到主 Sprite，补一次兜底查找。
            if (asset == null && targetType == typeof(Sprite))
            {
                foreach (Object candidate in AssetDatabase.LoadAllAssetsAtPath(assetPath))
                {
                    if (candidate is Sprite sprite)
                    {
                        asset = sprite;
                        break;
                    }
                }
            }

            if (asset == null)
            {
                error = $"asset not found or has wrong type: '{assetPath}' (expected {targetType.Name})";
            }

            return asset;
        }

        static Type ResolveComponentType(string name)
        {
            return UXPComponentRegistry.ResolveComponentType(name);
        }

        static bool IsTmpTextType(Type type)
        {
            return type != null &&
                   UXPComponentRegistry.TryGetInfo(type, out UXPComponentInfo info) &&
                   info.IsTmp;
        }

        static string GetProjectRoot()
        {
            return Directory.GetParent(Application.dataPath).FullName;
        }

        /// <summary>
        /// 把绝对路径或项目相对路径统一成 "Assets/..." 形式；项目外路径返回 null。
        /// </summary>
        public static string ToProjectRelative(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            string normalized = path.Trim().Replace('\\', '/');
            if (normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(normalized, "Assets", StringComparison.OrdinalIgnoreCase))
            {
                return normalized;
            }

            string projectRoot = GetProjectRoot().Replace('\\', '/');
            string full;
            try
            {
                full = Path.GetFullPath(path).Replace('\\', '/');
            }
            catch (Exception)
            {
                return null;
            }

            if (!full.StartsWith(projectRoot + "/", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return full.Substring(projectRoot.Length + 1);
        }

        static string ToAbsolutePath(string assetPath)
        {
            return Path.Combine(GetProjectRoot(), assetPath.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>
        /// 用完整路径判断资产路径是否仍在工程内，避免把文件名里的 ".." 误判为目录穿越。
        /// </summary>
        static bool IsInsideProject(string assetPath)
        {
            try
            {
                string root = Path.GetFullPath(GetProjectRoot())
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string full = Path.GetFullPath(ToAbsolutePath(assetPath));
                return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        static string NormalizeAssetPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            string normalized = path.Trim().Replace('\\', '/');
            while (normalized.Contains("//"))
            {
                normalized = normalized.Replace("//", "/");
            }

            if (normalized.StartsWith("./", StringComparison.Ordinal))
            {
                normalized = normalized.Substring(2);
            }

            return normalized.TrimEnd('/');
        }

        static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "Prefab";
            }

            char[] invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(name.Length);
            foreach (char character in name)
            {
                builder.Append(Array.IndexOf(invalid, character) >= 0 ? '_' : character);
            }

            string result = builder.ToString().Trim();
            return result.Length == 0 ? "Prefab" : result;
        }

        static bool EnsureFolder(string assetFolder, string xmlPath)
        {
            if (string.IsNullOrEmpty(assetFolder) ||
                string.Equals(assetFolder, "Assets", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (AssetDatabase.IsValidFolder(assetFolder))
            {
                return true;
            }

            string parent = Path.GetDirectoryName(assetFolder);
            parent = parent == null ? string.Empty : parent.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent))
            {
                Log.Error($"cannot resolve parent folder of '{assetFolder}' (xml: {xmlPath})");
                return false;
            }

            if (!EnsureFolder(parent, xmlPath))
            {
                return false;
            }

            string leaf = Path.GetFileName(assetFolder);
            string created = AssetDatabase.CreateFolder(parent, leaf);
            if (!string.IsNullOrEmpty(created))
            {
                return true;
            }

            // 目录可能已存在于磁盘但尚未被 AssetDatabase 收录，补一次刷新后再确认。
            try
            {
                Directory.CreateDirectory(ToAbsolutePath(assetFolder));
                AssetDatabase.Refresh();
            }
            catch (Exception e)
            {
                Log.Error($"failed to create folder '{assetFolder}': {e.Message} (xml: {xmlPath})");
                return false;
            }

            if (!AssetDatabase.IsValidFolder(assetFolder))
            {
                Log.Error($"failed to create folder '{assetFolder}' (xml: {xmlPath})");
                return false;
            }

            return true;
        }

        static string GetAttribute(XmlElement element, string name)
        {
            if (element == null || element.Attributes == null)
            {
                return null;
            }

            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (string.Equals(attribute.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return attribute.Value;
                }
            }

            return null;
        }

        static bool HasAttribute(XmlElement element, string name)
        {
            if (element == null || element.Attributes == null)
            {
                return false;
            }

            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (string.Equals(attribute.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        static bool IsNodeElement(XmlElement element)
        {
            return string.Equals(element.Name, NodeTag, StringComparison.OrdinalIgnoreCase);
        }

        static bool IsSchemaHintAttribute(XmlAttribute attribute)
        {
            if (attribute == null)
            {
                return false;
            }

            if (string.Equals(attribute.Prefix, "xmlns", StringComparison.Ordinal) ||
                string.Equals(attribute.Name, "xmlns", StringComparison.Ordinal) ||
                string.Equals(attribute.NamespaceURI, "http://www.w3.org/2000/xmlns/", StringComparison.Ordinal))
            {
                return true;
            }

            return string.Equals(
                       attribute.NamespaceURI,
                       "http://www.w3.org/2001/XMLSchema-instance",
                       StringComparison.Ordinal) &&
                   (string.Equals(attribute.LocalName, "noNamespaceSchemaLocation", StringComparison.Ordinal) ||
                    string.Equals(attribute.LocalName, "schemaLocation", StringComparison.Ordinal));
        }

        static bool IsOneOf(string value, params string[] candidates)
        {
            foreach (string candidate in candidates)
            {
                if (string.Equals(value, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 配置变更后丢弃字体缓存。
        /// </summary>
        internal static void ResetCaches()
        {
            s_tmpDefaultFontAsset = null;
            s_tmpDefaultFontResolved = false;
        }
    }
}
