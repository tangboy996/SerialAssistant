using System;
using System.ComponentModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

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
