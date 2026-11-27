using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SerialAssistant
{
    /// <summary>
    /// 极简 XLSX 写出器：手工拼装 OpenXML 包（zip + xml 部件），不依赖任何第三方库。
    /// 全部单元格按 inlineStr 写入，避免数字/日期被 Excel 二次解析改变原始文本。
    /// </summary>
    public static class XlsxWriter
    {
        public static void Write(string path, List<string[]> rows)
        {
            Write(path, rows, false);
        }

        /// <param name="append">true=把已有文件内容读出后合并写入（追加），false=覆盖</param>
        public static void Write(string path, List<string[]> rows, bool append)
        {
            if (append && File.Exists(path) && new FileInfo(path).Length > 0)
            {
                List<string[]> existing = Read(path);
                if (existing == null)
                    throw new InvalidOperationException("现有文件不是可识别的 Excel 结构，无法追加，请选择覆盖。");

                bool hasData = rows != null && rows.Count > 0;
                if (existing.Count > 0 && hasData && existing[0].Length != rows[0].Length)
                    throw new InvalidOperationException("现有表格列数与当前导出列数不同（可能“显示ASCII”设置变了），无法追加，请选择覆盖。");

                var merged = new List<string[]>(existing);
                if (hasData)
                {
                    // 已有文件带同样的表头时跳过一次表头，避免重复
                    bool sameHeader = existing.Count > 0 && existing[0].Length == rows[0].Length
                                      && existing[0].Length > 0 && existing[0][0] == rows[0][0];
                    if (sameHeader) merged.AddRange(rows.GetRange(1, rows.Count - 1));
                    else merged.AddRange(rows);
                }
                rows = merged;
            }

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                AddEntry(zip, "[Content_Types].xml", ContentTypes);
                AddEntry(zip, "_rels/.rels", RootRels);
                AddEntry(zip, "xl/workbook.xml", Workbook);
                AddEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRels);
                AddEntry(zip, "xl/worksheets/sheet1.xml", BuildSheet(rows));
            }
        }

        private const string ContentTypes =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
            "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
            "</Types>";

        private const string RootRels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
            "</Relationships>";

        private const string Workbook =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            "<sheets><sheet name=\"串口数据\" sheetId=\"1\" r:id=\"rId1\"/></sheets>" +
            "</workbook>";

        private const string WorkbookRels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
            "</Relationships>";

        private static string BuildSheet(List<string[]> rows)
        {
            int colCount = 1;
            foreach (string[] r in rows) if (r != null && r.Length > colCount) colCount = r.Length;

            // 按每列最长内容估算列宽（中文字符按 2 个宽度计）
            double[] widths = new double[colCount];
            for (int c = 0; c < colCount; c++) widths[c] = 8;
            foreach (string[] r in rows)
            {
                if (r == null) continue;
                for (int c = 0; c < r.Length && c < colCount; c++)
                {
                    double len = DisplayLength(r[c]);
                    if (len > widths[c]) widths[c] = len;
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            sb.Append("<cols>");
            for (int c = 0; c < colCount; c++)
            {
                double w = Math.Min(60, Math.Max(8, widths[c] + 2));
                sb.Append("<col min=\"").Append(c + 1).Append("\" max=\"").Append(c + 1)
                  .Append("\" width=\"").Append(w.ToString("0.##")).Append("\" customWidth=\"1\"/>");
            }
            sb.Append("</cols><sheetData>");

            int rowIndex = 0;
            foreach (string[] r in rows)
            {
                rowIndex++;
                sb.Append("<row r=\"").Append(rowIndex).Append("\">");
                int n = r == null ? 0 : r.Length;
                for (int c = 0; c < n; c++)
                {
                    string value = r[c];
                    if (string.IsNullOrEmpty(value)) continue; // 空值不写单元格，保持文件小
                    sb.Append("<c r=\"").Append((char)('A' + c)).Append(rowIndex)
                      .Append("\" t=\"inlineStr\"><is><t xml:space=\"preserve\">")
                      .Append(EscapeXml(value))
                      .Append("</t></is></c>");
                }
                sb.Append("</row>");
            }

            sb.Append("</sheetData></worksheet>");
            return sb.ToString();
        }

        private static double DisplayLength(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            double len = 0;
            foreach (char ch in s) len += ch > 0x7F ? 2.0 : 1.0;
            return len;
        }

        private static string EscapeXml(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                switch (ch)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    case '\'': sb.Append("&apos;"); break;
                    default:
                        // OpenXML 不接受非法控制字符，直接丢弃
                        if (ch < 0x20 && ch != '\r' && ch != '\n' && ch != '\t') break;
                        sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }

        private static void AddEntry(ZipArchive zip, string entryName, string content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using (Stream s = entry.Open())
            using (var w = new StreamWriter(s, new UTF8Encoding(false)))
            {
                w.Write(content);
            }
        }

        /// <summary>
        /// 读取本项目生成的 xlsx（inlineStr 单元格），返回逐行文本数组。
        /// 用于“追加”时把已有内容合并进来；遇到无法识别的结构返回 null。
        /// </summary>
        public static List<string[]> Read(string path)
        {
            if (!File.Exists(path)) return new List<string[]>();
            try
            {
                using (var zip = ZipFile.OpenRead(path))
                {
                    ZipArchiveEntry sheet = zip.GetEntry("xl/worksheets/sheet1.xml");
                    if (sheet == null) return null;

                    var rows = new List<string[]>();
                    using (Stream s = sheet.Open())
                    {
                        var doc = System.Xml.Linq.XDocument.Load(s);
                        var ns = doc.Root.GetDefaultNamespace();
                        foreach (var rowEl in doc.Root.Descendants(ns + "row"))
                        {
                            var cells = new List<string>();
                            foreach (var c in rowEl.Elements(ns + "c"))
                            {
                                string reference = (string)c.Attribute("r");
                                int col = ColumnIndex(reference);
                                while (cells.Count < col) cells.Add("");
                                var t = c.Descendants(ns + "t").FirstOrDefault();
                                if (cells.Count == col) cells.Add(t == null ? "" : t.Value);
                                else cells[col] = t == null ? "" : t.Value;
                            }
                            rows.Add(cells.ToArray());
                        }
                    }
                    return rows;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>"A1" → 0，"B1" → 1，"AA1" → 26</summary>
        private static int ColumnIndex(string cellReference)
        {
            if (string.IsNullOrEmpty(cellReference)) return 0;
            int col = 0;
            foreach (char ch in cellReference)
            {
                if (ch < 'A' || ch > 'Z') break;
                col = col * 26 + (ch - 'A' + 1);
            }
            return Math.Max(0, col - 1);
        }
    }
}
