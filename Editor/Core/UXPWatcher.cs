// 监听工程配置里源目录下的 .xml 导入，经防抖队列后自动生成 Prefab。
// 只在 delayCall 里生成以避免导入重入，队列写入 SessionState 可跨域重载恢复。
// 自写抑制表在 UXPSync：编辑器自己保存 XML 后照常生成 Prefab，但不触发预览重载。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Azur.UXP
{
    using Debug = UnityEngine.Debug;

    /// <summary>
    /// 监听工程配置里源目录下的 .xml 导入，经防抖队列后自动生成 Prefab。
    /// 只在 delayCall 里生成以避免导入重入，队列写入 SessionState 可跨域重载恢复。
    /// </summary>
    public sealed class UXPWatcher : AssetPostprocessor
    {
        /// <summary>
        /// 源目录；由工程配置决定，默认 Assets/UI/Source。
        /// </summary>
        public static string SourceFolder => UXPSettings.Instance.SourceFolder;

        /// <summary>
        /// 兼容旧代码的前缀别名；新代码用 <see cref="Log"/>。
        /// </summary>
        public const string LogPrefix = Log.Prefix;

        const string SessionKey = "UXP.PendingPaths";

        static SortedSet<string> s_pending;
        static bool s_scheduled;

        /// <summary>
        /// 当前处于自写抑制状态的路径（状态栏与自验收使用）。
        /// </summary>
        public static IReadOnlyList<string> SuppressAutoRefreshPaths => UXPSync.SuppressAutoRefreshPaths;

        /// <summary>
        /// 登记"这次写盘是编辑器自己做的"，后台生成 Prefab 后不触发预览重载。
        /// </summary>
        public static void SuppressAutoRefresh(string assetPath)
        {
            UXPSync.MarkSelfWrite(assetPath);
        }

        /// <summary>
        /// 手动解除抑制（正常由 20s 过期逻辑自动解除）。
        /// </summary>
        public static void ReleaseAutoRefresh(string assetPath)
        {
            UXPSync.ClearSelfWrite(assetPath);
        }

        public static bool IsSuppressed(string assetPath)
        {
            return UXPSync.IsSelfWrite(assetPath);
        }

        static SortedSet<string> Pending
        {
            get
            {
                if (s_pending == null)
                {
                    s_pending = LoadPending();
                }

                return s_pending;
            }
        }

        /// <summary>
        /// 当前等待处理的 XML 数量（供自验收 / CI 断言使用）。
        /// </summary>
        public static int PendingCount => Pending.Count;

        // 资产导入回调

        static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            bool added = false;

            foreach (string path in importedAssets)
            {
                added |= Enqueue(path);
            }

            foreach (string path in movedAssets)
            {
                added |= Enqueue(path);
            }

            if (added)
            {
                Schedule();
            }
        }

        // 路径过滤与去重

        /// <summary>
        /// 仅接受源目录及其子目录下的 .xml。
        /// </summary>
        public static bool IsWatchedXml(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string normalized = UXPPaths.NormalizeAssetPath(path);
            if (!UXPPaths.IsInside(normalized, SourceFolder))
            {
                return false;
            }

            if (!normalized.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string fileName = Path.GetFileName(normalized);
            if (string.IsNullOrEmpty(fileName))
            {
                return false;
            }

            // 忽略操作系统 / 编辑器临时文件，避免半写状态触发转换。
            if (fileName.StartsWith("~$", StringComparison.Ordinal) ||
                fileName.StartsWith(".", StringComparison.Ordinal) ||
                string.Equals(fileName, "Thumbs.db", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }

        static bool Enqueue(string path)
        {
            if (!IsWatchedXml(path))
            {
                return false;
            }

            // 关闭"保存即生成"后仍保留手动生成入口，不再自动排队。
            if (!UXPSettings.Instance.AutoGenerateOnSave)
            {
                return false;
            }

            string normalized = UXPPaths.NormalizeAssetPath(path);
            if (Pending.Add(normalized))
            {
                SavePending();
                return true;
            }

            return false;
        }

        // 防抖调度

        static void Schedule()
        {
            if (s_scheduled)
            {
                return;
            }

            s_scheduled = true;
            EditorApplication.delayCall += Flush;
        }

        /// <summary>
        /// 处理队列中的全部 XML；由 delayCall 触发，自验收测试会显式调用。
        /// </summary>
        public static void Flush()
        {
            s_scheduled = false;

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                // 等编辑器空闲后再试，避免在导入过程中写资产。
                Schedule();
                return;
            }

            if (Pending.Count == 0)
            {
                return;
            }

            var paths = new List<string>(Pending);
            Pending.Clear();
            SavePending();

            int failed = 0;
            foreach (string xmlPath in paths)
            {
                if (!File.Exists(ToAbsolutePath(xmlPath)))
                {
                    continue;
                }

                // 自写回写也要重建 Prefab，但通知带 selfWrite 标记，窗口据此跳过重新加载。
                bool selfWrite = UXPSync.IsSelfWrite(xmlPath);
                try
                {
                    if (!UXPBuilder.Build(xmlPath))
                    {
                        failed++;
                    }
                }
                catch (Exception e)
                {
                    failed++;
                    Log.Error($"unexpected failure while auto-generating '{xmlPath}': {e}");
                }

                UXPSync.NotifyXmlChanged(xmlPath, selfWrite);
            }

            if (failed > 0)
            {
                Log.Warn($"{failed} of {paths.Count} XML file(s) failed in this batch. " + "Other files were still processed.");
            }
        }

        // 域重载后恢复队列

        [InitializeOnLoadMethod]
        static void OnEditorLoaded()
        {
            if (Pending.Count > 0)
            {
                Schedule();
            }
        }

        // SessionState 持久化

        static SortedSet<string> LoadPending()
        {
            var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            string stored = SessionState.GetString(SessionKey, string.Empty);
            if (string.IsNullOrEmpty(stored))
            {
                return set;
            }

            foreach (string part in stored.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Length > 0)
                {
                    set.Add(part);
                }
            }

            return set;
        }

        static void SavePending()
        {
            SessionState.SetString(SessionKey, string.Join("|", Pending));
        }

        static string ToAbsolutePath(string assetPath)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.Combine(projectRoot, assetPath.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
