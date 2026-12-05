using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SerialAssistant
{
    /// <summary>
    /// 分帧设置对话框：分帧超时 + 多帧头识别。
    /// 帧头只作为“额外切分点”，不是成帧门槛：命中任一帧头就切开，没命中的报文仍靠超时成行。
    /// </summary>
    public static class ReciveTimeoutDialog
    {
        private const int MinMs = 1;
        private const int MaxMs = 1000;

        /// <summary>对话框的一次编辑结果。</summary>
        public class Result
        {
            public int TimeoutMs;
            public bool EnableFrameHeader;
            public string FrameHeadersText;
        }

        /// <summary>弹出设置窗口；点确定返回 true 并通过 result 回传全部值。</summary>
        public static bool Show(Window owner, int timeoutMs, bool enableHeader, string headersText, out Result result)
        {
            bool ok = false;
            var value = new Result
            {
                TimeoutMs = timeoutMs,
                EnableFrameHeader = enableHeader,
                FrameHeadersText = headersText ?? ""
            };

            var win = new Window
            {
                Title = "分帧设置",
                Width = 440,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                ShowInTaskbar = false,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                UseLayoutRounding = true
            };
            if (owner != null) win.Owner = owner;

            var grid = new Grid { Margin = new Thickness(18, 16, 18, 16) };
            for (int i = 0; i < 6; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 行0：超时说明
            var tip = new TextBlock
            {
                Text = "分帧超时：连续 N 毫秒没有新字节就认为一条报文结束。\r\n"
                     + "N 太小容易把一条报文拆成多行，太大则相邻报文会合并；默认 17ms。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                LineHeight = 19,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(tip, 0);
            grid.Children.Add(tip);

            // 行1：超时输入
            var rowTimeout = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            rowTimeout.Children.Add(new TextBlock { Text = "分帧超时 (ms)：", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var txtTimeout = new TextBox
            {
                Text = timeoutMs.ToString(CultureInfo.InvariantCulture),
                Width = 100,
                VerticalAlignment = VerticalAlignment.Center,
                MaxLength = 4
            };
            rowTimeout.Children.Add(txtTimeout);
            Grid.SetRow(rowTimeout, 1);
            grid.Children.Add(rowTimeout);

            // 行2：帧头开关
            var chkHeader = new CheckBox
            {
                Content = "启用帧头识别（帧头只作为额外切分点，不影响无帧头报文）",
                IsChecked = enableHeader,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(chkHeader, 2);
            grid.Children.Add(chkHeader);

            // 行3：帧头列表说明 + 输入框
            var headerTip = new TextBlock
            {
                Text = "每行一个帧头，HEX 形式（如 EB 90 EB 90、AA 55 01）。命中任意一个就切开。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                Margin = new Thickness(0, 0, 0, 4)
            };
            Grid.SetRow(headerTip, 3);
            grid.Children.Add(headerTip);

            var txtHeaders = new TextBox
            {
                Text = value.FrameHeadersText,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Height = 90,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas"),
                Margin = new Thickness(0, 0, 0, 6)
            };
            Grid.SetRow(txtHeaders, 4);
            grid.Children.Add(txtHeaders);

            // 行5：按钮
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnOk = new Button { Content = "确定", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var btnCancel = new Button { Content = "取消", Width = 80, IsCancel = true };
            buttons.Children.Add(btnOk);
            buttons.Children.Add(btnCancel);
            Grid.SetRow(buttons, 5);
            grid.Children.Add(buttons);

            btnOk.Click += (s, e) =>
            {
                int t;
                if (!int.TryParse((txtTimeout.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out t) || t < MinMs || t > MaxMs)
                {
                    MessageBox.Show(win, "分帧超时请输入 " + MinMs + "~" + MaxMs + " 之间的整数。", "提示");
                    return;
                }

                string headers = txtHeaders.Text ?? "";
                if (chkHeader.IsChecked == true)
                {
                    string[] lines = headers.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                    bool anyValid = false;
                    foreach (string line in lines)
                    {
                        int digits = 0;
                        foreach (char c in line) if (Uri.IsHexDigit(c)) digits++;
                        if (digits >= 2) { anyValid = true; break; }
                    }
                    if (!anyValid)
                    {
                        MessageBox.Show(win, "已启用帧头识别，请至少填写一个有效帧头（至少 1 字节 HEX，如 EB 90）。", "提示");
                        return;
                    }
                }

                value.TimeoutMs = t;
                value.EnableFrameHeader = chkHeader.IsChecked == true;
                value.FrameHeadersText = headers;
                ok = true;
                win.Close();
            };
            btnCancel.Click += (s, e) => win.Close();

            win.Content = grid;
            win.ShowDialog();
            result = value;
            return ok;
        }
    }
}
