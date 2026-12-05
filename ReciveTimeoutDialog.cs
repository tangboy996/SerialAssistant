using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SerialAssistant
{
    /// <summary>
    /// 分帧超时设置对话框。
    /// 接收线程用“连续 N ms 读不到新字节”判定一条报文结束，N 即为分帧超时。
    /// 值太小：同一条报文中途稍有停顿就被拆成两行；
    /// 值太大：两条间隔很短的报文会被合并成一行。
    /// </summary>
    public static class ReciveTimeoutDialog
    {
        private const int MinMs = 1;
        private const int MaxMs = 1000;

        /// <summary>弹出设置窗口；点确定返回 true 并通过 value 回传新值。</summary>
        public static bool Show(Window owner, int current, out int value)
        {
            bool ok = false;
            int result = current;

            var win = new Window
            {
                Title = "分帧超时设置",
                Width = 380,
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
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var tip = new TextBlock
            {
                Text = "接收方用“连续 N 毫秒没有新字节”判定一条报文结束。\r\n"
                     + "N 太小：一条报文可能被拆成多行；\r\n"
                     + "N 太大：间隔很短的两条报文会合并成一行。\r\n"
                     + "默认 17ms（原程序值），范围 1~1000ms。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                LineHeight = 20,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(tip, 0);
            grid.Children.Add(tip);

            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var lb = new TextBlock { Text = "分帧超时 (ms)：", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var txt = new TextBox
            {
                Text = current.ToString(CultureInfo.InvariantCulture),
                Width = 100,
                VerticalAlignment = VerticalAlignment.Center,
                MaxLength = 4
            };
            row.Children.Add(lb);
            row.Children.Add(txt);
            Grid.SetRow(row, 1);
            grid.Children.Add(row);

            var preview = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            };
            Grid.SetRow(preview, 2);
            grid.Children.Add(preview);

            Func<int> readValue = () =>
            {
                int v;
                if (!int.TryParse((txt.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return -1;
                return v;
            };
            Action updatePreview = () =>
            {
                int v = readValue();
                preview.Text = v >= MinMs && v <= MaxMs
                    ? "确定后立刻对后续接收生效，无需关闭串口或重启程序（已打开的串口会同步更新）。"
                    : "请输入 " + MinMs + "~" + MaxMs + " 之间的整数。";
            };
            txt.TextChanged += (s, e) => updatePreview();

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnOk = new Button { Content = "确定", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var btnCancel = new Button { Content = "取消", Width = 80, IsCancel = true };
            buttons.Children.Add(btnOk);
            buttons.Children.Add(btnCancel);
            Grid.SetRow(buttons, 3);
            grid.Children.Add(buttons);

            btnOk.Click += (s, e) =>
            {
                int v = readValue();
                if (v < MinMs || v > MaxMs)
                {
                    MessageBox.Show(win, "请输入 " + MinMs + "~" + MaxMs + " 之间的整数。", "提示");
                    return;
                }
                result = v;
                ok = true;
                win.Close();
            };
            btnCancel.Click += (s, e) => win.Close();

            win.Content = grid;
            updatePreview();
            win.ShowDialog();
            value = result;
            return ok;
        }
    }
}
