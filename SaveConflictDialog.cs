using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SerialAssistant
{
    /// <summary>
    /// 文件已存在时的三选对话框：覆盖 / 追加 / 取消。
    /// WPF 实现，无边框圆角卡片，白底 + 主题绿主按钮，与主程序风格一致。
    /// </summary>
    public static class SaveConflictDialog
    {
        public const int Overwrite = 0;
        public const int Append = 1;
        public const int Cancel = 2;

        private const double ShadowSpace = 14;   // 留给投影的透明外边距
        private const double CardWidth = 440;    // 卡片宽度（不含投影）

        private static readonly Color AccentBase = Color.FromRgb(0x00, 0xB6, 0x79);
        private static readonly Color AccentHover = Color.FromRgb(0x00, 0xA3, 0x6D);
        private static readonly Color AccentPressed = Color.FromRgb(0x00, 0x8E, 0x5F);
        private static readonly Color WhiteHover = Color.FromRgb(0xF2, 0xF6, 0xF7);
        private static readonly Color WhitePressed = Color.FromRgb(0xE8, 0xEE, 0xF0);
        private static readonly Color WhiteBorder = Color.FromRgb(0xD5, 0xDF, 0xE5);
        private static readonly Color TextDark = Color.FromRgb(0x33, 0x33, 0x33);
        private static readonly Color TextGray = Color.FromRgb(0x8C, 0x8C, 0x8C);

        public static int Show(string fileName, Window owner = null)
        {
            int result = Cancel;

            var window = new Window
            {
                Title = "提示",
                SizeToContent = SizeToContent.Height,
                Width = CardWidth + ShadowSpace * 2,
                MinWidth = CardWidth + ShadowSpace * 2,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                UseLayoutRounding = true
            };

            window.Content = BuildCard(fileName, window, v => result = v);

            if (owner != null) window.Owner = owner;
            window.ShowDialog();
            return result;
        }

        /// <summary>外层透明容器 + 圆角白卡片（带投影）。</summary>
        private static UIElement BuildCard(string fileName, Window window, Action<int> setResult)
        {
            var shadowBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = Brushes.White,
                Margin = new Thickness(ShadowSpace),
                Effect = MakeShadow()
            };

            var content = new Grid { Margin = new Thickness(26, 18, 26, 20) };
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 标题行
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 图标 + 文字
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 按钮

            // ---- 标题行：标题 + 关闭按钮，整行可拖动 ----
            var titleBar = new Grid { Margin = new Thickness(0, 0, 0, 16), Background = Brushes.Transparent };
            titleBar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                try { window.DragMove(); }
                catch (InvalidOperationException) { /* 窗口未激活时拖动会抛异常，忽略 */ }
            };

            titleBar.Children.Add(new TextBlock
            {
                Text = "提示",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(TextDark),
                VerticalAlignment = VerticalAlignment.Center
            });

            var closeBtn = MakeCloseButton(() => { setResult(Cancel); window.Close(); });
            closeBtn.HorizontalAlignment = HorizontalAlignment.Right;
            closeBtn.VerticalAlignment = VerticalAlignment.Top;
            closeBtn.Margin = new Thickness(0, -4, -6, 0);
            titleBar.Children.Add(closeBtn);

            Grid.SetRow(titleBar, 0);
            content.Children.Add(titleBar);

            // ---- 图标 + 提示文字 ----
            var body = new Grid { Margin = new Thickness(0, 0, 0, 22) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            FrameworkElement icon = BuildErrorIcon();
            icon.Margin = new Thickness(0, 1, 14, 0);
            icon.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(icon, 0);
            body.Children.Add(icon);

            var textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textCol.Children.Add(new TextBlock
            {
                Text = "该文件数据已经存在，是否覆盖原有内容或者追加数据？",
                Foreground = new SolidColorBrush(TextDark),
                LineHeight = 20,
                TextWrapping = TextWrapping.Wrap
            });
            textCol.Children.Add(new TextBlock
            {
                Text = fileName,
                Margin = new Thickness(0, 8, 0, 0),
                Foreground = new SolidColorBrush(TextGray),
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 36
            });
            Grid.SetColumn(textCol, 1);
            body.Children.Add(textCol);

            Grid.SetRow(body, 1);
            content.Children.Add(body);

            // ---- 按钮：右对齐 ----
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Action<int> finish = v => { setResult(v); window.Close(); }; // 选定后关闭窗口
            Button btnOverwrite = MakeButton("覆盖", true, finish, Overwrite, false);
            Button btnAppend = MakeButton("追加", false, finish, Append, false);
            Button btnCancel = MakeButton("取消", false, finish, Cancel, true);
            btnAppend.Margin = new Thickness(10, 0, 0, 0);
            btnCancel.Margin = new Thickness(10, 0, 0, 0);

            buttons.Children.Add(btnOverwrite);
            buttons.Children.Add(btnAppend);
            buttons.Children.Add(btnCancel);
            Grid.SetRow(buttons, 2);
            content.Children.Add(buttons);

            shadowBorder.Child = content;
            var root = new Grid { Background = Brushes.Transparent };
            root.Children.Add(shadowBorder);
            return root;
        }

        private static System.Windows.Media.Effects.DropShadowEffect MakeShadow()
        {
            var fx = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 2,
                Direction = 270,
                Opacity = 0.22
            };
            fx.Freeze();
            return fx;
        }

        /// <summary>红色圆形 + 白色 ✕ 的错误图标。</summary>
        private static FrameworkElement BuildErrorIcon()
        {
            var grid = new Grid { Width = 40, Height = 40 };
            grid.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(0xE8, 0x4C, 0x4C)) });

            var cross = new Path
            {
                Data = Geometry.Parse("M 6,6 L 16,16 M 16,6 L 6,16"),
                Stroke = Brushes.White,
                StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 22,
                Height = 22,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.Children.Add(cross);
            return grid;
        }

        /// <summary>标题栏右上角的小 ✕（无边框窗口自绘关闭）。</summary>
        private static Button MakeCloseButton(Action onClick)
        {
            var btn = new Button
            {
                Width = 26,
                Height = 26,
                Cursor = Cursors.Hand,
                Focusable = false,
                FocusVisualStyle = null,
                ToolTip = "关闭",
                Template = MakeCloseTemplate()
            };
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private static ControlTemplate MakeCloseTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "b";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);

            var path = new FrameworkElementFactory(typeof(Path));
            path.Name = "p";
            path.SetValue(Path.DataProperty, Geometry.Parse("M 0,0 L 10,10 M 10,0 L 0,10"));
            path.SetValue(Path.StrokeProperty, new SolidColorBrush(Color.FromRgb(0x99, 0x99, 0x99)));
            path.SetValue(Path.StrokeThicknessProperty, 1.6);
            path.SetValue(Path.StrokeStartLineCapProperty, PenLineCap.Round);
            path.SetValue(Path.StrokeEndLineCapProperty, PenLineCap.Round);
            path.SetValue(FrameworkElement.WidthProperty, 10.0);
            path.SetValue(FrameworkElement.HeightProperty, 10.0);
            path.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            path.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(path);

            template.VisualTree = border;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0)), "b"));
            hover.Setters.Add(new Setter(Path.StrokeProperty, new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)), "p"));
            template.Triggers.Add(hover);

            var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE0)), "b"));
            template.Triggers.Add(pressed);

            template.Seal();
            return template;
        }

        private static Button MakeButton(string text, bool accent, Action<int> setResult, int value, bool isCancel)
        {
            var btn = new Button
            {
                Content = text,
                MinWidth = 92,
                Height = 32,
                Cursor = Cursors.Hand,
                IsCancel = isCancel,
                FocusVisualStyle = null, // 去掉难看的虚线焦点框
                Template = MakeButtonTemplate(accent)
            };
            btn.Click += (s, e) => { setResult(value); };
            if (isCancel) btn.Focus(); // 默认焦点落在“取消”上，Enter 也是取消
            return btn;
        }

        /// <summary>圆角按钮模板：主按钮绿底白字，次按钮白底灰边，带悬停/按下反馈。</summary>
        private static ControlTemplate MakeButtonTemplate(bool accent)
        {
            var baseColor = accent ? AccentBase : Colors.White;
            var hoverColor = accent ? AccentHover : WhiteHover;
            var pressedColor = accent ? AccentPressed : WhitePressed;
            var borderColor = accent ? AccentBase : WhiteBorder;
            var textColor = accent ? Colors.White : TextDark;

            var template = new ControlTemplate(typeof(Button));

            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.Name = "b";
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            borderFactory.SetValue(Border.BackgroundProperty, new SolidColorBrush(baseColor));
            borderFactory.SetValue(Border.BorderBrushProperty, new SolidColorBrush(borderColor));

            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.MarginProperty, new Thickness(14, 4, 14, 4));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            content.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(textColor));
            borderFactory.AppendChild(content);

            template.VisualTree = borderFactory;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(hoverColor), "b"));
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(hoverColor), "b"));
            template.Triggers.Add(hover);

            var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(pressedColor), "b"));
            pressed.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(pressedColor), "b"));
            template.Triggers.Add(pressed);

            template.Seal();
            return template;
        }
    }
}
