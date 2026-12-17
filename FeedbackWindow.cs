#if NETFRAMEWORK
using System.Drawing;
using System.Net.Http;
using System.Windows.Forms;

namespace DenoBattery;

internal static class FeedbackWindow
{
    public static void Open(UiText ui, string snapshot)
    {
        bool en = ui.English;
        string T(string zh, string english) => en ? english : zh;
        using var font = new Font(en ? "Segoe UI" : "Microsoft YaHei UI", 10);
        using var title = new Font(font.FontFamily, 15, FontStyle.Bold);
        using var window = new Form {
            Text = T("电乃 · 问题反馈", "Deno · Feedback"), Font = font, BackColor = Color.White,
            ForeColor = Color.FromArgb(51,46,68), FormBorderStyle = FormBorderStyle.FixedDialog,
            AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96,96),
            MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen,
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), ClientSize = new Size(484,565)
        };
        var accent = Color.FromArgb(100,74,174);
        Label LabelAt(string label, int y, int h) => new() {
            Text = label, Left = 22, Top = y, Width = 440, Height = h, UseMnemonic = false
        };
        var heading = LabelAt(T("遇到了什么问题？", "What went wrong?"), 18, 38);
        heading.Font = title;
        var category = new ComboBox {
            Left = 22, Top = 62, Width = 440, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = T("问题类型", "Issue type"), TabIndex = 0
        };
        category.Items.AddRange(en
            ? new object[] { "Missing or misidentified device", "Missing battery level", "Incorrect battery level",
                "Crash or unexpected behavior", "Suggestion or other issue" }
            : new object[] { "设备没显示或认错了", "读不到电量", "电量不准确", "闪退或运行异常", "功能建议或其他问题" });
        category.SelectedIndex = 0;
        var prompt = LabelAt(T("补充说明（选填，可写下设备型号和连接方式）",
            "Details (optional, e.g. model and connection type)"), 103, 26);
        var message = new TextBox {
            Top = 132, Left = 22, Width = 440, Height = 94, MaxLength = 1200, Multiline = true,
            AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, TabIndex = 1, AccessibleName = prompt.Text
        };
        var include = new CheckBox {
            Text = T("附带下方的设备诊断信息", "Include the diagnostics below"),
            Checked = true, Left = 22, Top = 239, AutoSize = true, TabIndex = 2
        };
        var report = new TextBox {
            Left = 22, Top = 272, Width = 440, Height = 106, ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, BackColor = Color.FromArgb(248,246,253),
            Text = snapshot, TabIndex = 3, AccessibleName = T("诊断预览", "Diagnostic preview")
        };
        include.CheckedChanged += (_,_) => {
            report.Text = include.Checked ? snapshot : T("不发送设备诊断信息。", "No diagnostics will be sent.");
        };
        var privacy = LabelAt(T("点击发送后，反馈经 Cloudflare 交给电乃的私有 GitHub 仓库。请勿填写密码、联系方式或其他隐私信息。",
            "Send shares your report via Cloudflare with Deno’s private GitHub repository. Leave out personal details."), 391, 58);
        privacy.ForeColor = Color.FromArgb(91,84,110);
        var status = LabelAt("", 453, 46);
        status.ForeColor = accent;
        status.AccessibleRole = AccessibleRole.StatusBar;
        var copy = new Button { Text = T("复制反馈", "Copy report"), Left = 22, Top = 504, Width = 132, Height = 38, TabIndex = 4 };
        var close = new Button { Text = T("关闭", "Close"), Left = 218, Top = 504, Width = 98, Height = 38,
            DialogResult = DialogResult.Cancel, TabIndex = 6 };
        var submit = new Button {
            Text = T("发送反馈", "Send report"), Left = 326, Top = 504, Width = 136, Height = 38, TabIndex = 5,
            BackColor = accent, ForeColor = Color.White, FlatStyle = FlatStyle.Flat
        };
        FeedbackReport Current() => FeedbackReport.Create(category.SelectedIndex, message.Text, include.Checked, snapshot);
        copy.Click += (_,_) => {
            var data = Current();
            try
            {
                Clipboard.SetText($"{category.Text}\r\n{data.Message}\r\n{data.Diagnostics}".Trim());
                status.Text = T("已复制所选内容。", "Copied the selected information.");
            }
            catch (Exception) { status.Text = T("剪贴板暂不可用。", "Clipboard unavailable."); }
        };
        bool sending = false;
        window.FormClosing += (_,e) => { if (sending && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        submit.Click += async (_,_) => {
            if (sending) return;
            var data = Current();
            sending = true;
            submit.Enabled = message.Enabled = category.Enabled = include.Enabled = close.Enabled = false;
            status.Text = T("正在发送…", "Sending…");
            string result;
            try
            {
                using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) {
                    Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 1024
                };
                result = await data.Send(client);
            }
            catch (Exception) { result = "failed"; }
            if (window.IsDisposed) return;
            sending = false;
            close.Enabled = true;
            if (result.StartsWith("#", StringComparison.Ordinal))
            {
                status.Text = T($"谢谢，反馈已收到，编号 {result}。", $"Thank you. Report {result} received.");
                close.Focus();
                return;
            }
            submit.Enabled = message.Enabled = category.Enabled = include.Enabled = true;
            status.Text = result switch {
                "limit" => T("提交过于频繁，请稍后再试。", "Too many submissions. Please try again later."),
                "offline" => T("反馈服务暂不可用，请复制反馈以便稍后提交。", "Service unavailable. Copy the report and try later."),
                _ => T("未确认送达。请检查网络，或复制反馈留存。", "Delivery unconfirmed. Check your connection or copy the report.")
            };
        };
        window.CancelButton = close;
        window.Controls.AddRange([heading, category, prompt, message, include, report, privacy, status, copy, close, submit]);
        window.ShowDialog();
    }
}
#endif
