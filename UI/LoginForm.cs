using GitPushTool.App;

namespace GitPushTool.UI;

public sealed class LoginForm : Form
{
    private readonly GitHubClient _client;
    private TextBox _tokenBox = null!;
    private TextBox _clientIdBox = null!;
    private CheckBox _showToken = null!;
    private FlatTabControl _tabs = null!;
    private RoundButton _primary = null!;
    private RoundButton _cancel = null!;
    private Label _status = null!;
    private ProgressBar _progress = null!;
    private RoundedPanel _codePanel = null!;
    private Label _codeLabel = null!;
    private RoundButton _copyCode = null!;
    private LinkLabel _openDevice = null!;
    private CancellationTokenSource? _operationCts;
    private bool _busy;
    private DeviceCodeInfo? _deviceInfo;

    public AccountInfo? Account { get; private set; }
    public string Token { get; private set; } = "";
    public string OAuthClientId { get; private set; } = "";
    public string EnteredClientId => _clientIdBox?.Text.Trim() ?? "";

    public LoginForm(GitHubClient client, string initialClientId, int initialTab = 0)
    {
        _client = client;
        OAuthClientId = initialClientId ?? "";

        Text = "登录 GitHub - Git 推送助手";
        Icon = Theme.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(660, 590);
        BackColor = Theme.Background;
        Font = Theme.Font(9F);
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        var header = BuildHeader();
        var footer = BuildFooter();
        _tabs = BuildTabs();
        _tabs.SelectedIndex = Math.Clamp(initialTab, 0, _tabs.TabCount - 1);
        _tokenBox = (TextBox)_tabs.TabPages[0].Controls.Find("TokenBox", true)[0];
        _clientIdBox = (TextBox)_tabs.TabPages[1].Controls.Find("ClientIdBox", true)[0];
        _showToken = (CheckBox)_tabs.TabPages[0].Controls.Find("ShowToken", true)[0];
        _codePanel = (RoundedPanel)_tabs.TabPages[1].Controls.Find("CodePanel", true)[0];
        _codeLabel = (Label)_tabs.TabPages[1].Controls.Find("CodeLabel", true)[0];
        _copyCode = (RoundButton)_tabs.TabPages[1].Controls.Find("CopyCode", true)[0];
        _openDevice = (LinkLabel)_tabs.TabPages[1].Controls.Find("OpenDevice", true)[0];

        _primary = (RoundButton)footer.Controls.Find("PrimaryButton", true)[0];
        _cancel = (RoundButton)footer.Controls.Find("CancelButton", true)[0];
        _status = (Label)footer.Controls.Find("StatusLabel", true)[0];
        _progress = (ProgressBar)footer.Controls.Find("Progress", true)[0];

        Controls.Add(_tabs);
        Controls.Add(footer);
        Controls.Add(header);

        _showToken.CheckedChanged += (_, _) => _tokenBox.UseSystemPasswordChar = !_showToken.Checked;
        _tabs.SelectedIndexChanged += (_, _) => UpdatePrimaryText();
        _primary.Click += Primary_Click;
        _cancel.Click += Cancel_Click;
        _copyCode.Click += (_, _) =>
        {
            if (_deviceInfo is null) return;
            try
            {
                Clipboard.SetText(_deviceInfo.UserCode);
                SetStatus("授权码已复制，请粘贴到浏览器页面。", Theme.Accent);
            }
            catch
            {
                SetStatus("复制失败，请手动选中授权码。", Theme.Red);
            }
        };
        _openDevice.Click += (_, _) =>
        {
            if (_deviceInfo is not null)
            {
                Theme.OpenUrl(_deviceInfo.VerificationUri);
            }
        };

        AcceptButton = _primary;
        CancelButton = _cancel;
        UpdatePrimaryText();
    }

