// UXPLocalizedAttributes.cs —— 序列化字段的本地化标题 / 悬停：用 key 而不是中文字面量。
//
// 用法（替代 Unity 内置的 [Header("中文")] / [Tooltip("中文")]）：
//     [LHeader("ed.settings.section.folders")]
//     [LTooltip("ed.settings.source-folder.tooltip")]
//     [SerializeField] string sourceFolder = ...;
//
// key 走 UXPEditorText 的编辑器词表，和运行时 UI 多语言（textKey）无关。
// 两个特性都只加显示文案，不改变字段本身；绘制仍由 SerializedProperty 完成，
// 因此默认 Inspector、自定义 Editor、PropertyDrawer 三种路径都能生效。

using System;
using UnityEditor;
using UnityEngine;
using L = Azur.UXP.UXPEditorText;

namespace Azur.UXP
{
    /// <summary>
    /// 本地化分组标题，替代 [Header]。
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
    public sealed class LHeaderAttribute : PropertyAttribute
    {
        /// <summary>
        /// 编辑器文案 key（ed.*）。
        /// </summary>
        public readonly string Key;

        public LHeaderAttribute(string key)
        {
            Key = key;
        }
    }

    /// <summary>
    /// 本地化悬停提示，替代 [Tooltip]。
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
    public sealed class LTooltipAttribute : PropertyAttribute
    {
        /// <summary>
        /// 编辑器文案 key（ed.*）。
        /// </summary>
        public readonly string Key;

        public LTooltipAttribute(string key)
        {
            Key = key;
        }
    }

    /// <summary>
    /// 画 [LHeader] 的分组标题。
    /// </summary>
    [CustomPropertyDrawer(typeof(LHeaderAttribute))]
    sealed class LHeaderDrawer : DecoratorDrawer
    {
        /// <summary>
        /// 面板自己画分区标题时临时抑制装饰器（Project Settings 面板用）。
        /// 配置资产的默认 Inspector 不受影响。
        /// </summary>
        internal static bool Suppress;

        public override void OnGUI(Rect position)
        {
            if (Suppress)
            {
                return;
            }

            var header = (LHeaderAttribute)attribute;
            position.height = EditorGUIUtility.singleLineHeight;
            EditorGUI.LabelField(position, L.T(header.Key), EditorStyles.boldLabel);
        }

        public override float GetHeight()
        {
            return Suppress
                ? 0f
                : EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing * 2f;
        }
    }

    /// <summary>
    /// 把 [LTooltip] 的 key 解析成当前语言的悬停提示。
    /// </summary>
    [CustomPropertyDrawer(typeof(LTooltipAttribute))]
    sealed class LTooltipDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var tooltip = (LTooltipAttribute)attribute;

            // 调用方（例如 Project Settings 面板）已经给了 tooltip 就尊重它；
            // 默认 Inspector 传进来的 label 没有 tooltip，这里补上词表里的文案。
            // 复制一份再改，避免污染 GUIContent.none 这类共享实例。
            GUIContent content = label == null || ReferenceEquals(label, GUIContent.none)
                ? new GUIContent(property.displayName)
                : new GUIContent(label);
            if (string.IsNullOrEmpty(content.tooltip))
            {
                content.tooltip = L.T(tooltip.Key);
            }

            EditorGUI.PropertyField(position, property, content, true);
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return EditorGUI.GetPropertyHeight(property, label, true);
        }
    }
}
