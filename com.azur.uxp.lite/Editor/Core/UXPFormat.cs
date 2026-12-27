// UXPFormat.cs —— XML 属性值的统一格式化：不带区域设置，避免 1,5 与 1.5 的本地化差异。
//
// 值转换（核心）与回写（专业版）都用这一份规则，保证“编译出的 Prefab”和“写回的 XML”逐字节对得上。

using System.Globalization;
using UnityEngine;

namespace Azur.UXP
{
    /// <summary>
    /// XML 属性值的统一格式化，不带区域设置，避免 1,5 与 1.5 的本地化差异。
    /// </summary>
    public static class UXPFormat
    {
        public static string Float(float value)
        {
            if (Mathf.Approximately(value, 0f))
            {
                return "0";
            }

            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        public static string Int(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public static string Bool(bool value)
        {
            return value ? "true" : "false";
        }

        public static string Vector2Value(Vector2 value)
        {
            return Float(value.x) + "," + Float(value.y);
        }

        public static string Vector3Value(Vector3 value)
        {
            return Float(value.x) + "," + Float(value.y) + "," + Float(value.z);
        }

        public static string ColorValue(Color value)
        {
            int r = Mathf.Clamp(Mathf.RoundToInt(value.r * 255f), 0, 255);
            int g = Mathf.Clamp(Mathf.RoundToInt(value.g * 255f), 0, 255);
            int b = Mathf.Clamp(Mathf.RoundToInt(value.b * 255f), 0, 255);
            int a = Mathf.Clamp(Mathf.RoundToInt(value.a * 255f), 0, 255);

            return a >= 255
                ? $"#{r:X2}{g:X2}{b:X2}"
                : $"#{r:X2}{g:X2}{b:X2}{a:X2}";
        }

        public static string EnumName(object value)
        {
            return value == null ? string.Empty : value.ToString();
        }
    }
}
