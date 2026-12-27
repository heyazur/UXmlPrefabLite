// UXPBuilder.cs —— 编译管线的公共入口。
//
// 三阶段构建（建树 → 挂组件 / 补默认 → 写属性 + 自动绑定）在 UXPCompiler 里实现；
// 这一层给 Watcher、编辑窗口、自验收与 AI 脚本一个稳定入口，并负责布局强制刷新与组合模板片段。

using System;
using System.Collections.Generic;
using System.Xml;
using UnityEngine;
using UnityEngine.UI;

namespace Azur.UXP
{
    /// <summary>
    /// 编译管线的公共入口：三阶段构建在 <see cref="UXPCompiler"/> 里实现，这一层只做转发，
    /// 并负责布局强制刷新，给 Watcher、编辑窗口、自验收与 AI 脚本一个稳定调用面。
    /// </summary>
    public static class UXPBuilder
    {
        /// <summary>
        /// 把单个 XML 编译成 Prefab；失败只输出 Error，不覆盖已有 Prefab。
        /// </summary>
        public static bool Build(string xmlPath)
        {
            return UXPCompiler.Generate(xmlPath);
        }

        /// <summary>
        /// 从磁盘 XML 内存构建（不落盘、不生成 Prefab），供预览使用。
        /// </summary>
        public static bool TryBuildPreview(
            string xmlPath,
            out UXPCompiler.PreviewBuildResult result,
            out string error)
        {
            return UXPCompiler.TryBuildPreview(xmlPath, out result, out error);
        }

        /// <summary>
        /// 复用已解析的 XmlDocument 构建；回写器与构建必须共用同一文档，元素身份才一致。
        /// </summary>
        public static bool TryBuildFromDocument(
            XmlDocument document,
            string xmlPath,
            out UXPCompiler.PreviewBuildResult result,
            out string error)
        {
            return UXPCompiler.TryBuildPreviewFromDocument(document, xmlPath, out result, out error);
        }

        /// <summary>
        /// 自底向上重建布局：LayoutGroup / ContentSizeFitter 在编辑器非播放模式下不会自动重算。
        /// </summary>
        public static void ForceRebuildLayout(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();

            RectTransform[] rects = root.GetComponentsInChildren<RectTransform>(true);
            for (int i = rects.Length - 1; i >= 0; i--)
            {
                RectTransform rect = rects[i];
                if (rect != null &&
                    (rect.GetComponent<ContentSizeFitter>() != null || rect.GetComponent<LayoutGroup>() != null))
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
                }
            }

            Canvas.ForceUpdateCanvases();
        }
    }
}
