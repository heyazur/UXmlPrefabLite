// 预览编辑器与 UXPWatcher 之间的自写标记总线：
// 自己回写 XML 时抑制窗口重建，标记存 SessionState 并在 20 秒后过期。

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Azur.UXP
{
    /// <summary>
    /// 预览编辑器与 UXPWatcher 之间的自写标记总线。
    /// 自己回写 XML 时登记标记以抑制窗口重建，标记按路径保存在 SessionState 并在 20 秒后过期。
    /// </summary>
    public static class UXPSync
    {
        /// <summary>
        /// 自写标记的有效期（秒）。
        /// </summary>
        public const double SuppressSeconds = 20d;

        const string SessionKey = "UXPEditor.SuppressPaths";

        static readonly Dictionary<string, DateTime> s_suppressed =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        static bool s_loaded;

        /// <summary>
        /// XML 变化事件。参数：项目相对路径、是否由预览编辑器自己写入。
        /// </summary>
        public static event Action<string, bool> XmlChanged;

        /// <summary>
        /// 当前处于抑制状态的路径，供状态栏与自验收检查。
        /// </summary>
        public static IReadOnlyList<string> SuppressAutoRefreshPaths
        {
            get
            {
                EnsureLoaded();
                Prune();
                return new List<string>(s_suppressed.Keys);
            }
        }

        public static string Normalize(string path)
        {
            return string.IsNullOrWhiteSpace(path)
                ? string.Empty
                : path.Trim().Replace('\\', '/');
        }

        public static void MarkSelfWrite(string xmlPath)
        {
            string path = Normalize(xmlPath);
            if (path.Length == 0)
            {
                return;
            }

            EnsureLoaded();
            Prune();
            s_suppressed[path] = DateTime.UtcNow.AddSeconds(SuppressSeconds);
            Save();
        }

        public static bool IsSelfWrite(string xmlPath)
        {
            string path = Normalize(xmlPath);
            if (path.Length == 0)
            {
                return false;
            }

            EnsureLoaded();
            Prune();
            return s_suppressed.ContainsKey(path);
        }

        public static bool ConsumeSelfWrite(string xmlPath)
        {
            string path = Normalize(xmlPath);
            if (path.Length == 0)
            {
                return false;
            }

            EnsureLoaded();
            Prune();
            if (!s_suppressed.Remove(path))
            {
                return false;
            }

            Save();
            return true;
        }

        public static void ClearSelfWrite(string xmlPath)
        {
            string path = Normalize(xmlPath);
            if (path.Length == 0)
            {
                return;
            }

            EnsureLoaded();
            if (s_suppressed.Remove(path))
            {
                Save();
            }
        }

        public static void NotifyXmlChanged(string xmlPath, bool selfWrite)
        {
            string path = Normalize(xmlPath);
            if (path.Length == 0)
            {
                return;
            }

            Action<string, bool> handler = XmlChanged;
            if (handler == null)
            {
                return;
            }

            try
            {
                handler(path, selfWrite);
            }
            catch (Exception e)
            {
                Log.Error($"XmlChanged listener failed for '{path}': {e}");
            }
        }

        public static void ResetAll()
        {
            EnsureLoaded();
            s_suppressed.Clear();
            SessionState.EraseString(SessionKey);
        }

        // 持久化

        static void EnsureLoaded()
        {
            if (s_loaded)
            {
                return;
            }

            s_loaded = true;
            s_suppressed.Clear();

            string stored = SessionState.GetString(SessionKey, string.Empty);
            if (string.IsNullOrEmpty(stored))
            {
                return;
            }

            foreach (string line in stored.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = line.IndexOf('|');
                if (separator <= 0)
                {
                    continue;
                }

                string path = Normalize(line.Substring(0, separator));
                if (path.Length == 0 ||
                    !long.TryParse(line.Substring(separator + 1), out long ticks))
                {
                    continue;
                }

                DateTime expiry;
                try
                {
                    expiry = new DateTime(ticks, DateTimeKind.Utc);
                }
                catch (ArgumentOutOfRangeException)
                {
                    continue;
                }

                s_suppressed[path] = expiry;
            }

            Prune();
        }

        static void Save()
        {
            var builder = new System.Text.StringBuilder();
            foreach (KeyValuePair<string, DateTime> pair in s_suppressed)
            {
                if (builder.Length > 0)
                {
                    builder.Append('\n');
                }

                builder.Append(pair.Key).Append('|').Append(pair.Value.Ticks);
            }

            SessionState.SetString(SessionKey, builder.ToString());
        }

        static void Prune()
        {
            DateTime now = DateTime.UtcNow;
            List<string> expired = null;
            foreach (KeyValuePair<string, DateTime> pair in s_suppressed)
            {
                if (pair.Value <= now)
                {
                    expired = expired ?? new List<string>();
                    expired.Add(pair.Key);
                }
            }

            if (expired == null)
            {
                return;
            }

            foreach (string path in expired)
            {
                s_suppressed.Remove(path);
            }

            Save();
        }
    }
}
