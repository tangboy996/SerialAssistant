using System;
using System.Drawing;
using System.Windows.Forms;

namespace SerialAssistant
{
    /// <summary>
    /// 文件已存在时的三选对话框：覆盖 / 追加 / 取消（对应原版“Warning”提示）。
    /// 用 WinForms 实现，保持与原版一致的经典外观；SaveFileDialog 需关闭自身覆盖提示，交由这里决定。
    /// </summary>
    public static class SaveConflictDialog
    {
        public const int Overwrite = 0;
        public const int Append = 1;
        public const int Cancel = 2;

        public static int Show(string fileName)
        {
            using (var form = new Form())
            {
                form.Text = "Warning";
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.StartPosition = FormStartPosition.CenterParent;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                form.ShowInTaskbar = false;
                // 禁止自动按 DPI/字体缩放控件坐标，否则按钮会溢出窗口
                form.AutoScaleMode = AutoScaleMode.None;
                form.ClientSize = new Size(486, 142);
                form.Font = new Font("Microsoft YaHei UI", 9f);
                form.BackColor = SystemColors.Control;

                var pic = new PictureBox();
                pic.Bounds = new Rectangle(20, 30, 32, 32);
                pic.Image = SystemIcons.Error.ToBitmap();
                pic.SizeMode = PictureBoxSizeMode.AutoSize;
                form.Controls.Add(pic);

                var label = new Label();
                label.Text = "该文件数据已经存在，是否覆盖原有内容或者追加数据？\r\n" + fileName;
                label.Bounds = new Rectangle(66, 22, 400, 56);
                label.AutoSize = false;
                label.AutoEllipsis = true;
                form.Controls.Add(label);

                int result = Cancel;

                var btnOverwrite = new Button();
                btnOverwrite.Text = "覆盖";
                btnOverwrite.Bounds = new Rectangle(120, 104, 76, 26);
                btnOverwrite.Click += (s, e) => { result = Overwrite; form.Close(); };
                form.Controls.Add(btnOverwrite);

                var btnAppend = new Button();
                btnAppend.Text = "追加";
                btnAppend.Bounds = new Rectangle(204, 104, 76, 26);
                btnAppend.Click += (s, e) => { result = Append; form.Close(); };
                form.Controls.Add(btnAppend);

                var btnCancel = new Button();
                btnCancel.Text = "取消";
                btnCancel.Bounds = new Rectangle(288, 104, 76, 26);
                btnCancel.Click += (s, e) => { result = Cancel; form.Close(); };
                form.Controls.Add(btnCancel);

                form.AcceptButton = btnOverwrite;
                form.CancelButton = btnCancel;   // Esc 与关闭按钮都按“取消”处理

                form.ShowDialog();
                return result;
            }
        }
    }
}
