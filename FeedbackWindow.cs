#if NETFRAMEWORK
using System.Drawing;
using System.Net.Http;
using System.Windows.Forms;

namespace DenoBattery;

internal static class FeedbackWindow
{
    public static void Open(UiText ui, Func<(BatteryDevice[] Devices, string[] Trace)> latest)
    {
        var draft = new FeedbackReport.Draft(latest);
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
        var prompt = LabelAt(T("请描述问题、型号和连接方式（附诊断时可留空）",
            "Issue, model and connection (optional with diagnostics)"), 103, 26);
        var message = new TextBox {
            Top = 132, Left = 22, Width = 440, Height = 94, MaxLength = 1200, Multiline = true,
            AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, TabIndex = 1, AccessibleName = prompt.Text
        };
        var include = new CheckBox {
            Text = T("我同意本次附带设备诊断（可选）", "Include device diagnostics this time (optional)"),
            Checked = false, Left = 22, Top = 239, AutoSize = true, TabIndex = 2
        };
        string notice = T("勾选后可预览最近一次扫描的摘要，用于排查问题。发送前可取消。\r\n包括系统和应用版本、已知型号、VID/PID、接口、协议响应状态、电量和错误码。\r\n不附带自定义名称、序列号、路径、按键或原始报文。",
            "Preview the last scan to help us troubleshoot. Uncheck to remove it.\r\nIncludes app and OS versions, known models, VID/PID, interfaces, reply status, battery levels and error codes.\r\nExcludes custom names, serials, paths, keys and raw data.");
        var report = new TextBox {
            Left = 22, Top = 272, Width = 440, Height = 106, ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Vertical, WordWrap = true, BackColor = Color.FromArgb(248,246,253),
            Text = notice, TabIndex = 3, AccessibleName = T("诊断预览", "Diagnostic preview")
        };
        var privacy = LabelAt(T("点击发送后，所选内容经 Cloudflare 提交到电乃的私有 GitHub 仓库。补充说明会原样发送，请勿填写个人信息。",
            "Send shares your selection via Cloudflare with Deno’s private GitHub repository. Keep personal details out of your message."), 391, 58);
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
        include.CheckedChanged += (_,_) => {
            status.Text = "";
            try
            {
                draft.Include(include.Checked);
                report.Text = include.Checked ? draft.Preview : notice;
                submit.Text = include.Checked ? T("发送并附诊断", "Send with info") : T("发送反馈", "Send report");
            }
            catch (Exception)
            {
                include.Checked = false;
                status.Text = T("无法生成诊断，仍可发送文字反馈。", "Diagnostics unavailable. You can still send a message.");
            }
        };
        FeedbackReport Current() => draft.Create(category.SelectedIndex, message.Text);
        string? receipt = null;
        copy.Click += (_,_) => {
            var data = Current();
            try
            {
                Clipboard.SetText(receipt ?? $"{category.Text}\r\n{data.Message}\r\n{data.Diagnostics}".Trim());
                status.Text = receipt == null ? T("已复制所选内容。", "Copied the selected information.") :
                    T($"已复制反馈编号 {receipt}。", $"Copied report number {receipt}.");
            }
            catch (Exception) { status.Text = T("剪贴板暂不可用。", "Clipboard unavailable."); }
        };
        bool sending = false;
        window.FormClosing += (_,e) => { if (sending && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        submit.Click += async (_,_) => {
            if (sending) return;
            var data = Current();
            if (!data.HasDetails)
            {
                status.Text = T("请写一句问题描述，或自愿附带诊断。仅选择类型无法定位问题。",
                    "Describe the issue or include diagnostics. A category alone is not enough.");
                message.Focus();
                return;
            }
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
                receipt = result;
                copy.Text = T("复制编号", "Copy number");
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
