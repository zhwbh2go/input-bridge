using System;
using System.Drawing;
using System.Windows.Forms;

namespace InputBridge
{
    internal sealed class SettingsForm : Form
    {
        private readonly HostConfig config;
        private readonly ComboBox cbGesture = new ComboBox();
        private readonly NumericUpDown numSensitivity = new NumericUpDown();
        private readonly CheckBox chkClipboard = new CheckBox();
        private readonly CheckBox chkAutoStart = new CheckBox();
        private readonly TextBox txtKey = new TextBox();
        private readonly CheckBox chkShowKey = new CheckBox();
        private readonly ComboBox cbMode = new ComboBox();
        private readonly NumericUpDown numDwell = new NumericUpDown();
        private readonly ComboBox cbPos = new ComboBox();

        public SettingsForm(HostConfig config)
        {
            this.config = config;
            Text = "设置 - InputBridge";
            ClientSize = new Size(440, 466);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);

            Label l1 = new Label();
            l1.Text = "切换控制";
            l1.AutoSize = true;
            l1.Location = new Point(16, 22);

            cbGesture.DropDownStyle = ComboBoxStyle.DropDownList;
            cbGesture.Location = new Point(150, 18);
            cbGesture.Width = 200;
            cbGesture.Items.Add("鼠标 X1（后退键）单击");
            cbGesture.Items.Add("鼠标 X2（前进键）单击");
            cbGesture.SelectedIndex = config.Gesture == "x2" ? 1 : 0;

            Label l2 = new Label();
            l2.Text = "鼠标灵敏度";
            l2.AutoSize = true;
            l2.Location = new Point(16, 60);

            numSensitivity.Location = new Point(150, 56);
            numSensitivity.Width = 80;
            numSensitivity.DecimalPlaces = 1;
            numSensitivity.Minimum = 0.5M;
            numSensitivity.Maximum = 2.0M;
            numSensitivity.Increment = 0.1M;
            decimal v = (decimal)config.Sensitivity;
            if (v < 0.5M) v = 0.5M;
            if (v > 2.0M) v = 2.0M;
            numSensitivity.Value = v;

            Label lMode = new Label();
            lMode.Text = "切换方式";
            lMode.AutoSize = true;
            lMode.Location = new Point(16, 98);

            cbMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cbMode.Location = new Point(150, 94);
            cbMode.Width = 260;
            cbMode.Items.Add("手动：鼠标侧键 / Ctrl+Alt+F9");
            cbMode.Items.Add("自动：鼠标移到屏幕左右边缘切换");
            cbMode.SelectedIndex = config.SwitchMode == "auto" ? 1 : 0;

            Label lDwell = new Label();
            lDwell.Text = "贴边停留 (ms)";
            lDwell.AutoSize = true;
            lDwell.Location = new Point(16, 136);

            numDwell.Location = new Point(150, 132);
            numDwell.Width = 80;
            numDwell.Minimum = 10;
            numDwell.Maximum = 1000;
            numDwell.Increment = 10;
            numDwell.Value = Math.Max(10, Math.Min(1000, config.EdgeDwellMs));

            Label lPos = new Label();
            lPos.Text = "辅机位置";
            lPos.AutoSize = true;
            lPos.Location = new Point(16, 172);

            cbPos.DropDownStyle = ComboBoxStyle.DropDownList;
            cbPos.Location = new Point(150, 168);
            cbPos.Width = 200;
            cbPos.Items.Add("左侧（主机左边缘进入）");
            cbPos.Items.Add("右侧（主机右边缘进入）");
            cbPos.Items.Add("上方（主机上边缘进入）");
            cbPos.Items.Add("下方（主机下边缘进入）");
            cbPos.SelectedIndex = config.EdgePosition == "right" ? 1 : (config.EdgePosition == "top" ? 2 : (config.EdgePosition == "bottom" ? 3 : 0));

            chkClipboard.Text = "启用剪贴板同步（文字 + 图片）";
            chkClipboard.AutoSize = true;
            chkClipboard.Location = new Point(16, 208);
            chkClipboard.Checked = config.SyncClipboard;

            chkAutoStart.Text = "登录 Windows 后自动启动（最小化到托盘）";
            chkAutoStart.AutoSize = true;
            chkAutoStart.Location = new Point(16, 242);
            chkAutoStart.Checked = config.AutoStart;

            Label l3 = new Label();
            l3.Text = "密钥";
            l3.AutoSize = true;
            l3.Location = new Point(16, 280);

            txtKey.Text = config.Key;
            txtKey.Location = new Point(150, 276);
            txtKey.Width = 180;
            txtKey.UseSystemPasswordChar = true;

            chkShowKey.Text = "显示";
            chkShowKey.AutoSize = true;
            chkShowKey.Location = new Point(340, 278);
            chkShowKey.CheckedChanged += delegate
            {
                txtKey.UseSystemPasswordChar = !chkShowKey.Checked;
            };

            Label note = new Label();
            note.AutoSize = false;
            note.Location = new Point(16, 320);
            note.Size = new Size(404, 80);
            note.ForeColor = Color.DimGray;
            note.Text = "密钥要与辅机一致（辅机托盘右键“显示状态”可查看）。\r\n主机自启写入当前用户的启动项（不需要管理员权限）。\r\n切换热键固定为 Ctrl+Alt+F9。";

            Button btnOk = new Button();
            btnOk.Text = "保存";
            btnOk.Location = new Point(232, 422);
            btnOk.Size = new Size(84, 30);
            btnOk.Click += btnOk_Click;

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.Location = new Point(332, 422);
            btnCancel.Size = new Size(84, 30);
            btnCancel.DialogResult = DialogResult.Cancel;

            AcceptButton = btnOk;
            CancelButton = btnCancel;

            Controls.Add(l1);
            Controls.Add(cbGesture);
            Controls.Add(l2);
            Controls.Add(numSensitivity);
            Controls.Add(chkClipboard);
            Controls.Add(chkAutoStart);
            Controls.Add(lMode);
            Controls.Add(cbMode);
            Controls.Add(lDwell);
            Controls.Add(numDwell);
            Controls.Add(lPos);
            Controls.Add(cbPos);
            Controls.Add(l3);
            Controls.Add(txtKey);
            Controls.Add(chkShowKey);
            Controls.Add(note);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);
        }

        private void btnOk_Click(object sender, EventArgs e)
        {
            config.Gesture = cbGesture.SelectedIndex == 1 ? "x2" : "x1";
            config.Sensitivity = (double)numSensitivity.Value;
            config.SyncClipboard = chkClipboard.Checked;
            config.AutoStart = chkAutoStart.Checked;
            config.SwitchMode = cbMode.SelectedIndex == 1 ? "auto" : "manual";
            config.EdgeDwellMs = (int)numDwell.Value;
            switch (cbPos.SelectedIndex)
            {
                case 1:
                    config.EdgePosition = "right";
                    break;
                case 2:
                    config.EdgePosition = "top";
                    break;
                case 3:
                    config.EdgePosition = "bottom";
                    break;
                default:
                    config.EdgePosition = "left";
                    break;
            }
            string newKey = txtKey.Text.Trim();
            if (newKey.Length > 0)
            {
                config.Key = newKey;
            }
            config.Save();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
