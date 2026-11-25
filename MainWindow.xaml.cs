using System;
using System.ComponentModel;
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
    }
}
