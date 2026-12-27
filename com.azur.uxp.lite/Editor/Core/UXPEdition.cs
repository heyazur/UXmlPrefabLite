// UXPEdition.cs —— 版本定义与能力边界（Lite / Pro）。
//
// 两个发行版共用同一份核心源码，差异只在这一个文件里声明：
//   * 打包脚本把下面 IsPro 常量改成 false，即得到 Lite 版编译结果；
//   * Lite 只保留 RectTransform / Image / 文本 / Button 这套基础组件；
//   * 专业版专属编辑器（三栏工作台 / 撤销栈 / 回写 / 组合模板 / 模板变量 / 多语言 / 批处理）
//     物理上不出现在 Lite 包里，因此这里只需要声明“组件白名单”这一层边界。

using System.Collections.Generic;

namespace Azur.UXP
{
    /// <summary>
    /// 发行版本类型。
    /// </summary>
    public enum UXPEditionKind
    {
        Lite = 0,
        Pro = 1,
    }

    /// <summary>
    /// 版本元信息与组件白名单门控。
    /// </summary>
    public static class UXPEdition
    {
        /// <summary>
        /// true = 专业版。打包脚本生成的 Lite 包会把这一行改写成 false，
        /// 核心代码里不要再出现别处写死的版本判断。
        /// </summary>
        public const bool IsPro = false;

        /// <summary>
        /// 插件版本号（与 package.json 保持一致）。
        /// </summary>
        public const string Version = "1.0.0";

        public static UXPEditionKind Kind =>
            IsPro ? UXPEditionKind.Pro : UXPEditionKind.Lite;

        /// <summary>
        /// 运行期读版本用这个属性（不要直接用常量做 UI 分支）：常量分支会让另一个分支
        /// 被编译器判成“无法访问的代码”，在商业包里留下 CS0162 警告。
        /// </summary>
        public static bool ProBuild => IsPro;

        /// <summary>
        /// 产品名，用于窗口标题、日志与文档。
        /// </summary>
        public static string ProductName => IsPro ? "UXML Prefab" : "UXML Prefab Lite";

        /// <summary>
        /// UPM 包名。
        /// </summary>
        public static string PackageId => IsPro
            ? "com.azur.uxp"
            : "com.azur.uxp.lite";

        /// <summary>
        /// 项目内产品根目录（不含结尾斜杠）。
        /// </summary>
        public static string PackageRoot => IsPro
            ? "Assets/UXMLPrefabPro"
            : "Assets/UXMLPrefabLite";

        /// <summary>
        /// Asset Store 商品页 / 技术支持地址，用于升级提示。
        /// </summary>
        public const string StoreUrl = "https://assetstore.unity.com/packages/tools/gui/uxml-prefab";

        // Lite 允许的组件（大小写不敏感）。TextMeshProUGUI / Text 互为降级关系，两个都留，
        // 保证没装 TMP 的工程仍能出文字。
        static readonly HashSet<string> s_liteAllowList = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase)
        {
            "RectTransform",
            "CanvasRenderer",
            "Image",
            "TextMeshProUGUI",
            "TextMeshPro",
            "Text",
            "Button",
        };

        // 专业版才解锁的组件：用于把“未收录组件”的告警换成升级提示。
        static readonly HashSet<string> s_proOnlyComponents = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase)
        {
            "RawImage", "Shadow", "Outline", "Mask", "RectMask2D", "CanvasGroup",
            "Toggle", "ToggleGroup", "Slider", "Scrollbar", "Selectable", "EventTrigger",
            "Dropdown", "TMP_Dropdown", "InputField", "TMP_InputField",
            "HorizontalLayoutGroup", "VerticalLayoutGroup", "GridLayoutGroup",
            "LayoutElement", "ContentSizeFitter", "AspectRatioFitter",
            "ScrollRect",
            // 常用别名
            "ScrollView", "ScrollList", "Mask2D", "Fitter", "Toggle Group",
            "TMP", "TMPText", "TMP_Text", "TMP_TextWorld",
        };

        /// <summary>
        /// 该组件是否允许在当前版本里使用。
        /// </summary>
        public static bool IsComponentAllowed(string name)
        {
            if (IsPro || string.IsNullOrEmpty(name))
            {
                return true;
            }

            return s_liteAllowList.Contains(ShortName(name));
        }

        /// <summary>
        /// 该组件是否属于“专业版才能用”的能力（用于生成升级提示）。
        /// </summary>
        public static bool IsProOnlyComponent(string name)
        {
            return !IsPro && !string.IsNullOrEmpty(name) && s_proOnlyComponents.Contains(ShortName(name));
        }

        /// <summary>
        /// Lite 包遇到专业版组件时的提示文案。
        /// </summary>
        public static string ProOnlyMessage(string componentName)
        {
            return $"component '{componentName}' is only supported in the Pro edition; Lite keeps RectTransform / Image / Text / Button only. " +
                   $"The component was skipped; upgrade to {ProductName} Pro to generate it.";
        }

        /// <summary>
        /// 去掉命名空间前缀（UnityEngine.UI.Image → Image）。
        /// </summary>
        static string ShortName(string name)
        {
            string trimmed = name.Trim();
            int dot = trimmed.LastIndexOf('.');
            return dot >= 0 && dot + 1 < trimmed.Length ? trimmed.Substring(dot + 1) : trimmed;
        }
    }
}
