using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SerialAssistant
{
    /// <summary>
    /// 极简 CSV 读写：字段转义、整段解析（支持引号内的逗号与换行）、文件编码探测。
    /// 导出统一为 UTF-8（带 BOM）+ CRLF，Excel 双击直接打开不乱码；导入兼容 UTF-8 与 GBK（中文 Excel 另存 CSV 的默认编码）。
    /// </summary>
    public static class CsvTableIO
    {
        /// <summary>把一个字段转成 CSV 形式：含逗号、引号、换行时用双引号包裹，内部引号写两遍。</summary>
        public static string EscapeField(string s)
        {
            if (s == null) return "";
            if (s.IndexOf(',') < 0 && s.IndexOf('"') < 0 && s.IndexOf('\n') < 0 && s.IndexOf('\r') < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>拼一行（字段用逗号分隔，不自动加换行）。</summary>
        public static string BuildLine(params string[] fields)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(EscapeField(fields[i]));
            }
            return sb.ToString();
        }

        /// <summary>解析整段 CSV 文本为“行 → 字段”列表；空行也保留为空字段行，由调用方过滤。</summary>
        public static List<List<string>> Parse(string text)
        {
            List<List<string>> rows = new List<List<string>>();
            if (text == null) return rows;

            List<string> row = new List<string>();
            StringBuilder field = new StringBuilder();
            bool inQuotes = false;

            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];

                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i += 2; continue; }
                        inQuotes = false;
                        i++;
                        continue;
                    }
                    field.Append(c);
                    i++;
                    continue;
                }

                if (c == '"') { inQuotes = true; i++; continue; }
                if (c == ',') { row.Add(field.ToString()); field.Length = 0; i++; continue; }

                if (c == '\r' || c == '\n')
                {
                    row.Add(field.ToString());
                    field.Length = 0;
                    rows.Add(row);
                    row = new List<string>();
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    i++;
                    continue;
                }

                field.Append(c);
                i++;
            }

            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                rows.Add(row);
            }

            return rows;
        }

        /// <summary>读 CSV 文件，自动识别 UTF-8（含/不含 BOM）与 GBK/GB18030，encodingName 回传实际用的编码名。</summary>
        public static string ReadAllText(string path, out string encodingName)
        {
            encodingName = "UTF-8";
            byte[] raw = File.ReadAllBytes(path);
            if (raw.Length == 0) return "";

            if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
            {
                encodingName = "UTF-8";
                return Encoding.UTF8.GetString(raw, 3, raw.Length - 3);
            }

            string utf8 = Encoding.UTF8.GetString(raw);
            if (utf8.IndexOf('\uFFFD') < 0) return utf8;   // 正常 UTF-8

            try
            {
                encodingName = "GBK";
                return Encoding.GetEncoding("GB18030").GetString(raw);
            }
            catch (Exception)
            {
                return utf8;
            }
        }

        /// <summary>写 CSV 文件：UTF-8 带 BOM，换行由调用方拼好。</summary>
        public static void WriteAllText(string path, string text)
        {
            byte[] bom = new byte[] { 0xEF, 0xBB, 0xBF };
            byte[] body = Encoding.UTF8.GetBytes(text ?? "");
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                fs.Write(bom, 0, bom.Length);
                fs.Write(body, 0, body.Length);
            }
        }

        /// <summary>宽松解析布尔列：1/0、true/false、是/否、Y/N、√/×，空或无法识别时用 defaultValue。</summary>
        public static bool ParseBool(string s, bool defaultValue)
        {
            if (s == null) return defaultValue;
            string v = s.Trim().ToLowerInvariant();
            if (v.Length == 0) return defaultValue;
            if (v == "1" || v == "true" || v == "是" || v == "y" || v == "yes" || v == "√" || v == "开" || v == "勾选") return true;
            if (v == "0" || v == "false" || v == "否" || v == "n" || v == "no" || v == "×" || v == "关" || v == "不勾选") return false;
            return defaultValue;
        }

        /// <summary>该行是否全为空字段（用于跳过空行）。</summary>
        public static bool IsBlankRow(List<string> row)
        {
            if (row == null || row.Count == 0) return true;
            foreach (string s in row) if (!string.IsNullOrEmpty(s == null ? null : s.Trim())) return false;
            return true;
        }

        /// <summary>首行是否是表头（第一列出现“使能”或“enable”）。</summary>
        public static bool LooksLikeHeader(List<string> row)
        {
            if (row == null || row.Count == 0) return false;
            string first = (row[0] ?? "").Trim().ToLowerInvariant();
            return first == "使能" || first == "enable" || first == "启用";
        }
    }
}
