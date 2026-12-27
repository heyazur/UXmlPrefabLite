// UXPEditorText.cs —— 编辑器界面文案：显式 key（ed.*）→ 中 / 英，和 UI 多语言彻底分开。
//
// 为什么不用「中文原文当 key」：
//   旧方案 Pair("中文", "English") 双向查表，代码里写中文或写英文都能查到另一种，
//   于是「这句是编辑器文案，还是 Prefab 的 textKey 词条」只能靠肉眼分辨，很容易看错；
//   中文原文一改字，key 就跟着变，翻译直接丢。
// 现在：
//   * 编辑器文案一律用显式 key，格式 ed.<面板>.<名称>，只在本类的词表里解析；
//   * T() 只接受 key，不做任何反向查表，也不接受中文原文；
//   * 运行时 UI 多语言走 UXPLocalization（XML textKey + 工程里的 CSV），
//     两套词表互不可见，谁也解析不了对方的前缀。
//
// 词条数据不再写死在代码里：随包发布的
//   Editor/Localization/UXPEditorText.json
// 是唯一来源（key / chinese / english），本类只负责加载、校验与查表。
// 缺文件或 JSON 非法时记一条 Error，界面会显示 key 本身（不会空白），自验收会直接失败。
//
// 语言选择仍存在 EditorPrefs（按用户、按机器），默认跟随系统：
// 中文系统中文，其余英文。切换入口：Project Settings 顶部、各窗口工具栏的语言下拉。
// 菜单路径是编译期常量，固定英文，不随这里切换。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Azur.UXP
{
    /// <summary>
    /// 编辑器界面语言。Auto 按操作系统语言判断。
    /// </summary>
    public enum UXPEditorLanguage
    {
        Auto = 0,
        Chinese = 1,
        English = 2,
    }

    /// <summary>
    /// 一条编辑器文案（JSON 字段名固定）。
    /// </summary>
    [Serializable]
    public sealed class UXPEditorTextEntry
    {
        public string key;
        public string chinese;
        public string english;
    }

    /// <summary>
    /// 编辑器文案配置文件（Editor/Localization/UXPEditorText.json）。
    /// </summary>
    [Serializable]
    public sealed class UXPEditorTextDocument
    {
        public UXPEditorTextEntry[] entries;
    }

    /// <summary>
    /// 编辑器界面文案表（key → 中 / 英）。词条内容在 Editor/Localization/UXPEditorText.json。
    /// 只服务插件自己的窗口 / 按钮 / 悬停 / 对话框，不参与 Prefab 生成。
    /// </summary>
    public static class UXPEditorText
    {
        /// <summary>
        /// 编辑器文案 key 的固定前缀。运行时 textKey 不允许使用这个前缀。
        /// </summary>
        public const string KeyPrefix = "ed.";

        /// <summary>
        /// 词条配置相对工程根目录的路径。
        /// </summary>
        public const string ConfigRelativePath = "Editor/Localization/UXPEditorText.json";

        const string PrefKey = "UXP.EditorLanguage";
        const string LogCategory = "EditorText";

        sealed class TextEntry
        {
            public readonly string Chinese;
            public readonly string English;

            public TextEntry(string chinese, string english)
            {
                Chinese = chinese;
                English = english;
            }
        }

        static readonly Dictionary<string, TextEntry> s_entries =
            new Dictionary<string, TextEntry>(StringComparer.Ordinal);

        static readonly List<string> s_keys = new List<string>();
        static readonly HashSet<string> s_warned = new HashSet<string>(StringComparer.Ordinal);
        static readonly List<string> s_tableErrors = new List<string>();

        static UXPEditorText()
        {
            LoadTable();
        }

        /// <summary>
        /// 词条配置的工程内路径（用于报错与自验收）。
        /// </summary>
        public static string ConfigPath => UXPEdition.PackageRoot + "/" + ConfigRelativePath;

        /// <summary>
        /// 语言变化后触发；窗口可用它刷新标题。
        /// </summary>
        public static event Action Changed;

        /// <summary>
        /// 全部词条 key（声明顺序），自验收与工具用。
        /// </summary>
        public static IReadOnlyList<string> Keys => s_keys;

        /// <summary>
        /// 词条数量。
        /// </summary>
        public static int EntryCount => s_entries.Count;

        /// <summary>
        /// 词表自检发现的问题（配置缺失 / 重复 key / 缺语言 / 占位符不一致）；正常为空。
        /// </summary>
        public static IReadOnlyList<string> TableErrors => s_tableErrors;

        public static UXPEditorLanguage Mode
        {
            get
            {
                int stored = EditorPrefs.GetInt(PrefKey, (int)UXPEditorLanguage.Auto);
                if (stored < 0 || stored > (int)UXPEditorLanguage.English)
                {
                    stored = (int)UXPEditorLanguage.Auto;
                }

                return (UXPEditorLanguage)stored;
            }
            set
            {
                if (Mode == value)
                {
                    return;
                }

                EditorPrefs.SetInt(PrefKey, (int)value);
                NotifyChanged();
            }
        }

        public static bool IsEnglish => ResolveLanguage() == UXPEditorLanguage.English;

        public static UXPEditorLanguage ResolveLanguage()
        {
            UXPEditorLanguage mode = Mode;
            if (mode != UXPEditorLanguage.Auto)
            {
                return mode;
            }

            return IsChineseSystem
                ? UXPEditorLanguage.Chinese
                : UXPEditorLanguage.English;
        }

        static bool IsChineseSystem
        {
            get
            {
                switch (Application.systemLanguage)
                {
                    case SystemLanguage.Chinese:
                    case SystemLanguage.ChineseSimplified:
                    case SystemLanguage.ChineseTraditional:
                        return true;
                    default:
                        return false;
                }
            }
        }

        /// <summary>
        /// 按当前语言取文案；key 不存在时返回 key 本身并告警一次（不会出现空白界面）。
        /// </summary>
        public static string T(string key)
        {
            return Resolve(key, ResolveLanguage());
        }

        /// <summary>
        /// 模板翻译：词条里用 {0} 占位，翻译后再格式化。
        /// </summary>
        public static string T(string key, params object[] args)
        {
            string translated = T(key);
            return args == null || args.Length == 0
                ? translated
                : string.Format(CultureInfo.InvariantCulture, translated, args);
        }

        /// <summary>
        /// 批量解析 key；下拉标签这类字符串数组用。
        /// </summary>
        public static string[] ResolveAll(string[] keys)
        {
            if (keys == null)
            {
                return null;
            }

            var translated = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                translated[i] = T(keys[i]);
            }

            return translated;
        }

        /// <summary>
        /// 指定语言取词。不读 EditorPrefs，自验收用它验证双向词表，
        /// 不会把测试用的语言写进用户偏好。
        /// </summary>
        public static string Resolve(string key, UXPEditorLanguage language)
        {
            if (string.IsNullOrEmpty(key))
            {
                return key;
            }

            if (!IsEditorKey(key))
            {
                WarnOnce(key, "is not an editor text key (expected the 'ed.' prefix)");
                return key;
            }

            if (!s_entries.TryGetValue(key, out TextEntry entry))
            {
                WarnOnce(key, "is missing from the editor text table");
                return key;
            }

            language = language == UXPEditorLanguage.Auto ? ResolveLanguage() : language;
            return language == UXPEditorLanguage.English ? entry.English : entry.Chinese;
        }

        /// <summary>
        /// key 是否属于编辑器词表命名空间。
        /// </summary>
        public static bool IsEditorKey(string key)
        {
            return !string.IsNullOrEmpty(key) && key.StartsWith(KeyPrefix, StringComparison.Ordinal);
        }

        public static bool Has(string key)
        {
            return IsEditorKey(key) && s_entries.ContainsKey(key);
        }

        /// <summary>
        /// 工具栏用的语言下拉：跟随系统 / 中文 / English。
        /// </summary>
        public static void DrawLanguagePopup(params GUILayoutOption[] options)
        {
            string[] labels = { T("ed.settings.system"), "中文", "English" };
            int current = (int)Mode;
            int picked = EditorGUILayout.Popup(current, labels, EditorStyles.toolbarPopup, options);
            if (picked != current)
            {
                Mode = (UXPEditorLanguage)picked;
            }
        }

        static void NotifyChanged()
        {
            Changed?.Invoke();

            // 已打开的窗口（含 Project Settings 面板）立刻重绘，不用等鼠标划过。
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (window != null)
                {
                    window.Repaint();
                }
            }

            // Project Settings 面板不是 EditorWindow，单独刷一次。
            SettingsService.RepaintAllSettingsWindow();
        }

        // 词表加载与校验

        /// <summary>
        /// 从随包发布的 JSON 装载词条；文件缺失或格式错误时记录到 TableErrors。
        /// </summary>
        static void LoadTable()
        {
            string assetPath = ConfigPath;
            string absolute = ToAbsolutePath(assetPath);
            if (!File.Exists(absolute))
            {
                AddTableError("editor text config is missing: " + assetPath);
                return;
            }

            UXPEditorTextDocument document;
            try
            {
                string json = File.ReadAllText(absolute, Encoding.UTF8);
                document = JsonUtility.FromJson<UXPEditorTextDocument>(json);
            }
            catch (Exception e)
            {
                AddTableError("cannot read the editor text config '" + assetPath + "': " + e.Message);
                return;
            }

            if (document == null || document.entries == null || document.entries.Length == 0)
            {
                AddTableError("the editor text config has no entries: " + assetPath);
                return;
            }

            foreach (UXPEditorTextEntry entry in document.entries)
            {
                if (entry == null)
                {
                    AddTableError("the editor text config has a null entry");
                    continue;
                }

                Add(entry.key, entry.chinese, entry.english);
            }
        }

        static string ToAbsolutePath(string assetPath)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.Combine(projectRoot, assetPath.Replace('/', Path.DirectorySeparatorChar));
        }

        static void Add(string key, string chinese, string english)
        {
            if (!IsEditorKey(key))
            {
                AddTableError("key must start with '" + KeyPrefix + "': " + key);
                return;
            }

            if (s_entries.ContainsKey(key))
            {
                AddTableError("duplicate key: " + key);
                return;
            }

            if (string.IsNullOrEmpty(chinese) || string.IsNullOrEmpty(english))
            {
                AddTableError("missing Chinese or English text: " + key);
                return;
            }

            if (!PlaceholdersMatch(chinese, english))
            {
                AddTableError("placeholder mismatch between Chinese and English: " + key);
            }

            s_entries.Add(key, new TextEntry(chinese, english));
            s_keys.Add(key);
        }

        /// <summary>
        /// 中英两列的 {n} 占位符必须完全一致，否则格式化时必然丢参数。
        /// </summary>
        static bool PlaceholdersMatch(string chinese, string english)
        {
            var left = new HashSet<int>();
            var right = new HashSet<int>();
            CollectPlaceholders(chinese, left);
            CollectPlaceholders(english, right);
            if (left.Count != right.Count)
            {
                return false;
            }

            foreach (int index in left)
            {
                if (!right.Contains(index))
                {
                    return false;
                }
            }

            return true;
        }

        static void CollectPlaceholders(string text, HashSet<int> into)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '{')
                {
                    continue;
                }

                int cursor = i + 1;
                int value = 0;
                bool anyDigit = false;
                while (cursor < text.Length && text[cursor] >= '0' && text[cursor] <= '9')
                {
                    value = value * 10 + (text[cursor] - '0');
                    cursor++;
                    anyDigit = true;
                }

                if (anyDigit && cursor < text.Length && text[cursor] == '}')
                {
                    into.Add(value);
                    i = cursor;
                }
            }
        }

        static void AddTableError(string message)
        {
            s_tableErrors.Add(message);
            Log.Error(message, LogCategory);
        }

        static void WarnOnce(string key, string detail)
        {
            if (s_warned.Add(key))
            {
                Log.Warn("editor text key '" + key + "' " + detail, LogCategory);
            }
        }
    }
}
