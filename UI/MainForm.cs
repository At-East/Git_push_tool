using System.Diagnostics;
using System.Text;
using GitPushTool.App;

namespace GitPushTool.UI;

public sealed class MainForm : Form
{
    private enum LogKind
    {
        Normal,
        Info,
        Success,
        Warning,
        Error,
        Git,
        Step,
    }

    private readonly GitHubClient _github = new();
    private readonly ToolTip _toolTip = new();
    private readonly bool _demoMode;
    private readonly bool _persistSettings;
    private readonly float _uiScale;
    private AppSettings _settings;

    private ComboBox _folderBox = null!;
    private TextBox _remoteBox = null!;
    private TextBox _branchBox = null!;
    private TextBox _messageBox = null!;
    private CheckBox _gitignoreCheck = null!;
    private CheckBox _forceCheck = null!;
    private CheckBox _openRepoCheck = null!;
    private CheckBox _autoScroll = null!;
    private RoundButton _browseButton = null!;
    private RoundButton _pickRepoButton = null!;
    private RoundButton _newRepoButton = null!;
    private RoundButton _pushButton = null!;
    private RoundButton _commitButton = null!;
    private RoundButton _cancelButton = null!;
    private RoundButton _loginButton = null!;
    private RoundButton _accountAction = null!;
    private AvatarControl _headerAvatar = null!;
    private AvatarControl _cardAvatar = null!;
    private Panel _accountPanel = null!;
    private Label _headerTitle = null!;
    private Label _headerSubtitle = null!;
    private Label _headerName = null!;
    private Label _headerStatus = null!;
    private Label _cardName = null!;
    private Label _cardStatus = null!;
    private Label _folderStatus = null!;
    private Label _remoteHint = null!;
    private Label _scopeWarning = null!;
    private Label _forceWarning = null!;
    private Label _statusBar = null!;
    private Label _changeSummary = null!;
    private Label _changeEmpty = null!;
    private Label _versionLabel = null!;
    private LinkLabel _openFolderLink = null!;
    private LinkLabel _refreshLink = null!;
    private StatView _statChanges = null!;
    private StatView _statAhead = null!;
    private StatView _statBranch = null!;
    private ListView _changeList = null!;
    private RichTextBox _log = null!;
    private ProgressBar _progress = null!;
    private FlatTabControl _tabs = null!;
    private FlowLayoutPanel _leftFlow = null!;
    private readonly List<RoundedPanel> _cards = new();

    private AccountInfo? _account;
    private string _token = "";
    private RepoState? _state;
    private string _currentFolder = "";
    private string _lastInspectRoot = "";
    private CancellationTokenSource? _inspectCts;
    private CancellationTokenSource? _operationCts;
    private bool _busy;
    private bool _suppressFolderEvent;
    private bool _suppressRemoteEvent;
    private bool _suppressBranchEvent;
    private bool _suppressMessageEvent;
    private bool _remoteUserEdited;
    private bool _branchUserEdited;
    private bool _autoMessage = true;
    private bool _initializing = true;
    private bool _closing;

