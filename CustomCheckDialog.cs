using System;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SerialAssistant
{
    /// <summary>“自定义”校验方法的参数设置对话框：宽度、多项式、初值、异或值、反射、跳过字节、字节序，并实时预览。</summary>
    public static class CustomCheckDialog
    {
        /// <summary>弹出设置窗口；点确定返回 true 并把参数写回 p。</summary>
        public static bool Show(Window owner, CustomCheckParams p, byte[] body)
        {
            bool ok = false;

            var win = new Window
            {
                Title = "自定义校验",
                Width = 420,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                ShowInTaskbar = false,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                UseLayoutRounding = true
            };
            if (owner != null) win.Owner = owner;

            var grid = new Grid { Margin = new Thickness(18, 14, 18, 16) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            int rowIndex = 0;
            Action<string, UIElement> addRow = (labelText, ctrl) =>
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var lb = new TextBlock
                {
                    Text = labelText,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, 10, 8)
                };
                Grid.SetRow(lb, rowIndex);
                Grid.SetColumn(lb, 0);
                grid.Children.Add(lb);

                ctrl.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 8));
                Grid.SetRow(ctrl, rowIndex);
                Grid.SetColumn(ctrl, 1);
                grid.Children.Add(ctrl);
                rowIndex++;
            };
            Action<UIElement> addWide = ctrl =>
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(ctrl, rowIndex);
                Grid.SetColumn(ctrl, 0);
                Grid.SetColumnSpan(ctrl, 2);
                grid.Children.Add(ctrl);
                rowIndex++;
            };

            // ---- 参数控件（先建临时副本，确定时再写回） ----
            CustomCheckParams temp = new CustomCheckParams
            {
                width = p.width,
                poly = p.poly,
                init = p.init,
                xorout = p.xorout,
                refin = p.refin,
                refout = p.refout,
                skipBytes = p.skipBytes,
                bigEndian = p.bigEndian
            };

            ComboBox cbWidth = new ComboBox { Width = 130, HorizontalAlignment = HorizontalAlignment.Left };
            cbWidth.Items.Add("16 位（CRC16）");
            cbWidth.Items.Add("8 位（CRC8）");
            cbWidth.SelectedIndex = temp.width == 8 ? 1 : 0;

            TextBox txtPoly = new TextBox { Text = temp.poly.ToString("X4"), Width = 130, HorizontalAlignment = HorizontalAlignment.Left };
            TextBox txtInit = new TextBox { Text = temp.init.ToString("X4"), Width = 130, HorizontalAlignment = HorizontalAlignment.Left };
            TextBox txtXor = new TextBox { Text = temp.xorout.ToString("X4"), Width = 130, HorizontalAlignment = HorizontalAlignment.Left };

            StackPanel pnlRef = new StackPanel { Orientation = Orientation.Horizontal };
            CheckBox chkRefin = new CheckBox { Content = "输入反射", IsChecked = temp.refin, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            CheckBox chkRefout = new CheckBox { Content = "输出反射", IsChecked = temp.refout, VerticalAlignment = VerticalAlignment.Center };
            pnlRef.Children.Add(chkRefin);
            pnlRef.Children.Add(chkRefout);

            StackPanel pnlSkip = new StackPanel { Orientation = Orientation.Horizontal };
            TextBox txtSkip = new TextBox { Text = temp.skipBytes.ToString(), Width = 60, VerticalAlignment = VerticalAlignment.Center };
            TextBlock lbSkip = new TextBlock { Text = "字节（不参与校验，如EB 90）", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            pnlSkip.Children.Add(txtSkip);
            pnlSkip.Children.Add(lbSkip);

            StackPanel pnlEndian = new StackPanel { Orientation = Orientation.Horizontal };
            RadioButton rbLittle = new RadioButton { Content = "低字节在前", IsChecked = !temp.bigEndian, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            RadioButton rbBig = new RadioButton { Content = "高字节在前", IsChecked = temp.bigEndian, VerticalAlignment = VerticalAlignment.Center };
            pnlEndian.Children.Add(rbLittle);
            pnlEndian.Children.Add(rbBig);

            TextBlock tbPreview = new TextBlock
            {
                Margin = new Thickness(0, 2, 0, 10),
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55))
            };

            // ---- 读取控件值到 temp；非法时返回 false ----
            Func<bool> readParams = () =>
            {
                int poly, init, xor;
                if (!TryHex(txtPoly.Text, out poly) || !TryHex(txtInit.Text, out init) || !TryHex(txtXor.Text, out xor)) return false;

                int skip;
                if (!int.TryParse((txtSkip.Text ?? "").Trim(), out skip) || skip < 0) return false;

                temp.width = cbWidth.SelectedIndex == 1 ? 8 : 16;
                temp.poly = poly;
                temp.init = init;
                temp.xorout = xor;
                temp.refin = chkRefin.IsChecked == true;
                temp.refout = chkRefout.IsChecked == true;
                temp.skipBytes = skip;
                temp.bigEndian = rbBig.IsChecked == true;
                return true;
            };

            Action updatePreview = () =>
            {
                pnlEndian.IsEnabled = cbWidth.SelectedIndex == 0;   // 8 位只有一个字节，字节序无意义
                if (!readParams())
                {
                    tbPreview.Text = "参数无效：多项式/初值/异或值请填十六进制（如 8005、FFFF），跳过字节数请填非负整数。";
                    return;
                }
                byte[] chk = CustomCheck.Compute(body, temp);
                if (chk == null || chk.Length == 0)
                {
                    tbPreview.Text = "发送区没有数据，算出校验为空。";
                    return;
                }
                StringBuilder v = new StringBuilder();
                foreach (byte b in chk)
                {
                    if (v.Length > 0) v.Append(' ');
                    v.Append(b.ToString("X2"));
                }
                int start = temp.skipBytes > 0 ? Math.Min(temp.skipBytes, body.Length) : 0;
                tbPreview.Text = "对发送内容（" + body.Length + " 字节，跳过前 " + start + " 字节）计算 → " + v;
            };

            txtPoly.TextChanged += (s, e) => updatePreview();
            txtInit.TextChanged += (s, e) => updatePreview();
            txtXor.TextChanged += (s, e) => updatePreview();
            txtSkip.TextChanged += (s, e) => updatePreview();
            chkRefin.Checked += (s, e) => updatePreview();
            chkRefin.Unchecked += (s, e) => updatePreview();
            chkRefout.Checked += (s, e) => updatePreview();
            chkRefout.Unchecked += (s, e) => updatePreview();
            rbLittle.Checked += (s, e) => updatePreview();
            rbBig.Checked += (s, e) => updatePreview();
            cbWidth.SelectionChanged += (s, e) => updatePreview();

            // ---- 组装 ----
            addRow("校验宽度", cbWidth);
            addRow("多项式(HEX)", txtPoly);
            addRow("初值(HEX)", txtInit);
            addRow("结果异或(HEX)", txtXor);
            addRow("反射", pnlRef);
            addRow("跳过开头", pnlSkip);
            addRow("输出字节序", pnlEndian);
            addWide(tbPreview);

            var buttonRow = new DockPanel
            {
                LastChildFill = false,
                Margin = new Thickness(0, 4, 0, 0)
            };
            var btnReset = new Button { Content = "重置", Width = 60 };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var btnOk = new Button { Content = "确定", Width = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            var btnCancel = new Button { Content = "取消", Width = 80, IsCancel = true };
            buttons.Children.Add(btnOk);
            buttons.Children.Add(btnCancel);
            DockPanel.SetDock(buttons, Dock.Right);
            DockPanel.SetDock(btnReset, Dock.Left);
            buttonRow.Children.Add(buttons);
            buttonRow.Children.Add(btnReset);
            addWide(buttonRow);

            // 重置：把各控件恢复成 CustomCheck 的出厂参数（16 位 / 8005 / FFFF / 0000 / 输入+输出反射 / 跳 4 字节 / 低字节在前）
            btnReset.Click += (s, e) =>
            {
                CustomCheckParams def = new CustomCheckParams();
                cbWidth.SelectedIndex = def.width == 8 ? 1 : 0;
                txtPoly.Text = def.poly.ToString("X4");
                txtInit.Text = def.init.ToString("X4");
                txtXor.Text = def.xorout.ToString("X4");
                chkRefin.IsChecked = def.refin;
                chkRefout.IsChecked = def.refout;
                txtSkip.Text = def.skipBytes.ToString();
                rbLittle.IsChecked = !def.bigEndian;
                rbBig.IsChecked = def.bigEndian;
                updatePreview();
            };

            btnOk.Click += (s, e) =>
            {
                if (!readParams())
                {
                    MessageBox.Show(win, "参数格式不对：HEX 填 0~FFFF（如 8005），跳过字节数填非负整数。", "提示");
                    return;
                }
                p.width = temp.width;
                p.poly = temp.poly;
                p.init = temp.init;
                p.xorout = temp.xorout;
                p.refin = temp.refin;
                p.refout = temp.refout;
                p.skipBytes = temp.skipBytes;
                p.bigEndian = temp.bigEndian;
                ok = true;
                win.Close();
            };
            btnCancel.Click += (s, e) => win.Close();

            win.Content = grid;
            updatePreview();
            win.ShowDialog();
            return ok;
        }

        private static bool TryHex(string s, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(s)) return false;
            s = s.Trim();
            if (s.StartsWith("0x") || s.StartsWith("0X")) s = s.Substring(2);
            return int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }
    }
}
