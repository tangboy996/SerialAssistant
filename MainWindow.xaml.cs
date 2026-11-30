using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SerialAssistant
{
    public partial class MainWindow : Window
    {
        /// <summary>Ctrl+R：实时转存开关（与右键菜单项同一行为）。</summary>
        public static readonly RoutedUICommand reciveTransferCommand =
            new RoutedUICommand("转存接收区内容", "ReciveTransfer", typeof(MainWindow));

        public static readonly RoutedUICommand recivePauseCommand =
            new RoutedUICommand("暂停/继续转存", "RecivePause", typeof(MainWindow));

        public static readonly RoutedUICommand toggleTimeDateCommand =
            new RoutedUICommand("时间列显示年月日开关", "ToggleTimeDate", typeof(MainWindow));

        public MainWindowModel ViewModel { get; set; }

        public MainWindow()
        {
            InitializeComponent();

            try { Icon = ResourceHelper.LoadImage("resources/comm.ico"); }
            catch (Exception) { }

            ViewModel = new MainWindowModel(this);
            DataContext = ViewModel;

            display_dataGridCol(null, null);

            // 时间列宽度需要随“是否显示年月日”变化；Auto 列宽在数据追加后不会重算（WPF 行为），故显式给宽度。
            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
            adjustTimeColumnWidth();
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e != null && e.PropertyName == "isShowTimeWithDate") adjustTimeColumnWidth();
        }

        /// <summary>按当前显示格式（带/不带年月日）算出时间列应有的宽度：单元格边框 + 内容留白 + 少量余量。</summary>
        private void adjustTimeColumnWidth()
        {
            if (dataGrid_recive == null || dataGrid_recive.Columns.Count < 2) return;
            if (ViewModel == null) return;

            // 用真实可能出现的两种最长文本做测量基准，保证不会被截断
            string sample = ViewModel.isShowTimeWithDate ? "2026-11-27 17:04:59.520" : "17:04:59.520";

            TextBlock probe = new TextBlock
            {
                FontFamily = dataGrid_recive.FontFamily,
                FontSize = dataGrid_recive.FontSize,
                FontStyle = dataGrid_recive.FontStyle,
                FontWeight = dataGrid_recive.FontWeight,
                FontStretch = dataGrid_recive.FontStretch,
                Text = sample
            };
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double textWidth = probe.DesiredSize.Width;

            // 单元格 1px 边框 + 默认内容留白（约 2px），再加 4px 余量防止字体舍入导致肉眼截断
            dataGrid_recive.Columns[1].Width = new DataGridLength(Math.Ceiling(textWidth) + 7);
        }

        private void ComboBox_MouseEnter(object sender, MouseEventArgs e)
        {
            if (ViewModel != null) ViewModel.refreshCommPortArr();
        }

        /// <summary>启用接收过滤勾选框：写回模型并立即重算表格视图（原程序也是勾选后马上过滤已有数据）。</summary>
        private void reciveFilterChanged(object sender, RoutedEventArgs e)
        {
            CheckBox box = sender as CheckBox;
            if (box == null || ViewModel == null) return;
            ViewModel.enableReciveFilter = box.IsChecked == true;
            ViewModel.reflushDataView(true);
        }

        /// <summary>过滤表达式变化时重算视图。</summary>
        private void filterTextChanged(object sender, TextChangedEventArgs e)
        {
            if (ViewModel != null) ViewModel.reflushDataView(true);
        }

        private void display_dataGridCol(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null || dataGrid_recive == null) return;
            if (dataGrid_recive.Columns.Count < 4) return;

            dataGrid_recive.Columns[2].Visibility = ViewModel.isDisplayHex ? Visibility.Visible : Visibility.Collapsed;
            dataGrid_recive.Columns[3].Visibility = ViewModel.isDisplayAscii ? Visibility.Visible : Visibility.Collapsed;
        }

        private void delRow(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null) return;
            Button btn = sender as Button;
            if (btn == null) return;

            clcSendDataClass clcItem = btn.Tag as clcSendDataClass;
            if (clcItem != null)
            {
                Dispatcher.BeginInvoke(new Action(() => ViewModel.list_clcSend.Remove(clcItem)));
                return;
            }

            conditionSendDataClass conditionItem = btn.Tag as conditionSendDataClass;
            if (conditionItem != null)
            {
                Dispatcher.BeginInvoke(new Action(() => ViewModel.list_conditionSend.Remove(conditionItem)));
            }
        }

        private void WindowViewBase_Closing(object sender, CancelEventArgs e)
        {
            if (ViewModel != null)
            {
                // 关闭程序前停止转存，保证文件句柄释放、最后的数据落盘
                if (ViewModel.reciveSaver != null)
                {
                    try { ViewModel.reciveSaver.Stop(); } catch (Exception) { }
                    ViewModel.reciveSaver = null;
                }
                ViewModel.saveSettings();
                ViewModel.closeAll();
            }
        }

        private void GroupBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ViewModel != null) ViewModel.resetCounter();
        }

        private void btn_clearRecive_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel != null) ViewModel.clearRecive();
        }

        private void btn_copy_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null) return;
            string text = ViewModel.buildAllText();
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception) { }
        }

        // ---------------- 接收区右键菜单：复制单行报文 ----------------

        /// <summary>右键菜单弹出时鼠标相对接收区表格的位置（菜单弹出后鼠标会移到菜单上，需要在打开时记下）。</summary>
        private Point reciveMenuPos = new Point(-1, -1);

        private void reciveMenu_Opened(object sender, RoutedEventArgs e)
        {
            try { reciveMenuPos = Mouse.GetPosition(dataGrid_recive); }
            catch (Exception) { reciveMenuPos = new Point(-1, -1); }
        }

        /// <summary>复制右键点到的那一行报文的 HEX 内容（没点中行时退回当前选中行）。</summary>
        private void menu_copyRow_Click(object sender, RoutedEventArgs e)
        {
            OneSerialDataClass row = null;

            if (reciveMenuPos.X >= 0)
            {
                DependencyObject d = null;
                try { d = dataGrid_recive.InputHitTest(reciveMenuPos) as DependencyObject; }
                catch (Exception) { }
                while (d != null && !(d is DataGridRow))
                {
                    try { d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d); }
                    catch (Exception) { d = null; }
                }
                if (d is DataGridRow) row = ((DataGridRow)d).Item as OneSerialDataClass;
            }

            if (row == null && dataGrid_recive.SelectedCells.Count > 0)
                row = dataGrid_recive.SelectedCells[0].Item as OneSerialDataClass;
            if (row == null) return;

            string text = row.hexData;
            if (string.IsNullOrEmpty(text)) return;
            try { Clipboard.SetText(text); }
            catch (Exception) { }
        }

        // ---------------- 接收区内容实时转存：右键菜单开关 ----------------

        private void menu_saveFile_Click(object sender, RoutedEventArgs e) { toggleReciveSaving(); }

        // Ctrl+R：转存开关
        private void reciveTransfer_Executed(object sender, ExecutedRoutedEventArgs e) { toggleReciveSaving(); }

        // Ctrl+Z：暂停/继续转存
        private void recivePause_Executed(object sender, ExecutedRoutedEventArgs e) { togglePauseReciveSaving(); }

        // Ctrl+T：时间列显示年月日开关（与右键菜单勾选项同一个属性）
        private void toggleTimeDate_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            if (ViewModel == null) return;
            ViewModel.isShowTimeWithDate = !ViewModel.isShowTimeWithDate;
        }

        private void menu_pauseFile_Click(object sender, RoutedEventArgs e) { togglePauseReciveSaving(); }

        private string titleBase;

        /// <summary>转存状态标识（0=未转存，1=转存中，2=已暂停），停止后恢复原标题。</summary>
        private void setTransferTitle(int state)
        {
            if (ViewModel == null) return;
            if (state != 0)
            {
                if (titleBase == null) titleBase = ViewModel.Title;
                ViewModel.Title = titleBase + (state == 2 ? "   ● 转存中（已暂停）" : "   ● 转存中");
            }
            else if (titleBase != null)
            {
                ViewModel.Title = titleBase;
                titleBase = null;
            }
        }

        /// <summary>按转存当前状态同步右键菜单项：未转存时隐藏“暂停转存”。</summary>
        private void syncPauseMenu()
        {
            if (menu_pauseFile == null) return;
            ReciveFileSaver saver = ViewModel == null ? null : ViewModel.reciveSaver;
            if (saver == null)
            {
                menu_pauseFile.Visibility = Visibility.Collapsed;
                menu_pauseFile.Header = "暂停转存（Ctrl+Z）";
                return;
            }
            menu_pauseFile.Visibility = Visibility.Visible;
            menu_pauseFile.Header = saver.isPaused
                ? "继续转存（" + Path.GetFileName(saver.filePath) + "）  Ctrl+Z"
                : "暂停转存（Ctrl+Z）";
        }

        /// <summary>Ctrl+Z / 右键菜单：转存中在“暂停”和“继续”之间切换。</summary>
        private void togglePauseReciveSaving()
        {
            if (ViewModel == null || ViewModel.reciveSaver == null) return;
            ReciveFileSaver saver = ViewModel.reciveSaver;

            if (saver.isPaused)
            {
                bool ok = saver.Resume();
                if (!ok) { syncPauseMenu(); return; } // 补写失败会走 errorHandler 自动停止
                syncPauseMenu();
                setTransferTitle(1);
            }
            else
            {
                if (!saver.Pause()) return;
                syncPauseMenu();
                setTransferTitle(2);
            }
        }

        // Ctrl+S 走一次性保存（数据区当前内容 → 文件）
        private void saveAll_Executed(object sender, ExecutedRoutedEventArgs e) { saveDataOnce(); }

        /// <summary>
        /// 转存开关：未转存时弹出“接收区显示内容另存为”让用户选位置/文件名/格式，确认后开始实时写入；
        /// 已在转存时再次触发则停止并关闭文件。
        /// </summary>
        private void toggleReciveSaving()
        {
            if (ViewModel == null) return;

            // 已在转存 → 停止
            if (ViewModel.reciveSaver != null)
            {
                StopReciveSaving();
                return;
            }

            var dlg = new System.Windows.Forms.SaveFileDialog();
            dlg.Title = "接收区显示内容另存为";
            dlg.Filter = "文本文件 (*.txt)|*.txt|CSV 表格 (*.csv)|*.csv|Excel 工作簿 (*.xlsx)|*.xlsx";
            dlg.FilterIndex = 1;
            dlg.FileName = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            dlg.DefaultExt = "txt";
            dlg.AddExtension = true;
            dlg.RestoreDirectory = true;
            dlg.AutoUpgradeEnabled = false; // 经典老式外观，与原版一致
            dlg.ShowHelp = false;
            dlg.OverwritePrompt = false;    // 覆盖/追加交给下面的三选对话框

            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

            // 文件已存在 → 覆盖 / 追加 / 取消
            bool append = false;
            if (File.Exists(dlg.FileName))
            {
                int choice = SaveConflictDialog.Show(dlg.FileName, this);
                if (choice == SaveConflictDialog.Cancel) return;
                append = choice == SaveConflictDialog.Append;
            }

            // 格式以用户实际选定的类型为准（保存类型下拉），扩展名已由对话框补全
            int kind = resolveSaveKind(dlg.FileName, dlg.FilterIndex);

            ReciveFileSaver saver;
            try
            {
                saver = new ReciveFileSaver(dlg.FileName, kind, ViewModel.isDisplayHex, ViewModel.isDisplayAscii, append);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法创建转存文件：" + ex.Message, "转存文件", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // 写入失败（磁盘满、文件被删/被占用等）时自动停止并提示
            saver.errorHandler = (msg) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (ViewModel != null && ViewModel.reciveSaver == saver) ViewModel.reciveSaver = null;
                menu_saveFile.Header = "接收区内容转存到文件";
                setTransferTitle(0);
                syncPauseMenu();
                MessageBox.Show(msg, "转存文件", MessageBoxButton.OK, MessageBoxImage.Error);
            }));

            ViewModel.reciveSaver = saver;
            // 先把接收区当前已有的内容补写进文件，再开始实时追加。
            // 期间新到的数据还排在 UI 队列里（会在这段同步代码之后入表并写入），不重不漏。
            int prefill = 0;
            try
            {
                foreach (OneSerialDataClass row in ViewModel.list_allData.ToArray())
                {
                    saver.Append(row);
                    prefill++;
                }
            }
            catch (Exception ex)
            {
                saver.Stop();
                ViewModel.reciveSaver = null;
                menu_saveFile.Header = "接收区内容转存到文件";
                setTransferTitle(0);
                syncPauseMenu();
                MessageBox.Show("写入已有数据时出错：" + ex.Message, "转存文件", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            menu_saveFile.Header = "停止转存（" + Path.GetFileName(dlg.FileName) + "）";
            setTransferTitle(1); // 标题栏显示 ● 转存中
            syncPauseMenu();
            MessageBox.Show("已开始实时转存到：\r\n" + dlg.FileName
                + "\r\n\r\n接收区已有的 " + prefill + " 条已写入，之后每收到一条都会追加。"
                + "\r\n再次点击该菜单项或按 Ctrl+R 可停止转存；按 Ctrl+Z 可暂停/继续转存。", "转存文件", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>停止实时转存并关闭文件。</summary>
        private void StopReciveSaving()
        {
            ReciveFileSaver saver = ViewModel.reciveSaver;
            if (saver == null) return;

            // 暂停状态下直接停止：先提示缓存数据未写入，避免数据悄悄丢掉
            int buffered = saver.pendingCount;
            bool wasPaused = saver.isPaused;

            saver.Stop();
            ViewModel.reciveSaver = null;
            menu_saveFile.Header = "接收区内容转存到文件";
            setTransferTitle(0);
            syncPauseMenu();

            string tip = "已停止转存，共写入 " + saver.rowCount + " 条到：\r\n" + saver.filePath;
            if (wasPaused && buffered > 0)
                tip += "\r\n\r\n注意：当时处于暂停状态，" + buffered + " 条缓存数据未写入文件。";
            if (!string.IsNullOrEmpty(saver.lastError)) tip += "\r\n\r\n注意：" + saver.lastError;
            MessageBox.Show(tip, "转存文件", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>按扩展名判定写出格式（0=txt，1=csv，2=xlsx），扩展名缺失时退回保存类型下拉的序号。</summary>
        private static int resolveSaveKind(string fileName, int filterIndex)
        {
            string ext = (Path.GetExtension(fileName) ?? "").Trim('.').ToLower();
            if (ext == "csv") return 1;
            if (ext == "xlsx") return 2;
            if (ext == "txt") return 0;
            return Math.Max(0, Math.Min(2, filterIndex - 1));
        }

        // ---------------- 保存数据区内容到文件（一次性导出） ----------------

        private void menu_saveData_Click(object sender, RoutedEventArgs e) { saveDataOnce(); }

        /// <summary>
        /// 把数据区当前内容一次性写入文件（与实时转存互不影响）。
        /// 同样弹出经典另存为窗口，位置/文件名/格式由用户自选。
        /// </summary>
        private void saveDataOnce()
        {
            if (ViewModel == null) return;
            if (ViewModel.list_allData.Count == 0)
            {
                MessageBox.Show("数据区还没有数据，无需保存。", "保存数据", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlg = new System.Windows.Forms.SaveFileDialog();
            dlg.Title = "接收区显示内容另存为";
            dlg.Filter = "文本文件 (*.txt)|*.txt|CSV 表格 (*.csv)|*.csv|Excel 工作簿 (*.xlsx)|*.xlsx";
            dlg.FilterIndex = 1;
            dlg.FileName = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            dlg.DefaultExt = "txt";
            dlg.AddExtension = true;
            dlg.RestoreDirectory = true;
            dlg.AutoUpgradeEnabled = false; // 经典老式外观，与原版一致
            dlg.ShowHelp = false;
            dlg.OverwritePrompt = false;    // 覆盖/追加交给下面的三选对话框

            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

            // 文件已存在 → 覆盖 / 追加 / 取消
            bool append = false;
            if (File.Exists(dlg.FileName))
            {
                int choice = SaveConflictDialog.Show(dlg.FileName, this);
                if (choice == SaveConflictDialog.Cancel) return;
                append = choice == SaveConflictDialog.Append;
            }

            int kind = resolveSaveKind(dlg.FileName, dlg.FilterIndex);
            try
            {
                switch (kind)
                {
                    case 1:
                        // CSV 追加：文件已有内容时不重复写表头
                        if (append)
                            File.AppendAllText(dlg.FileName, ViewModel.buildCsvDataRowsOnly(), new UTF8Encoding(false));
                        else
                            File.WriteAllText(dlg.FileName, ViewModel.buildCsv(), new UTF8Encoding(true));
                        break;
                    case 2:
                        XlsxWriter.Write(dlg.FileName, ViewModel.buildXlsxRows(), append);
                        break;
                    default:
                        // TXT 追加：直接接在文件末尾（每组自带结尾空行）
                        if (append)
                            File.AppendAllText(dlg.FileName, ViewModel.buildTxtLog(), new UTF8Encoding(false));
                        else
                            File.WriteAllText(dlg.FileName, ViewModel.buildTxtLog(), new UTF8Encoding(false));
                        break;
                }
                MessageBox.Show((append ? "已追加 " : "已保存 ") + ViewModel.list_allData.Count + " 行到：\r\n" + dlg.FileName,
                    "保存数据", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：" + ex.Message, "保存数据", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void btn_stopRecive_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null) return;
            ViewModel.isPauseDisplay = !ViewModel.isPauseDisplay;
            btn_stopRecive.Content = ViewModel.isPauseDisplay ? "继续显示" : "暂停显示";
            // 暂停期间视图停在原地，恢复时强制跳回最新行，否则贴底检测判为“未贴底”不再跟随
            if (!ViewModel.isPauseDisplay) ViewModel.forceScrollReciveToEnd();
        }

        /// <summary>
        /// 三个表格共用：单击已选中的唯一单元格时取消选中（默认行为需 Ctrl+单击才能取消）。
        /// 点击 CheckBox/按钮等交互控件时不接管，保证使能勾选、删除按钮的正常点击。
        /// </summary>
        private void gridCellClickDeselect(object sender, MouseButtonEventArgs e)
        {
            DataGrid grid = sender as DataGrid;
            if (grid == null) return;

            DataGridCell cell = null;
            DependencyObject d = e.OriginalSource as DependencyObject;
            while (d != null)
            {
                if (d is ButtonBase) return; // 使能勾选框、删除按钮：保持默认点击行为
                cell = d as DataGridCell;
                if (cell != null) break;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(d)
                    : LogicalTreeHelper.GetParent(d);
            }

            if (cell == null || !cell.IsSelected) return;
            if (grid.SelectedCells.Count != 1) return; // 多选/框选时保持默认行为

            grid.UnselectAll();
            grid.UnselectAllCells(); // SelectionUnit=Cell 时必须用这个清单元格选，UnselectAll 只清行选
            e.Handled = true; // 吞掉本次按下，避免 DataGrid 又把单元格选回去
        }

        // 循环/条件发送的开启勾选框：单向显示绑定，勾选变化直接写回模型，同时驱动下方控件禁用
        private void enableClcSend_CheckedChanged(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null) return;
            ViewModel.enableClcSend = chk_enableClcSend.IsChecked == true;
        }

        // Click 在 Checked/Unchecked 之后触发，兜底再写回一次，确保任何切换方式下状态都同步到模型
        private void enableClcSend_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null) return;
            ViewModel.enableClcSend = chk_enableClcSend.IsChecked == true;
        }

        private void enableConditionSend_CheckedChanged(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null) return;
            ViewModel.enableConditionSend = chk_enableConditionSend.IsChecked == true;
        }

        private void reflushCheckText(object sender, SelectionChangedEventArgs e)
        {
            if (ViewModel != null) ViewModel.reflushCheckText();
        }

        // 发送框 / 循环发送区 / 条件发送区的输入框统一自动排版：HEX 模式下只保留十六进制字符、小写转大写、每 2 位插一个空格
        private bool formattingHexText;

        private void sendTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            tryFormatHexBox(sender as TextBox);
        }

        private void HexText_TextChanged(object sender, TextChangedEventArgs e)
        {
            tryFormatHexBox(sender as TextBox);
        }

        /// <summary>循环发送区/条件发送区的“使能”勾选框：勾选状态直接写回行模型，循环/条件发送只取使能的行。</summary>
        private void rowEnableChanged(object sender, RoutedEventArgs e)
        {
            CheckBox box = sender as CheckBox;
            if (box == null) return;

            clcSendDataClass clcRow = box.DataContext as clcSendDataClass;
            if (clcRow != null)
            {
                clcRow.enable = box.IsChecked == true;
                return;
            }

            conditionSendDataClass conditionRow = box.DataContext as conditionSendDataClass;
            if (conditionRow != null) conditionRow.enable = box.IsChecked == true;
        }

        private void tryFormatHexBox(TextBox box)
        {
            if (formattingHexText || box == null || ViewModel == null || !ViewModel.isSendHex) return;

            string raw = box.Text ?? "";
            string normalized = formatHexText(raw);
            if (normalized == raw) return;

            int caret = box.CaretIndex;
            int hexBefore = 0;
            for (int i = 0; i < caret && i < raw.Length; i++)
            {
                if (Uri.IsHexDigit(raw[i])) hexBefore++;
            }

            formattingHexText = true;
            try
            {
                box.Text = normalized;
                int newCaret = hexBefore + hexBefore / 2;
                if (newCaret > normalized.Length) newCaret = normalized.Length;
                box.CaretIndex = newCaret;
            }
            finally
            {
                formattingHexText = false;
            }
        }

        /// <summary>Delete/Backspace 遇到分隔空格时跳过空格删数字，避免自动排版把空格重新插回来导致“删不掉”。</summary>
        private void HexBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box == null) return;

            if (e.Key == Key.Delete)
            {
                if (deleteHexCharAt(box, box.CaretIndex, true)) e.Handled = true;
            }
            else if (e.Key == Key.Back)
            {
                if (deleteHexCharAt(box, box.CaretIndex, false)) e.Handled = true;
            }
        }

        /// <summary>删掉光标后（forward）或前一个十六进制数字，分隔空格自动跳过；返回是否已处理。</summary>
        private bool deleteHexCharAt(TextBox box, int caret, bool forward)
        {
            if (box == null || ViewModel == null || !ViewModel.isSendHex) return false;
            if (box.SelectionLength > 0) return false;

            string text = box.Text ?? "";
            int j = forward ? caret : caret - 1;
            if (forward)
            {
                while (j < text.Length && text[j] == ' ') j++;
                if (j >= text.Length || !Uri.IsHexDigit(text[j])) return false;
            }
            else
            {
                while (j >= 0 && text[j] == ' ') j--;
                if (j < 0 || !Uri.IsHexDigit(text[j])) return false;
            }

            RemoveHexCharAt(box, j);
            return true;
        }

        private void RemoveHexCharAt(TextBox box, int index)
        {
            string raw = box.Text ?? "";
            if (index < 0 || index >= raw.Length) return;

            int digitsBefore = 0;
            for (int i = 0; i < index; i++)
            {
                if (Uri.IsHexDigit(raw[i])) digitsBefore++;
            }

            string normalized = formatHexText(raw.Remove(index, 1));

            formattingHexText = true;
            try
            {
                box.Text = normalized;
                int newCaret = digitsBefore + digitsBefore / 2;
                if (newCaret > normalized.Length) newCaret = normalized.Length;
                box.CaretIndex = newCaret;
            }
            finally
            {
                formattingHexText = false;
            }
        }

        private static string formatHexText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";

            StringBuilder hex = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (Uri.IsHexDigit(c)) hex.Append(char.ToUpperInvariant(c));
            }

            StringBuilder result = new StringBuilder(hex.Length + hex.Length / 2);
            for (int i = 0; i < hex.Length; i++)
            {
                if (i > 0 && i % 2 == 0) result.Append(' ');
                result.Append(hex[i]);
            }
            return result.ToString();
        }
    }
}
