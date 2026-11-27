using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace SerialAssistant
{
    /// <summary>
    /// 接收区内容实时转存。
    /// txt / csv 是纯文本，逐条追加落盘（收到即写，断电不丢）；
    /// xlsx 是 zip 包无法追加，改为内存累积 + 后台定时整份重写（准实时，不占用 UI 线程）。
    /// </summary>
    public class ReciveFileSaver
    {
        /// <summary>0=txt，1=csv，2=xlsx</summary>
        public int kind { get; private set; }
        public string filePath { get; private set; }
        public int rowCount { get; private set; }
        public string lastError { get; private set; }

        /// <summary>写入失败时的回调（由界面侧包装到 UI 线程弹提示）。</summary>
        public Action<string> errorHandler;

        private readonly bool withAscii;   // csv/xlsx 是否带 ASCII 列
        private readonly bool useAscii;    // txt 输出 ASCII 数据（而不是 HEX）
        private readonly object sync = new object();

        private StreamWriter writer;
        private List<string[]> xlsxRows;
        private Timer xlsxTimer;
        private bool stopped;
        private bool dirty;

        private const int XlsxRefreshMs = 1000;

        public ReciveFileSaver(string path, int kind, bool displayHex, bool displayAscii)
            : this(path, kind, displayHex, displayAscii, false) { }

        /// <param name="append">true=追加到已有文件，false=覆盖</param>
        public ReciveFileSaver(string path, int kind, bool displayHex, bool displayAscii, bool append)
        {
            this.filePath = path;
            this.kind = kind;
            withAscii = displayAscii;
            useAscii = !displayHex && displayAscii;

            bool fileHasContent = append && File.Exists(path) && new FileInfo(path).Length > 0;

            if (kind == 2)
            {
                xlsxRows = new List<string[]>();
                if (fileHasContent)
                {
                    // 追加：把已有表格内容读进来，作为整份重写的初始内容
                    List<string[]> existing = XlsxWriter.Read(path);
                    if (existing == null)
                        throw new InvalidOperationException("现有文件结构无法识别，请选择覆盖或取消。");
                    if (existing.Count > 0 && existing[0].Length != (withAscii ? 4 : 3))
                        throw new InvalidOperationException("现有表格列结构与当前“显示ASCII”设置不同，请选择覆盖或取消。");
                    xlsxRows.AddRange(existing);
                    if (xlsxRows.Count == 0) xlsxRows.Add(HeaderRow());
                }
                else
                {
                    xlsxRows.Add(HeaderRow());
                }
                XlsxWriter.Write(filePath, xlsxRows);
                xlsxTimer = new Timer(OnXlsxTick, null, XlsxRefreshMs, XlsxRefreshMs);
            }
            else
            {
                // FileShare 放开到 ReadWrite|Delete：转存期间记事本、Excel 等仍可打开/复制该文件
                FileStream fs = new FileStream(path, append ? FileMode.Append : FileMode.Create,
                                              FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                // csv 带 UTF-8 BOM，Excel 打开中文表头不乱码
                bool writeBom = kind == 1 && !fileHasContent;
                writer = new StreamWriter(fs, writeBom ? new UTF8Encoding(true) : new UTF8Encoding(false));
                writer.AutoFlush = true; // 每条立即落盘
                // csv 表头只在文件原本为空时写，避免追加时出现重复表头
                if (kind == 1 && !fileHasContent)
                    writer.Write(withAscii ? "方向,时间,HEX数据,ASCII数据\r\n" : "方向,时间,HEX数据\r\n");
            }
        }

        private string[] HeaderRow()
        {
            return withAscii
                ? new[] { "方向", "时间", "HEX数据", "ASCII数据" }
                : new[] { "方向", "时间", "HEX数据" };
        }

        /// <summary>写入一条记录（IN/OUT 都记）。</summary>
        public void Append(OneSerialDataClass row)
        {
            if (row == null) return;
            bool failed = false;
            string msg = null;

            lock (sync)
            {
                if (stopped) return;
                rowCount++;
                try
                {
                    if (kind == 2)
                    {
                        xlsxRows.Add(withAscii
                            ? new[] { Dir(row), row.buildTime, row.hexData, row.asciiData }
                            : new[] { Dir(row), row.buildTime, row.hexData });
                        dirty = true;
                    }
                    else if (kind == 1)
                    {
                        writer.Write(FormatCsv(row));
                    }
                    else
                    {
                        writer.Write(FormatTxt(row));
                    }
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                    msg = ex.Message;
                    failed = true;
                    StopInternal();
                }
            }

            if (failed && errorHandler != null) errorHandler("转存写入失败，已停止：" + msg);
        }

        /// <summary>停止转存并关闭文件（xlsx 会补写最后一次）。</summary>
        public void Stop()
        {
            lock (sync) StopInternal();
        }

        private void StopInternal()
        {
            if (stopped) return;
            stopped = true;

            if (xlsxTimer != null)
            {
                try { xlsxTimer.Dispose(); } catch (Exception) { }
                xlsxTimer = null;
            }

            if (kind == 2)
            {
                try { XlsxWriter.Write(filePath, xlsxRows); } catch (Exception ex) { lastError = ex.Message; }
            }

            if (writer != null)
            {
                try { writer.Flush(); writer.Dispose(); } catch (Exception ex) { lastError = ex.Message; }
                writer = null;
            }
        }

        private void OnXlsxTick(object state)
        {
            List<string[]> snapshot = null;
            lock (sync)
            {
                if (stopped || !dirty) return;
                dirty = false;
                snapshot = new List<string[]>(xlsxRows);
            }
            try
            {
                XlsxWriter.Write(filePath, snapshot);
            }
            catch (Exception)
            {
                // 文件被 Excel 占用等：留待下一轮重试，不影响继续接收
                lock (sync) { dirty = true; }
            }
        }

        private static string Dir(OneSerialDataClass row)
        {
            return row.inOrOut == "IN" ? "RECV" : "SEND";
        }

        /// <summary>txt 日志：每组“头部 + 数据 + 空行”，与既有样本格式一致。</summary>
        private string FormatTxt(OneSerialDataClass row)
        {
            string data = useAscii
                ? (row.asciiData ?? "")
                : (string.IsNullOrEmpty(row.hexData) ? "" : row.hexData.TrimEnd() + " ");
            return "[" + row.buildTime + "]# " + Dir(row) + " " + (useAscii ? "ASCII" : "HEX") + ">\r\n"
                 + data + "\r\n\r\n";
        }

        private string FormatCsv(OneSerialDataClass row)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(CsvField(Dir(row))).Append(',')
              .Append(CsvField(row.buildTime)).Append(',')
              .Append(CsvField(row.hexData));
            if (withAscii) sb.Append(',').Append(CsvField(row.asciiData));
            sb.Append("\r\n");
            return sb.ToString();
        }

        private static string CsvField(string value)
        {
            if (value == null) return "";
            if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            return value;
        }
    }
}
