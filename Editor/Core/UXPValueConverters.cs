// UXPValueConverters.cs —— XML 属性文本 <-> C# 值 的唯一转换入口。
//
// 编译器、检查器、值回写共用这套规则；第三方可以用 Register 追加自己的转换器
// （例如把 "1fr" 解析成自定义长度类型）。内置转换器覆盖基础类型与常用 Unity 结构体。

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace Azur.UXP
{
    using Object = UnityEngine.Object;

    /// <summary>
    /// 值转换规则接口：把 XML 文本解析成目标类型，或把值格式化回 XML 属性文本。
    /// </summary>
    public interface IUXPValueConverter
    {
        /// <summary>
        /// 该类型在检查器里的字段形态；返回 Unsupported 表示不接管。
        /// </summary>
        UXPFieldKind GetKind(Type type);

        bool TryConvert(string text, Type targetType, out object value, out string error);

        bool TryFormat(object value, Type targetType, out string text);
    }

    /// <summary>
    /// 值转换器注册表；后注册的优先匹配，可覆盖内置规则。
    /// </summary>
    public static class UXPValueConverters
    {
        static readonly List<IUXPValueConverter> s_converters =
            new List<IUXPValueConverter>();

        static UXPValueConverters()
        {
            s_converters.Add(new UXPBuiltinValueConverter());
        }

        public static IReadOnlyList<IUXPValueConverter> All => s_converters;

        /// <summary>
        /// 注册转换器；插到最前面，因此可以覆盖同名类型的内置规则。
        /// </summary>
        public static void Register(IUXPValueConverter converter)
        {
            if (converter == null)
            {
                return;
            }

            s_converters.Insert(0, converter);
        }

        public static bool Unregister(IUXPValueConverter converter)
        {
            return converter != null && s_converters.Remove(converter);
        }

        public static bool TryConvert(string text, Type targetType, out object value, out string error)
        {
            value = null;
            error = null;
            foreach (IUXPValueConverter converter in s_converters)
            {
                if (converter.GetKind(targetType) == UXPFieldKind.Unsupported)
                {
                    continue;
                }

                if (converter.TryConvert(text, targetType, out value, out error))
                {
                    return true;
                }

                // 类型已命中但值非法：直接返回该转换器的错误，避免落到下一个规则给出误导信息。
                return false;
            }

            error = $"unsupported value type '{targetType.Name}'";
            return false;
        }

        public static bool TryFormat(object value, Type targetType, out string text)
        {
            text = null;
            foreach (IUXPValueConverter converter in s_converters)
            {
                if (converter.GetKind(targetType) == UXPFieldKind.Unsupported)
                {
                    continue;
                }

                return converter.TryFormat(value, targetType, out text);
            }

            return false;
        }

        public static UXPFieldKind GetKind(Type type)
        {
            if (type == null)
            {
                return UXPFieldKind.Unsupported;
            }

            foreach (IUXPValueConverter converter in s_converters)
            {
                UXPFieldKind kind = converter.GetKind(type);
                if (kind != UXPFieldKind.Unsupported)
                {
                    return kind;
                }
            }

            return UXPFieldKind.Unsupported;
        }
    }

    /// <summary>
    /// 内置转换器：基础类型 + Unity 常用结构体。
    /// </summary>
    public sealed class UXPBuiltinValueConverter : IUXPValueConverter
    {
        public UXPFieldKind GetKind(Type type)
        {
            if (type == null)
            {
                return UXPFieldKind.Unsupported;
            }

            if (typeof(Object).IsAssignableFrom(type))
            {
                // 场景内引用与资产都由检查器单独处理，这里只声明可格式化。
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

            return UXPFieldKind.Unsupported;
        }

        public bool TryConvert(string raw, Type targetType, out object value, out string error)
        {
            value = null;
            error = null;

            string text = raw == null ? string.Empty : raw.Trim();

            if (targetType == typeof(string))
            {
                value = raw ?? string.Empty;
                return true;
            }

            if (targetType == typeof(bool))
            {
                if (bool.TryParse(text, out bool boolValue))
                {
                    value = boolValue;
                    return true;
                }

                if (text == "1")
                {
                    value = true;
                    return true;
                }

                if (text == "0")
                {
                    value = false;
                    return true;
                }

                error = $"'{text}' is not a valid bool (expected true/false/1/0)";
                return false;
            }

            if (targetType == typeof(int))
            {
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int intValue))
                {
                    value = intValue;
                    return true;
                }

                error = $"'{text}' is not a valid int";
                return false;
            }

            if (targetType == typeof(long))
            {
                if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long longValue))
                {
                    value = longValue;
                    return true;
                }

                error = $"'{text}' is not a valid long";
                return false;
            }

            if (targetType == typeof(float))
            {
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float floatValue))
                {
                    value = floatValue;
                    return true;
                }

                error = $"'{text}' is not a valid float";
                return false;
            }

            if (targetType == typeof(double))
            {
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleValue))
                {
                    value = doubleValue;
                    return true;
                }

                error = $"'{text}' is not a valid double";
                return false;
            }

            if (targetType.IsEnum)
            {
                try
                {
                    value = Enum.Parse(targetType, text, true);
                    return true;
                }
                catch (Exception)
                {
                    error = $"'{text}' is not a valid {targetType.Name} value " +
                            $"(expected one of: {string.Join(", ", Enum.GetNames(targetType))})";
                    return false;
                }
            }

            if (targetType == typeof(Vector2) || targetType == typeof(Vector3) || targetType == typeof(Vector4))
            {
                int count = targetType == typeof(Vector2) ? 2 : targetType == typeof(Vector3) ? 3 : 4;
                if (!TryParseFloats(text, count, out float[] components))
                {
                    error = $"'{text}' is not a valid {targetType.Name} (expected {count} comma separated numbers)";
                    return false;
                }

                if (count == 2)
                {
                    value = new Vector2(components[0], components[1]);
                }
                else if (count == 3)
                {
                    value = new Vector3(components[0], components[1], components[2]);
                }
                else
                {
                    value = new Vector4(components[0], components[1], components[2], components[3]);
                }

                return true;
            }

            if (targetType == typeof(Vector2Int) || targetType == typeof(Vector3Int))
            {
                int count = targetType == typeof(Vector2Int) ? 2 : 3;
                if (!TryParseInts(text, count, out int[] components))
                {
                    error = $"'{text}' is not a valid {targetType.Name} (expected {count} comma separated integers)";
                    return false;
                }

                value = count == 2
                    ? (object)new Vector2Int(components[0], components[1])
                    : new Vector3Int(components[0], components[1], components[2]);
                return true;
            }

            if (targetType == typeof(Color))
            {
                if (!TryConvertColor(text, out Color color, out error))
                {
                    return false;
                }

                value = color;
                return true;
            }

            if (targetType == typeof(Color32))
            {
                if (!TryConvertColor32(text, out Color32 color, out error))
                {
                    return false;
                }

                value = color;
                return true;
            }

            if (targetType == typeof(Rect))
            {
                if (!TryParseFloats(text, 4, out float[] parts))
                {
                    error = $"'{text}' is not a valid Rect (expected x,y,width,height)";
                    return false;
                }

                value = new Rect(parts[0], parts[1], parts[2], parts[3]);
                return true;
            }

            if (targetType == typeof(RectOffset))
            {
                if (!TryParseInts(text, 4, out int[] parts))
                {
                    if (TryParseInts(text, 1, out int[] single))
                    {
                        value = new RectOffset(single[0], single[0], single[0], single[0]);
                        return true;
                    }

                    error = $"'{text}' is not a valid RectOffset (expected left,right,top,bottom)";
                    return false;
                }

                value = new RectOffset(parts[0], parts[1], parts[2], parts[3]);
                return true;
            }

            if (targetType == typeof(Quaternion))
            {
                // 3 个数按欧拉角（度）解析，4 个数按 x,y,z,w 原始四元数解析。
                if (TryParseFloats(text, 3, out float[] euler))
                {
                    value = Quaternion.Euler(euler[0], euler[1], euler[2]);
                    return true;
                }

                if (TryParseFloats(text, 4, out float[] xyzw))
                {
                    value = new Quaternion(xyzw[0], xyzw[1], xyzw[2], xyzw[3]);
                    return true;
                }

                error = $"'{text}' is not a valid Quaternion (expected euler x,y,z or raw x,y,z,w)";
                return false;
            }

            error = $"unsupported value type '{targetType.Name}'";
            return false;
        }

        public bool TryFormat(object value, Type targetType, out string text)
        {
            text = null;

            if (targetType == typeof(string))
            {
                text = (string)value ?? string.Empty;
                return true;
            }

            if (targetType == typeof(bool))
            {
                text = UXPFormat.Bool((bool)value);
                return true;
            }

            if (targetType == typeof(int))
            {
                text = UXPFormat.Int((int)value);
                return true;
            }

            if (targetType == typeof(long))
            {
                text = ((long)value).ToString(CultureInfo.InvariantCulture);
                return true;
            }

            if (targetType == typeof(float))
            {
                text = UXPFormat.Float((float)value);
                return true;
            }

            if (targetType == typeof(double))
            {
                text = ((double)value).ToString("0.###", CultureInfo.InvariantCulture);
                return true;
            }

            if (targetType.IsEnum)
            {
                text = UXPFormat.EnumName(value);
                return true;
            }

            if (targetType == typeof(Color))
            {
                text = UXPFormat.ColorValue((Color)value);
                return true;
            }

            if (targetType == typeof(Color32))
            {
                text = UXPFormat.ColorValue((Color32)value);
                return true;
            }

            if (targetType == typeof(Vector2))
            {
                text = UXPFormat.Vector2Value((Vector2)value);
                return true;
            }

            if (targetType == typeof(Vector3))
            {
                text = UXPFormat.Vector3Value((Vector3)value);
                return true;
            }

            if (targetType == typeof(Vector4))
            {
                Vector4 vector = (Vector4)value;
                text = UXPFormat.Float(vector.x) + "," + UXPFormat.Float(vector.y) + "," +
                       UXPFormat.Float(vector.z) + "," + UXPFormat.Float(vector.w);
                return true;
            }

            if (targetType == typeof(Vector2Int))
            {
                Vector2Int vector = (Vector2Int)value;
                text = UXPFormat.Int(vector.x) + "," + UXPFormat.Int(vector.y);
                return true;
            }

            if (targetType == typeof(Vector3Int))
            {
                Vector3Int vector = (Vector3Int)value;
                text = UXPFormat.Int(vector.x) + "," + UXPFormat.Int(vector.y) + "," +
                       UXPFormat.Int(vector.z);
                return true;
            }

            if (targetType == typeof(Rect))
            {
                Rect rect = (Rect)value;
                text = UXPFormat.Float(rect.x) + "," + UXPFormat.Float(rect.y) + "," +
                       UXPFormat.Float(rect.width) + "," + UXPFormat.Float(rect.height);
                return true;
            }

            if (targetType == typeof(RectOffset))
            {
                RectOffset offset = (RectOffset)value;
                text = UXPFormat.Int(offset.left) + "," + UXPFormat.Int(offset.right) + "," +
                       UXPFormat.Int(offset.top) + "," + UXPFormat.Int(offset.bottom);
                return true;
            }

            if (targetType == typeof(Quaternion))
            {
                Vector3 euler = ((Quaternion)value).eulerAngles;
                text = UXPFormat.Vector3Value(euler);
                return true;
            }

            if (typeof(Object).IsAssignableFrom(targetType))
            {
                Object asset = value as Object;
                if (asset == null)
                {
                    text = null;
                    return true;
                }

                string path = AssetDatabase.GetAssetPath(asset);
                if (string.IsNullOrEmpty(path))
                {
                    return false;
                }

                text = "@" + path.Replace('\\', '/');
                return true;
            }

            return false;
        }

        // 解析辅助

        static bool TryParseFloats(string text, int expectedCount, out float[] values)
        {
            values = null;
            string[] parts = text.Split(',');
            if (parts.Length != expectedCount)
            {
                return false;
            }

            var parsed = new float[expectedCount];
            for (int i = 0; i < expectedCount; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed[i]))
                {
                    return false;
                }
            }

            values = parsed;
            return true;
        }

        static bool TryParseInts(string text, int expectedCount, out int[] values)
        {
            values = null;
            string[] parts = text.Split(',');
            if (parts.Length != expectedCount)
            {
                return false;
            }

            var parsed = new int[expectedCount];
            for (int i = 0; i < expectedCount; i++)
            {
                if (!int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed[i]))
                {
                    return false;
                }
            }

            values = parsed;
            return true;
        }

        static bool TryConvertColor(string text, out Color color, out string error)
        {
            color = default;
            error = null;

            if (text.StartsWith("#", StringComparison.Ordinal))
            {
                if (ColorUtility.TryParseHtmlString(text, out color))
                {
                    return true;
                }

                error = $"'{text}' is not a valid hex color (supported: #RGB / #RRGGBB / #RRGGBBAA)";
                return false;
            }

            string[] parts = text.Split(',');
            if (parts.Length != 3 && parts.Length != 4)
            {
                error = $"'{text}' is not a valid Color (expected hex or r,g,b[,a])";
                return false;
            }

            var components = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out components[i]))
                {
                    error = $"'{parts[i]}' is not a valid color component";
                    return false;
                }
            }

            bool normalized = true;
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i] > 1f)
                {
                    normalized = false;
                    break;
                }
            }

            if (!normalized)
            {
                for (int i = 0; i < components.Length; i++)
                {
                    components[i] /= 255f;
                }
            }

            color = new Color(
                components[0],
                components[1],
                components[2],
                components.Length == 4 ? components[3] : 1f);
            return true;
        }

        static bool TryConvertColor32(string text, out Color32 color, out string error)
        {
            color = default;
            error = null;

            if (text.StartsWith("#", StringComparison.Ordinal))
            {
                if (!ColorUtility.TryParseHtmlString(text, out Color parsed))
                {
                    error = $"'{text}' is not a valid hex color";
                    return false;
                }

                color = parsed;
                return true;
            }

            if (!TryParseFloats(text, 4, out float[] parts) && !TryParseFloats(text, 3, out parts))
            {
                error = $"'{text}' is not a valid Color32 (expected r,g,b[,a] in 0~255)";
                return false;
            }

            byte ToByte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value), 0, 255);

            color = new Color32(
                ToByte(parts[0]),
                ToByte(parts[1]),
                ToByte(parts[2]),
                parts.Length == 4 ? ToByte(parts[3]) : (byte)255);
            return true;
        }
    }
}
