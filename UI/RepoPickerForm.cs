using GitPushTool.App;

namespace GitPushTool.UI;

public sealed class RepoPickerForm : Form
{
    private readonly GitHubClient _client;
    private readonly string _token;
    private readonly bool _demoMode;
    private readonly ListView _list;
    private readonly TextBox _search;
    private readonly Label _emptyLabel;
    private readonly Label _selectedLabel;
    private readonly ProgressBar _progress;
    private readonly RoundButton _useButton;
    private readonly RoundButton _createButton;
    private readonly RoundButton _refreshButton;
    private List<RepoInfo> _allRepos = new();
    private CancellationTokenSource? _cts;
    private bool _loading;

    public string SelectedUrl { get; private set; } = "";

    public RepoPickerForm(GitHubClient client, string token, bool demoMode = false)
    {
        _client = client;
        _token = token;
        _demoMode = demoMode;

        Text = "选择 GitHub 仓库 - Git 推送助手";
        Icon = Theme.AppIcon;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(820, 620);
        MinimumSize = new Size(700, 520);
        BackColor = Theme.Background;
        Font = Theme.Font(9F);
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Theme.Background,
            Padding = Padding.Empty,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));

        var header = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Padding = new Padding(24, 16, 24, 10),
        };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        var title = Theme.Label("选择 GitHub 仓库", 13F, FontStyle.Bold);
        title.Location = new Point(24, 15);
        var subtitle = Theme.Label("选择一个已有仓库，或新建空仓库作为推送目标", 8.5F, FontStyle.Regular, Theme.Muted);
        subtitle.Location = new Point(26, 43);
        _refreshButton = Theme.SecondaryButton("刷新列表", 100);
        _refreshButton.Height = 32;
        _refreshButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _refreshButton.Location = new Point(header.Width - 124, 22);
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        header.Controls.Add(_refreshButton);
        header.Resize += (_, _) => _refreshButton.Left = header.Width - _refreshButton.Width - 24;

        var toolbar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Background,
            Padding = new Padding(24, 10, 24, 6),
        };
        _search = Theme.TextBox();
        _search.PlaceholderText = "搜索仓库名称或说明…";
        _search.Location = new Point(24, 12);
        _search.Width = 320;
        _search.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _search.TextChanged += (_, _) => ApplyFilter();
        _createButton = Theme.PrimaryButton("新建仓库", 112);
        _createButton.Height = 32;
        _createButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _createButton.Location = new Point(820 - 112 - 24, 12);
        toolbar.Controls.Add(_search);
        toolbar.Controls.Add(_createButton);
        toolbar.Resize += (_, _) =>
        {
            _createButton.Left = toolbar.Width - _createButton.Width - 24;
            _search.Width = Math.Max(180, _createButton.Left - 40 - 24);
        };

        var listHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Padding = new Padding(24, 0, 24, 8),
        };
        var listBorder = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Padding = new Padding(1),
            BorderStyle = BorderStyle.FixedSingle,
        };
        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            BorderStyle = BorderStyle.None,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Font = Theme.Font(9F),
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            UseCompatibleStateImageBehavior = false,
        };
        _list.Columns.Add("仓库", 310);
        _list.Columns.Add("可见性", 76);
        _list.Columns.Add("最近更新", 180);
        _list.Columns.Add("说明", 260);
        _list.SelectedIndexChanged += (_, _) => UpdateSelection();
        _list.DoubleClick += (_, _) => AcceptSelection();
        _list.Resize += (_, _) => ResizeColumns();
        listBorder.Controls.Add(_list);

        _emptyLabel = new Label
        {
            Text = "正在读取仓库列表…",
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface,
        };
        listBorder.Controls.Add(_emptyLabel);
        _emptyLabel.BringToFront();

        listHost.Controls.Add(listBorder);
        root.Controls.Add(header, 0, 0);
        root.Controls.Add(toolbar, 0, 1);
        root.Controls.Add(listHost, 0, 2);

        var footer = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Background,
            Padding = new Padding(24, 14, 24, 12),
        };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };

        _selectedLabel = new Label
        {
            Text = "未选择仓库",
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Muted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
        };
        var cancel = Theme.SecondaryButton("取消", 82);
        cancel.Margin = new Padding(0, 0, 8, 0);
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _useButton = Theme.PrimaryButton("使用此仓库", 132);
        _useButton.Enabled = false;
        _useButton.Margin = Padding.Empty;
        _useButton.Click += (_, _) => AcceptSelection();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_useButton);

        _progress = new ProgressBar
        {
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 35,
            Dock = DockStyle.Bottom,
            Height = 3,
            Visible = false,
        };

        footer.Controls.Add(_selectedLabel);
        footer.Controls.Add(buttons);
        footer.Controls.Add(_progress);
        root.Controls.Add(footer, 0, 3);

        Controls.Add(root);

        _refreshButton.Click += async (_, _) => await LoadRepositoriesAsync();
        _createButton.Click += Create_Click;
        CancelButton = cancel;
        if (_demoMode)
        {
            Shown += (_, _) => LoadDemoRepositories();
        }
        else
        {
            Shown += async (_, _) => await LoadRepositoriesAsync();
        }
    }

    private void LoadDemoRepositories()
    {
        _allRepos = new List<RepoInfo>
        {
            new()
            {
                Name = "railway-rescue",
                FullName = "octocat/railway-rescue",
                Description = "AI 辅助铁路救援决策桌面应用",
                CloneUrl = "https://github.com/octocat/railway-rescue.git",
                DefaultBranch = "main",
                IsPrivate = true,
                CanPush = true,
                UpdatedAt = DateTimeOffset.Now.AddHours(-2),
            },
            new()
            {
                Name = "rescue-docs",
                FullName = "octocat/rescue-docs",
                Description = "救援方案与培训资料",
                CloneUrl = "https://github.com/octocat/rescue-docs.git",
                DefaultBranch = "main",
                IsPrivate = false,
                CanPush = true,
                UpdatedAt = DateTimeOffset.Now.AddDays(-1),
            },
            new()
            {
                Name = "shared-utils",
                FullName = "octocat/shared-utils",
                Description = "公共工具库（只读）",
                CloneUrl = "https://github.com/octocat/shared-utils.git",
                DefaultBranch = "main",
                IsPrivate = false,
                CanPush = false,
                UpdatedAt = DateTimeOffset.Now.AddDays(-4),
            },
        };
        ApplyFilter();
        if (_list.Items.Count > 0)
        {
            _list.Items[0].Selected = true;
            _list.Select();
        }
        _emptyLabel.Visible = false;
        BeginInvoke(new Action(ResizeColumns));
    }

    private async Task LoadRepositoriesAsync()
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        _cts?.Cancel();
        _cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        _refreshButton.Enabled = false;
        _progress.Visible = true;
        _emptyLabel.Text = "正在读取仓库列表…";
        _emptyLabel.Visible = true;
        _allRepos = new List<RepoInfo>();
        _list.Items.Clear();
        UpdateSelection();

        try
        {
            _allRepos = await _client.GetRepositoriesAsync(_token, _cts.Token);
            ApplyFilter();
            _emptyLabel.Text = _allRepos.Count == 0
                ? "你的账号下还没有仓库。\r\n点击上方“新建仓库”创建一个空仓库。"
                : "没有匹配的仓库。";
            _emptyLabel.Visible = _list.Items.Count == 0;
        }
        catch (OperationCanceledException)
        {
            _emptyLabel.Text = "读取已取消，点击“刷新列表”重试。";
            _emptyLabel.Visible = true;
        }
        catch (GitHubException ex)
        {
            _emptyLabel.Text = "读取仓库失败。\r\n" + ex.Message;
            _emptyLabel.Visible = true;
        }
        catch (Exception ex)
        {
            _emptyLabel.Text = "读取仓库失败。\r\n" + ex.Message;
            _emptyLabel.Visible = true;
        }
        finally
        {
            _loading = false;
            _refreshButton.Enabled = true;
            _progress.Visible = false;
        }
    }

    private void ApplyFilter()
    {
        var query = _search.Text.Trim();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var repo in _allRepos)
        {
            if (query.Length > 0 &&
                !repo.FullName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !repo.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var item = new ListViewItem(repo.FullName) { Tag = repo };
            item.SubItems.Add(repo.VisibilityText);
            item.SubItems.Add(repo.UpdatedText);
            item.SubItems.Add(Formatting.Shorten(repo.Description, 80));
            if (!repo.CanPush)
            {
                item.ForeColor = Theme.Faint;
                item.ToolTipText = "当前账号对该仓库没有推送权限。";
            }
            _list.Items.Add(item);
        }
        _list.EndUpdate();

        _emptyLabel.Visible = _list.Items.Count == 0;
        _emptyLabel.BringToFront();
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var repo = SelectedRepository;
        if (repo is null)
        {
            _selectedLabel.Text = "未选择仓库";
            _selectedLabel.ForeColor = Theme.Muted;
            _useButton.Enabled = false;
            return;
        }

        _selectedLabel.Text = repo.FullName + (repo.CanPush ? "" : "（无推送权限）");
        _selectedLabel.ForeColor = repo.CanPush ? Theme.Text : Theme.Red;
        _useButton.Enabled = repo.CanPush;
    }

    private RepoInfo? SelectedRepository =>
        _list.SelectedItems.Count == 1 ? _list.SelectedItems[0].Tag as RepoInfo : null;

    private void AcceptSelection()
    {
        var repo = SelectedRepository;
        if (repo is null || !repo.CanPush)
        {
            return;
        }

        SelectedUrl = string.IsNullOrWhiteSpace(repo.CloneUrl)
            ? $"https://github.com/{repo.FullName}.git"
            : repo.CloneUrl;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void Create_Click(object? sender, EventArgs e)
    {
        using var dialog = new CreateRepoForm(_client, _token);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.CreatedRepository is not null)
        {
            var repo = dialog.CreatedRepository;
            SelectedUrl = string.IsNullOrWhiteSpace(repo.CloneUrl)
                ? $"https://github.com/{repo.FullName}.git"
                : repo.CloneUrl;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private void ResizeColumns()
    {
        if (_list.Columns.Count < 4)
        {
            return;
        }
        var width = Math.Max(280, _list.ClientSize.Width - 4);
        _list.Columns[0].Width = (int)(width * 0.36);
        _list.Columns[1].Width = 76;
        _list.Columns[2].Width = 180;
        _list.Columns[3].Width = Math.Max(120, width - _list.Columns[0].Width - 76 - 180 - 4);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        base.OnFormClosing(e);
    }
}
