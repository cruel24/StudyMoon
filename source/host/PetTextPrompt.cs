using System;
using System.Drawing;
using System.Windows.Forms;

/// <summary>
/// 简易文本输入对话框（不依赖 Microsoft.VisualBasic）。
/// 在 UI 线程调用 <see cref="Show"/>；确定返回去空白文本，取消返回 null。
/// </summary>
public static class PetTextPrompt
{
    /// <summary>
    /// 弹出输入框。
    /// </summary>
    /// <param name="title">窗口标题；为空时默认「输入」。</param>
    /// <param name="prompt">提示文案；为空时默认「请输入内容」。</param>
    /// <param name="initial">预填文本；可为 null。</param>
    /// <returns>用户输入的去空白文本；取消返回 null。</returns>
    public static string Show(string title, string prompt, string initial)
    {
        if (string.IsNullOrWhiteSpace(title)) title = "输入";
        if (string.IsNullOrWhiteSpace(prompt)) prompt = "请输入内容";

        Form dialog = new Form();
        TextBox box = null;
        try
        {
            dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
            dialog.MaximizeBox = false;
            dialog.MinimizeBox = false;
            dialog.ShowInTaskbar = false;
            dialog.StartPosition = FormStartPosition.CenterScreen;
            dialog.Text = title;
            dialog.Font = new Font("Microsoft YaHei UI", 9f);
            dialog.ClientSize = new Size(360, 150);

            Label label = new Label();
            label.Text = prompt;
            label.AutoSize = true;
            label.MaximumSize = new Size(328, 0);
            label.Location = new Point(16, 16);

            box = new TextBox();
            box.Text = initial ?? "";
            box.Location = new Point(16, 50);
            box.Width = 328;

            Button ok = new Button();
            ok.Text = "确定";
            ok.DialogResult = DialogResult.OK;
            ok.Location = new Point(196, 96);
            ok.Width = 80;
            ok.Height = 28;

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Location = new Point(288, 96);
            cancel.Width = 60;
            cancel.Height = 28;

            dialog.AcceptButton = ok;
            dialog.CancelButton = cancel;
            dialog.Controls.Add(label);
            dialog.Controls.Add(box);
            dialog.Controls.Add(ok);
            dialog.Controls.Add(cancel);

            // 兜底：TextBox 内回车确定、Esc 取消（AcceptButton / CancelButton 已覆盖表单级按键）。
            box.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter)
                {
                    dialog.DialogResult = DialogResult.OK;
                    dialog.Close();
                    ke.Handled = true;
                }
                else if (ke.KeyCode == Keys.Escape)
                {
                    dialog.DialogResult = DialogResult.Cancel;
                    dialog.Close();
                    ke.Handled = true;
                }
            };

            DialogResult dr = dialog.ShowDialog();
            if (dr == DialogResult.OK) return (box.Text ?? "").Trim();
            return null;
        }
        finally
        {
            dialog.Dispose();
        }
    }
}