    public MainForm(bool demoMode = false, bool persistSettings = true)
    {
        _demoMode = demoMode;
        _persistSettings = persistSettings;
        _uiScale = DetectUiScale();
        _settings = SettingsStore.Load();

        Text = "Git 推送助手";
        Icon = Theme.AppIcon;
        Font = Theme.Font(9F);
        BackColor = Theme.Background;
        var working = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        var maxWidth = Math.Max(920, working.Width - 60);
        var maxHeight = Math.Max(620, working.Height - 60);
        var initialWidth = Math.Min(Math.Max(1080, _settings.WindowWidth), maxWidth);
        var initialHeight = Math.Min(Math.Max(700, _settings.WindowHeight), maxHeight);
        ClientSize = new Size(initialWidth, initialHeight);
        MinimumSize = new Size(Math.Min(640, maxWidth), Math.Min(480, maxHeight));
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;
        AllowDrop = true;
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Background,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72 * _uiScale));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36 * _uiScale));

        var header = BuildHeader();
        header.Dock = DockStyle.Fill;
        var footer = BuildFooter();
        footer.Dock = DockStyle.Fill;
        var content = BuildContent();
        content.Dock = DockStyle.Fill;
        root.Controls.Add(header, 0, 0);
        root.Controls.Add(content, 0, 1);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);

        RestoreWindowGeometry();
        WireEvents();
        LoadSettingsIntoUi();
        _initializing = false;
        _pushButton.Enabled = false;
        _commitButton.Enabled = false;
        ApplyAccountUi();
        UpdateRemoteHint();
        UpdateStats(null);

        var session = AuthStore.Load();
        if (session is not null)
        {
            _account = session.Account;
            _token = session.Token;
            ApplyAccountUi();
        }

        if (demoMode)
        {
            LoadDemoState();
        }

        if (demoMode)
        {
            Shown += (_, _) =>
            {
                UpdateCardWidths();
                SetStatus("就绪");
            };
        }
        else
        {
            Shown += OnShown;
        }
        Shown += (_, _) => UpdateCardWidths();
        FormClosing += OnClosing;
        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;
        KeyDown += OnKeyDown;
    }

    private Control BuildHeader()
    {
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 72,
            BackColor = Theme.Surface,
            Padding = new Padding(20, 0, 20, 0),
        };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };

        var logo = new PictureBox
        {
            Image = Theme.AppIcon.ToBitmap(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(38, 38),
            Location = new Point(20, 17),
            BackColor = Color.Transparent,
        };
        var headerText = new TableLayoutPanel
        {
            Location = new Point(70, 10),
            Width = 520,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        headerText.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        headerText.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        headerText.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _headerTitle = Theme.Label("Git 推送助手", 14.5F, FontStyle.Bold);
        _headerTitle.BackColor = Theme.Surface;
        _headerTitle.Margin = Padding.Empty;
        _headerTitle.Dock = DockStyle.Fill;
        _headerSubtitle = Theme.Label("选择文件夹，一键提交并推送到 GitHub", 8.5F, FontStyle.Regular, Theme.Muted);
        _headerSubtitle.BackColor = Theme.Surface;
        _headerSubtitle.Margin = new Padding(0, 3, 0, 0);
        _headerSubtitle.Dock = DockStyle.Fill;
        headerText.Controls.Add(_headerTitle, 0, 0);
        headerText.Controls.Add(_headerSubtitle, 0, 1);

        _accountPanel = new Panel
        {
            Dock = DockStyle.Right,
            Width = 350,
            BackColor = Theme.Surface,
        };

        _headerAvatar = new AvatarControl
        {
            Location = new Point(0, 15),
            Size = new Size(42, 42),
        };
        _headerName = new Label
        {
            AutoSize = false,
            Width = 172,
            Height = 20,
            Location = new Point(52, 12),
            Font = Theme.Font(9.5F, FontStyle.Bold),
            ForeColor = Theme.Text,
            BackColor = Theme.Surface,
            AutoEllipsis = true,
            Text = "未登录",
        };
        _headerStatus = new Label
        {
            AutoSize = false,
            Width = 190,
            Height = 18,
            Location = new Point(52, 34),
            Font = Theme.Font(8F),
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface,
            AutoEllipsis = true,
            Text = "登录后即可推送",
        };
        _loginButton = Theme.PrimaryButton("登录 GitHub", 112);
        _loginButton.Height = 32;
        _loginButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _loginButton.Location = new Point(_accountPanel.Width - _loginButton.Width, 19);
        _accountPanel.Controls.Add(_headerAvatar);
        _accountPanel.Controls.Add(_headerName);
        _accountPanel.Controls.Add(_headerStatus);
        _accountPanel.Controls.Add(_loginButton);
        _accountPanel.Resize += (_, _) => LayoutHeaderAccount();

        header.Controls.Add(logo);
        header.Controls.Add(headerText);
        header.Controls.Add(_accountPanel);
        return header;
    }

    private Control BuildFooter()
    {
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 36,
            BackColor = Theme.Surface,
        };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };

        _statusBar = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Text = "就绪",
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface,
            Padding = new Padding(18, 0, 0, 0),
            AutoEllipsis = true,
        };

        _versionLabel = new Label
        {
            Dock = DockStyle.Right,
            AutoSize = false,
            Width = 92,
            Text = "v1.0.2",
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = Theme.Faint,
            BackColor = Theme.Surface,
            Padding = new Padding(0, 0, 16, 0),
            Font = Theme.Font(8F),
        };

        var activity = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Padding = new Padding(0, 8, 8, 8),
        };
        _progress = new ProgressBar
        {
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 35,
            Width = 120,
            Height = 4,
            Visible = false,
            Margin = new Padding(0, 7, 10, 0),
        };
        _cancelButton = Theme.SecondaryButton("取消", 66);
        _cancelButton.Height = 26;
        _cancelButton.Font = Theme.Font(8F, FontStyle.Bold);
        _cancelButton.Visible = false;
        _cancelButton.Margin = new Padding(0, 0, 0, 0);
        activity.Controls.Add(_progress);
        activity.Controls.Add(_cancelButton);

        footer.Controls.Add(_statusBar);
        footer.Controls.Add(activity);
        footer.Controls.Add(_versionLabel);
        return footer;
    }

    private Control BuildContent()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Background,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 452 * _uiScale));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _leftFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Theme.Background,
            Padding = new Padding(16, 16, 8, 16),
            Margin = Padding.Empty,
        };
        _leftFlow.Resize += (_, _) => UpdateCardWidths();

        _leftFlow.Controls.Add(BuildAccountCard());
        _leftFlow.Controls.Add(BuildFolderCard());
        _leftFlow.Controls.Add(BuildRemoteCard());
        _leftFlow.Controls.Add(BuildPushCard());

        var left = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Background,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
        };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 58 * _uiScale));
        left.Controls.Add(_leftFlow, 0, 0);
        left.Controls.Add(BuildLeftActionBar(), 0, 1);

        var right = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Background,
            Padding = new Padding(0, 0, 16, 0),
            Margin = Padding.Empty,
        };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 98 * _uiScale));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var overview = BuildOverview();
        overview.Margin = new Padding(0, 16, 0, 0);
        right.Controls.Add(overview, 0, 0);
        right.Controls.Add(BuildTabs(), 0, 1);

        content.Controls.Add(left, 0, 0);
        content.Controls.Add(right, 1, 0);
        return content;
    }

    private Control BuildLeftActionBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Background,
            Padding = new Padding(16, 10, 8, 8),
        };
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSoft);
            e.Graphics.DrawLine(pen, 16, 0, bar.Width - 8, 0);
        };

        var buttons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Background,
            Margin = Padding.Empty,
        };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _pushButton = Theme.PrimaryButton("提交并推送", 240);
        _pushButton.Dock = DockStyle.Fill;
        _pushButton.Height = 38;
        _pushButton.Margin = new Padding(0, 0, 8, 0);
        _pushButton.Enabled = false;
        _toolTip.SetToolTip(_pushButton, "执行 git add -A 并提交，然后推送；.gitignore 中的文件不会被加入。");

        _commitButton = Theme.SecondaryButton("仅提交", 84);
        _commitButton.Dock = DockStyle.Fill;
        _commitButton.Height = 38;
        _commitButton.Margin = Padding.Empty;
        _commitButton.Enabled = false;

        _pushButton.Click += async (_, _) => await StartPushAsync(commitOnly: false);
        _commitButton.Click += async (_, _) => await StartPushAsync(commitOnly: true);

        buttons.Controls.Add(_pushButton, 0, 0);
        buttons.Controls.Add(_commitButton, 1, 0);
        bar.Controls.Add(buttons);
        return bar;
    }

    private RoundedPanel NewCard()
    {
        var card = new RoundedPanel
        {
            AutoSize = false,
            Height = 180,
            BackColor = Theme.Surface,
            FillColor = Theme.Surface,
            BorderColor = Theme.BorderSoft,
            Padding = new Padding(16, 14, 16, 14),
            Margin = new Padding(0, 0, 0, 12),
        };
        _cards.Add(card);
        return card;
    }

    private static TableLayoutPanel NewStack()
    {
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            BackColor = Theme.Surface,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return stack;
    }

    private static void AddRow(TableLayoutPanel stack, Control control, int topMargin = 0, int bottomMargin = 0)
    {
        stack.RowCount++;
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Dock = DockStyle.Top;
        control.Margin = new Padding(0, topMargin, 0, bottomMargin);
        stack.Controls.Add(control, 0, stack.RowCount - 1);
    }

    private RoundedPanel BuildAccountCard()
    {
        var card = NewCard();
        var stack = NewStack();
        AddRow(stack, new StepHeader(1, "GitHub 账号", "登录后即可选择仓库并推送"));
        AddRow(stack, BuildAccountRow(), 12, 0);

        _scopeWarning = Theme.WrapLabel("", 8F, Theme.Amber, 360);
        _scopeWarning.Visible = false;
        _scopeWarning.Margin = new Padding(0, 8, 0, 0);
        AddRow(stack, _scopeWarning);

        AddRow(stack, Theme.WrapLabel(
            "令牌由 Windows DPAPI 加密，仅保存在本机，不会上传。",
            8F, Theme.Faint, 360), 8, 0);

        card.Controls.Add(stack);
        return card;
    }

    private Control BuildAccountRow()
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Height = 48,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.Surface,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _cardAvatar = new AvatarControl { Size = new Size(42, 42), Margin = new Padding(0, 2, 0, 0) };
        _cardAvatar.Anchor = AnchorStyles.Left;

        var textHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
        _cardName = new Label
        {
            AutoSize = false,
            Width = 190,
            Height = 20,
            Location = new Point(0, 2),
            Font = Theme.Font(9.5F, FontStyle.Bold),
            ForeColor = Theme.Text,
            BackColor = Theme.Surface,
            AutoEllipsis = true,
            Text = "未登录",
        };
        _cardStatus = new Label
        {
            AutoSize = false,
            Width = 200,
            Height = 18,
            Location = new Point(0, 24),
            Font = Theme.Font(8F),
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface,
            AutoEllipsis = true,
            Text = "使用 GitHub 账号登录",
        };
        textHost.Controls.Add(_cardName);
        textHost.Controls.Add(_cardStatus);

        _accountAction = Theme.SecondaryButton("登录", 72);
        _accountAction.Height = 30;
        _accountAction.Margin = new Padding(0, 6, 0, 0);
        _accountAction.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        row.Controls.Add(_cardAvatar, 0, 0);
        row.Controls.Add(textHost, 1, 0);
        row.Controls.Add(_accountAction, 2, 0);
        return row;
    }

    private RoundedPanel BuildFolderCard()
    {
        var card = NewCard();
        var stack = NewStack();
        AddRow(stack, new StepHeader(2, "本地文件夹", "选择要提交并推送的文件夹"));

        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Height = 38,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 12, 0, 0),
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _folderBox = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDown,
            Font = Theme.Font(9.5F),
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            AutoCompleteMode = AutoCompleteMode.SuggestAppend,
            AutoCompleteSource = AutoCompleteSource.ListItems,
            IntegralHeight = false,
            DropDownHeight = 260,
            Margin = new Padding(0, 3, 8, 0),
        };
        _toolTip.SetToolTip(_folderBox, "选择要推送的文件夹，也可以直接拖入窗口");
        _browseButton = Theme.SecondaryButton("浏览…", 76);
        _browseButton.Height = 32;
        _browseButton.Margin = new Padding(0, 0, 0, 0);
        row.Controls.Add(_folderBox, 0, 0);
        row.Controls.Add(_browseButton, 1, 0);
        AddRow(stack, row);

        _folderStatus = Theme.WrapLabel("尚未选择文件夹。", 8.5F, Theme.Muted, 360);
        _folderStatus.Margin = new Padding(0, 9, 0, 0);
        AddRow(stack, _folderStatus);

        var links = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 7, 0, 0),
        };
        _refreshLink = Theme.Link("刷新状态", "", 8F);
        _refreshLink.LinkClicked += (_, _) => _ = RefreshInspectAsync();
        _openFolderLink = Theme.Link("打开文件夹", "", 8F);
        _openFolderLink.LinkClicked += (_, _) => OpenCurrentFolder();
        links.Controls.Add(_refreshLink);
        links.Controls.Add(Theme.Label("   ·   ", 8F, FontStyle.Regular, Theme.Faint));
        links.Controls.Add(_openFolderLink);
        AddRow(stack, links);

        var dropHint = Theme.WrapLabel("也可以把文件夹直接拖到窗口中。", 8F, Theme.Faint, 360);
        dropHint.Margin = new Padding(0, 3, 0, 0);
        AddRow(stack, dropHint);

        card.Controls.Add(stack);
        return card;
    }

    private RoundedPanel BuildRemoteCard()
    {
        var card = NewCard();
        var stack = NewStack();
        AddRow(stack, new StepHeader(3, "推送目标", "填写 GitHub 仓库地址，或从账号中选择"));

        _remoteBox = Theme.TextBox();
        _remoteBox.Font = Theme.Font(8.5F);
        _remoteBox.Dock = DockStyle.Top;
        _remoteBox.Margin = new Padding(0, 12, 0, 0);
        _remoteBox.PlaceholderText = "owner/repo 或 https://github.com/owner/repo.git";
        _toolTip.SetToolTip(_remoteBox, "填写 owner/repo 或完整的 GitHub 仓库地址");
        AddRow(stack, _remoteBox);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 8, 0, 0),
        };
        _pickRepoButton = Theme.SecondaryButton("选择仓库", 96);
        _pickRepoButton.Height = 30;
        _pickRepoButton.Font = Theme.Font(8.5F, FontStyle.Bold);
        _pickRepoButton.Margin = new Padding(0, 0, 8, 0);
        _newRepoButton = Theme.SecondaryButton("新建仓库", 88);
        _newRepoButton.Height = 30;
        _newRepoButton.Font = Theme.Font(8.5F, FontStyle.Bold);
        _newRepoButton.Margin = Padding.Empty;
        actions.Controls.Add(_pickRepoButton);
        actions.Controls.Add(_newRepoButton);
        AddRow(stack, actions);

        _remoteHint = Theme.WrapLabel("", 8F, Theme.Muted, 360);
        _remoteHint.Margin = new Padding(0, 7, 0, 0);
        AddRow(stack, _remoteHint);

        card.Controls.Add(stack);
        return card;
    }

    private RoundedPanel BuildPushCard()
    {
        var card = NewCard();
        var stack = NewStack();
        AddRow(stack, new StepHeader(4, "提交并推送", "确认分支和提交说明后执行"));

        var branchRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 12, 0, 0),
            Padding = Padding.Empty,
        };
        var branchLabel = Theme.Label("分支", 9F, FontStyle.Bold);
        branchLabel.Margin = new Padding(0, 8, 8, 0);
        _branchBox = Theme.TextBox();
        _branchBox.Width = 142;
        _branchBox.Margin = new Padding(0, 4, 10, 0);
        var branchHint = Theme.Label("不存在时自动创建", 8F, FontStyle.Regular, Theme.Faint);
        branchHint.Margin = new Padding(0, 9, 0, 0);
        branchRow.Controls.Add(branchLabel);
        branchRow.Controls.Add(_branchBox);
        branchRow.Controls.Add(branchHint);
        AddRow(stack, branchRow);

        var messageLabel = Theme.Label("提交说明", 9F, FontStyle.Bold);
        messageLabel.Margin = new Padding(0, 10, 0, 4);
        AddRow(stack, messageLabel);

        _messageBox = Theme.TextBox(multiline: true);
        _messageBox.Dock = DockStyle.Top;
        _messageBox.Height = 62;
        _messageBox.ScrollBars = ScrollBars.Vertical;
        _messageBox.Margin = new Padding(0, 4, 0, 0);
        AddRow(stack, _messageBox);

        _gitignoreCheck = Theme.CheckBox("新仓库自动生成基础 .gitignore");
        _gitignoreCheck.Checked = true;
        _gitignoreCheck.Margin = new Padding(0, 8, 0, 0);
        AddRow(stack, _gitignoreCheck);

        _forceCheck = Theme.CheckBox("强制推送（--force-with-lease）");
        _forceCheck.Margin = new Padding(0, 4, 0, 0);
        AddRow(stack, _forceCheck);

        _forceWarning = Theme.WrapLabel(
            "强制推送可能覆盖远程分支上的提交，只有在确认不会影响他人时才使用。",
            8F, Theme.Red, 360);
        _forceWarning.Visible = false;
        _forceWarning.Margin = new Padding(0, 4, 0, 0);
        AddRow(stack, _forceWarning);

        _openRepoCheck = Theme.CheckBox("推送成功后询问是否打开仓库");
        _openRepoCheck.Checked = true;
        _openRepoCheck.Margin = new Padding(0, 6, 0, 0);
        AddRow(stack, _openRepoCheck);

        card.Controls.Add(stack);
        return card;
    }

    private RoundedPanel BuildOverview()
    {
        var panel = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            FillColor = Theme.Surface,
            BorderColor = Theme.BorderSoft,
            Padding = new Padding(16, 12, 16, 12),
        };
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = Theme.Surface,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _statChanges = new StatView("变更文件", "0") { Dock = DockStyle.Fill, Margin = new Padding(2, 4, 4, 0) };
        _statAhead = new StatView("待推送提交", "0") { Dock = DockStyle.Fill, Margin = new Padding(12, 4, 4, 0) };
        _statBranch = new StatView("当前分支", "无") { Dock = DockStyle.Fill, Margin = new Padding(12, 4, 2, 0) };

        var sep1 = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BorderSoft, Margin = new Padding(0, 12, 0, 12) };
        var sep2 = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BorderSoft, Margin = new Padding(0, 12, 0, 12) };

        table.Controls.Add(_statChanges, 0, 0);
        table.Controls.Add(sep1, 1, 0);
        table.Controls.Add(_statAhead, 2, 0);
        table.Controls.Add(sep2, 3, 0);
        table.Controls.Add(_statBranch, 4, 0);
        panel.Controls.Add(table);
        return panel;
    }

    private Control BuildTabs()
    {
        _tabs = new FlatTabControl
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 12, 0, 16),
            Padding = new Point(14, 6),
        };

        var logPage = new TabPage("推送日志")
        {
            BackColor = Theme.Surface,
            Padding = new Padding(12),
        };
        logPage.Controls.Add(BuildLogTab());

        var changesPage = new TabPage("变更文件")
        {
            BackColor = Theme.Surface,
            Padding = new Padding(12),
        };
        changesPage.Controls.Add(BuildChangesTab());

        var helpPage = new TabPage("使用说明")
        {
            BackColor = Theme.Surface,
            Padding = new Padding(12),
        };
        helpPage.Controls.Add(BuildHelpTab());

        _tabs.TabPages.Add(logPage);
        _tabs.TabPages.Add(changesPage);
        _tabs.TabPages.Add(helpPage);
        _tabs.ItemSize = new Size((int)Math.Round(112 * _uiScale), (int)Math.Round(36 * _uiScale));
        return _tabs;
    }

    private Control BuildLogTab()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Surface,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var toolbar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Theme.Surface,
            Padding = Padding.Empty,
        };
        var clear = Theme.SecondaryButton("清空", 58);
        clear.Height = 28;
        clear.Font = Theme.Font(8F, FontStyle.Bold);
        clear.Margin = new Padding(0, 0, 6, 0);
        clear.Click += (_, _) => _log.Clear();
        var copy = Theme.SecondaryButton("复制", 58);
        copy.Height = 28;
        copy.Font = Theme.Font(8F, FontStyle.Bold);
        copy.Margin = new Padding(0, 0, 6, 0);
        copy.Click += (_, _) => CopyLog();
        var open = Theme.SecondaryButton("打开文件夹", 92);
        open.Height = 28;
        open.Font = Theme.Font(8F, FontStyle.Bold);
        open.Margin = Padding.Empty;
        open.Click += (_, _) => OpenCurrentFolder();
        buttons.Controls.Add(clear);
        buttons.Controls.Add(copy);
        buttons.Controls.Add(open);

        _autoScroll = Theme.CheckBox("自动滚动");
        _autoScroll.Checked = true;
        _autoScroll.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _autoScroll.Location = new Point(520, 4);
        toolbar.Controls.Add(buttons);
        toolbar.Controls.Add(_autoScroll);
        toolbar.Resize += (_, _) => _autoScroll.Left = toolbar.Width - _autoScroll.Width - 6;

        var logShell = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            FillColor = Theme.LogBackground,
            BackColor = Theme.LogBackground,
            BorderColor = Color.FromArgb(48, 54, 61),
            Padding = new Padding(10),
            Margin = new Padding(0, 4, 0, 0),
        };
        _log = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.LogBackground,
            ForeColor = Theme.LogText,
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            DetectUrls = false,
            WordWrap = false,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            Font = Theme.MonoFont(9.2F),
            HideSelection = false,
            Margin = Padding.Empty,
        };
        logShell.Controls.Add(_log);

        layout.Controls.Add(toolbar, 0, 0);
        layout.Controls.Add(logShell, 0, 1);
        return layout;
    }

    private Control BuildChangesTab()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Surface,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 0, 0, 4),
        };
        _changeList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            BorderStyle = BorderStyle.FixedSingle,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Font = Theme.Font(8.8F),
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            ShowItemToolTips = true,
            UseCompatibleStateImageBehavior = false,
        };
        _changeList.Columns.Add("状态", 68);
        _changeList.Columns.Add("文件", 360);
        _changeList.Columns.Add("大小", 80);
        _changeList.Resize += (_, _) => ResizeChangeColumns();
        _changeList.DoubleClick += (_, _) => OpenSelectedChange();

        _changeEmpty = new Label
        {
            Text = "尚未检测到 Git 仓库。",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface,
        };
        host.Controls.Add(_changeList);
        host.Controls.Add(_changeEmpty);
        _changeEmpty.BringToFront();

        _changeSummary = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.Muted,
            BackColor = Theme.Surface,
            AutoEllipsis = true,
        };

        layout.Controls.Add(host, 0, 0);
        layout.Controls.Add(_changeSummary, 0, 1);
        return layout;
    }

    private Control BuildHelpTab()
    {
        var help = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Theme.Surface,
            Padding = new Padding(18, 12, 18, 18),
        };

        AddHelpHeading(help, "三步完成推送");
        AddHelpBody(help, "1. 点击“登录 GitHub”，用访问令牌或浏览器授权登录。");
        AddHelpBody(help, "2. 选择一个本地文件夹；如果还不是 Git 仓库，程序会询问是否初始化。");
        AddHelpBody(help, "3. 填写或选择目标仓库，确认分支和提交说明，点击“提交并推送”。");
        AddHelpLink(help, "创建经典访问令牌（勾选 repo）", "https://github.com/settings/tokens/new?scopes=repo&description=Git%20%E6%8E%A8%E9%80%81%E5%8A%A9%E6%89%8B");
        AddHelpLink(help, "创建细粒度访问令牌", "https://github.com/settings/personal-access-tokens/new");

        AddHelpHeading(help, "令牌需要什么权限");
        AddHelpBody(help, "细粒度令牌：目标仓库的 Contents 设为 Read and write，Metadata 设为 Read。");
        AddHelpBody(help, "经典令牌：勾选 repo。若组织启用了 SAML SSO，还需要为令牌授权该组织。");
        AddHelpBody(help, "仅推送公开仓库时，也可以使用只读权限的令牌，但本工具默认按读写推送设计。");

        AddHelpHeading(help, "安全说明");
        AddHelpBody(help, "令牌使用 Windows DPAPI 加密，绑定当前 Windows 用户和本机，不会以明文写入配置文件。");
        AddHelpBody(help, "推送时令牌只通过环境变量传给 git，不会写进 remote URL、日志或仓库配置。");
        AddHelpBody(help, "本工具只接受 github.com 的 HTTPS 地址，避免令牌被发送到其他主机。");

        AddHelpHeading(help, "常见问题");
        AddHelpBody(help, "认证失败：重新登录，确认令牌未过期且具有 Contents 写权限。");
        AddHelpBody(help, "推送被拒绝（non-fast-forward）：远程有新提交，先拉取合并；确认安全后再使用强制推送。");
        AddHelpBody(help, "文件超过 100 MB：GitHub 会拒绝推送，请移出仓库或改用 Git LFS。");
        AddHelpBody(help, "分支受保护：不能直接推送，请新建分支并通过 Pull Request 合并。");
        AddHelpBody(help, "组织仓库 403：可能需要在 GitHub 设置中为令牌启用 SAML SSO。");

        AddHelpHeading(help, "关于");
        AddHelpBody(help, "Git 推送助手 v1.0.2 · 使用 Windows 原生 WinForms 界面，不依赖第三方 UI 框架。");
        AddHelpBody(help, "本程序只调用本机 git 命令和 GitHub REST API，不上传文件夹内容到其他位置。");

        return help;
    }

    private static void AddHelpHeading(FlowLayoutPanel panel, string text)
    {
        var label = Theme.Label(text, 11F, FontStyle.Bold);
        label.Margin = new Padding(0, 14, 0, 4);
        panel.Controls.Add(label);
    }

    private static void AddHelpBody(FlowLayoutPanel panel, string text)
    {
        var label = Theme.WrapLabel(text, 9F, Theme.Muted, 720);
        label.Margin = new Padding(0, 2, 0, 2);
        panel.Controls.Add(label);
    }

    private static void AddHelpLink(FlowLayoutPanel panel, string text, string url)
    {
        var link = Theme.Link(text, url, 9F);
        link.Margin = new Padding(0, 3, 0, 3);
        panel.Controls.Add(link);
    }

    private void WireEvents()
    {
        _browseButton.Click += (_, _) => BrowseFolder();
        _folderBox.SelectedIndexChanged += (_, _) =>
        {
            if (!_suppressFolderEvent && _folderBox.SelectedIndex >= 0)
            {
                var selected = _folderBox.SelectedItem?.ToString() ?? "";
                if (selected.Length > 0)
                {
                    ApplyFolder(selected, keepRemote: false);
                }
            }
        };
        _folderBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                ApplyFolder(_folderBox.Text, keepRemote: false);
            }
        };
        _folderBox.Leave += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_folderBox.Text) &&
                !string.Equals(_folderBox.Text.Trim(), _currentFolder, StringComparison.OrdinalIgnoreCase))
            {
                ApplyFolder(_folderBox.Text, keepRemote: false);
            }
        };

        _remoteBox.TextChanged += (_, _) =>
        {
            if (!_suppressRemoteEvent)
            {
                _remoteUserEdited = true;
                UpdateRemoteHint();
            }
        };
        _remoteBox.Leave += (_, _) =>
        {
            if (RemoteInfo.TryParse(_remoteBox.Text, out var info, out _))
            {
                SetRemoteText(info.Url, markEdited: true);
            }
            SaveSettings();
        };
        _branchBox.TextChanged += (_, _) =>
        {
            if (!_suppressBranchEvent)
            {
                _branchUserEdited = true;
            }
        };
        _messageBox.TextChanged += (_, _) =>
        {
            if (!_suppressMessageEvent)
            {
                _autoMessage = false;
            }
        };
        _forceCheck.CheckedChanged += (_, _) =>
        {
            _forceWarning.Visible = _forceCheck.Checked;
            UpdateCardWidths();
        };
        _cancelButton.Click += (_, _) =>
        {
            _operationCts?.Cancel();
            SetStatus("正在取消…");
            _cancelButton.Enabled = false;
        };
        _pickRepoButton.Click += (_, _) => PickRepository();
        _newRepoButton.Click += (_, _) => CreateRepository();
        _loginButton.Click += (_, _) => LoginOrLogout();
        _accountAction.Click += (_, _) => LoginOrLogout();
        _openRepoCheck.CheckedChanged += (_, _) => SaveSettings();
        _gitignoreCheck.CheckedChanged += (_, _) => SaveSettings();
        _forceCheck.CheckedChanged += (_, _) => SaveSettings();
    }

    private void LoadSettingsIntoUi()
    {
        _suppressRemoteEvent = true;
        _remoteBox.Text = _settings.RemoteUrl;
        _suppressRemoteEvent = false;
        _remoteUserEdited = false;

        _suppressBranchEvent = true;
        _branchBox.Text = string.IsNullOrWhiteSpace(_settings.Branch) ? "main" : _settings.Branch;
        _suppressBranchEvent = false;
        _branchUserEdited = false;

        _gitignoreCheck.Checked = _settings.CreateGitIgnore;
        _forceCheck.Checked = _settings.ForcePush;
        _forceWarning.Visible = _settings.ForcePush;
        _openRepoCheck.Checked = _settings.OpenRepoAfterPush;

        _folderBox.Items.Clear();
        foreach (var folder in _settings.RecentFolders.Where(Directory.Exists))
        {
            _folderBox.Items.Add(folder);
        }
        if (!string.IsNullOrWhiteSpace(_settings.LastFolder))
        {
            _folderBox.Text = _settings.LastFolder;
        }
    }

    private async void OnShown(object? sender, EventArgs e)
    {
        // AutoScaleMode.Dpi can enlarge the window past small/high-DPI work areas.
        // Clamp once the real (scaled) size is known, then let the left column scroll.
        var area = Screen.FromControl(this).WorkingArea;
        if (Width > area.Width - 20 || Height > area.Height - 20)
        {
            Width = Math.Min(Width, area.Width - 20);
            Height = Math.Min(Height, area.Height - 20);
        }

        // AutoScaleMode.Dpi scales fonts but not manually positioned labels.
        // Reflow them from their actual post-scale font metrics.
        foreach (var header in Descendants<StepHeader>(this))
        {
            header.Reflow();
        }
        foreach (var stat in Descendants<StatView>(this))
        {
            stat.Reflow();
        }
        LayoutHeaderAccount();
        UpdateCardWidths();

        if (_account is not null)
        {
            AppendLog("已加载保存的 GitHub 登录，正在验证…", LogKind.Info);
            _ = ValidateSavedLoginAsync();
        }
        else
        {
            AppendLog("欢迎使用 Git 推送助手。请先登录 GitHub，再选择要推送的文件夹。", LogKind.Info);
        }

        if (!string.IsNullOrWhiteSpace(_settings.LastFolder) && Directory.Exists(_settings.LastFolder))
        {
            await ApplyFolderAsync(_settings.LastFolder, keepRemote: true);
        }
        else
        {
            SetStatus("请选择一个本地文件夹。");
        }
    }

    private async Task ApplyFolderAsync(string folder, bool keepRemote)
    {
        string full;
        try
        {
            full = Path.GetFullPath(folder.Trim().Trim('"'));
        }
        catch
        {
            SetStatus("文件夹路径不正确。");
            return;
        }

        if (!Directory.Exists(full))
        {
            SetStatus("文件夹不存在：" + full);
            return;
        }

        var sameFolder = string.Equals(full, _currentFolder, StringComparison.OrdinalIgnoreCase);
        _currentFolder = full;
        _state = null;
        _remoteUserEdited = false;
        _branchUserEdited = false;

        _suppressFolderEvent = true;
        if (!_folderBox.Items.Cast<object>().Any(i => string.Equals(i.ToString(), full, StringComparison.OrdinalIgnoreCase)))
        {
            _folderBox.Items.Insert(0, full);
        }
        _folderBox.SelectedIndex = -1;
        _folderBox.Text = full;
        _toolTip.SetToolTip(_folderBox, full);
        _suppressFolderEvent = false;

        if (!sameFolder)
        {
            if (!keepRemote)
            {
                SetRemoteText("", markEdited: false);
            }
            SetBranchText("main");
            SetDefaultMessage(full);
        }

        SettingsStore.AddRecentFolder(_settings, full);
        _settings.LastFolder = full;
        SaveSettings();

        _pushButton.Enabled = false;
        _commitButton.Enabled = false;
        _folderStatus.Text = "正在检测 Git 状态…";
        _folderStatus.ForeColor = Theme.Muted;
        _changeEmpty.Text = "正在读取文件夹状态…";
        _changeEmpty.Visible = true;
        UpdateStats(null);
        await RefreshInspectAsync();
    }

    private void ApplyFolder(string folder, bool keepRemote)
    {
        _ = ApplyFolderAsync(folder, keepRemote);
    }

    private void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择要提交并推送到 GitHub 的文件夹",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = Directory.Exists(_currentFolder) ? _currentFolder : "",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            ApplyFolder(dialog.SelectedPath, keepRemote: false);
        }
    }

    private async Task RefreshInspectAsync()
    {
        var folder = _currentFolder;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return;
        }

        _inspectCts?.Cancel();
        var cts = new CancellationTokenSource();
        _inspectCts = cts;
        try
        {
            var state = await GitService.InspectAsync(folder, cts.Token);
            if (cts.IsCancellationRequested || _closing || IsDisposed)
            {
                return;
            }

            _state = state;
            UpdateStateUi();
        }
        catch (OperationCanceledException)
        {
            // A newer inspection replaced this one.
        }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested || IsDisposed)
            {
                return;
            }
            _state = null;
            _folderStatus.Text = "检测失败：" + ex.Message;
            _folderStatus.ForeColor = Theme.Red;
            AppendLog("检测失败：" + ex.Message, LogKind.Error);
        }
        finally
        {
            if (ReferenceEquals(_inspectCts, cts))
            {
                _inspectCts = null;
            }
            cts.Dispose();
        }
    }

    private void UpdateStateUi()
    {
        var state = _state;
        if (state is null)
        {
            UpdateStats(null);
            return;
        }

        if (!state.IsRepo)
        {
            _folderStatus.Text = "未检测到 Git 仓库。点击推送时会询问是否自动初始化。";
            _folderStatus.ForeColor = Theme.Amber;
            _changeEmpty.Text = "这个文件夹还不是 Git 仓库。";
            _changeList.Items.Clear();
            _changeEmpty.Visible = true;
            _changeSummary.Text = "尚未初始化 Git，推送时会在本地初始化仓库。";
            _pushButton.Enabled = !_busy;
            _commitButton.Enabled = !_busy;
            if (!_branchUserEdited)
            {
                SetBranchText("main");
            }
            UpdateStats(state);
            UpdateRemoteHint();
            if (IsHandleCreated)
            {
                UpdateCardWidths();
            }
            return;
        }

        var rootMismatch = !string.Equals(state.Root, state.SelectedFolder, StringComparison.OrdinalIgnoreCase);
        var branch = string.IsNullOrWhiteSpace(state.Branch) ? "main" : state.Branch;
        _folderStatus.Text = "Git 仓库 · " + branch + " · " +
                             (state.HasCommits ? $"{state.ChangeCount} 项变更" : "尚无提交") +
                             (rootMismatch ? " · 使用上级仓库根目录" : "");
        _folderStatus.ForeColor = Theme.Muted;

        if (!_branchUserEdited)
        {
            SetBranchText(branch);
        }

        if (!_remoteUserEdited && !string.IsNullOrWhiteSpace(state.Remote))
        {
            if (RemoteInfo.TryParse(state.Remote, out var info, out _))
            {
                SetRemoteText(info.Url, markEdited: false);
            }
            else
            {
                SetRemoteText(state.Remote, markEdited: false);
            }
        }

        if (_autoMessage || string.IsNullOrWhiteSpace(_messageBox.Text))
        {
            SetDefaultMessage(state.SelectedFolder);
        }

        if (rootMismatch)
        {
            AppendLog("所选文件夹位于 Git 仓库内，将使用仓库根目录：" + state.Root, LogKind.Warning);
        }

        _lastInspectRoot = state.Root;
        UpdateChanges(state);
        UpdateStats(state);
        _pushButton.Enabled = !_busy;
        _commitButton.Enabled = !_busy;
        UpdateRemoteHint();
        if (IsHandleCreated)
        {
            UpdateCardWidths();
        }
    }

    private void UpdateChanges(RepoState state)
    {
        _changeList.BeginUpdate();
        _changeList.Items.Clear();
        foreach (var change in state.Changes)
        {
            var item = new ListViewItem(change.StatusText)
            {
                Tag = change,
                ForeColor = ChangeColor(change),
            };
            item.SubItems.Add(change.DisplayPath);
            item.SubItems.Add(change.IsDeleted ? "—" : Formatting.Bytes(change.Size));
            item.ToolTipText = Path.Combine(state.Root, change.Path);
            _changeList.Items.Add(item);
        }
        _changeList.EndUpdate();

        _changeEmpty.Text = state.Changes.Count == 0
            ? "工作区没有未提交的变更。"
            : "";
        _changeEmpty.Visible = state.Changes.Count == 0;
        _changeEmpty.BringToFront();
        _changeSummary.Text = state.Changes.Count == 0
            ? "共 0 项变更"
            : $"共 {state.ChangeCount:N0} 项变更 · 合计 {Formatting.Bytes(state.TotalChangeBytes)}" +
              (state.ScanTruncated ? " · 变更过多，仅显示前 5000 项" : "");
        ResizeChangeColumns();
    }

    private static Color ChangeColor(GitChange change)
    {
        if (change.StatusText == "删除")
        {
            return Theme.Red;
        }
        if (change.StatusText == "新增")
        {
            return Theme.Accent;
        }
        if (change.StatusText == "未跟踪")
        {
            return Theme.Muted;
        }
        if (change.StatusText == "冲突")
        {
            return Theme.Red;
        }
        return Theme.Text;
    }

    private void UpdateStats(RepoState? state)
    {
        if (state is null || !state.IsRepo)
        {
            _statChanges.Value = "0";
            _statChanges.ValueColor = Theme.Muted;
            _statAhead.Value = "0";
            _statAhead.ValueColor = Theme.Muted;
            _statBranch.Value = "无";
            _statBranch.ValueColor = Theme.Muted;
            return;
        }

        _statChanges.Value = state.ChangeCount.ToString("N0");
        _statChanges.ValueColor = state.ChangeCount > 0 ? Theme.Amber : Theme.Text;

        if (!state.HasCommits)
        {
            _statAhead.Value = "0";
        }
        else if (!state.HasUpstream)
        {
            _statAhead.Value = "未关联";
        }
        else
        {
            _statAhead.Value = state.Ahead.ToString("N0");
        }
        _statAhead.ValueColor = state.HasUpstream && state.Ahead > 0 ? Theme.Accent : Theme.Text;
        _statBranch.Value = string.IsNullOrWhiteSpace(state.Branch) ? "main" : state.Branch;
        _statBranch.ValueColor = Theme.Text;
    }

    private void UpdateRemoteHint()
    {
        var text = _remoteBox.Text.Trim();
        _toolTip.SetToolTip(_remoteBox, text.Length == 0 ? "填写 owner/repo 或完整的 GitHub 仓库地址" : text);
        if (text.Length == 0)
        {
            _remoteHint.Text = "登录后可点击“选择…”从账号中挑选仓库。";
            _remoteHint.ForeColor = Theme.Muted;
            return;
        }

        if (RemoteInfo.TryParse(text, out var info, out var error))
        {
            _remoteHint.Text = "将推送到 github.com/" + info.FullName;
            _remoteHint.ForeColor = Theme.Accent;
        }
        else
        {
            _remoteHint.Text = error;
            _remoteHint.ForeColor = Theme.Red;
        }

        if (IsHandleCreated)
        {
            UpdateCardWidths();
        }
    }

    private void SetRemoteText(string value, bool markEdited)
    {
        _suppressRemoteEvent = true;
        _remoteBox.Text = value ?? "";
        _suppressRemoteEvent = false;
        _remoteUserEdited = markEdited;
        UpdateRemoteHint();
    }

    private void SetBranchText(string value)
    {
        _suppressBranchEvent = true;
        _branchBox.Text = value ?? "";
        _suppressBranchEvent = false;
    }

    private void SetDefaultMessage(string folder)
    {
        var name = new DirectoryInfo(folder).Name;
        var message = $"更新 {name}（{DateTime.Now:yyyy-MM-dd HH:mm}）";
        _suppressMessageEvent = true;
        _messageBox.Text = message;
        _suppressMessageEvent = false;
        _autoMessage = true;
    }

    private static float DetectUiScale()
    {
        try
        {
            using var graphics = Graphics.FromHwnd(IntPtr.Zero);
            return Math.Max(1F, graphics.DpiX / 96F);
        }
        catch
        {
            return 1F;
        }
    }

    private static IEnumerable<T> Descendants<T>(Control root) where T : Control
    {
        foreach (Control child in root.Controls)
        {
            if (child is T match)
            {
                yield return match;
            }
            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private void UpdateCardWidths()
    {
        if (IsDisposed || _leftFlow.IsDisposed || _leftFlow.ClientSize.Width <= 0)
        {
            return;
        }

        var target = Math.Max(320, _leftFlow.ClientSize.Width - _leftFlow.Padding.Horizontal -
                                   SystemInformation.VerticalScrollBarWidth - 4);
        var totalHeight = _leftFlow.Padding.Vertical;
        foreach (var card in _cards)
        {
            if (card.Width != target)
            {
                card.Width = target;
            }

            if (card.Controls.Count == 0)
            {
                continue;
            }

            card.Controls[0].PerformLayout();
            var preferred = card.Controls[0].GetPreferredSize(new Size(target - card.Padding.Horizontal, 0));
            var height = Math.Max(80, preferred.Height + card.Padding.Vertical + 2);
            if (card.Height != height)
            {
                card.Height = height;
            }
            totalHeight += height + card.Margin.Vertical;
        }

        var needsScroll = totalHeight > _leftFlow.ClientSize.Height;
        if (_leftFlow.AutoScroll != needsScroll)
        {
            _leftFlow.AutoScroll = needsScroll;
        }

        var scrollSize = needsScroll ? new Size(0, totalHeight) : Size.Empty;
        if (_leftFlow.AutoScrollMinSize != scrollSize)
        {
            _leftFlow.AutoScrollMinSize = scrollSize;
        }
        if (!needsScroll && _leftFlow.AutoScrollPosition.Y != 0)
        {
            _leftFlow.AutoScrollPosition = new Point(0, 0);
        }
    }

    private void ResizeChangeColumns()
    {
        if (_changeList.Columns.Count < 3)
        {
            return;
        }
        var width = Math.Max(320, _changeList.ClientSize.Width - 4);
        _changeList.Columns[0].Width = 68;
        _changeList.Columns[1].Width = Math.Max(160, width - 68 - 80 - 4);
        _changeList.Columns[2].Width = 80;
    }

    private void OpenCurrentFolder()
    {
        if (Directory.Exists(_currentFolder))
        {
            TryStart("explorer.exe", "\"" + _currentFolder + "\"");
        }
    }

    private void OpenSelectedChange()
    {
        if (_changeList.SelectedItems.Count != 1 ||
            _changeList.SelectedItems[0].Tag is not GitChange change ||
            _state is null)
        {
            return;
        }

        var path = Path.Combine(_state.Root, change.Path);
        if (File.Exists(path))
        {
            TryStart("explorer.exe", "/select,\"" + path + "\"");
        }
        else
        {
            OpenCurrentFolder();
        }
    }

    private static void TryStart(string file, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true });
        }
        catch
        {
            // Explorer can fail if the folder was removed; no need to interrupt the app.
        }
    }

    private void LoginOrLogout()
    {
        if (_account is null)
        {
            ShowLoginDialog();
        }
        else
        {
            Logout();
        }
    }

    private bool ShowLoginDialog()
    {
        using var dialog = new LoginForm(_github, _settings.OAuthClientId);
        var result = dialog.ShowDialog(this);
        var enteredClientId = string.IsNullOrWhiteSpace(dialog.OAuthClientId)
            ? dialog.EnteredClientId
            : dialog.OAuthClientId;
        if (!string.IsNullOrWhiteSpace(enteredClientId))
        {
            _settings.OAuthClientId = enteredClientId;
            SaveSettings();
        }

        if (result != DialogResult.OK || dialog.Account is null)
        {
            return false;
        }

        _account = dialog.Account;
        _token = dialog.Token;
        SaveSettings();
        ApplyAccountUi();

        var saved = AuthStore.Save(_account, _token);
        AppendLog($"已登录 GitHub：@{_account.Login}", LogKind.Success);
        if (!saved)
        {
            AppendLog("警告：登录成功，但令牌无法写入本机安全存储；本次关闭程序后需要重新登录。", LogKind.Warning);
        }
        SetStatus("已登录 GitHub：@" + _account.Login);
        return true;
    }

    private async Task<bool> EnsureLoginAsync()
    {
        if (_account is not null && !string.IsNullOrWhiteSpace(_token))
        {
            return true;
        }
        if (!ShowLoginDialog())
        {
            return false;
        }
        await Task.CompletedTask;
        return true;
    }

    private async Task ValidateSavedLoginAsync()
    {
        if (_account is null || string.IsNullOrWhiteSpace(_token))
        {
            return;
        }

        _headerStatus.Text = "@" + _account.Login + " · 正在验证…";
        _cardStatus.Text = "@" + _account.Login + " · 正在验证…";
        try
        {
            var fresh = await _github.GetUserAsync(_token, CancellationToken.None);
            if (IsDisposed)
            {
                return;
            }
            _account = fresh;
            ApplyAccountUi();
            AuthStore.Save(_account, _token);
            AppendLog($"登录状态有效：@{_account.Login}", LogKind.Success);
        }
        catch (GitHubException ex) when (ex.StatusCode == 401)
        {
            ClearLogin(clearStore: true);
            AppendLog("保存的 GitHub 登录已失效，请重新登录。", LogKind.Warning);
            SetStatus("GitHub 登录已失效，请重新登录。");
        }
        catch (GitHubException ex)
        {
            if (IsDisposed)
            {
                return;
            }
            _headerStatus.Text = "@" + _account.Login + " · 离线缓存";
            _cardStatus.Text = "@" + _account.Login + " · 离线缓存";
            AppendLog("暂时无法验证登录状态：" + ex.Message, LogKind.Warning);
        }
        catch (Exception ex)
        {
            AppendLog("验证登录状态时出错：" + ex.Message, LogKind.Warning);
        }
    }

    private void ApplyAccountUi()
    {
        if (_account is null)
        {
            _headerAvatar.Text = "?";
            _headerAvatar.Active = false;
            _headerName.Text = "未登录";
            _headerStatus.Text = "登录后即可推送";
            _loginButton.Text = "登录 GitHub";
            FitButtonWidth(_loginButton, 112);
            _loginButton.FillColor = Theme.Accent;
            _loginButton.HoverColor = Theme.AccentHover;
            _loginButton.PressedColor = Theme.AccentPressed;
            _loginButton.TextColor = Color.White;
            _loginButton.BorderColor = Color.Transparent;

            _cardAvatar.Text = "?";
            _cardAvatar.Active = false;
            _cardName.Text = "未登录";
            _cardStatus.Text = "使用 GitHub 账号登录";
            _accountAction.Text = "登录";
            _accountAction.FillColor = Theme.Accent;
            _accountAction.HoverColor = Theme.AccentHover;
            _accountAction.PressedColor = Theme.AccentPressed;
            _accountAction.TextColor = Color.White;
            _accountAction.BorderColor = Color.Transparent;
            FitButtonWidth(_accountAction, 72);

            _scopeWarning.Visible = false;
            _newRepoButton.Enabled = true;
        }
        else
        {
            _headerAvatar.Text = _account.Initial;
            _headerAvatar.Active = true;
            _headerName.Text = _account.DisplayName;
            _headerStatus.Text = "@" + _account.Login + " · 已连接";
            _loginButton.Text = "退出";
            FitButtonWidth(_loginButton, 72);
            _loginButton.FillColor = Theme.Surface;
            _loginButton.HoverColor = Color.FromArgb(243, 244, 246);
            _loginButton.PressedColor = Color.FromArgb(235, 238, 242);
            _loginButton.TextColor = Theme.Text;
            _loginButton.BorderColor = Theme.Border;

            _cardAvatar.Text = _account.Initial;
            _cardAvatar.Active = true;
            _cardName.Text = _account.DisplayName;
            _cardStatus.Text = "@" + _account.Login + " · 已连接";
            _accountAction.Text = "退出";
            _accountAction.FillColor = Theme.Surface;
            _accountAction.HoverColor = Color.FromArgb(243, 244, 246);
            _accountAction.PressedColor = Color.FromArgb(235, 238, 242);
            _accountAction.TextColor = Theme.Text;
            _accountAction.BorderColor = Theme.Border;
            FitButtonWidth(_accountAction, 72);

            _scopeWarning.Visible = _account.HasRepoScope == false;
            if (_account.HasRepoScope == false)
            {
                _scopeWarning.Text = "当前令牌没有 repo 权限，只能访问公开仓库；私有仓库推送会失败。";
            }
            _newRepoButton.Enabled = true;
        }

        LayoutHeaderAccount();
        if (IsHandleCreated)
        {
            UpdateCardWidths();
        }
    }

    private void LayoutHeaderAccount()
    {
        if (_accountPanel is null || _loginButton is null)
        {
            return;
        }

        _loginButton.Left = Math.Max(52, _accountPanel.ClientSize.Width - _loginButton.Width - 2);
        var textWidth = Math.Max(90, _loginButton.Left - 60);
        _headerName.Width = textWidth;
        _headerStatus.Width = textWidth;
        _accountPanel.Invalidate(true);
    }

    private void Logout()
    {
        if (MessageBox.Show(this, "确定退出 GitHub 登录吗？本机保存的令牌会被删除。", "退出登录",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }
        ClearLogin(clearStore: true);
        AppendLog("已退出 GitHub 登录。", LogKind.Info);
        SetStatus("已退出登录。");
    }

    private void ClearLogin(bool clearStore)
    {
        _account = null;
        _token = "";
        if (clearStore)
        {
            AuthStore.Clear();
        }
        ApplyAccountUi();
    }

    private void PickRepository()
    {
        if (_account is null && !ShowLoginDialog())
        {
            return;
        }
        if (_account is null)
        {
            return;
        }

        using var dialog = new RepoPickerForm(_github, _token);
        if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedUrl))
        {
            SetRemoteText(dialog.SelectedUrl, markEdited: true);
            SaveSettings();
            SetStatus("已选择目标仓库。");
            AppendLog("目标仓库：" + (_remoteHint.Text), LogKind.Info);
        }
    }

    private void CreateRepository()
    {
        if (_account is null && !ShowLoginDialog())
        {
            return;
        }
        if (_account is null)
        {
            return;
        }

        using var dialog = new CreateRepoForm(_github, _token);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.CreatedRepository is not null)
        {
            var repo = dialog.CreatedRepository;
            SetRemoteText(repo.CloneUrl, markEdited: true);
            if (!string.IsNullOrWhiteSpace(repo.DefaultBranch))
            {
                SetBranchText(repo.DefaultBranch);
                _branchUserEdited = false;
            }
            SaveSettings();
            AppendLog($"已创建仓库：{repo.FullName}", LogKind.Success);
            SetStatus("仓库已创建，可以开始推送。");
        }
    }

    private async Task StartPushAsync(bool commitOnly)
    {
        if (_busy)
        {
            return;
        }

        var folder = (_folderBox.Text ?? "").Trim().Trim('"');
        if (!Directory.Exists(folder))
        {
            MessageBox.Show(this, "请先选择一个存在的本地文件夹。", "Git 推送助手",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _currentFolder = Path.GetFullPath(folder);

        if (!await GitService.IsGitAvailableAsync(CancellationToken.None))
        {
            MessageBox.Show(this,
                "未找到 Git。请先安装 Git for Windows，并确认 git.exe 已加入 PATH。",
                "缺少 Git", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        RemoteInfo? remote = null;
        if (!commitOnly)
        {
            if (!RemoteInfo.TryParse(_remoteBox.Text, out remote, out var remoteError))
            {
                MessageBox.Show(this, remoteError, "仓库地址不正确",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _remoteBox.Focus();
                return;
            }

            if (!await EnsureLoginAsync())
            {
                return;
            }
        }

        var branch = _branchBox.Text.Trim();
        if (branch.Length == 0)
        {
            MessageBox.Show(this, "请填写要推送的分支名，例如 main。", "分支不能为空",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _branchBox.Focus();
            return;
        }

        try
        {
            await GitService.ValidateBranchNameAsync(branch, CancellationToken.None);
        }
        catch (GitException ex)
        {
            MessageBox.Show(this, ex.Message, "分支名不正确", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _branchBox.Focus();
            return;
        }

        if (_state is null || !string.Equals(_state.SelectedFolder, _currentFolder, StringComparison.OrdinalIgnoreCase))
        {
            await RefreshInspectAsync();
        }

        var isRepo = _state?.IsRepo == true;
        var root = isRepo ? _state!.Root : _currentFolder;
        if (!isRepo)
        {
            var answer = MessageBox.Show(this,
                "这个文件夹还不是 Git 仓库。\r\n\r\n是否立即初始化，并继续" + (commitOnly ? "提交" : "提交并推送") + "？",
                "初始化 Git 仓库", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
            {
                return;
            }
        }

        if (!commitOnly && isRepo && !string.IsNullOrWhiteSpace(_state!.Remote) &&
            RemoteInfo.TryParse(_state.Remote, out var existingRemote, out _) &&
            !string.Equals(existingRemote.Url, remote!.Url, StringComparison.OrdinalIgnoreCase))
        {
            var answer = MessageBox.Show(this,
                $"当前仓库的 origin 指向：\r\n{existingRemote.FullName}\r\n\r\n本次将改为：\r\n{remote.FullName}\r\n\r\n继续吗？",
                "修改远程仓库", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
            {
                return;
            }
        }

        if (!commitOnly && _forceCheck.Checked)
        {
            var answer = MessageBox.Show(this,
                "强制推送会用本地历史覆盖远程分支（使用 --force-with-lease）。\r\n\r\n" +
                "如果远程分支有其他人的新提交，仍可能造成丢失。确定继续吗？",
                "确认强制推送", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                return;
            }
        }

        var message = _messageBox.Text.Trim();
        if (message.Length == 0)
        {
            message = BuildDefaultCommitMessage(_currentFolder);
            SetDefaultMessage(_currentFolder);
        }

        _operationCts = new CancellationTokenSource();
        var token = _operationCts.Token;
        SetBusy(true, commitOnly ? "正在提交…" : "正在推送…");
        AppendLog("────────────────────────────────────────", LogKind.Normal);
        AppendLog(commitOnly ? "开始提交" : "开始提交并推送", LogKind.Step);
        AppendLog("文件夹：" + _currentFolder, LogKind.Info);
        if (remote is not null)
        {
            AppendLog("目标仓库：" + remote.FullName + " · 分支 " + branch, LogKind.Info);
        }

        IProgress<string> gitLog = new Progress<string>(line => AppendLog("  " + line, LogKind.Git));
        IProgress<string> infoLog = new Progress<string>(messageText => AppendLog(messageText, LogKind.Info));
        var success = false;
        var commitHash = "";
        var repoWebUrl = remote is null ? "" : "https://github.com/" + remote.FullName;

        try
        {
            if (!isRepo)
            {
                root = await GitService.InitRepositoryAsync(
                    _currentFolder, branch, _gitignoreCheck.Checked, infoLog.Report, token);
                isRepo = true;
            }

            if (!commitOnly)
            {
                AppendLog("设置远程仓库…", LogKind.Step);
                await GitService.SetRemoteAsync(root, remote!.Url, token);
                _remoteUserEdited = false;
                SetRemoteText(remote.Url, markEdited: false);
            }

            await GitService.EnsureIdentityAsync(root, _account, infoLog.Report, token);
            await GitService.CheckoutBranchAsync(root, branch, token);

            var largeFiles = await GitService.FindLargeFilesAsync(root, GitService.WarnFileSize, token);
            if (largeFiles.Count > 0)
            {
                var hasBlocking = largeFiles.Any(f => f.Size >= GitService.GitHubMaxFileSize);
                var preview = string.Join("\r\n", largeFiles.Take(5)
                    .Select(f => "• " + f.Path + "  (" + Formatting.Bytes(f.Size) + ")"));
                if (largeFiles.Count > 5)
                {
                    preview += $"\r\n…另有 {largeFiles.Count - 5} 个文件";
                }

                var question = "发现较大的文件：\r\n\r\n" + preview + "\r\n\r\n" +
                               (hasBlocking
                                   ? "其中有文件达到或超过 GitHub 的 100 MB 单文件限制，推送很可能被拒绝。\r\n" +
                                     "建议先移出仓库、加入 .gitignore，或改用 Git LFS。\r\n\r\n仍要尝试继续吗？"
                                   : "GitHub 对单个文件有 100 MB 限制，超过 50 MB 的文件建议使用 Git LFS。\r\n\r\n仍要继续吗？");
                var answer = MessageBox.Show(this, question, "大文件检查",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer != DialogResult.Yes)
                {
                    AppendLog("已取消：用户选择先处理大文件。", LogKind.Warning);
                    SetStatus("已取消，请先处理大文件。");
                    return;
                }
            }

            AppendLog("暂存全部变更…", LogKind.Step);
            await GitService.StageAllAsync(root, token);

            var hasStaged = await GitService.HasStagedChangesAsync(root, token);
            if (hasStaged)
            {
                AppendLog("提交说明：" + message, LogKind.Step);
                var (committed, hash) = await GitService.CommitAsync(root, message, token);
                if (committed)
                {
                    commitHash = hash;
                    AppendLog("提交完成：" + hash, LogKind.Success);
                }
            }
            else
            {
                AppendLog("工作区没有新的变更。", LogKind.Info);
                if (!await GitService.HasCommitsAsync(root, token))
                {
                    throw new GitException("没有可提交的文件。文件夹为空，或所有文件都被 .gitignore 忽略了。");
                }
            }

            if (!commitOnly)
            {
                AppendLog("推送分支 " + branch + " 到 " + remote!.FullName + " …", LogKind.Step);
                await GitService.PushAsync(root, branch, remote.Url, _token, _forceCheck.Checked, gitLog.Report, token);
                AppendLog("推送完成。", LogKind.Success);
            }

            success = true;
            SetStatus(commitOnly ? "提交完成。" : "推送完成。");
        }
        catch (Exception) when (IsDisposed)
        {
            return;
        }
        catch (OperationCanceledException)
        {
            AppendLog("操作已取消。", LogKind.Warning);
            SetStatus("操作已取消。");
        }
        catch (GitException ex)
        {
            var friendly = GitService.FriendlyError(ex.Result?.Text ?? ex.Message);
            AppendLog(friendly, LogKind.Error);
            if (ex.Result is not null && !string.IsNullOrWhiteSpace(ex.Result.Text))
            {
                AppendLog(ex.Result.Text.TrimEnd(), LogKind.Git);
            }
            SetStatus("操作失败。");
            if (!IsDisposed)
            {
                MessageBox.Show(this,
                    friendly + "\r\n\r\n详细信息见“推送日志”。",
                    commitOnly ? "提交失败" : "推送失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        catch (Exception ex)
        {
            AppendLog("发生错误：" + ex.Message, LogKind.Error);
            SetStatus("操作失败。");
            if (!IsDisposed)
            {
                MessageBox.Show(this, "发生错误：\r\n" + ex.Message, "Git 推送助手",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            SetBusy(false);
            _operationCts?.Dispose();
            _operationCts = null;
            await RefreshInspectAsync();
        }

        if (success && !IsDisposed)
        {
            if (commitOnly)
            {
                var summary = "提交成功。" + (commitHash.Length > 0 ? "\r\n\r\n提交：" + commitHash : "");
                MessageBox.Show(this, summary, "提交成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                var summary = "推送成功。" + (commitHash.Length > 0 ? "\r\n提交：" + commitHash : "") +
                              "\r\n\r\n仓库：https://github.com/" + remote!.FullName;
                if (_openRepoCheck.Checked && repoWebUrl.Length > 0)
                {
                    var result = MessageBox.Show(this, summary + "\r\n\r\n是否在浏览器中打开仓库？",
                        "推送成功", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (result == DialogResult.Yes)
                    {
                        Theme.OpenUrl(repoWebUrl);
                    }
                }
                else
                {
                    MessageBox.Show(this, summary, "推送成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }
    }

    private static string BuildDefaultCommitMessage(string folder)
    {
        var name = new DirectoryInfo(folder).Name;
        return $"更新 {name}（{DateTime.Now:yyyy-MM-dd HH:mm}）";
    }

    private void SetBusy(bool busy, string? status = null)
    {
        if (IsDisposed)
        {
            return;
        }
        _busy = busy;
        _progress.Visible = busy;
        _cancelButton.Visible = busy;
        _cancelButton.Enabled = busy;
        _pushButton.Enabled = !busy && _state is not null;
        _commitButton.Enabled = !busy && _state is not null;
        _browseButton.Enabled = !busy;
        _pickRepoButton.Enabled = !busy;
        _newRepoButton.Enabled = !busy;
        _refreshLink.Enabled = !busy;
        _openFolderLink.Enabled = !busy;
        _loginButton.Enabled = !busy;
        _accountAction.Enabled = !busy;
        _forceCheck.Enabled = !busy;
        _gitignoreCheck.Enabled = !busy;
        _openRepoCheck.Enabled = !busy;
        _folderBox.Enabled = !busy;
        _remoteBox.Enabled = !busy;
        _branchBox.Enabled = !busy;
        _messageBox.Enabled = !busy;
        UseWaitCursor = busy;
        if (!string.IsNullOrWhiteSpace(status))
        {
            SetStatus(status);
        }
    }

    private void FitButtonWidth(Control button, int minWidth)
    {
        var scale = Math.Max(1F, DeviceDpi / 96F);
        var measured = TextRenderer.MeasureText(button.Text, button.Font).Width;
        button.Width = Math.Max((int)Math.Round(minWidth * scale), measured + 30);
    }

    private void SetStatus(string text)
    {
        if (!IsDisposed)
        {
            _statusBar.Text = text;
        }
    }

    private void AppendLog(string message, LogKind kind)
    {
        if (IsDisposed || _log.IsDisposed)
        {
            return;
        }

        if (_log.TextLength > 400_000)
        {
            _log.Clear();
            _log.SelectionColor = Theme.LogMuted;
            _log.AppendText("（日志过长，已清理较早内容）" + Environment.NewLine);
        }

        var color = kind switch
        {
            LogKind.Success => Color.FromArgb(87, 171, 90),
            LogKind.Warning => Color.FromArgb(210, 153, 34),
            LogKind.Error => Color.FromArgb(248, 81, 73),
            LogKind.Info => Color.FromArgb(121, 192, 255),
            LogKind.Git => Theme.LogMuted,
            LogKind.Step => Color.FromArgb(165, 214, 255),
            _ => Theme.LogText,
        };

        _log.SelectionStart = _log.TextLength;
        _log.SelectionColor = Theme.LogMuted;
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] ");
        _log.SelectionColor = color;

        var lines = (message ?? "").Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                _log.AppendText(Environment.NewLine + "           ");
            }
            _log.AppendText(lines[i]);
        }
        _log.AppendText(Environment.NewLine);
        _log.SelectionColor = Theme.LogText;

        if (_autoScroll.Checked)
        {
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }
    }

    private void CopyLog()
    {
        try
        {
            if (!string.IsNullOrEmpty(_log.Text))
            {
                Clipboard.SetText(_log.Text);
                SetStatus("日志已复制到剪贴板。");
            }
        }
        catch
        {
            SetStatus("复制失败。");
        }
    }

    private void SaveSettings()
    {
        if (!_persistSettings || _demoMode || _closing || _initializing)
        {
            return;
        }

        _settings.LastFolder = _currentFolder;
        _settings.RemoteUrl = _remoteBox.Text.Trim();
        _settings.Branch = _branchBox.Text.Trim();
        _settings.CreateGitIgnore = _gitignoreCheck.Checked;
        _settings.ForcePush = _forceCheck.Checked;
        _settings.OpenRepoAfterPush = _openRepoCheck.Checked;

        var scale = Math.Max(1F, DeviceDpi / 96F);
        if (WindowState == FormWindowState.Normal)
        {
            _settings.WindowWidth = (int)Math.Round(ClientSize.Width / scale);
            _settings.WindowHeight = (int)Math.Round(ClientSize.Height / scale);
            _settings.Maximized = false;
        }
        else
        {
            var bounds = RestoreBounds;
            _settings.WindowWidth = (int)Math.Round(bounds.Width / scale);
            _settings.WindowHeight = (int)Math.Round(bounds.Height / scale);
            _settings.Maximized = WindowState == FormWindowState.Maximized;
        }

        SettingsStore.Save(_settings);
    }

    private void RestoreWindowGeometry()
    {
        // Size is applied in logical (96-DPI) units in the constructor and then
        // auto-scaled by WinForms; only the maximized state needs restoring here.
        if (_settings.Maximized)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (_busy)
        {
            var answer = MessageBox.Show(this,
                "当前正在执行 Git 操作。退出会中断操作，确定退出吗？",
                "确认退出", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            _operationCts?.Cancel();
        }

        _closing = true;
        _inspectCts?.Cancel();
        _operationCts?.Cancel();
        if (_demoMode || !_persistSettings)
        {
            return;
        }
        _settings.LastFolder = _currentFolder;
        _settings.RemoteUrl = _remoteBox.Text.Trim();
        _settings.Branch = _branchBox.Text.Trim();
        _settings.CreateGitIgnore = _gitignoreCheck.Checked;
        _settings.ForcePush = _forceCheck.Checked;
        _settings.OpenRepoAfterPush = _openRepoCheck.Checked;
        var scale = Math.Max(1F, DeviceDpi / 96F);
        if (WindowState == FormWindowState.Normal)
        {
            _settings.WindowWidth = (int)Math.Round(ClientSize.Width / scale);
            _settings.WindowHeight = (int)Math.Round(ClientSize.Height / scale);
            _settings.Maximized = false;
        }
        else
        {
            var bounds = RestoreBounds;
            _settings.WindowWidth = (int)Math.Round(bounds.Width / scale);
            _settings.WindowHeight = (int)Math.Round(bounds.Height / scale);
            _settings.Maximized = WindowState == FormWindowState.Maximized;
        }
        SettingsStore.Save(_settings);
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true &&
            e.Data.GetData(DataFormats.FileDrop) is string[] paths &&
            paths.Any(Directory.Exists))
        {
            e.Effect = DragDropEffects.Copy;
        }
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths &&
            paths.FirstOrDefault(Directory.Exists) is { } folder)
        {
            ApplyFolder(folder, keepRemote: false);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.O)
        {
            e.SuppressKeyPress = true;
            BrowseFolder();
        }
        else if (e.KeyCode == Keys.F5)
        {
            e.SuppressKeyPress = true;
            _ = RefreshInspectAsync();
        }
        else if (e.Control && e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            if (_pushButton.Enabled)
            {
                _ = StartPushAsync(commitOnly: false);
            }
        }
        else if (e.KeyCode == Keys.Escape && _busy)
        {
            _operationCts?.Cancel();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    internal void SetStartupFolder(string folder)
    {
        _settings.LastFolder = folder;
        _folderBox.Text = folder;
    }

    internal void DemoScrollToBottom()
    {
        UpdateCardWidths();
        _leftFlow.AutoScrollPosition = new Point(0, _leftFlow.VerticalScroll.Maximum);
    }

    private void LoadDemoState()
    {
        _account = new AccountInfo
        {
            Id = 1234567,
            Login = "octocat",
            Name = "Octo Cat",
            Scopes = new List<string> { "repo" },
        };
        _token = "demo";
        ApplyAccountUi();
        _currentFolder = @"D:\Projects\railway-rescue";
        _folderBox.Text = _currentFolder;
        _remoteBox.Text = "https://github.com/octocat/railway-rescue.git";
        _branchBox.Text = "main";
        _messageBox.Text = "更新 救援系统报告与界面优化（2026-12-11 21:30）";

        var state = new RepoState
        {
            SelectedFolder = _currentFolder,
            Root = _currentFolder,
            IsRepo = true,
            Branch = "main",
            HasCommits = true,
            Remote = "https://github.com/octocat/railway-rescue.git",
            RemoteFullName = "octocat/railway-rescue",
            HasUpstream = true,
            Ahead = 2,
            Changes = new List<GitChange>
            {
                new() { StatusCode = " M", Path = "main.py", Size = 112_433 },
                new() { StatusCode = "??", Path = "技术特征朗读稿（完整版）.md", Size = 5_047 },
                new() { StatusCode = " M", Path = "assets/screenshot.png", Size = 384_512 },
                new() { StatusCode = " D", Path = "railway_rescue.log", IsDeleted = true },
                new() { StatusCode = " M", Path = "程序技术特征与运行方式.md", Size = 6_302 },
            },
        };
        _state = state;
        UpdateStateUi();
        AppendLog("已登录 GitHub：@octocat", LogKind.Success);
        AppendLog("Git 仓库 · main · 5 项变更", LogKind.Info);
        AppendLog("目标仓库：octocat/railway-rescue · 分支 main", LogKind.Info);
        AppendLog("尚未开始推送。准备好后点击“提交并推送”。", LogKind.Normal);
        _folderStatus.Text = "Git 仓库 · main · 5 项变更";
        SetStatus("就绪");
    }
}
