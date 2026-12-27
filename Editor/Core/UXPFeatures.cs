// UXPFeatures.cs —— 版本扩展点：把“专业版才有的构建阶段”从核心管线里解耦。
//
// 核心转换器（UXPCompiler.TryBuildRoot）在构建前需要做两件专业版的事：
//   1. 模板预处理（<Vars> / <Style> / <Include>）
//   2. 多语言注入（textKey → text）
// 这两步的实现在专业版的 Editor/Template、Editor/Localization 下，Lite 包里不存在。
// 因此核心只依赖这里的 IUXPBuildExtension，具体实现由专业版程序集提供。
//
// 实现通过类型扫描懒定位（一次，然后缓存）：这样不依赖 [InitializeOnLoad] 的执行顺序，
// 在 batchmode / -executeMethod 场景下也能拿到实现。

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Xml;

namespace Azur.UXP
{
    /// <summary>
    /// 模板展开后，副本元素到源文档元素的映射。
    /// 双向编辑器要按原文精确回写，就必须拿到“这个构建节点对应哪个源 &lt;Node&gt;”。
    /// Lite 版没有模板阶段，映射为 null，核心按同一元素处理。
    /// </summary>
    public interface IUXPTemplateMapping
    {
        XmlElement GetOriginal(XmlElement element);

        /// <summary>
        /// 元素是否来自 Include 等外部片段（不可回写）。
        /// </summary>
        bool IsForeign(XmlElement element);
    }

    /// <summary>
    /// 可选构建阶段的扩展点；Lite 版没有实现，核心会自动跳过这两步。
    /// </summary>
    public interface IUXPBuildExtension
    {
        /// <summary>
        /// 展开模板：变量 / 样式 / Include。返回 false 表示构建应当中止。
        /// <paramref name="expanded"/> 是展开后的只读副本，源文档保持不变。
        /// </summary>
        bool TryExpandTemplate(
            XmlDocument source,
            string relativeXmlPath,
            out XmlDocument expanded,
            out IUXPTemplateMapping mapping,
            out IReadOnlyList<string> warnings,
            out string error);

        /// <summary>
        /// 把 textKey 按语言表注入到副本的 text 属性上，返回告警列表。
        /// </summary>
        IReadOnlyList<string> ApplyLocalization(XmlDocument document, string languageTableAssetPath, string language);
    }

    /// <summary>
    /// 构建扩展点的注册与定位；Lite 版没有扩展实现，核心会自动跳过。
    /// </summary>
    public static class UXPFeatures
    {
        /// <summary>
        /// textKey 是构建期元数据，不写进组件成员。
        /// </summary>
        public const string TextKeyAttribute = "textKey";

        /// <summary>
        /// 工程配置变更通知。核心的设置资产在 Lite / Pro 都有，但“模板目录”这类
        /// 只有专业版才有的缓存由扩展自己订阅刷新，核心不反向依赖扩展类型。
        /// </summary>
        public static event Action SettingsChanged;

        /// <summary>
        /// 工程配置保存后调用，广播给订阅了扩展缓存的模块。
        /// </summary>
        public static void NotifySettingsChanged()
        {
            SettingsChanged?.Invoke();
        }

        static IUXPBuildExtension s_extension;
        static bool s_located;

        /// <summary>
        /// 当前生效的扩展实现；Lite 版为 null（核心跳过模板与多语言阶段）。
        /// 显式赋值后不再做类型扫描。
        /// </summary>
        public static IUXPBuildExtension Extension
        {
            get
            {
                if (!s_located)
                {
                    s_located = true;
                    s_extension = LocateExtension();
                }

                return s_extension;
            }
            set
            {
                s_extension = value;
                s_located = true;
            }
        }

        /// <summary>
        /// 当前是否具备专业版的构建扩展（模板变量 / 多语言）。
        /// </summary>
        public static bool HasBuildExtension => Extension != null;

        /// <summary>
        /// 在所有已加载程序集里找 IUXPBuildExtension 的唯一实现。
        /// 编辑器程序集在域重载后都已加载，这里只跑一次。
        /// </summary>
        static IUXPBuildExtension LocateExtension()
        {
            Type contract = typeof(IUXPBuildExtension);
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types;
                }
                catch (Exception)
                {
                    continue;
                }

                if (types == null)
                {
                    continue;
                }

                foreach (Type type in types)
                {
                    if (type == null || type.IsAbstract || type.IsInterface ||
                        !contract.IsAssignableFrom(type) || type.GetConstructor(Type.EmptyTypes) == null)
                    {
                        continue;
                    }

                    try
                    {
                        return (IUXPBuildExtension)Activator.CreateInstance(type);
                    }
                    catch (Exception)
                    {
                        // 构造失败就当没有实现，不让版本差异阻断构建。
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// 测试 / CI 用：重新做一次实现定位。
        /// </summary>
        public static void ResetExtensionLookup()
        {
            s_located = false;
            s_extension = null;
        }
    }
}