    private Panel BuildHeader()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 88,
            BackColor = Theme.Dark,
            Padding = new Padding(22, 16, 22, 12),
        };

        var icon = new PictureBox
        {
            Image = Theme.AppIcon.ToBitmap(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(38, 38),
            Location = new Point(22, 24),
            BackColor = Color.Transparent,
        };
        var title = Theme.Label("登录 GitHub", 15F, FontStyle.Bold, Color.White);
        title.Location = new Point(74, 22);
        var subtitle = Theme.Label("登录后即可创建仓库、选择仓库并安全推送", 9F, FontStyle.Regular, Color.FromArgb(201, 209, 217));
        subtitle.Location = new Point(76, 51);

        header.Controls.Add(icon);
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        return header;
    }

    private Panel BuildFooter()
    {
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 70,
            BackColor = Theme.Background,
            Padding = new Padding(22, 12, 22, 12),
        };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };

        _status = new Label
        {
            Name = "StatusLabel",
            Text = "选择一种登录方式。",
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
        };

        var statusHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
        };
        statusHost.Controls.Add(_status);

        _progress = new ProgressBar
        {
            Name = "Progress",
            Dock = DockStyle.Bottom,
            Height = 3,
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 35,
            Visible = false,
        };
        statusHost.Controls.Add(_progress);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
        };

        _cancel = new RoundButton
        {
            Name = "CancelButton",
            Text = "取消",
            Width = 82,
            Height = 36,
            FillColor = Theme.Surface,
            HoverColor = Color.FromArgb(243, 244, 246),
            PressedColor = Color.FromArgb(235, 238, 242),
            TextColor = Theme.Text,
            BorderColor = Theme.Border,
            Margin = new Padding(0, 0, 8, 0),
        };
        _primary = new RoundButton
        {
            Name = "PrimaryButton",
            Text = "登录 GitHub",
            Width = 168,
            Height = 36,
            Margin = Padding.Empty,
        };
        buttons.Controls.Add(_cancel);
        buttons.Controls.Add(_primary);

        footer.Controls.Add(statusHost);
        footer.Controls.Add(buttons);
        return footer;
    }

    private FlatTabControl BuildTabs()
    {
        var tabs = new FlatTabControl
        {
            Dock = DockStyle.Fill,
            Padding = new Point(16, 6),
        };

        var patPage = new TabPage("访问令牌")
        {
            BackColor = Theme.Surface,
            Padding = new Padding(20),
        };
        patPage.Controls.Add(BuildPatContent());

        var oauthPage = new TabPage("浏览器授权")
        {
            BackColor = Theme.Surface,
            Padding = new Padding(20),
        };
        oauthPage.Controls.Add(BuildOAuthContent());

        tabs.TabPages.Add(patPage);
        tabs.TabPages.Add(oauthPage);
        return tabs;
    }

    private Control BuildPatContent()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 7,
            BackColor = Theme.Surface,
            Padding = Padding.Empty,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        layout.Controls.Add(Theme.WrapLabel(
            "使用 GitHub 访问令牌登录。令牌只保存在本机，并使用 Windows 数据保护加密。",
            9F, Theme.Muted, 580));
        layout.Controls.Add(Theme.Label("GitHub 访问令牌", 9F, FontStyle.Bold));

        var tokenRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 4, 0, 0),
        };
        tokenRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tokenRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74));

        _tokenBox = new TextBox
        {
            Name = "TokenBox",
            Dock = DockStyle.Fill,
            UseSystemPasswordChar = true,
            Font = Theme.Font(10.5F),
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 3, 10, 3),
        };
        _showToken = new CheckBox
        {
            Name = "ShowToken",
            Text = "显示",
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 3, 0, 3),
        };
        tokenRow.Controls.Add(_tokenBox, 0, 0);
        tokenRow.Controls.Add(_showToken, 1, 0);
        layout.Controls.Add(tokenRow);

        var links = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 2, 0, 10),
        };
        links.Controls.Add(Theme.Link("创建经典令牌（勾选 repo）", "https://github.com/settings/tokens/new?scopes=repo&description=Git%20%E6%8E%A8%E9%80%81%E5%8A%A9%E6%89%8B"));
        links.Controls.Add(Theme.Label("   ·   ", 9F, FontStyle.Regular, Theme.Faint));
        links.Controls.Add(Theme.Link("创建细粒度令牌", "https://github.com/settings/personal-access-tokens/new"));
        layout.Controls.Add(links);

        layout.Controls.Add(BuildInfoBox(
            "细粒度令牌：仓库权限至少选择 Contents（Read and write）与 Metadata（Read）。\r\n" +
            "经典令牌：请勾选 repo。令牌权限不足时，推送会收到 403 错误。",
            580));

        var hint = Theme.WrapLabel(
            "提示：登录只验证令牌并读取账号信息，不会上传令牌。密码登录已不受 GitHub 支持。",
            8.5F, Theme.Faint, 580);
        hint.Margin = new Padding(0, 10, 0, 0);
        layout.Controls.Add(hint);

        return layout;
    }

    private Control BuildOAuthContent()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 7,
            BackColor = Theme.Surface,
            Padding = Padding.Empty,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        layout.Controls.Add(Theme.WrapLabel(
            "通过 GitHub OAuth App 的设备授权登录，全程不需要输入密码。此方式需要你自己的 OAuth App Client ID。",
            9F, Theme.Muted, 580));

        layout.Controls.Add(Theme.Label("OAuth App Client ID", 9F, FontStyle.Bold));
        _clientIdBox = new TextBox
        {
            Name = "ClientIdBox",
            Dock = DockStyle.Top,
            Font = Theme.Font(10.5F),
            BorderStyle = BorderStyle.FixedSingle,
            Text = OAuthClientId,
            Margin = new Padding(0, 4, 0, 2),
        };
        layout.Controls.Add(_clientIdBox);

        var oauthLinks = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 2, 0, 10),
        };
        oauthLinks.Controls.Add(Theme.Link("创建 OAuth App", "https://github.com/settings/developers"));
        oauthLinks.Controls.Add(Theme.Label("   在 OAuth App 设置中勾选 Enable Device Flow", 8.5F, FontStyle.Regular, Theme.Faint));
        layout.Controls.Add(oauthLinks);

        layout.Controls.Add(BuildInfoBox(
            "使用步骤：创建 OAuth App → 勾选 Enable Device Flow → 将 Client ID 填到上方。\r\n" +
            "普通用户如果没有 OAuth App，建议直接使用左侧的访问令牌登录。",
            580));

        _codePanel = new RoundedPanel
        {
            Name = "CodePanel",
            Dock = DockStyle.Top,
            Height = 112,
            BackColor = Theme.Background,
            FillColor = Theme.Background,
            BorderColor = Theme.BorderSoft,
            Padding = new Padding(14),
            Margin = new Padding(0, 12, 0, 0),
            Visible = false,
        };

        var codeCaption = Theme.Label("在浏览器中打开 github.com/login/device，输入此代码：", 8.5F, FontStyle.Regular, Theme.Muted);
        codeCaption.Location = new Point(14, 12);
        _codeLabel = new Label
        {
            Name = "CodeLabel",
            Text = "--------",
            AutoSize = true,
            Font = Theme.MonoFont(23F),
            ForeColor = Theme.Text,
            BackColor = Theme.Background,
            Location = new Point(14, 35),
        };
        _copyCode = new RoundButton
        {
            Name = "CopyCode",
            Text = "复制代码",
            Width = 92,
            Height = 30,
            FillColor = Theme.Surface,
            HoverColor = Color.FromArgb(243, 244, 246),
            PressedColor = Color.FromArgb(235, 238, 242),
            TextColor = Theme.Text,
            BorderColor = Theme.Border,
            CornerRadius = 6,
            Font = Theme.Font(8.5F, FontStyle.Bold),
            Location = new Point(250, 40),
        };
        _openDevice = new LinkLabel
        {
            Name = "OpenDevice",
            Text = "重新打开授权页",
            AutoSize = true,
            Font = Theme.Font(8.5F),
            LinkColor = Theme.Blue,
            ActiveLinkColor = Theme.Blue,
            VisitedLinkColor = Theme.Blue,
            BackColor = Theme.Background,
            Location = new Point(352, 47),
            Cursor = Cursors.Hand,
        };
        _codePanel.Controls.Add(codeCaption);
        _codePanel.Controls.Add(_codeLabel);
        _codePanel.Controls.Add(_copyCode);
        _codePanel.Controls.Add(_openDevice);
        layout.Controls.Add(_codePanel);

        var hint = Theme.WrapLabel(
            "授权完成后本窗口会自动继续登录。授权码有效期约 15 分钟。",
            8.5F, Theme.Faint, 580);
        hint.Margin = new Padding(0, 4, 0, 0);
        layout.Controls.Add(hint);

        return layout;
    }

    private static RoundedPanel BuildInfoBox(string text, int width)
    {
        var panel = new RoundedPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FillColor = Color.FromArgb(246, 248, 250),
            BorderColor = Theme.BorderSoft,
            BackColor = Color.FromArgb(246, 248, 250),
            Padding = new Padding(14),
            Margin = new Padding(0, 10, 0, 0),
        };
        var label = Theme.WrapLabel(text, 8.5F, Theme.Muted, width);
        label.BackColor = Color.Transparent;
        panel.Controls.Add(label);
        return panel;
    }

    private void UpdatePrimaryText()
    {
        if (_busy)
        {
            return;
        }
        _primary.Text = _tabs.SelectedIndex == 0 ? "登录 GitHub" : "开始浏览器授权";
        SetStatus(_tabs.SelectedIndex == 0
            ? "令牌只保存在本机，不会上传。"
            : "需要已启用 Device Flow 的 OAuth App。", Theme.Muted);
        _codePanel.Visible = _tabs.SelectedIndex == 1 && _deviceInfo is not null;
    }

    private async void Primary_Click(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        if (_tabs.SelectedIndex == 0)
        {
            await LoginWithTokenAsync();
        }
        else
        {
            await LoginWithDeviceFlowAsync();
        }
    }

    private async Task LoginWithTokenAsync()
    {
        var token = _tokenBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            SetStatus("请粘贴 GitHub 访问令牌。", Theme.Red);
            _tokenBox.Focus();
            return;
        }

        _operationCts = new CancellationTokenSource();
        SetBusy(true, "正在验证令牌…");
        try
        {
            var account = await _client.GetUserAsync(token, _operationCts.Token);
            Token = token;
            Account = account;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (OperationCanceledException)
        {
            SetStatus("已取消。", Theme.Muted);
        }
        catch (GitHubException ex)
        {
            SetStatus(ex.Message, Theme.Red);
        }
        catch (Exception ex)
        {
            SetStatus("登录失败：" + ex.Message, Theme.Red);
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false);
            }
        }
    }

    private async Task LoginWithDeviceFlowAsync()
    {
        var clientId = _clientIdBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(clientId))
        {
            SetStatus("请填写 OAuth App 的 Client ID。", Theme.Red);
            _clientIdBox.Focus();
            return;
        }

        OAuthClientId = clientId;
        _operationCts = new CancellationTokenSource(TimeSpan.FromMinutes(16));
        SetBusy(true, "正在向 GitHub 申请设备授权码…");
        _codePanel.Visible = false;

        try
        {
            var info = await _client.StartDeviceFlowAsync(clientId, "repo read:user", _operationCts.Token);
            _deviceInfo = info;
            _codeLabel.Text = info.UserCode;
            _codePanel.Visible = true;
            try
            {
                Clipboard.SetText(info.UserCode);
                SetStatus("授权码已复制，请在浏览器中粘贴并确认。", Theme.Accent);
            }
            catch
            {
                SetStatus("请在浏览器中输入下面的授权码。", Theme.Text);
            }

            Theme.OpenUrl(info.VerificationUri);
            var token = await _client.PollDeviceTokenAsync(
                info, clientId,
                message => SetStatus(message, Theme.Muted),
                _operationCts.Token);

            SetStatus("授权成功，正在读取账号信息…", Theme.Accent);
            var account = await _client.GetUserAsync(token, _operationCts.Token);
            Token = token;
            Account = account;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (OperationCanceledException)
        {
            SetStatus("已取消浏览器授权。", Theme.Muted);
        }
        catch (GitHubException ex)
        {
            SetStatus(ex.Message, Theme.Red);
            _codePanel.Visible = _deviceInfo is not null;
        }
        catch (Exception ex)
        {
            SetStatus("浏览器授权失败：" + ex.Message, Theme.Red);
            _codePanel.Visible = _deviceInfo is not null;
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false);
            }
        }
    }

    private void Cancel_Click(object? sender, EventArgs e)
    {
        if (_busy)
        {
            _operationCts?.Cancel();
            SetStatus("正在取消…", Theme.Muted);
            _cancel.Enabled = false;
            return;
        }
        DialogResult = DialogResult.Cancel;
        Close();
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        _progress.Visible = busy;
        _primary.Enabled = !busy;
        _tabs.Enabled = !busy;
        _cancel.Enabled = true;
        _cancel.Text = busy ? "取消等待" : "取消";
        UseWaitCursor = busy;
        if (!string.IsNullOrWhiteSpace(status))
        {
            SetStatus(status, Theme.Muted);
        }
    }

    private void SetStatus(string text, Color color)
    {
        if (IsDisposed)
        {
            return;
        }
        _status.Text = text;
        _status.ForeColor = color;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _operationCts?.Cancel();
        base.OnFormClosing(e);
    }
}
