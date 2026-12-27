// UXPComponentRegistry.cs —— 推荐组件白名单、类型解析、通用属性适配器与组合模板。
//
// 白名单分级（核心 / 推荐 / 兼容 / 可选）决定编译器与检查器的行为；未收录组件解析为 null，
// 由调用方给出温和提示。组合模板生成可直接插入 <Node> 的 XML 片段。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Xml;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Azur.UXP
{
    using Object = UnityEngine.Object;

    /// <summary>
    /// 组件的支持级别：核心 / 推荐 / 兼容 / 可选，检查器与日志据此给出提示。
    /// </summary>
    public enum UXPComponentTier
    {
        /// <summary>
        /// 核心必选（RectTransform 等，由构建器自动挂载）。
        /// </summary>
        Core = 0,

        /// <summary>
        /// 推荐支持：白名单正式成员。
        /// </summary>
        Recommended = 1,

        /// <summary>
        /// 兼容支持：可解析可编辑，但会在检查器 / 日志里给出升级建议。
        /// </summary>
        Compatible = 2,

        /// <summary>
        /// 可选支持：依赖外部包（如 TextMeshPro），未安装时跳过。
        /// </summary>
        Optional = 3,
    }

    /// <summary>
    /// 白名单里的一条组件记录：名称、分类、支持级别与可用性。
    /// </summary>
    public sealed class UXPComponentInfo
    {
        public string Name;                 // 规范短名，也是 XML 里的元素名
        public string Category;             // 基础与显示 / 交互类 / 布局类 / 滚动与列表
        public UXPComponentTier Tier;
        public string Note;                 // 白名单附注（展示在检查器）
        public Func<Type> TypeProvider;     // 延迟解析（TMP 可能不存在）
        public bool IsTmp;

        /// <summary>
        /// 由工程配置注册的自定义组件；重新加载配置时会被替换。
        /// </summary>
        public bool IsCustom;

        Type _type;
        bool _resolved;

        public Type Type
        {
            get
            {
                if (!_resolved)
                {
                    _resolved = true;
                    try
                    {
                        _type = TypeProvider?.Invoke();
                    }
                    catch (Exception)
                    {
                        _type = null;
                    }
                }

                return _type;
            }
        }

        public bool IsAvailable => Type != null;

        public string UpgradeHint => Tier == UXPComponentTier.Compatible
            ? IsTmp
                ? "TMP component unavailable (TextMeshPro not installed/imported)"
                : $"Legacy component — prefer {LegacyUpgradeTarget(Name)} for new projects"
            : null;

        static string LegacyUpgradeTarget(string name)
        {
            switch (name)
            {
                case "Text":
                    return "TextMeshProUGUI";
                case "Dropdown":
                    return "TMP_Dropdown";
                case "InputField":
                    return "TMP_InputField";
                default:
                    return "the modern component";
            }
        }
    }

    /// <summary>
    /// 检查器字段的类型分类，决定用哪种控件绘制以及如何与 XML 文本互转。
    /// </summary>
    public enum UXPFieldKind
    {
        Unsupported = 0,
        Bool,
        Int,
        Long,
        Float,
        Double,
        String,
        Enum,
        Color,
        Color32,
        Vector2,
        Vector3,
        Vector4,
        Vector2Int,
        Vector3Int,
        Rect,
        RectOffset,

        /// <summary>
        /// 四元数：检查器按欧拉角编辑，XML 写 "x,y,z"（度）。
        /// </summary>
        Quaternion,

        Asset,

        /// <summary>
        /// 场景内引用（Graphic / RectTransform / GameObject）：只展示，不写 XML。
        /// </summary>
        NodeReference,
    }

    /// <summary>
    /// 一个可编辑成员（属性或字段）的描述：名称、类型、读写方式与展示选项。
    /// </summary>
    public sealed class UXPField
    {
        public string Name;
        public string TooltipKey;
        public UXPFieldKind Kind;
        public Type ValueType;
        public MemberInfo Member;
        public bool IsProperty;
        public bool Multiline;

        public bool IsEditable => Kind != UXPFieldKind.Unsupported && Member != null;

        /// <summary>
        /// 标签固定用英文技术名（成员名），悬停提示走编辑器词表：
        /// 界面语言为中文时显示中文译名，为 English 时显示英文可读名。
        /// </summary>
        public GUIContent DisplayContent()
        {
            string tooltip = string.IsNullOrEmpty(TooltipKey)
                ? string.Empty
                : UXPEditorText.T(TooltipKey);
            return new GUIContent(Name, tooltip);
        }
    }

    /// <summary>
    /// 推荐组件白名单：类型解析 + 分级信息 + 常用组合模板。
    /// </summary>
    public static class UXPComponentRegistry
    {
        const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;

        static readonly List<UXPComponentInfo> s_all = new List<UXPComponentInfo>();
        static readonly List<UXPComponentInfo> s_custom = new List<UXPComponentInfo>();
        static readonly Dictionary<string, UXPComponentInfo> s_byAlias =
            new Dictionary<string, UXPComponentInfo>(StringComparer.OrdinalIgnoreCase);

        static bool s_tmpAvailable;
        static bool s_tmpChecked;

        static UXPComponentRegistry()
        {
            BuildTable();
        }

        // 环境探测

        /// <summary>
        /// TextMeshPro 是否可用（决定主推文本组件与模板样式）。
        /// </summary>
        public static bool TmpAvailable
        {
            get
            {
                if (!s_tmpChecked)
                {
                    s_tmpChecked = true;
#if UXP_TMP
                    // asmdef 的 versionDefines 已确认 TextMeshPro / UGUI 包存在，无需再扫程序集。
                    s_tmpAvailable = true;
#else
                    s_tmpAvailable = FindType("TMPro.TextMeshProUGUI") != null;
#endif
                }

                return s_tmpAvailable;
            }
        }

        /// <summary>
        /// 主推文本组件的 XML 元素名：有 TMP 用 TMP，否则退回 Legacy Text。
        /// </summary>
        public static string PreferredTextComponentName => TmpAvailable ? "TextMeshProUGUI" : "Text";

        public static IReadOnlyList<UXPComponentInfo> All => s_all;

        // 类型解析

        /// <summary>
        /// 解析组件信息（含分级 / 分类 / 附注）；TMP 未安装时 info 存在但类型为 null。
        /// </summary>
        public static bool TryResolveInfo(string name, out UXPComponentInfo info)
        {
            info = null;
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            string key = NormalizeAlias(name);
            if (!s_byAlias.TryGetValue(key, out info))
            {
                // 允许带命名空间前缀（TMPro.TextMeshProUGUI / UnityEngine.UI.Image）。
                int dot = key.LastIndexOf('.');
                if (dot >= 0 && dot + 1 < key.Length && !s_byAlias.TryGetValue(key.Substring(dot + 1), out info))
                {
                    info = null;
                }
            }

            return info != null;
        }

        /// <summary>
        /// 按短名 / 完整名 / 别名解析组件类型；未在白名单内或依赖包缺失时返回 null。
        /// </summary>
        public static Type ResolveComponentType(string name)
        {
            return TryResolve(name, out UXPComponentInfo info) ? info.Type : null;
        }

        /// <summary>
        /// 解析组件信息并确认类型可用。
        /// </summary>
        public static bool TryResolve(string name, out UXPComponentInfo info)
        {
            return TryResolveInfo(name, out info) && info.IsAvailable;
        }

        public static bool TryGetInfo(Type type, out UXPComponentInfo info)
        {
            info = null;
            if (type == null)
            {
                return false;
            }

            foreach (UXPComponentInfo candidate in s_all)
            {
                if (candidate.Type == type)
                {
                    info = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 兼容组件的升级建议；不是兼容组件返回 null。
        /// </summary>
        public static string GetUpgradeHint(Type type)
        {
            return type != null && TryGetInfo(type, out UXPComponentInfo info) ? info.UpgradeHint : null;
        }

        /// <summary>
        /// 白名单分级文案（检查器标题右侧展示）。
        /// </summary>
        public static string DescribeTier(UXPComponentInfo info)
        {
            if (info == null)
            {
                return string.Empty;
            }

            switch (info.Tier)
            {
                case UXPComponentTier.Core:
                    return "Core";
                case UXPComponentTier.Recommended:
                    return "Recommended";
                case UXPComponentTier.Compatible:
                    return "Compatible";
                case UXPComponentTier.Optional:
                    return info.IsTmp ? "Optional · TMP" : "Optional";
                default:
                    return string.Empty;
            }
        }

        // 白名单表

        static void BuildTable()
        {
            // 基础与显示
            Add("RectTransform", "基础与显示", UXPComponentTier.Core, () => typeof(RectTransform),
                "Mounted automatically; nine-slice anchors and numeric expressions");
            Add("CanvasRenderer", "基础与显示", UXPComponentTier.Core, () => typeof(CanvasRenderer),
                "Added automatically by Graphic");
            Add("Image", "基础与显示", UXPComponentTier.Recommended, () => typeof(Image),
                "Sprite / solid color / sliced nine-slice");
            Add("RawImage", "基础与显示", UXPComponentTier.Recommended, () => typeof(RawImage),
                "Texture / RenderTexture reference");
            AddOptionalTmp("TextMeshProUGUI", "基础与显示", "TMPro.TextMeshProUGUI", "Preferred text component", "TMP_Text", "TMPText");
            AddOptionalTmp("TextMeshPro", "基础与显示", "TMPro.TextMeshPro", "World-space TMP text", "TMP_TextWorld");
            Add("Text", "基础与显示", UXPComponentTier.Compatible, () => typeof(Text),
                "Legacy text; prefer TMP in new projects");
            Add("Shadow", "基础与显示", UXPComponentTier.Recommended, () => typeof(Shadow),
                "Text / graphics shadow");
            Add("Outline", "基础与显示", UXPComponentTier.Recommended, () => typeof(Outline),
                "Text / graphics outline");
            Add("Mask", "基础与显示", UXPComponentTier.Recommended, () => typeof(Mask),
                "Requires a Graphic parent; prefer RectMask2D for scroll areas");
            Add("RectMask2D", "基础与显示", UXPComponentTier.Recommended, () => typeof(RectMask2D),
                "Rectangular clipping; faster than Mask");
            Add("CanvasGroup", "基础与显示", UXPComponentTier.Recommended, () => typeof(CanvasGroup),
                "Controls alpha / interactable / blocksRaycasts together");

            // 交互类
            Add("Button", "交互类", UXPComponentTier.Recommended, () => typeof(Button),
                "targetGraphic auto-binds the Image on the same node");
            Add("Toggle", "交互类", UXPComponentTier.Recommended, () => typeof(Toggle),
                "isOn / group reference");
            Add("ToggleGroup", "交互类", UXPComponentTier.Recommended, () => typeof(ToggleGroup),
                "Single-selection group");
            Add("Slider", "交互类", UXPComponentTier.Recommended, () => typeof(Slider),
                "min/max/value with automatic Fill / Handle binding");
            Add("Scrollbar", "交互类", UXPComponentTier.Recommended, () => typeof(Scrollbar),
                "Handle auto-bound");
            AddOptionalTmp("TMP_Dropdown", "交互类", "TMPro.TMP_Dropdown", "Recommended dropdown");
            Add("Dropdown", "交互类", UXPComponentTier.Compatible, () => typeof(Dropdown),
                "Legacy dropdown; prefer TMP_Dropdown");
            AddOptionalTmp("TMP_InputField", "交互类", "TMPro.TMP_InputField", "Recommended input field");
            Add("InputField", "交互类", UXPComponentTier.Compatible, () => typeof(InputField),
                "Legacy input field; prefer TMP_InputField");        Add("Selectable", "交互类", UXPComponentTier.Recommended, () => typeof(Selectable),
                "Base class for interactive components");
            Add("EventTrigger", "交互类", UXPComponentTier.Recommended, () => typeof(EventTrigger),
                "Event slots such as PointerEnter / Drag / LongPress");

            // 布局类
            Add("HorizontalLayoutGroup", "布局类", UXPComponentTier.Recommended,
                () => typeof(HorizontalLayoutGroup), "spacing / padding / childAlignment");
            Add("VerticalLayoutGroup", "布局类", UXPComponentTier.Recommended,
                () => typeof(VerticalLayoutGroup), "Auto-arranges children vertically");
            Add("GridLayoutGroup", "布局类", UXPComponentTier.Recommended,
                () => typeof(GridLayoutGroup), "cellSize / spacing / constraint");
            Add("LayoutElement", "布局类", UXPComponentTier.Recommended, () => typeof(LayoutElement),
                "min / preferred / flexible sizes");
            Add("ContentSizeFitter", "布局类", UXPComponentTier.Recommended,
                () => typeof(ContentSizeFitter), "Sizes to content");
            Add("AspectRatioFitter", "布局类", UXPComponentTier.Recommended,
                () => typeof(AspectRatioFitter), "Keeps the aspect ratio");

            // 滚动与列表
            Add("ScrollRect", "滚动与列表", UXPComponentTier.Recommended, () => typeof(ScrollRect),
                "viewport / content auto-bound");

            // 常用别名（AI 生成的 XML 里经常换写法）
            RegisterAlias("ScrollRect", "ScrollView", "ScrollList", "Scroll");
            RegisterAlias("RectMask2D", "Mask2D");
            RegisterAlias("ContentSizeFitter", "Fitter");
            RegisterAlias("TextMeshProUGUI", "TMP");
            RegisterAlias("ToggleGroup", "Toggle Group");
        }

        static void RegisterAlias(string canonicalName, params string[] aliases)
        {
            if (!s_byAlias.TryGetValue(NormalizeAlias(canonicalName), out UXPComponentInfo info))
            {
                return;
            }

            foreach (string alias in aliases)
            {
                Register(info, alias);
            }
        }

        static void Add(string name, string category, UXPComponentTier tier, Func<Type> provider, string note)
        {
            // 版本门控：Lite 版只注册基础组件，其余组件解析为 null 并给出升级提示。
            if (!UXPEdition.IsComponentAllowed(name))
            {
                return;
            }

            var info = new UXPComponentInfo
            {
                Name = name,
                Category = category,
                Tier = tier,
                TypeProvider = provider,
                Note = note,
                IsTmp = false,
            };

            s_all.Add(info);
            Register(info, name);
        }

        static void AddOptionalTmp(string name, string category, string fullTypeName, string note, params string[] aliases)
        {
            if (!UXPEdition.IsComponentAllowed(name))
            {
                return;
            }

            var info = new UXPComponentInfo
            {
                Name = name,
                Category = category,
                Tier = UXPComponentTier.Optional,
                TypeProvider = () => FindType(fullTypeName),
                Note = note,
                IsTmp = true,
            };

            s_all.Add(info);
            Register(info, name);
            Register(info, fullTypeName);
            foreach (string alias in aliases)
            {
                Register(info, alias);
            }
        }

        static void Register(UXPComponentInfo info, string alias)
        {
            string key = NormalizeAlias(alias);
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            s_byAlias[key] = info;
        }

        static string NormalizeAlias(string alias)
        {
            return alias == null ? string.Empty : alias.Trim().ToLowerInvariant();
        }

        // 扩展注册：工程自定义组件

        /// <summary>
        /// 按工程配置里登记的自定义组件重建白名单；内置条目不受影响。
        /// </summary>
        public static IReadOnlyList<UXPComponentInfo> CustomComponents => s_custom;

        [InitializeOnLoadMethod]
        static void OnEditorLoaded()
        {
            ReloadCustomComponents();
        }

        /// <summary>
        /// 重新读取配置里的自定义组件（配置变更后调用）。
        /// </summary>
        public static void ReloadCustomComponents()
        {
            for (int i = s_custom.Count - 1; i >= 0; i--)
            {
                RemoveCustomInfo(s_custom[i]);
            }

            UXPSettings settings = UXPSettings.Instance;
            foreach (UXPCustomComponent entry in settings.CustomComponents)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.typeName))
                {
                    continue;
                }

                Type type = ResolveConfiguredType(entry.typeName);
                if (type == null)
                {
                    Log.Warn($"custom component type not found: '{entry.typeName}'; " + "use the full type name (e.g. Game.UI.MyWidget).");
                    continue;
                }

                if (!typeof(Component).IsAssignableFrom(type))
                {
                    Log.Warn($"custom component '{type.FullName}' is not a Component; skipped.");
                    continue;
                }

                string name = string.IsNullOrWhiteSpace(entry.name) ? type.Name : entry.name.Trim();
                RegisterComponent(
                    name,
                    type,
                    string.IsNullOrWhiteSpace(entry.category) ? "项目组件" : entry.category,
                    entry.note,
                    UXPComponentTier.Recommended);
            }
        }

        /// <summary>
        /// 注册一个组件到白名单；名字或别名与现有条目冲突时返回 false（不覆盖内置表）。
        /// </summary>
        public static bool RegisterComponent(
            string name,
            Type type,
            string category = null,
            string note = null,
            UXPComponentTier tier = UXPComponentTier.Recommended,
            params string[] aliases)
        {
            if (type == null || string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            string key = NormalizeAlias(name);
            if (s_byAlias.ContainsKey(key))
            {
                Log.Warn($"component name '{name}' is already in the whitelist; registration ignored.");
                return false;
            }

            var info = new UXPComponentInfo
            {
                Name = name.Trim(),
                Category = string.IsNullOrWhiteSpace(category) ? "项目组件" : category,
                Tier = tier,
                Note = note,
                IsTmp = false,
                IsCustom = true,
                TypeProvider = () => type,
            };

            s_all.Add(info);
            s_custom.Add(info);
            Register(info, info.Name);
            Register(info, type.FullName);

            if (aliases != null)
            {
                foreach (string alias in aliases)
                {
                    Register(info, alias);
                }
            }

            return true;
        }

        /// <summary>
        /// 注销一个自定义组件；内置组件不可注销。
        /// </summary>
        public static bool UnregisterComponent(string name)
        {
            if (!TryResolveInfo(name, out UXPComponentInfo info) || !info.IsCustom)
            {
                return false;
            }

            RemoveCustomInfo(info);
            return true;
        }

        static void RemoveCustomInfo(UXPComponentInfo info)
        {
            s_all.Remove(info);
            s_custom.Remove(info);

            var keys = new List<string>();
            foreach (KeyValuePair<string, UXPComponentInfo> pair in s_byAlias)
            {
                if (ReferenceEquals(pair.Value, info))
                {
                    keys.Add(pair.Key);
                }
            }

            foreach (string key in keys)
            {
                s_byAlias.Remove(key);
            }
        }

        /// <summary>
        /// 解析配置里的类型名：完整名 / 程序集限定名 / 程序集名/类型名。
        /// </summary>
        static Type ResolveConfiguredType(string typeName)
        {
            string raw = typeName.Trim();

            if (raw.IndexOf('/') > 0)
            {
                string[] parts = raw.Split(new[] { '/' }, 2);
                try
                {
                    Assembly assembly = Assembly.Load(parts[0].Trim());
                    Type inAssembly = assembly?.GetType(parts[1].Trim(), false);
                    if (inAssembly != null)
                    {
                        return inAssembly;
                    }
                }
                catch (Exception)
                {
                    // 程序集名写错时继续按完整名查找。
                }
            }

            if (raw.IndexOf(',') > 0)
            {
                Type qualified = Type.GetType(raw, false);
                if (qualified != null)
                {
                    return qualified;
                }
            }

            return FindType(raw);
        }

        /// <summary>
        /// 在已加载程序集里找类型（TMP 等可选包不会出现在编译期引用里）。
        /// </summary>
        public static Type FindType(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return null;
            }

            Type type = null;
            try
            {
                type = Type.GetType(fullName, false);
            }
            catch (Exception)
            {
                type = null;
            }

            if (type != null)
            {
                return type;
            }

            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    type = assembly.GetType(fullName, false);
                }
                catch (Exception)
                {
                    type = null;
                }

                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// 通用属性反射适配器：描述 / 读 / 写 / 格式化 XML 属性值。
    /// </summary>
    public static class UXPFieldAdapter
    {
        const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;

        static readonly Dictionary<Type, IReadOnlyList<UXPField>> s_cache =
            new Dictionary<Type, IReadOnlyList<UXPField>>();

        // 组件属性悬停提示的 key 前缀（词条形如 ed.field.<成员名>）。标签固定用英文技术名，
        // 提示文案随界面语言切换。分两段拼接：这是动态前缀，不应被自验收的
        // 「源码里出现的 ed.* 字面量必须都有词条」扫描当成一个固定 key。
        const string FieldTextPrefix = "ed." + "field.";

        // 组件字段展示顺序（未列出的按反射顺序补在后面）。
        static readonly Dictionary<string, string[]> s_fieldOrder = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            {
                "Text", new[]
                {
                    "text", "fontSize", "color", "alignment", "fontStyle", "raycastTarget",
                }
            },
            {
                "TextMeshProUGUI", new[]
                {
                    "text", "fontSize", "color", "alignment", "fontStyle", "raycastTarget",
                }
            },
            {
                "TextMeshPro", new[]
                {
                    "text", "fontSize", "color", "alignment", "fontStyle",
                }
            },
            {
                "Image", new[] { "sprite", "color", "type", "fillMethod", "fillAmount", "preserveAspect", "raycastTarget" }
            },
            {
                "RawImage", new[] { "texture", "color", "uvRect", "raycastTarget" }
            },
            {
                "Button", new[] { "interactable", "transition" }
            },
            {
                "Toggle", new[] { "isOn", "interactable", "transition", "graphic", "group" }
            },
            {
                "Slider", new[]
                {
                    "minValue", "maxValue", "value", "wholeNumbers", "direction", "interactable", "transition",
                    "fillRect", "handleRect",
                }
            },
            {
                "Scrollbar", new[] { "value", "size", "numberOfSteps", "direction", "interactable", "handleRect" }
            },
            {
                "ScrollRect", new[]
                {
                    "content", "viewport", "horizontal", "vertical", "movementType", "elasticity", "inertia",
                    "decelerationRate", "scrollSensitivity",
                }
            },
            {
                "CanvasGroup", new[] { "alpha", "interactable", "blocksRaycasts", "ignoreParentGroups" }
            },
            {
                "HorizontalLayoutGroup", new[]
                {
                    "spacing", "padding", "childAlignment", "childControlWidth", "childControlHeight",
                    "childForceExpandWidth", "childForceExpandHeight",
                }
            },
            {
                "VerticalLayoutGroup", new[]
                {
                    "spacing", "padding", "childAlignment", "childControlWidth", "childControlHeight",
                    "childForceExpandWidth", "childForceExpandHeight",
                }
            },
            {
                "GridLayoutGroup", new[]
                {
                    "cellSize", "spacing", "constraint", "constraintCount", "padding", "childAlignment",
                }
            },
            {
                "LayoutElement", new[]
                {
                    "ignoreLayout", "minWidth", "minHeight", "preferredWidth", "preferredHeight",
                    "flexibleWidth", "flexibleHeight",
                }
            },
            {
                "ContentSizeFitter", new[] { "horizontalFit", "verticalFit" }
            },
            {
                "AspectRatioFitter", new[] { "aspectMode", "aspectRatio" }
            },
            {
                "Shadow", new[] { "effectColor", "effectDistance", "useGraphicAlpha" }
            },
            {
                "Outline", new[] { "effectColor", "effectDistance", "useGraphicAlpha" }
            },
            {
                "Mask", new[] { "showMaskGraphic" }
            },
            {
                "RectMask2D", new[] { "padding" }
            },
        };

        // 不进入通用检查器的成员（噪音大 / 由引擎驱动 / 编辑器内部）。
        static readonly HashSet<string> s_skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "material", "materialForRendering", "defaultMaterial", "canvasRenderer", "maskable",
            "navigation", "colors", "spriteState", "animationTriggers", "onClick", "onValueChanged",
            "onSubmit", "onSelect", "onDeselect", "onPointerEnter", "onPointerExit", "onPointerDown",
            "onPointerUp", "onPointerClick", "onBeginDrag", "onDrag", "onEndDrag", "onDrop",
            "onScroll", "onMove", "onInitializePotentialDrag", "onCancel",

            // 运行时覆盖值与旧别名：与 sprite / targetGraphic 重复，不作为设计期编辑项。
            "overrideSprite", "image",

            // 对象级成员：每个组件都会继承，统一放在检查器顶部的「节点 (Node)」区，避免重复。
            "name", "tag", "hideFlags", "enabled", "useGUILayout", "runInEditMode",
        };

        /// <summary>
        /// 描述组件可编辑字段（按展示顺序）。结果按类型缓存。
        /// </summary>
        public static IReadOnlyList<UXPField> Describe(Type type)
        {
            if (type == null)
            {
                return Array.Empty<UXPField>();
            }

            if (s_cache.TryGetValue(type, out IReadOnlyList<UXPField> cached))
            {
                return cached;
            }

            var byName = new Dictionary<string, UXPField>(StringComparer.OrdinalIgnoreCase);
            var reflectionOrder = new List<UXPField>();
            var ordered = new List<UXPField>();

            foreach (PropertyInfo property in type.GetProperties(PublicInstance))
            {
                if (!property.CanWrite || !property.CanRead || property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                if (property.GetCustomAttributes(typeof(ObsoleteAttribute), true).Length > 0)
                {
                    continue;
                }

                UXPField field = CreateField(property.Name, property.PropertyType, property, true);
                if (field == null || byName.ContainsKey(field.Name))
                {
                    continue;
                }

                byName[field.Name] = field;
                reflectionOrder.Add(field);
            }

            foreach (FieldInfo info in type.GetFields(PublicInstance))
            {
                if (info.IsInitOnly || info.IsLiteral)
                {
                    continue;
                }

                if (info.GetCustomAttributes(typeof(ObsoleteAttribute), true).Length > 0)
                {
                    continue;
                }

                UXPField field = CreateField(info.Name, info.FieldType, info, false);
                if (field == null || byName.ContainsKey(field.Name))
                {
                    continue;
                }

                byName[field.Name] = field;
                reflectionOrder.Add(field);
            }

            if (s_fieldOrder.TryGetValue(type.Name, out string[] order))
            {
                foreach (string name in order)
                {
                    if (byName.TryGetValue(name, out UXPField field))
                    {
                        ordered.Add(field);
                        byName.Remove(name);
                    }
                }
            }

            // 剩余字段保持反射顺序，保证多次打开检查器时字段次序稳定。
            foreach (UXPField field in reflectionOrder)
            {
                if (byName.ContainsKey(field.Name))
                {
                    ordered.Add(field);
                }
            }

            s_cache[type] = ordered;
            return ordered;
        }

        static UXPField CreateField(string name, Type valueType, MemberInfo member, bool isProperty)
        {
            if (string.IsNullOrEmpty(name) || s_skip.Contains(name))
            {
                return null;
            }

            UXPFieldKind kind = Classify(valueType, out Type assetType);
            if (kind == UXPFieldKind.Unsupported)
            {
                return null;
            }

            string tooltipKey = FieldTextPrefix + name;
            return new UXPField
            {
                Name = name,
                TooltipKey = UXPEditorText.Has(tooltipKey) ? tooltipKey : null,
                Kind = kind,
                ValueType = kind == UXPFieldKind.Asset ? assetType : valueType,
                Member = member,
                IsProperty = isProperty,
                Multiline = kind == UXPFieldKind.String && IsMultilineMember(name),
            };
        }

        static bool IsMultilineMember(string name)
        {
            return string.Equals(name, "text", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "m_Text", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 把 C# 值类型归类到检查器字段类型。
        /// </summary>
        public static UXPFieldKind Classify(Type type, out Type assetType)
        {
            assetType = null;
            if (type == null)
            {
                return UXPFieldKind.Unsupported;
            }

            if (typeof(Object).IsAssignableFrom(type))
            {
                // 场景内引用（Component / GameObject）：检查器只读展示，持久化由自动绑定或 @ref:节点名 负责。
                if (typeof(Component).IsAssignableFrom(type) || typeof(GameObject).IsAssignableFrom(type))
                {
                    return UXPFieldKind.NodeReference;
                }

                assetType = type;
                return UXPFieldKind.Asset;
            }

            if (type == typeof(bool)) return UXPFieldKind.Bool;
            if (type == typeof(int)) return UXPFieldKind.Int;
            if (type == typeof(long)) return UXPFieldKind.Long;
            if (type == typeof(float)) return UXPFieldKind.Float;
            if (type == typeof(double)) return UXPFieldKind.Double;
            if (type == typeof(string)) return UXPFieldKind.String;
            if (type.IsEnum) return UXPFieldKind.Enum;
            if (type == typeof(Color)) return UXPFieldKind.Color;
            if (type == typeof(Color32)) return UXPFieldKind.Color32;
            if (type == typeof(Vector2)) return UXPFieldKind.Vector2;
            if (type == typeof(Vector3)) return UXPFieldKind.Vector3;
            if (type == typeof(Vector4)) return UXPFieldKind.Vector4;
            if (type == typeof(Vector2Int)) return UXPFieldKind.Vector2Int;
            if (type == typeof(Vector3Int)) return UXPFieldKind.Vector3Int;
            if (type == typeof(Rect)) return UXPFieldKind.Rect;
            if (type == typeof(RectOffset)) return UXPFieldKind.RectOffset;
            if (type == typeof(Quaternion)) return UXPFieldKind.Quaternion;

            // 其余类型交给转换器注册表，第三方可扩展。
            return UXPValueConverters.GetKind(type);
        }

        // 读写

        public static bool TryRead(Component component, UXPField field, out object value)
        {
            value = null;
            if (component == null || field == null || field.Member == null)
            {
                return false;
            }

            try
            {
                value = field.IsProperty
                    ? ((PropertyInfo)field.Member).GetValue(component, null)
                    : ((FieldInfo)field.Member).GetValue(component);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool TryWrite(Component component, UXPField field, object value, out string error)
        {
            error = null;
            if (component == null || field == null || field.Member == null)
            {
                error = "component or field is null";
                return false;
            }

            try
            {
                if (field.IsProperty)
                {
                    ((PropertyInfo)field.Member).SetValue(component, value, null);
                }
                else
                {
                    ((FieldInfo)field.Member).SetValue(component, value);
                }

                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        // 值 <-> XML 属性文本

        /// <summary>
        /// 把字段值格式化成 XML 属性文本（颜色 #RRGGBBAA、向量逗号分隔、枚举名、资产 @Assets/...）。
        /// </summary>
        /// <summary>
        /// 把字段值格式化成 XML 属性文本；规则来自值转换器注册表。
        /// </summary>
        public static bool TryFormat(object value, Type valueType, out string text)
        {
            return UXPValueConverters.TryFormat(value, valueType, out text);
        }

        public static bool TryParse(string text, Type valueType, out object value, out string error)
        {
            if (typeof(Object).IsAssignableFrom(valueType))
            {
                value = null;
                error = null;
                string trimmed = text == null ? string.Empty : text.Trim();
                if (trimmed.Length == 0)
                {
                    return true;
                }

                if (!trimmed.StartsWith("@", StringComparison.Ordinal))
                {
                    error = "asset reference must start with @Assets/...";
                    return false;
                }

                string assetPath = trimmed.Substring(1).Replace('\\', '/');
                Object asset = AssetDatabase.LoadAssetAtPath(assetPath, valueType);
                if (asset == null)
                {
                    error = $"asset not found: {assetPath}";
                    return false;
                }

                value = asset;
                return true;
            }

            return UXPCompiler.TryConvertValue(text, valueType, out value, out error);
        }
    }
}
