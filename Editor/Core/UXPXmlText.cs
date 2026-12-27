// UXPXmlText.cs —— XML 文本层的小工具：属性值转义等。
//
// 放在核心层是为了让“生成”和“回写”两侧共用同一份转义规则：
// 核心层（注册表 / 组合模板）不依赖回写器 UXPDocument（专业版）。

using System.Text;

namespace Azur.UXP
{
    /// <summary>
    /// XML 文本层的小工具：把属性值转义成可安全写入双引号属性的文本。
    /// 生成与回写两侧共用这一份转义规则，避免出现两套互相对不上的实现。
    /// </summary>
    public static class UXPXmlText
    {
        /// <summary>
        /// 把任意字符串转义成可安全放进双引号属性里的文本。
        /// </summary>
        public static string EscapeAttributeValue(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                switch (c)
                {
                    case '&':
                        builder.Append("&amp;");
                        break;
                    case '<':
                        builder.Append("&lt;");
                        break;
                    case '>':
                        builder.Append("&gt;");
                        break;
                    case '"':
                        builder.Append("&quot;");
                        break;
                    case '\r':
                        builder.Append("&#xD;");
                        break;
                    case '\n':
                        builder.Append("&#xA;");
                        break;
                    case '\t':
                        builder.Append("&#x9;");
                        break;
                    default:
                        builder.Append(c);
                        break;
                }
            }

            return builder.ToString();
        }
    }
}
