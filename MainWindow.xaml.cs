using System;
using System.ComponentModel;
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
        public MainWindowModel ViewModel { get; set; }

        public MainWindow()
        {
            InitializeComponent();

            try { Icon = ResourceHelper.LoadImage("resources/comm.ico"); }
            catch (Exception) { }

            ViewModel = new MainWindowModel(this);
            DataContext = ViewModel;

            display_dataGridCol(null, null);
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

        private void btn_stopRecive_Click(object sender, RoutedEventArgs e)
        {
            if (ViewModel == null) return;
            ViewModel.isPauseDisplay = !ViewModel.isPauseDisplay;
            btn_stopRecive.Content = ViewModel.isPauseDisplay ? "继续显示" : "暂停显示";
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
