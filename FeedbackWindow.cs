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
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), ClientSize = new Size(492,686),
            AutoScroll = true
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
        var checks = VerificationQueue.Current;
        var verify = new CheckBox {
            Text=T("同意更新后自动回传一次验证结果","Share one automatic check after updating"),
            Checked=false,Enabled=checks!=null,Left=22,Top=389,AutoSize=true,TabIndex=4
        };
        var target = new ComboBox {
            Left=22,Top=419,Width=440,DropDownStyle=ComboBoxStyle.DropDownList,Enabled=false,
            AccessibleName=T("验证对象","Device to check"),TabIndex=5
        };
        var manage = new LinkLabel { Left=315,Top=23,Width=150,Height=28,TabIndex=10,
            TextAlign=ContentAlignment.MiddleRight,Text=T("撤销待回传授权","Cancel a check"),
            Visible=checks?.Numbers.Length>0 };
        var status = LabelAt("", 582, 46);
        string? receipt = null;
        using var pending = new ContextMenuStrip();
        manage.LinkClicked += (_,_) => {
            if (checks==null) return;
            pending.Items.Clear();
            foreach (long id in checks.Numbers)
            {
                pending.Items.Add(T($"撤销反馈 #{id} 的回传",$"Cancel check for #{id}"),null,(_,_)=>{
                    bool stopped=checks.Cancel(id);
                    if (stopped && receipt=="#"+id) verify.Checked=false;
                    status.Text=stopped ? T($"已停止 #{id} 的后续回传。",$"Further sharing stopped for #{id}.") :
                        T("撤销失败，请稍后重试。","Could not cancel. Try again.");
                    manage.Visible=checks.Numbers.Length!=0;
                });
            }
            manage.Visible=pending.Items.Count>0;
            if (manage.Visible) pending.Show(manage,0,manage.Height);
        };
        var policy=LabelAt(T("仅限本单，30 天内有效。回传前可在此撤销。只回传反馈编号、版本、对象类别和检测状态，不传设备标识、具体电量或日志。断网后会重试。",
            "For this report only, up to 30 days. Cancel here before delivery. Shares report number, versions, category and status. No device ID, levels or logs. Retries offline."),458,64);
        var privacy = LabelAt(T("所选内容经 Cloudflare 存入电乃的私有 GitHub 仓库。请勿在说明中填写个人信息。",
            "Selected data goes via Cloudflare to Deno’s private GitHub repository. Do not enter personal information."), 526, 54);
        privacy.ForeColor = Color.FromArgb(91,84,110);
        policy.ForeColor=privacy.ForeColor;
        status.ForeColor = accent;
        status.AccessibleRole = AccessibleRole.StatusBar;
        var copy = new Button { Text = T("复制反馈", "Copy report"), Left = 22, Top = 630, Width = 132, Height = 38, TabIndex = 6 };
        var close = new Button { Text = T("关闭", "Close"), Left = 218, Top = 630, Width = 98, Height = 38,
            DialogResult = DialogResult.Cancel, TabIndex = 8 };
        var submit = new Button {
            Text = T("发送反馈", "Send report"), Left = 326, Top = 630, Width = 136, Height = 38, TabIndex = 7,
            BackColor = accent, ForeColor = Color.White, FlatStyle = FlatStyle.Flat
        };
        void ResetTarget()
        {
            target.Items.Clear();
            target.Enabled=verify.Checked;
            if (verify.Checked)
            {
                target.Items.AddRange(draft.Targets(category.SelectedIndex,ui));
                if (category.SelectedIndex==3) target.SelectedIndex=0;
            }
            else
            {
                target.Items.Add(T("默认关闭 · 仅发送本次反馈","Off by default · Send this report only"));
                target.SelectedIndex=0;
            }
        }
        ResetTarget();
        verify.CheckedChanged += (_,_) => {
            ResetTarget();
            status.Text=verify.Checked && target.SelectedIndex<0 ?
                T("请选择要验证的设备。","Choose a device to check.") : "";
        };
        category.SelectedIndexChanged += (_,_) => {
            verify.Checked=false;
            verify.Enabled=checks!=null && category.SelectedIndex!=4;
        };
        include.CheckedChanged += (_,_) => {
            status.Text = "";
            try
            {
                draft.Include(include.Checked);
                if (verify.Checked) ResetTarget();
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
            var selected=verify.Checked ? target.SelectedItem as CheckTarget : null;
            if (verify.Checked && selected==null)
            {
                status.Text=T("请选择要验证的设备，或取消自动回传。","Select a device or turn off the check.");
                target.Focus();
                return;
            }
            if (selected!=null) data.Verification=new() {Target=selected.Target};
            sending = true;
            target.Enabled=verify.Enabled=false;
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
                if (selected!=null && checks!=null)
                {
                    bool saved=checks.Enroll(long.Parse(result.Substring(1)),data.Ticket,selected);
                    status.Text+=saved ? T(" 已启用一次验证。"," One check enabled.") :
                        T(" 未启用自动回传。"," Automatic check unavailable.");
                    manage.Visible=checks.Numbers.Length>0;
                }
                close.Focus();
                return;
            }
            submit.Enabled = message.Enabled = category.Enabled = include.Enabled = true;
            verify.Enabled=checks!=null && category.SelectedIndex!=4;
            target.Enabled=verify.Checked;
            status.Text = result switch {
                "limit" => T("提交过于频繁，请稍后再试。", "Too many submissions. Please try again later."),
                "offline" => T("反馈服务暂不可用，请复制反馈以便稍后提交。", "Service unavailable. Copy the report and try later."),
                _ => T("未确认送达。请检查网络，或复制反馈留存。", "Delivery unconfirmed. Check your connection or copy the report.")
            };
        };
        window.CancelButton = close;
        window.Controls.AddRange([manage,heading,category,prompt,message,include,report,verify,target,policy,privacy,status,copy,close,submit]);
        heading.Width=285;
        window.Shown+=(_,_)=>{
            int height=Screen.FromControl(window).WorkingArea.Height;
            if (window.Height>height) { window.Height=height; window.Top=Screen.FromControl(window).WorkingArea.Top; }
        };
        window.ShowDialog();
    }
}
#endif
