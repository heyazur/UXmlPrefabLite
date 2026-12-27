// Inspector 与预览窗口共用的工具：XML 资产识别、分辨率/布局、棋盘格背景与 RectTransform 摘要。

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Azur.UXP
{
    /// <summary>
    /// 预览画布的背景样式：Checker 为透明棋盘格，其余三种为纯色填充。
    /// </summary>
    public enum UXPBackground
    {
        Checker = 0,
        Dark = 1,
        MidGray = 2,
        Light = 3,
    }

    /// <summary>
    /// 画布上的安全区 / 设备比例参考框。
    /// </summary>
    public enum UXPSafeArea
    {
        Off = 0,
        Safe90 = 1,
        PhoneNotch = 2,
        Tablet = 3,
    }

    /// <summary>
    /// Inspector 与预览窗口共用的静态工具：识别 XML 资产、计算预览分辨率与布局、
    /// 绘制棋盘格背景与边框，并生成 RectTransform 摘要文本。
    /// </summary>
    public static class UXPUtility
    {
        /// <summary>
        /// 预览默认打开目录；由工程配置决定。
        /// </summary>
        public static string PreviewDefaultFolder => UXPSettings.Instance.SourceFolder;

        public const int MaxPreviewDimension = 2048;
        public const int InspectorPreviewDimension = 1024;

        static Texture2D s_checker;

        public static readonly Color DarkBackground = new Color(0.105f, 0.112f, 0.125f, 1f);
        public static readonly Color MidGrayBackground = new Color(0.28f, 0.29f, 0.31f, 1f);
        public static readonly Color LightBackground = new Color(0.78f, 0.79f, 0.80f, 1f);

        // 资产识别

        public static string GetAssetPath(UnityEngine.Object asset)
        {
            if (asset == null)
            {
                return null;
            }

            return AssetDatabase.GetAssetPath(asset);
        }

        public static bool IsXmlAssetPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string normalized = path.Trim().Replace('\\', '/');
            return normalized.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) &&
                   normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsPreviewable(TextAsset asset)
        {
            return asset != null && IsXmlAssetPath(GetAssetPath(asset));
        }

        public static bool IsPreviewablePath(string assetPath)
        {
            return IsXmlAssetPath(assetPath) && File.Exists(ToAbsolutePath(assetPath));
        }

        public static string ToAbsolutePath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return string.Empty;
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.Combine(projectRoot, assetPath.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>
        /// 统一的安全 XML 读取：禁用 DTD 与外部解析器，忽略注释与空白。
        /// </summary>
        public static XmlDocument LoadXmlDocument(string absolutePath)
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

        /// <summary>
        /// 时间戳 + 文件长度，用于检测保存；读不到时返回空串。
        /// </summary>
        public static string GetFileStamp(string assetPath)
        {
            string absolute = ToAbsolutePath(assetPath);
            try
            {
                if (!File.Exists(absolute))
                {
                    return string.Empty;
                }

                var info = new FileInfo(absolute);
                return $"{info.LastWriteTimeUtc.Ticks}:{info.Length}";
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        public static DateTime GetFileWriteTimeUtc(string assetPath)
        {
            string absolute = ToAbsolutePath(assetPath);
            try
            {
                return File.Exists(absolute) ? File.GetLastWriteTimeUtc(absolute) : DateTime.MinValue;
            }
            catch (Exception)
            {
                return DateTime.MinValue;
            }
        }

        // 分辨率 / 布局

        /// <summary>
        /// 根据根节点尺寸推导预览分辨率；拉伸型根节点回退到 1920x1080。
        /// </summary>
        public static void ChooseResolution(
            GameObject root,
            int maxDimension,
            out int width,
            out int height)
        {
            width = 1920;
            height = 1080;

            RectTransform rect = root == null ? null : root.GetComponent<RectTransform>();
            if (rect != null)
            {
                Vector2 size = rect.sizeDelta;
                if (size.x > 1f && size.y > 1f)
                {
                    width = Mathf.RoundToInt(size.x * 1.08f + 32f);
                    height = Mathf.RoundToInt(size.y * 1.08f + 32f);
                }
            }

            FitWithin(ref width, ref height, Mathf.Max(64, maxDimension));
        }

        public static void FitWithin(ref int width, ref int height, int maxDimension)
        {
            width = Mathf.Clamp(width, 16, 8192);
            height = Mathf.Clamp(height, 16, 8192);

            int longest = Mathf.Max(width, height);
            if (longest <= maxDimension)
            {
                return;
            }

            float scale = maxDimension / (float)longest;
            width = Mathf.Max(16, Mathf.RoundToInt(width * scale));
            height = Mathf.Max(16, Mathf.RoundToInt(height * scale));
        }

        public static Rect FitRect(Rect container, int width, int height)
        {
            if (container.width <= 1f || container.height <= 1f || width <= 0 || height <= 0)
            {
                return new Rect(container.x, container.y, 0f, 0f);
            }

            float aspect = width / (float)height;
            float containerAspect = container.width / container.height;
            float drawWidth;
            float drawHeight;

            if (containerAspect > aspect)
            {
                drawHeight = container.height;
                drawWidth = drawHeight * aspect;
            }
            else
            {
                drawWidth = container.width;
                drawHeight = drawWidth / aspect;
            }

            return new Rect(
                container.x + (container.width - drawWidth) * 0.5f,
                container.y + (container.height - drawHeight) * 0.5f,
                drawWidth,
                drawHeight);
        }

        /// <summary>
        /// 计算设备比例框与安全区：PhoneNotch 使用 19.5:9 框 + 上下刘海内缩，
        /// Tablet 使用 4:3 框 + 5% 边距，Safe90 只画 5% 通用安全区。
        /// </summary>
        public static void ComputeSafeArea(
            Rect display,
            UXPSafeArea mode,
            out Rect frame,
            out Rect safe)
        {
            frame = display;
            safe = display;

            if (display.width <= 1f || display.height <= 1f || mode == UXPSafeArea.Off)
            {
                return;
            }

            if (mode == UXPSafeArea.Safe90)
            {
                float insetX = display.width * 0.05f;
                float insetY = display.height * 0.05f;
                safe = new Rect(
                    display.x + insetX,
                    display.y + insetY,
                    Mathf.Max(1f, display.width - insetX * 2f),
                    Mathf.Max(1f, display.height - insetY * 2f));
                return;
            }

            float targetAspect = mode == UXPSafeArea.PhoneNotch ? 19.5f / 9f : 4f / 3f;
            float width = display.width;
            float height = width / targetAspect;
            if (height > display.height)
            {
                height = display.height;
                width = height * targetAspect;
            }

            frame = new Rect(
                display.x + (display.width - width) * 0.5f,
                display.y + (display.height - height) * 0.5f,
                width,
                height);

            if (mode == UXPSafeArea.PhoneNotch)
            {
                // 刘海屏：顶部状态栏 / 挖孔 + 底部 Home 指示条 + 少量左右内缩。
                float left = frame.width * 0.025f;
                float right = frame.width * 0.025f;
                float top = frame.height * 0.055f;
                float bottom = frame.height * 0.035f;
                safe = new Rect(
                    frame.x + left,
                    frame.y + top,
                    Mathf.Max(1f, frame.width - left - right),
                    Mathf.Max(1f, frame.height - top - bottom));
            }
            else
            {
                float insetX = frame.width * 0.05f;
                float insetY = frame.height * 0.05f;
                safe = new Rect(
                    frame.x + insetX,
                    frame.y + insetY,
                    Mathf.Max(1f, frame.width - insetX * 2f),
                    Mathf.Max(1f, frame.height - insetY * 2f));
            }
        }

        // 背景 / 边框

        public static Color GetBackgroundColor(UXPBackground background)
        {
            switch (background)
            {
                case UXPBackground.Dark:
                    return DarkBackground;
                case UXPBackground.MidGray:
                    return MidGrayBackground;
                case UXPBackground.Light:
                    return LightBackground;
                default:
                    return new Color(0f, 0f, 0f, 0f);
            }
        }

        public static bool IsTransparent(UXPBackground background)
        {
            return background == UXPBackground.Checker;
        }

        public static void DrawBackground(Rect rect, UXPBackground background)
        {
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            if (IsTransparent(background))
            {
                DrawChecker(rect);
                return;
            }

            EditorGUI.DrawRect(rect, GetBackgroundColor(background));
        }

        public static void DrawChecker(Rect rect)
        {
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            Texture2D checker = GetCheckerTexture();
            Color oldColor = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(
                rect,
                checker,
                new Rect(0f, 0f, Mathf.Max(1f, rect.width / 16f), Mathf.Max(1f, rect.height / 16f)));
            GUI.color = oldColor;
        }

        public static void DrawBorder(Rect rect, Color color, float thickness = 1f)
        {
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

        public static void DrawPreviewTexture(Rect rect, Texture texture)
        {
            if (texture == null || rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            Color oldColor = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, true);
            GUI.color = oldColor;
            DrawBorder(rect, new Color(0f, 0f, 0f, 0.55f));
        }

        static Texture2D GetCheckerTexture()
        {
            if (s_checker != null)
            {
                return s_checker;
            }

            const int size = 16;
            s_checker = new Texture2D(size * 2, size * 2, TextureFormat.RGBA32, false)
            {
                name = "UXPChecker",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                anisoLevel = 0,
            };

            Color light = new Color(0.42f, 0.43f, 0.45f, 1f);
            Color dark = new Color(0.33f, 0.34f, 0.36f, 1f);
            var pixels = new Color[size * 2 * size * 2];
            for (int y = 0; y < size * 2; y++)
            {
                for (int x = 0; x < size * 2; x++)
                {
                    bool second = (x / size + y / size) % 2 == 1;
                    pixels[y * size * 2 + x] = second ? dark : light;
                }
            }

            s_checker.SetPixels(pixels);
            s_checker.Apply(false, false);
            return s_checker;
        }

        public static string DescribeRect(RectTransform rect)
        {
            if (rect == null)
            {
                return string.Empty;
            }

            Rect localRect = rect.rect;
            string components = DescribeComponents(rect.gameObject);
            return $"{rect.name}\n{localRect.width:0.#} x {localRect.height:0.#}" +
                   (string.IsNullOrEmpty(components) ? string.Empty : $"\n{components}");
        }

        static string DescribeComponents(GameObject go)
        {
            var names = new List<string>();
            foreach (Component component in go.GetComponents<Component>())
            {
                if (component == null || component is RectTransform || component is CanvasRenderer)
                {
                    continue;
                }

                names.Add(component.GetType().Name);
            }

            return string.Join(", ", names);
        }
    }
}
