// Log.cs —— 统一的 Console 输出入口（类名 Log，文件名保留完整前缀便于检索）。
// 前缀、级别词与告警累计都在这里处理；调用方只传正文，批处理 / 自验收用 category 加子标签。

using UnityEngine;

namespace Azur.UXP
{
    /// <summary>
    /// 统一的 Console 输出入口：在这里补前缀、级别词与子标签，调用方只传正文。
    /// </summary>
    public static class Log
    {
        public const string Prefix = "[UXP]";

        /// <summary>
        /// 普通信息。
        /// </summary>
        public static void Info(string message)
        {
            Write(LogType.Log, Prefix, message);
        }

        /// <summary>
        /// 普通信息，带子标签（例如 Batch、SelfTest）。
        /// </summary>
        public static void Info(string message, string category)
        {
            Write(LogType.Log, PrefixOf(category), message);
        }

        /// <summary>
        /// 提示级信息，前缀后带 "Note:"。
        /// </summary>
        public static void Note(string message)
        {
            Write(LogType.Log, Prefix, "Note: " + message);
        }

        /// <summary>
        /// 提示级信息，带子标签。
        /// </summary>
        public static void Note(string message, string category)
        {
            Write(LogType.Log, PrefixOf(category), "Note: " + message);
        }

        /// <summary>
        /// 告警，前缀后带 "Warning:"。
        /// </summary>
        public static void Warn(string message)
        {
            Write(LogType.Warning, Prefix, "Warning: " + message);
        }

        /// <summary>
        /// 告警，带子标签。
        /// </summary>
        public static void Warn(string message, string category)
        {
            Write(LogType.Warning, PrefixOf(category), "Warning: " + message);
        }

        /// <summary>
        /// 错误，前缀后带 "Error:"。
        /// </summary>
        public static void Error(string message)
        {
            Write(LogType.Error, Prefix, "Error: " + message);
        }

        /// <summary>
        /// 错误，带子标签。
        /// </summary>
        public static void Error(string message, string category)
        {
            Write(LogType.Error, PrefixOf(category), "Error: " + message);
        }

        /// <summary>
        /// 先计入 BuildStats 再打印；stats.LogWarnings 为 false 时只统计、不打日志。
        /// </summary>
        internal static void Warn(UXPCompiler.BuildStats stats, string message)
        {
            if (stats != null)
            {
                stats.Warnings++;
                stats.WarningMessages.Add(message);
                if (!stats.LogWarnings)
                {
                    return;
                }
            }

            Warn(message);
        }

        /// <summary>
        /// 子标签前缀：Prefix + [category]；category 为空时就是 Prefix。
        /// </summary>
        public static string PrefixOf(string category)
        {
            return string.IsNullOrEmpty(category) ? Prefix : Prefix + "[" + category + "]";
        }

        static void Write(LogType type, string prefix, string message)
        {
            string line = string.IsNullOrEmpty(message) ? prefix : prefix + " " + message;

            switch (type)
            {
                case LogType.Warning:
                    Debug.LogWarning(line);
                    break;
                case LogType.Error:
                    Debug.LogError(line);
                    break;
                default:
                    Debug.Log(line);
                    break;
            }
        }
    }
}
