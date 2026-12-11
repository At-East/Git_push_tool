using System.Text.RegularExpressions;
using GitPushTool.App;

namespace GitPushTool.UI;

public sealed class CreateRepoForm : Form
{
    private readonly GitHubClient _client;
    private readonly string _token;
    private readonly TextBox _nameBox;
    private readonly TextBox _descriptionBox;
    private readonly CheckBox _privateBox;
    private readonly Label _status;
    private readonly RoundButton _createButton;
    private readonly RoundButton _cancelButton;
    private readonly ProgressBar _progress;
    private CancellationTokenSource? _cts;
    private bool _busy;

    public RepoInfo? CreatedRepository { get; private set; }

    public CreateRepoForm(GitHubClient client, string token)
    {
        _client = client;
        _token = token;

        Text = "新建 GitHub 仓库 - Git 推送助手";
        Icon = Theme.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 430);
        BackColor = Theme.Background;
        Font = Theme.Font(9F);
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = Theme.Surface,
            Padding = new Padding(24, 16, 24, 10),
        };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        var title = Theme.Label("新建 GitHub 仓库", 13F, FontStyle.Bold);
        title.Location = new Point(24, 16);
        var subtitle = Theme.Label("创建一个空仓库，然后把当前文件夹推送上去", 8.5F, FontStyle.Regular, Theme.Muted);
        subtitle.Location = new Point(26, 43);
        header.Controls.Add(title);
        header.Controls.Add(subtitle);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9,
            Padding = new Padding(24, 16, 24, 8),
            BackColor = Theme.Background,
            AutoScroll = true,
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 9; i++)
        {
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        body.Controls.Add(Theme.WrapLabel(
            "仓库将创建在你的 GitHub 账号下。空仓库不包含 README，首次推送不会发生冲突。",
            8.5F, Theme.Muted, 500));

        body.Controls.Add(Theme.Label("仓库名称", 9F, FontStyle.Bold));
        _nameBox = Theme.TextBox();
        _nameBox.Dock = DockStyle.Top;
        _nameBox.Margin = new Padding(0, 4, 0, 2);
        body.Controls.Add(_nameBox);

        var nameHint = Theme.WrapLabel("只能包含字母、数字、点、下划线和连字符，例如 my-project。", 8F, Theme.Faint, 500);
        nameHint.Margin = new Padding(0, 0, 0, 10);
        body.Controls.Add(nameHint);

        body.Controls.Add(Theme.Label("描述（可选）", 9F, FontStyle.Bold));
        _descriptionBox = Theme.TextBox(multiline: true);
        _descriptionBox.Dock = DockStyle.Top;
        _descriptionBox.Height = 64;
        _descriptionBox.ScrollBars = ScrollBars.Vertical;
        _descriptionBox.Margin = new Padding(0, 4, 0, 10);
        body.Controls.Add(_descriptionBox);

        _privateBox = Theme.CheckBox("私有仓库（只有你和你邀请的人可见）");
        _privateBox.Checked = true;
        _privateBox.Margin = new Padding(0, 2, 0, 12);
        body.Controls.Add(_privateBox);

        var info = new RoundedPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FillColor = Color.FromArgb(246, 248, 250),
            BorderColor = Theme.BorderSoft,
            BackColor = Color.FromArgb(246, 248, 250),
            Padding = new Padding(14),
            Margin = new Padding(0, 0, 0, 8),
        };
        var infoText = Theme.WrapLabel(
            "创建完成后会自动把仓库地址填入主界面，你只需要确认分支和提交说明，然后点击“提交并推送”。",
            8.5F, Theme.Muted, 490);
        infoText.BackColor = Color.Transparent;
        info.Controls.Add(infoText);
        body.Controls.Add(info);

        _status = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 24,
            MinimumSize = new Size(0, 24),
            Text = "",
            ForeColor = Theme.Red,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0, 4, 0, 0),
        };
        body.Controls.Add(_status);

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 68,
            BackColor = Theme.Background,
            Padding = new Padding(24, 14, 24, 12),
        };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };

        var buttonRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
        };
        _cancelButton = Theme.SecondaryButton("取消", 82);
        _cancelButton.Margin = new Padding(0, 0, 8, 0);
        _createButton = Theme.PrimaryButton("创建仓库", 118);
        _createButton.Margin = Padding.Empty;
        buttonRow.Controls.Add(_cancelButton);
        buttonRow.Controls.Add(_createButton);

        _progress = new ProgressBar
        {
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 35,
            Width = 180,
            Height = 4,
            Location = new Point(24, 32),
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Visible = false,
        };

        footer.Controls.Add(buttonRow);
        footer.Controls.Add(_progress);

        Controls.Add(body);
        Controls.Add(footer);
        Controls.Add(header);

        _createButton.Click += Create_Click;
        _cancelButton.Click += (_, _) =>
        {
            if (_busy)
            {
                _cts?.Cancel();
                return;
            }
            DialogResult = DialogResult.Cancel;
            Close();
        };
        AcceptButton = _createButton;
        CancelButton = _cancelButton;
        Shown += (_, _) => _nameBox.Focus();
    }

    private async void Create_Click(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var name = _nameBox.Text.Trim();
        if (name.Length == 0)
        {
            SetStatus("请填写仓库名称。");
            _nameBox.Focus();
            return;
        }
        if (name.Length > 100 || !Regex.IsMatch(name, @"^[A-Za-z0-9._-]+$") || name is "." or "..")
        {
            SetStatus("仓库名称只能包含字母、数字、点、下划线和连字符，且不能超过 100 个字符。");
            _nameBox.Focus();
            return;
        }

        _cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        SetBusy(true, "正在创建仓库…");
        try
        {
            CreatedRepository = await _client.CreateRepositoryAsync(
                _token,
                name,
                _descriptionBox.Text.Trim(),
                _privateBox.Checked,
                _cts.Token);

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (OperationCanceledException)
        {
            SetStatus("已取消。");
        }
        catch (GitHubException ex)
        {
            SetStatus(ex.Message);
        }
        catch (Exception ex)
        {
            SetStatus("创建仓库失败：" + ex.Message);
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false, "");
            }
        }
    }

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        _progress.Visible = busy;
        _nameBox.Enabled = !busy;
        _descriptionBox.Enabled = !busy;
        _privateBox.Enabled = !busy;
        _createButton.Enabled = !busy;
        _cancelButton.Text = busy ? "取消" : "取消";
        UseWaitCursor = busy;
        if (!string.IsNullOrWhiteSpace(status))
        {
            SetStatus(status);
        }
    }

    private void SetStatus(string text)
    {
        _status.Text = text;
        _status.ForeColor = text.Length == 0 ? Theme.Muted : Theme.Red;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        base.OnFormClosing(e);
    }
}
