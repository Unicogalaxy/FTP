using System.Text.Json;
using FtpClient.Business;
using FtpClient.Data;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Forms
{
    /// <summary>
    /// 主窗口 - FTP客户端主界面
    /// </summary>
    public class MainForm : Form
    {
        // === 业务逻辑字段 ===
        private FtpClientCore? _ftpClient;
        private TransferManager _transferManager = null!;
        private RemoteFileManager? _remoteFileManager;
        private BatchTransferManager? _batchTransferManager;
        private ResumeManager? _resumeManager;
        private DatabaseManager? _dbManager;
        private ConnectionBookmarkManager _bookmarkManager = null!;
        private ContextMenuManager _contextMenuManager = null!;
        private DragDropHandler? _dragDropHandler;
        private NotificationManager? _notificationManager;
        private TransferVerifier? _transferVerifier;
        private ConnectionResilienceManager? _resilienceManager;
        private ResilienceSettings _resilienceSettings = new();
        private SpeedLimiter _speedLimiter = new();
        private string _currentLocalPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        private string _currentRemotePath = "/";

        // === 顶部连接栏控件 ===
        private Panel _connectionPanel = null!;
        private Label _lblHost = null!;
        private TextBox _txtHost = null!;
        private Label _lblPort = null!;
        private TextBox _txtPort = null!;
        private Label _lblUsername = null!;
        private TextBox _txtUsername = null!;
        private Label _lblPassword = null!;
        private TextBox _txtPassword = null!;
        private Button _btnConnect = null!;
        private Button _btnDisconnect = null!;
        private ComboBox _cmbConnectionMode = null!;
        private CheckBox _chkAcceptSelfSigned = null!;
        private Label _lblEncryptionStatus = null!;

        // === 书签/历史控件 ===
        private ComboBox _cmbBookmarks = null!;
        private Button _btnSaveBookmark = null!;
        private ComboBox _cmbHistory = null!;
        private ContextMenuStrip _bookmarkContextMenu = null!;

        // === 左侧本地文件面板控件 ===
        private Label _lblLocalTitle = null!;
        private TextBox _txtLocalPath = null!;
        private Button _btnLocalGo = null!;
        private Button _btnLocalUp = null!;
        private ListView _lvLocal = null!;

        // === 右侧远程文件面板控件 ===
        private Label _lblRemoteTitle = null!;
        private Label _lblRemotePath = null!;
        private Button _btnRemoteUp = null!;
        private ListView _lvRemote = null!;

        // === 中间操作按钮 ===
        private Button _btnUpload = null!;
        private Button _btnDownload = null!;

        // === 底部传输队列面板 ===
        private ListView _lvTransferQueue = null!;
        private Button _btnResume = null!;
        private Button _btnCancel = null!;

        // === 底部日志面板 ===
        private RichTextBox _rtbLog = null!;

        // === SplitContainer 控件（用于 UI 状态持久化） ===
        private SplitContainer _mainSplitter = null!;
        private SplitContainer _fileSplitter = null!;
        private SplitContainer _bottomSplitter = null!;

        // === 限速设置控件 ===
        private Label _lblUploadLimit = null!;
        private NumericUpDown _nudUploadLimit = null!;
        private Label _lblDownloadLimit = null!;
        private NumericUpDown _nudDownloadLimit = null!;

        // === UI 状态管理 ===
        private UiStateManager _uiStateManager = new();
        private string _savedRemoteDirectory = "/";
        private Button _btnExportLog = null!;

        public MainForm()
        {
            InitializeControls();
            SetConnectedState(false);
            InitializeBusinessLogic();
            InitializeEventHandlers();
            RestoreUiState();
            RefreshLocalList();
            this.Load += (s, e) => AdjustSplittersFromState();
        }

        private void AdjustSplittersFromState()
        {
            // Apply saved splitter ratios from UI state
            var state = _uiStateManager.Load();
            try
            {
                double mainRatio = UiStateManager.ClampRatio(state.MainSplitterRatio);
                double fileRatio = UiStateManager.ClampRatio(state.FileSplitterRatio);
                double bottomRatio = UiStateManager.ClampRatio(state.BottomSplitterRatio);

                if (_mainSplitter.Height > 0)
                    _mainSplitter.SplitterDistance = (int)(_mainSplitter.Height * mainRatio);
                if (_fileSplitter.Width > 0)
                    _fileSplitter.SplitterDistance = (int)(_fileSplitter.Width * fileRatio);
                if (_bottomSplitter.Width > 0)
                    _bottomSplitter.SplitterDistance = (int)(_bottomSplitter.Width * bottomRatio);
            }
            catch
            {
                // If splitter distances fail to apply, use defaults
            }
        }

        /// <summary>
        /// 启动时恢复 UI 状态：窗口位置/尺寸、本地目录、远程目录路径
        /// </summary>
        private void RestoreUiState()
        {
            var state = _uiStateManager.Load();

            // 恢复窗口尺寸
            this.Width = state.WindowWidth;
            this.Height = state.WindowHeight;

            // 恢复窗口位置（校验可见性）
            if (UiStateManager.IsPositionVisible(state.WindowX, state.WindowY, state.WindowWidth, state.WindowHeight))
            {
                this.StartPosition = FormStartPosition.Manual;
                this.Location = new Point(state.WindowX, state.WindowY);
            }
            else
            {
                // 不可见时居中主屏幕
                this.StartPosition = FormStartPosition.CenterScreen;
            }

            // 恢复本地目录（不存在则回退到桌面）
            if (!string.IsNullOrEmpty(state.LastLocalDirectory) && Directory.Exists(state.LastLocalDirectory))
            {
                _currentLocalPath = state.LastLocalDirectory;
                _txtLocalPath.Text = _currentLocalPath;
            }
            else
            {
                _currentLocalPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                _txtLocalPath.Text = _currentLocalPath;
            }

            // 存储远程目录路径，连接成功后应用
            _savedRemoteDirectory = state.LastRemoteDirectory;
        }

        /// <summary>
        /// 根据连接状态启用/禁用按钮
        /// </summary>
        public void SetConnectedState(bool connected)
        {
            _btnConnect.Enabled = !connected;
            _btnDisconnect.Enabled = connected;
            _btnUpload.Enabled = connected;
            _btnDownload.Enabled = connected;
            _btnRemoteUp.Enabled = connected;
            _lvRemote.Enabled = connected;
            _btnResume.Enabled = connected;
            _btnCancel.Enabled = connected;
        }

        // === 公共属性，供外部访问控件 ===
        public TextBox TxtHost => _txtHost;
        public TextBox TxtPort => _txtPort;
        public TextBox TxtUsername => _txtUsername;
        public TextBox TxtPassword => _txtPassword;
        public Button BtnConnect => _btnConnect;
        public Button BtnDisconnect => _btnDisconnect;
        public TextBox TxtLocalPath => _txtLocalPath;
        public Button BtnLocalGo => _btnLocalGo;
        public Button BtnLocalUp => _btnLocalUp;
        public ListView LvLocal => _lvLocal;
        public Label LblRemotePath => _lblRemotePath;
        public Button BtnRemoteUp => _btnRemoteUp;
        public ListView LvRemote => _lvRemote;
        public Button BtnUpload => _btnUpload;
        public Button BtnDownload => _btnDownload;
        public ListView LvTransferQueue => _lvTransferQueue;
        public Button BtnResume => _btnResume;
        public Button BtnCancel => _btnCancel;
        public RichTextBox RtbLog => _rtbLog;
        public ComboBox CmbConnectionMode => _cmbConnectionMode;
        public CheckBox ChkAcceptSelfSigned => _chkAcceptSelfSigned;
        public Label LblEncryptionStatus => _lblEncryptionStatus;
        public SpeedLimiter SpeedLimiter => _speedLimiter;

        private void InitializeControls()
        {
            // === 窗体基本设置 (Task 10.1) ===
            this.Text = "FTP客户端";
            this.Size = new Size(1200, 800);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.MinimumSize = new Size(900, 600);

            // === 顶部连接栏 (Task 10.2) ===
            _connectionPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 80,
                Padding = new Padding(5)
            };

            _lblHost = new Label { Text = "服务器:", AutoSize = true, Location = new Point(8, 14) };
            _txtHost = new TextBox { Location = new Point(68, 10), Width = 150 };
            _lblPort = new Label { Text = "端口:", AutoSize = true, Location = new Point(225, 14) };
            _txtPort = new TextBox { Location = new Point(268, 10), Width = 45, Text = "21" };
            _lblUsername = new Label { Text = "用户名:", AutoSize = true, Location = new Point(322, 14) };
            _txtUsername = new TextBox { Location = new Point(382, 10), Width = 110 };
            _lblPassword = new Label { Text = "密码:", AutoSize = true, Location = new Point(500, 14) };
            _txtPassword = new TextBox { Location = new Point(543, 10), Width = 110, PasswordChar = '*' };
            _btnConnect = new Button { Text = "连接", Location = new Point(665, 8), Width = 70, Height = 26 };
            _btnDisconnect = new Button { Text = "断开", Location = new Point(742, 8), Width = 70, Height = 26 };

            // 连接模式下拉框
            _cmbConnectionMode = new ComboBox
            {
                Location = new Point(820, 10),
                Width = 140,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbConnectionMode.Items.AddRange(new object[] { "FTP（明文）", "FTPS（显式TLS）", "FTPS（隐式TLS）" });
            _cmbConnectionMode.SelectedIndex = 0; // 默认选中"FTP（明文）"
            _cmbConnectionMode.SelectedIndexChanged += CmbConnectionMode_SelectedIndexChanged;

            // 接受自签名证书复选框（初始隐藏）
            _chkAcceptSelfSigned = new CheckBox
            {
                Text = "接受自签名证书",
                Location = new Point(968, 12),
                AutoSize = true,
                Visible = false
            };

            // 加密状态指示标签
            _lblEncryptionStatus = new Label
            {
                Text = "",
                Location = new Point(1110, 14),
                AutoSize = true,
                ForeColor = Color.Green,
                Visible = false
            };

            _connectionPanel.Controls.AddRange(new Control[]
            {
                _lblHost, _txtHost, _lblPort, _txtPort,
                _lblUsername, _txtUsername, _lblPassword, _txtPassword,
                _btnConnect, _btnDisconnect,
                _cmbConnectionMode, _chkAcceptSelfSigned, _lblEncryptionStatus
            });

            // === 书签/历史控件（第二行） ===
            var _lblBookmark = new Label { Text = "书签:", AutoSize = true, Location = new Point(8, 49) };
            _cmbBookmarks = new ComboBox
            {
                Location = new Point(50, 45),
                Width = 160,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _btnSaveBookmark = new Button
            {
                Text = "保存书签",
                Location = new Point(216, 44),
                Width = 70,
                Height = 24
            };
            var _lblHistory = new Label { Text = "历史:", AutoSize = true, Location = new Point(296, 49) };
            _cmbHistory = new ComboBox
            {
                Location = new Point(338, 45),
                Width = 200,
                DropDownStyle = ComboBoxStyle.DropDownList
            };

            // 书签右键菜单
            _bookmarkContextMenu = new ContextMenuStrip();
            var deleteBookmarkItem = new ToolStripMenuItem("删除书签");
            deleteBookmarkItem.Click += DeleteBookmarkMenuItem_Click;
            _bookmarkContextMenu.Items.Add(deleteBookmarkItem);
            _cmbBookmarks.ContextMenuStrip = _bookmarkContextMenu;

            _connectionPanel.Controls.AddRange(new Control[]
            {
                _lblBookmark, _cmbBookmarks, _btnSaveBookmark, _lblHistory, _cmbHistory
            });

            // === 限速设置控件（第二行右侧）===
            _lblUploadLimit = new Label { Text = "上传限速(KB/s):", AutoSize = true, Location = new Point(550, 49) };
            _nudUploadLimit = new NumericUpDown
            {
                Location = new Point(660, 45),
                Width = 80,
                Minimum = 0,
                Maximum = 102400,
                Value = 0,
                Increment = 100
            };
            _lblDownloadLimit = new Label { Text = "下载限速(KB/s):", AutoSize = true, Location = new Point(750, 49) };
            _nudDownloadLimit = new NumericUpDown
            {
                Location = new Point(860, 45),
                Width = 80,
                Minimum = 0,
                Maximum = 102400,
                Value = 0,
                Increment = 100
            };

            _nudUploadLimit.ValueChanged += NudUploadLimit_ValueChanged;
            _nudDownloadLimit.ValueChanged += NudDownloadLimit_ValueChanged;

            _connectionPanel.Controls.AddRange(new Control[]
            {
                _lblUploadLimit, _nudUploadLimit, _lblDownloadLimit, _nudDownloadLimit
            });

            // === 主体区域：使用SplitContainer分上下两部分 ===
            _mainSplitter = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                Panel1MinSize = 50,
                Panel2MinSize = 50
            };

            // === 上半部分：本地 | 操作按钮 | 远程 ===
            _fileSplitter = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                Panel1MinSize = 50,
                Panel2MinSize = 50
            };

            // --- 左侧面板（本地文件）内部再分：本地 + 中间按钮 ---
            var leftPanel = new Panel { Dock = DockStyle.Fill };

            // 本地文件面板 (Task 10.3)
            var localPanel = new Panel { Dock = DockStyle.Fill };

            _lblLocalTitle = new Label
            {
                Text = "本地文件",
                Dock = DockStyle.Top,
                Height = 22,
                Font = new Font(this.Font.FontFamily, 9, FontStyle.Bold),
                Padding = new Padding(3, 3, 0, 0)
            };

            var localPathPanel = new Panel { Dock = DockStyle.Top, Height = 30 };
            _txtLocalPath = new TextBox
            {
                Location = new Point(3, 4),
                Width = 330,
                Text = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };
            _btnLocalGo = new Button { Text = "转到", Location = new Point(338, 3), Width = 45, Height = 23 };
            _btnLocalUp = new Button { Text = "上级", Location = new Point(388, 3), Width = 45, Height = 23 };
            localPathPanel.Controls.AddRange(new Control[] { _txtLocalPath, _btnLocalGo, _btnLocalUp });

            _lvLocal = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = true
            };
            _lvLocal.Columns.Add("文件名", 200);
            _lvLocal.Columns.Add("大小", 80, HorizontalAlignment.Right);
            _lvLocal.Columns.Add("修改时间", 130);

            localPanel.Controls.Add(_lvLocal);
            localPanel.Controls.Add(localPathPanel);
            localPanel.Controls.Add(_lblLocalTitle);

            // 中间操作按钮 (Task 10.5)
            var centerButtonPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = 85
            };

            _btnUpload = new Button
            {
                Text = "上传 →",
                Width = 75,
                Height = 30,
                Location = new Point(5, 140)
            };
            _btnDownload = new Button
            {
                Text = "← 下载",
                Width = 75,
                Height = 30,
                Location = new Point(5, 180)
            };
            centerButtonPanel.Controls.AddRange(new Control[] { _btnUpload, _btnDownload });

            leftPanel.Controls.Add(localPanel);
            leftPanel.Controls.Add(centerButtonPanel);

            // --- 右侧面板（远程文件）(Task 10.4) ---
            var remotePanel = new Panel { Dock = DockStyle.Fill };

            _lblRemoteTitle = new Label
            {
                Text = "远程文件",
                Dock = DockStyle.Top,
                Height = 22,
                Font = new Font(this.Font.FontFamily, 9, FontStyle.Bold),
                Padding = new Padding(3, 3, 0, 0)
            };

            var remotePathPanel = new Panel { Dock = DockStyle.Top, Height = 30 };
            _lblRemotePath = new Label
            {
                Text = "/",
                Location = new Point(3, 7),
                AutoSize = false,
                Width = 380,
                Height = 20
            };
            _btnRemoteUp = new Button { Text = "上级", Location = new Point(388, 3), Width = 45, Height = 23 };
            remotePathPanel.Controls.AddRange(new Control[] { _lblRemotePath, _btnRemoteUp });

            _lvRemote = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = true
            };
            _lvRemote.Columns.Add("文件名", 200);
            _lvRemote.Columns.Add("大小", 80, HorizontalAlignment.Right);
            _lvRemote.Columns.Add("修改时间", 130);

            remotePanel.Controls.Add(_lvRemote);
            remotePanel.Controls.Add(remotePathPanel);
            remotePanel.Controls.Add(_lblRemoteTitle);

            _fileSplitter.Panel1.Controls.Add(leftPanel);
            _fileSplitter.Panel2.Controls.Add(remotePanel);

            _mainSplitter.Panel1.Controls.Add(_fileSplitter);

            // === 下半部分：传输队列 | 日志 (Task 10.6, 10.7) ===
            _bottomSplitter = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                Panel1MinSize = 50,
                Panel2MinSize = 50
            };

            // 传输队列面板 (Task 10.6)
            var transferPanel = new Panel { Dock = DockStyle.Fill };

            var lblTransferTitle = new Label
            {
                Text = "传输队列",
                Dock = DockStyle.Top,
                Height = 20,
                Font = new Font(this.Font.FontFamily, 9, FontStyle.Bold),
                Padding = new Padding(3, 2, 0, 0)
            };

            var transferButtonPanel = new Panel { Dock = DockStyle.Bottom, Height = 32 };
            _btnResume = new Button { Text = "恢复", Location = new Point(3, 4), Width = 60, Height = 24 };
            _btnCancel = new Button { Text = "取消", Location = new Point(68, 4), Width = 60, Height = 24 };
            transferButtonPanel.Controls.AddRange(new Control[] { _btnResume, _btnCancel });

            _lvTransferQueue = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true
            };
            _lvTransferQueue.Columns.Add("文件名", 160);
            _lvTransferQueue.Columns.Add("方向", 50);
            _lvTransferQueue.Columns.Add("进度", 80);
            _lvTransferQueue.Columns.Add("速度", 80);
            _lvTransferQueue.Columns.Add("状态", 70);

            transferPanel.Controls.Add(_lvTransferQueue);
            transferPanel.Controls.Add(transferButtonPanel);
            transferPanel.Controls.Add(lblTransferTitle);

            // 日志面板 (Task 10.7)
            var logPanel = new Panel { Dock = DockStyle.Fill };

            var lblLogTitle = new Label
            {
                Text = "日志",
                Dock = DockStyle.Top,
                Height = 20,
                Font = new Font(this.Font.FontFamily, 9, FontStyle.Bold),
                Padding = new Padding(3, 2, 0, 0)
            };

            var logButtonPanel = new Panel { Dock = DockStyle.Bottom, Height = 32 };
            _btnExportLog = new Button { Text = "导出日志", Location = new Point(3, 4), Width = 75, Height = 24 };
            logButtonPanel.Controls.Add(_btnExportLog);

            _rtbLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BackColor = Color.White,
                Font = new Font("Consolas", 9)
            };

            logPanel.Controls.Add(_rtbLog);
            logPanel.Controls.Add(logButtonPanel);
            logPanel.Controls.Add(lblLogTitle);

            _bottomSplitter.Panel1.Controls.Add(transferPanel);
            _bottomSplitter.Panel2.Controls.Add(logPanel);

            _mainSplitter.Panel2.Controls.Add(_bottomSplitter);

            // === 将控件添加到窗体 ===
            this.Controls.Add(_mainSplitter);
            this.Controls.Add(_connectionPanel);
        }

        #region 业务逻辑初始化

        private void InitializeBusinessLogic()
        {
            // 加载连接韧性配置（需在 TransferManager 初始化前完成，以便传递缓冲区配置）
            _resilienceSettings = LoadResilienceSettings();

            _transferManager = new TransferManager(_resilienceSettings.LargeFileBuffer);
            _transferManager.SpeedLimiter = _speedLimiter;

            // 初始化书签管理器
            string bookmarkConfigPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "FtpClient", "connections.json");
            _bookmarkManager = new ConnectionBookmarkManager(bookmarkConfigPath);
            RefreshBookmarkDropdown();
            RefreshHistoryDropdown();

            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
                if (File.Exists(configPath))
                {
                    string json = File.ReadAllText(configPath);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("DatabaseSettings", out var db))
                    {
                        string server = db.GetProperty("Server").GetString() ?? "localhost";
                        int port = db.GetProperty("Port").GetInt32();
                        string database = db.GetProperty("Database").GetString() ?? "ftp_client";
                        string user = db.GetProperty("Username").GetString() ?? "root";
                        string pass = db.GetProperty("Password").GetString() ?? "";

                        string connStr = $"Server={server};Port={port};Database={database};User={user};Password={pass};";
                        _dbManager = new DatabaseManager(connStr);

                        if (!_dbManager.Initialize())
                        {
                            ShowDatabaseConfig();
                        }
                        else
                        {
                            _resumeManager = new ResumeManager(_dbManager);
                        }
                    }
                }
            }
            catch
            {
                // DB not available - app still works without resume
            }

            // 加载TLS配置并应用到GUI控件
            LoadTlsSettings();

            // 加载限速配置
            LoadSpeedLimitSettings();

            // 初始化右键上下文菜单管理器
            _contextMenuManager = new ContextMenuManager(_lvRemote);
            _contextMenuManager.IsConnected = () => _ftpClient != null;
            _contextMenuManager.Initialize();
            _contextMenuManager.OpenDirectoryRequested += ContextMenu_OpenDirectoryRequested;
            _contextMenuManager.DownloadRequested += ContextMenu_DownloadRequested;
            _contextMenuManager.RenameRequested += ContextMenu_RenameRequested;
            _contextMenuManager.DeleteRequested += ContextMenu_DeleteRequested;
            _contextMenuManager.CreateDirectoryRequested += ContextMenu_CreateDirectoryRequested;
            _contextMenuManager.RefreshRequested += ContextMenu_RefreshRequested;

            // 初始化拖拽处理器
            _dragDropHandler = new DragDropHandler(_lvLocal, _lvRemote);
            _dragDropHandler.IsConnected = () => _ftpClient?.State == FtpConnectionState.Authenticated
                                                || _ftpClient?.State == FtpConnectionState.Transferring;
            _dragDropHandler.Initialize();
            _dragDropHandler.UploadRequested += DragDrop_UploadRequested;
            _dragDropHandler.DownloadRequested += DragDrop_DownloadRequested;

            // 初始化通知管理器
            _notificationManager = new NotificationManager(this);
            _transferManager.TransferCompleted += NotificationManager_TransferCompleted;
        }

        /// <summary>
        /// 从appsettings.json加载TLS配置并应用到GUI控件
        /// </summary>
        private void LoadTlsSettings()
        {
            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
                if (!File.Exists(configPath)) return;

                string json = File.ReadAllText(configPath);
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("TlsSettings", out var tlsSection))
                {
                    // 读取连接模式
                    if (tlsSection.TryGetProperty("Mode", out var modeProp))
                    {
                        string modeStr = modeProp.GetString() ?? "PlainFtp";
                        _cmbConnectionMode.SelectedIndex = modeStr switch
                        {
                            "ExplicitFtps" => 1,
                            "ImplicitFtps" => 2,
                            _ => 0
                        };
                    }

                    // 读取是否接受自签名证书
                    if (tlsSection.TryGetProperty("AcceptSelfSignedCertificates", out var acceptProp))
                    {
                        _chkAcceptSelfSigned.Checked = acceptProp.GetBoolean();
                    }
                }
                // 若不存在TlsSettings节，保持默认值（PlainFtp，不接受自签名）
            }
            catch
            {
                // 配置读取失败时保持默认值
            }
        }

        /// <summary>
        /// 将当前TLS配置保存到appsettings.json
        /// </summary>
        private void SaveTlsSettings()
        {
            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");

                // 读取现有配置（若存在）
                Dictionary<string, object>? root = null;
                if (File.Exists(configPath))
                {
                    string existingJson = File.ReadAllText(configPath);
                    root = JsonSerializer.Deserialize<Dictionary<string, object>>(existingJson,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
                root ??= new Dictionary<string, object>();

                // 构建TlsSettings对象
                string modeStr = _cmbConnectionMode.SelectedIndex switch
                {
                    1 => "ExplicitFtps",
                    2 => "ImplicitFtps",
                    _ => "PlainFtp"
                };
                var tlsConfig = new Dictionary<string, object>
                {
                    ["Mode"] = modeStr,
                    ["AcceptSelfSignedCertificates"] = _chkAcceptSelfSigned.Checked
                };

                root["TlsSettings"] = tlsConfig;

                // 写回配置文件
                string updatedJson = JsonSerializer.Serialize(root, new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                File.WriteAllText(configPath, updatedJson);
            }
            catch
            {
                // 配置保存失败时静默处理，不影响用户操作
            }
        }

        /// <summary>
        /// 从appsettings.json加载限速配置并应用到SpeedLimiter
        /// </summary>
        private void LoadSpeedLimitSettings()
        {
            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
                if (!File.Exists(configPath)) return;

                string json = File.ReadAllText(configPath);
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("SpeedLimitSettings", out var section))
                {
                    if (section.TryGetProperty("UploadLimitKBps", out var uploadProp))
                    {
                        int uploadLimit = uploadProp.GetInt32();
                        if (SpeedLimiter.IsValidLimit(uploadLimit))
                        {
                            _speedLimiter.UploadLimitKBps = uploadLimit;
                            _nudUploadLimit.Value = uploadLimit;
                        }
                    }

                    if (section.TryGetProperty("DownloadLimitKBps", out var downloadProp))
                    {
                        int downloadLimit = downloadProp.GetInt32();
                        if (SpeedLimiter.IsValidLimit(downloadLimit))
                        {
                            _speedLimiter.DownloadLimitKBps = downloadLimit;
                            _nudDownloadLimit.Value = downloadLimit;
                        }
                    }
                }
            }
            catch
            {
                // 配置读取失败时保持默认值（无限速）
            }
        }

        /// <summary>
        /// 将当前限速配置保存到appsettings.json
        /// </summary>
        public void SaveSpeedLimitSettings()
        {
            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");

                // 读取现有配置（若存在）
                Dictionary<string, object>? root = null;
                if (File.Exists(configPath))
                {
                    string existingJson = File.ReadAllText(configPath);
                    root = JsonSerializer.Deserialize<Dictionary<string, object>>(existingJson,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                }
                root ??= new Dictionary<string, object>();

                // 构建SpeedLimitSettings对象
                var speedLimitConfig = new Dictionary<string, object>
                {
                    ["UploadLimitKBps"] = _speedLimiter.UploadLimitKBps,
                    ["DownloadLimitKBps"] = _speedLimiter.DownloadLimitKBps
                };

                root["SpeedLimitSettings"] = speedLimitConfig;

                // 写回配置文件
                string updatedJson = JsonSerializer.Serialize(root, new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                File.WriteAllText(configPath, updatedJson);
            }
            catch
            {
                // 配置保存失败时静默处理，不影响用户操作
            }
        }

        private void ShowDatabaseConfig()
        {
            using var configForm = new DatabaseConfigForm();
            if (configForm.ShowDialog(this) == DialogResult.OK)
            {
                _dbManager?.Dispose();
                _dbManager = new DatabaseManager(configForm.ConnectionString);
                if (_dbManager.Initialize())
                {
                    _resumeManager = new ResumeManager(_dbManager);
                }
            }
        }

        private void InitializeEventHandlers()
        {
            _btnConnect.Click += BtnConnect_Click;
            _btnDisconnect.Click += BtnDisconnect_Click;
            _btnLocalGo.Click += BtnLocalGo_Click;
            _btnLocalUp.Click += BtnLocalUp_Click;
            _lvLocal.DoubleClick += LvLocal_DoubleClick;
            _lvLocal.SelectedIndexChanged += LvLocal_SelectedIndexChanged;
            _lvLocal.KeyDown += LvLocal_KeyDown;
            _btnRemoteUp.Click += BtnRemoteUp_Click;
            _lvRemote.DoubleClick += LvRemote_DoubleClick;
            _lvRemote.SelectedIndexChanged += LvRemote_SelectedIndexChanged;
            _lvRemote.KeyDown += LvRemote_KeyDown;
            _btnDownload.Click += BtnDownload_Click;
            _btnUpload.Click += BtnUpload_Click;
            _btnCancel.Click += BtnCancel_Click;
            _btnResume.Click += BtnResume_Click;
            _chkAcceptSelfSigned.CheckedChanged += ChkAcceptSelfSigned_CheckedChanged;

            // 书签/历史事件
            _cmbBookmarks.SelectedIndexChanged += CmbBookmarks_SelectedIndexChanged;
            _cmbHistory.SelectedIndexChanged += CmbHistory_SelectedIndexChanged;
            _btnSaveBookmark.Click += BtnSaveBookmark_Click;

            _transferManager.ProgressChanged += TransferManager_ProgressChanged;
            _transferManager.TransferCompleted += TransferManager_TransferCompleted;
            _transferManager.TransferError += TransferManager_TransferError;

            // 日志导出按钮
            _btnExportLog.Click += BtnExportLog_Click;

            this.FormClosing += MainForm_FormClosing;
        }

        #endregion

        #region 连接事件处理 (Task 11.1)

        /// <summary>
        /// 连接模式下拉框选择变更事件 - 选择FTPS时显示复选框，选择FTP时隐藏
        /// </summary>
        private void CmbConnectionMode_SelectedIndexChanged(object? sender, EventArgs e)
        {
            bool isFtps = _cmbConnectionMode.SelectedIndex == 1 || _cmbConnectionMode.SelectedIndex == 2;
            _chkAcceptSelfSigned.Visible = isFtps;

            // 若非FTPS模式，隐藏加密状态标签
            if (!isFtps)
            {
                _lblEncryptionStatus.Visible = false;
            }

            // 隐式FTPS模式：默认端口改为990（仅当端口为默认值21时自动切换）
            if (_cmbConnectionMode.SelectedIndex == 2)
            {
                if (_txtPort.Text == "21" || string.IsNullOrWhiteSpace(_txtPort.Text))
                {
                    _txtPort.Text = "990";
                }
            }
            else
            {
                // 从隐式切回其他模式时，若端口仍为990则恢复为21
                if (_txtPort.Text == "990")
                {
                    _txtPort.Text = "21";
                }
            }

            // 保存当前TLS配置到appsettings.json
            SaveTlsSettings();
        }

        /// <summary>
        /// 接受自签名证书复选框状态变更事件 - 保存配置
        /// </summary>
        private void ChkAcceptSelfSigned_CheckedChanged(object? sender, EventArgs e)
        {
            // 保存当前TLS配置到appsettings.json
            SaveTlsSettings();
        }

        /// <summary>
        /// 上传限速值变更事件 - 实时更新 SpeedLimiter 并持久化
        /// </summary>
        private void NudUploadLimit_ValueChanged(object? sender, EventArgs e)
        {
            int value = (int)_nudUploadLimit.Value;
            if (!SpeedLimiter.IsValidLimit(value))
            {
                MessageBox.Show($"上传限速值无效，请输入 0 到 {SpeedLimiter.MaxLimitKBps} 之间的整数（0 表示无限制）。",
                    "输入无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _nudUploadLimit.Value = _speedLimiter.UploadLimitKBps;
                return;
            }
            _speedLimiter.UploadLimitKBps = value;
            SaveSpeedLimitSettings();
        }

        /// <summary>
        /// 下载限速值变更事件 - 实时更新 SpeedLimiter 并持久化
        /// </summary>
        private void NudDownloadLimit_ValueChanged(object? sender, EventArgs e)
        {
            int value = (int)_nudDownloadLimit.Value;
            if (!SpeedLimiter.IsValidLimit(value))
            {
                MessageBox.Show($"下载限速值无效，请输入 0 到 {SpeedLimiter.MaxLimitKBps} 之间的整数（0 表示无限制）。",
                    "输入无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _nudDownloadLimit.Value = _speedLimiter.DownloadLimitKBps;
                return;
            }
            _speedLimiter.DownloadLimitKBps = value;
            SaveSpeedLimitSettings();
        }

        private void BtnConnect_Click(object? sender, EventArgs e)
        {
            try
            {
                string host = _txtHost.Text.Trim();
                if (!int.TryParse(_txtPort.Text, out int port)) port = 21;
                string username = _txtUsername.Text;
                string password = _txtPassword.Text;

                if (string.IsNullOrEmpty(host))
                {
                    MessageBox.Show("请输入服务器地址。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                _ftpClient = new FtpClientCore();
                _ftpClient.CommandSent += FtpClient_CommandSent;
                _ftpClient.ResponseReceived += FtpClient_ResponseReceived;

                // 读取连接模式和TLS配置
                var connectionMode = _cmbConnectionMode.SelectedIndex switch
                {
                    1 => ConnectionMode.ExplicitFtps,
                    2 => ConnectionMode.ImplicitFtps,
                    _ => ConnectionMode.PlainFtp
                };
                _ftpClient.Mode = connectionMode;
                _ftpClient.TlsSettings = new TlsSettings
                {
                    Mode = connectionMode,
                    AcceptSelfSignedCertificates = _chkAcceptSelfSigned.Checked
                };

                // 订阅TLS握手完成事件
                _ftpClient.TlsHandshakeCompleted += FtpClient_TlsHandshakeCompleted;

                if (!_ftpClient.Connect(host, port))
                {
                    MessageBox.Show("连接服务器失败。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                if (!_ftpClient.Login(username, password))
                {
                    MessageBox.Show("认证失败，请检查用户名和密码。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                if (_resumeManager != null)
                {
                    _resumeManager.ServerAddress = host;
                    _resumeManager.ServerPort = port;
                    _resumeManager.Username = username;
                }

                // 初始化远程文件管理器和批量传输管理器
                _remoteFileManager = new RemoteFileManager(_ftpClient);
                _batchTransferManager = new BatchTransferManager(_ftpClient, _transferManager, _remoteFileManager);

                // 初始化传输校验器
                _transferVerifier = new TransferVerifier(_ftpClient, _resilienceSettings);
                _transferVerifier.VerificationFailed += TransferVerifier_VerificationFailed;

                // 初始化连接韧性管理器
                _resilienceManager?.Dispose();
                _resilienceManager = new ConnectionResilienceManager(_ftpClient, _resilienceSettings);
                _resilienceManager.ReconnectAttempting += ResilienceManager_ReconnectAttempting;
                _resilienceManager.ReconnectSucceeded += ResilienceManager_ReconnectSucceeded;
                _resilienceManager.ReconnectFailed += ResilienceManager_ReconnectFailed;
                _resilienceManager.DirectoryFallback += ResilienceManager_DirectoryFallback;
                _resilienceManager.StartKeepAlive();

                SetConnectedState(true);

                // 记录连接历史
                _bookmarkManager.RecordConnection(host, port, username, connectionMode);
                RefreshHistoryDropdown();

                // 若FTPS模式连接成功，显示加密状态标签
                if ((connectionMode == ConnectionMode.ExplicitFtps || connectionMode == ConnectionMode.ImplicitFtps)
                    && _ftpClient.IsTlsActive)
                {
                    _lblEncryptionStatus.Text = $"🔒 已加密 (TLS)";
                    _lblEncryptionStatus.Visible = true;
                    string modeLabel = connectionMode == ConnectionMode.ImplicitFtps ? "隐式FTPS" : "显式FTPS";
                    AppendLog($"连接模式: {modeLabel} - 已加密");
                }
                else
                {
                    _lblEncryptionStatus.Visible = false;
                    AppendLog("连接模式: 纯文本FTP");
                }

                // 连接成功后应用保存的远程目录路径
                ApplySavedRemoteDirectory();

                RefreshRemoteList();
            }
            catch (IOException ex) when (ex.Message.Contains("TLS") || ex.Message.Contains("加密") || ex.Message.Contains("证书"))
            {
                // TLS相关错误：在日志面板中显示详细信息
                AppendLog($"TLS错误: {ex.Message}");
                if (ex.InnerException != null)
                {
                    AppendLog($"  详细: {ex.InnerException.Message}");
                }
                MessageBox.Show($"TLS连接错误: {ex.Message}", "TLS错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _lblEncryptionStatus.Visible = false;
            }
            catch (Exception ex)
            {
                AppendLog($"连接错误: {ex.Message}");
                MessageBox.Show($"连接错误: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _lblEncryptionStatus.Visible = false;
            }
        }

        /// <summary>
        /// TLS握手完成事件处理 - 在日志中记录TLS版本和密码套件，更新加密状态标签
        /// </summary>
        private void FtpClient_TlsHandshakeCompleted(object? sender, TlsHandshakeEventArgs e)
        {
            if (InvokeRequired)
            {
                Invoke(() => FtpClient_TlsHandshakeCompleted(sender, e));
                return;
            }

            // 记录TLS握手信息到日志
            AppendLog($"TLS握手完成 - 版本: {e.TlsVersion}, 密码套件: {e.CipherSuite}");

            // 更新加密状态标签，显示实际协商的TLS版本
            string versionStr = e.TlsVersion switch
            {
                System.Security.Authentication.SslProtocols.Tls13 => "1.3",
                System.Security.Authentication.SslProtocols.Tls12 => "1.2",
                _ => e.TlsVersion.ToString()
            };
            _lblEncryptionStatus.Text = $"🔒 已加密 (TLS {versionStr})";
            _lblEncryptionStatus.Visible = true;
        }

        private void BtnDisconnect_Click(object? sender, EventArgs e)
        {
            try
            {
                // 1. 停止 Keep-Alive 定时器，避免断开过程中尝试发送 NOOP
                _resilienceManager?.Dispose();
                _resilienceManager = null;

                // 2. 取消所有活跃传输任务（设置 CancellationToken）
                var cancelledTasks = _transferManager?.CancelAllTransfers() ?? new List<TransferTask>();

                // 3. 关闭数据连接，解除 TransferData 中阻塞的 source.Read()
                //    后台传输线程收到 IOException 后会退出 lock 块，释放 CommandLock
                if (cancelledTasks.Count > 0)
                {
                    _ftpClient?.CloseDataConnection();

                    // 等待后台传输任务退出 lock 块（最多 2 秒）
                    var waitStart = Environment.TickCount64;
                    while (Environment.TickCount64 - waitStart < 2000)
                    {
                        bool allDone = true;
                        foreach (var task in cancelledTasks)
                        {
                            if (task.Status == TransferStatus.Transferring)
                            {
                                allDone = false;
                                break;
                            }
                        }
                        if (allDone) break;
                        Thread.Sleep(50);
                    }

                    // 4. 消费服务器因数据连接关闭而发送的 226（或中止后的 426）响应
                    //    必须在 CorrectTransferredBytes 之前处理，否则 GetFileSize(SIZE)
                    //    的 ReadResponse 会读到陈旧的 226，导致校正失败
                    try
                    {
                        _ftpClient?.FinalizeTransfer();
                    }
                    catch { }

                    // 5. 校正 TransferredBytes：查询服务器实际文件大小（SIZE）来修正传输进度，
                    //    防止 TCP 缓冲区数据未送达导致 TransferredBytes 虚高，
                    //    恢复时 REST 位置超过服务器文件大小引发 554 错误
                    CorrectTransferredBytes(cancelledTasks);
                }

                // 5. 保存进度到数据库（此时 TransferredBytes 已校正）
                foreach (var task in cancelledTasks)
                {
                    try { _resumeManager?.SaveProgress(task); } catch { }
                }

                // 6. 安全断开 FTP 连接（此时 CommandLock 已可用，不会发生死锁）
                _ftpClient?.Disconnect();
            }
            catch { }
            finally
            {
                _ftpClient?.Dispose();
                _ftpClient = null;
                _batchTransferManager = null;
                _remoteFileManager = null;
                _transferVerifier = null;
                SetConnectedState(false);
                _lvRemote.Items.Clear();
                _lblRemotePath.Text = "/";
                _currentRemotePath = "/";
                // 断开连接时隐藏加密状态标签
                _lblEncryptionStatus.Visible = false;
                _lblEncryptionStatus.Text = "";
            }
        }

        /// <summary>
        /// 窗口关闭事件 - 保存所有活跃传输任务的进度到数据库，以便下次恢复；保存 UI 状态
        /// </summary>
        private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            // 保存 UI 状态（窗口尺寸/位置、分割器比例、目录路径）
            SaveUiState();

            // 1. 停止 Keep-Alive 定时器
            _resilienceManager?.Dispose();
            _resilienceManager = null;

            // 2. 取消所有活跃传输任务并保存进度
            if (_transferManager != null)
            {
                var activeTasks = _transferManager.ActiveTasks;
                var interruptedTasks = new List<TransferTask>();
                foreach (var task in activeTasks)
                {
                    if (task.Status == TransferStatus.Transferring || task.Status == TransferStatus.Waiting)
                    {
                        // 取消 CTS 以通知后台线程停止
                        _transferManager.CancelTransfer(task);
                        task.Status = TransferStatus.Interrupted; // 覆写为 Interrupted 以便恢复
                        interruptedTasks.Add(task);
                    }
                }

                // 3. 关闭数据连接，解除 TransferData 中阻塞的 source.Read()
                if (interruptedTasks.Count > 0)
                {
                    _ftpClient?.CloseDataConnection();

                    // 等待后台传输任务退出 lock 块（最多 2 秒）
                    var waitStart = Environment.TickCount64;
                    while (Environment.TickCount64 - waitStart < 2000)
                    {
                        bool allDone = true;
                        foreach (var task in interruptedTasks)
                        {
                            if (task.Status == TransferStatus.Transferring)
                            {
                                allDone = false;
                                break;
                            }
                        }
                        if (allDone) break;
                        Thread.Sleep(50);
                    }

                    // 消费服务器因数据连接关闭而发送的 226 响应
                    try { _ftpClient?.FinalizeTransfer(); } catch { }

                    // 4. 校正 TransferredBytes（查询实际文件大小）
                    CorrectTransferredBytes(interruptedTasks);
                }

                // 5. 保存进度到数据库
                foreach (var task in interruptedTasks)
                {
                    try { _resumeManager?.SaveProgress(task); } catch { }
                }
            }

            // 6. 断开FTP连接（此时 CommandLock 已可用）
            try
            {
                _ftpClient?.Disconnect();
                _ftpClient?.Dispose();
            }
            catch { }

            _dbManager?.Dispose();
            _notificationManager?.Dispose();
        }

        /// <summary>
        /// 收集当前 UI 状态并保存到文件
        /// </summary>
        private void SaveUiState()
        {
            try
            {
                var state = new UiState
                {
                    WindowWidth = this.Width,
                    WindowHeight = this.Height,
                    WindowX = this.Location.X,
                    WindowY = this.Location.Y,
                    LastLocalDirectory = _currentLocalPath,
                    LastRemoteDirectory = _currentRemotePath
                };

                // 计算分割器比例
                if (_mainSplitter.Height > 0)
                    state.MainSplitterRatio = (double)_mainSplitter.SplitterDistance / _mainSplitter.Height;
                if (_fileSplitter.Width > 0)
                    state.FileSplitterRatio = (double)_fileSplitter.SplitterDistance / _fileSplitter.Width;
                if (_bottomSplitter.Width > 0)
                    state.BottomSplitterRatio = (double)_bottomSplitter.SplitterDistance / _bottomSplitter.Width;

                // 使用 ClampRatio 确保分割器比例合法
                state.MainSplitterRatio = UiStateManager.ClampRatio(state.MainSplitterRatio);
                state.FileSplitterRatio = UiStateManager.ClampRatio(state.FileSplitterRatio);
                state.BottomSplitterRatio = UiStateManager.ClampRatio(state.BottomSplitterRatio);

                _uiStateManager.Save(state);
            }
            catch
            {
                // 保存失败时静默忽略
            }
        }

        /// <summary>
        /// 连接成功后尝试切换到保存的远程目录路径
        /// </summary>
        private void ApplySavedRemoteDirectory()
        {
            if (_ftpClient == null || string.IsNullOrEmpty(_savedRemoteDirectory) || _savedRemoteDirectory == "/")
                return;

            try
            {
                _ftpClient.ChangeDirectory(_savedRemoteDirectory);
                _currentRemotePath = _savedRemoteDirectory;
            }
            catch
            {
                // 远程目录不存在或无法切换，保留当前目录（通常为根目录）
            }
        }

        #endregion

        #region 本地文件浏览 (Task 11.2)

        private void BtnLocalGo_Click(object? sender, EventArgs e)
        {
            string path = _txtLocalPath.Text.Trim();
            if (Directory.Exists(path))
            {
                _currentLocalPath = path;
                RefreshLocalList();
            }
            else
            {
                MessageBox.Show("目录不存在。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void BtnLocalUp_Click(object? sender, EventArgs e)
        {
            var parent = Directory.GetParent(_currentLocalPath);
            if (parent != null)
            {
                _currentLocalPath = parent.FullName;
                _txtLocalPath.Text = _currentLocalPath;
                RefreshLocalList();
            }
        }

        private void LvLocal_DoubleClick(object? sender, EventArgs e)
        {
            if (_lvLocal.SelectedItems.Count == 0) return;
            var item = _lvLocal.SelectedItems[0];
            string name = item.Text;
            string fullPath = Path.Combine(_currentLocalPath, name);

            if (Directory.Exists(fullPath))
            {
                _currentLocalPath = fullPath;
                _txtLocalPath.Text = _currentLocalPath;
                RefreshLocalList();
            }
            else if (File.Exists(fullPath))
            {
                // 双击本地文件：用系统默认应用打开
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = fullPath,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"无法打开文件: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void RefreshLocalList()
        {
            _lvLocal.Items.Clear();
            _txtLocalPath.Text = _currentLocalPath;

            try
            {
                foreach (var dir in Directory.GetDirectories(_currentLocalPath))
                {
                    var di = new DirectoryInfo(dir);
                    var item = new ListViewItem(di.Name);
                    item.SubItems.Add("<目录>");
                    item.SubItems.Add(di.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                    _lvLocal.Items.Add(item);
                }

                foreach (var file in Directory.GetFiles(_currentLocalPath))
                {
                    var fi = new FileInfo(file);
                    var item = new ListViewItem(fi.Name);
                    item.SubItems.Add(FormatFileSize(fi.Length));
                    item.SubItems.Add(fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                    _lvLocal.Items.Add(item);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"无法访问目录: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        #endregion

        #region 远程文件浏览 (Task 11.3)

        private void BtnRemoteUp_Click(object? sender, EventArgs e)
        {
            try
            {
                if (_ftpClient == null) return;
                _ftpClient.ChangeDirectory("..");
                RefreshRemoteList();
            }
            catch (Exception ex)
            {
                AppendLog($"错误: {ex.Message}");
            }
        }

        private async void LvRemote_DoubleClick(object? sender, EventArgs e)
        {
            if (_lvRemote.SelectedItems.Count == 0 || _ftpClient == null) return;
            var item = _lvRemote.SelectedItems[0];

            if (item.SubItems[1].Text == "<目录>")
            {
                // 目录：进入该目录（保留现有行为）
                try
                {
                    _ftpClient.ChangeDirectory(item.Text);
                    RefreshRemoteList();
                }
                catch (Exception ex)
                {
                    AppendLog($"错误: {ex.Message}");
                }
            }
            else
            {
                // 文件：通过 PreviewDownloader 下载到临时目录并用默认应用打开
                string fileName = item.Text;
                string remotePath = _currentRemotePath.TrimEnd('/') + "/" + fileName;

                AppendLog($"预览下载: {fileName}");

                try
                {
                    // PreviewDownloader.DownloadForPreview 内部调用 TransferManager.StartDownload，
                    // 进度通过已有的 ProgressChanged 事件自动更新传输队列。
                    // 需要在下载开始前将条目添加到传输队列中。
                    string previewLocalPath = Path.Combine(PreviewDownloader.GetPreviewDirectory(), fileName);
                    Directory.CreateDirectory(PreviewDownloader.GetPreviewDirectory());

                    // 先手动添加传输队列条目（StartDownload 后立即添加）
                    var task = _transferManager.StartDownload(_ftpClient, remotePath, previewLocalPath);
                    AddTransferQueueItem(task);

                    // 等待传输完成
                    var tcs = new TaskCompletionSource<bool>();

                    void OnCompleted(object? s, TransferCompletedEventArgs args)
                    {
                        if (args.Task.Id == task.Id)
                        {
                            _transferManager.TransferCompleted -= OnCompleted;
                            _transferManager.TransferError -= OnError;
                            tcs.TrySetResult(true);
                        }
                    }

                    void OnError(object? s, TransferErrorEventArgs args)
                    {
                        if (args.Task.Id == task.Id)
                        {
                            _transferManager.TransferCompleted -= OnCompleted;
                            _transferManager.TransferError -= OnError;
                            tcs.TrySetException(new IOException(
                                $"预览下载失败: {args.Error.Message}", args.Error));
                        }
                    }

                    _transferManager.TransferCompleted += OnCompleted;
                    _transferManager.TransferError += OnError;

                    await tcs.Task;

                    // 下载完成后用默认应用打开
                    PreviewDownloader.OpenWithDefaultApp(previewLocalPath);
                    AppendLog($"已打开预览文件: {fileName}");
                }
                catch (InvalidOperationException ex)
                {
                    // 无默认应用
                    MessageBox.Show(ex.Message, "无法打开文件",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    AppendLog($"预览打开失败: {ex.Message}");
                }
                catch (Exception ex)
                {
                    // 网络/服务器错误 — 删除不完整临时文件
                    string tempFile = Path.Combine(PreviewDownloader.GetPreviewDirectory(), fileName);
                    try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }

                    MessageBox.Show($"预览下载失败: {ex.Message}", "错误",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    AppendLog($"预览下载错误: {ex.Message}");
                }
            }
        }

        private void RefreshRemoteList()
        {
            if (_ftpClient == null) return;

            try
            {
                _currentRemotePath = _ftpClient.GetCurrentDirectory();
                _lblRemotePath.Text = _currentRemotePath;
                _lvRemote.Items.Clear();

                var files = _ftpClient.ListDirectoryMlsd();
                foreach (var file in files)
                {
                    var item = new ListViewItem(file.Name);
                    item.SubItems.Add(file.IsDirectory ? "<目录>" : FormatFileSize(file.Size));
                    item.SubItems.Add(file.LastModified.ToString("yyyy-MM-dd HH:mm"));
                    item.Tag = file;
                    _lvRemote.Items.Add(item);
                }
            }
            catch (Exception ex)
            {
                AppendLog($"刷新远程列表错误: {ex.Message}");
                MessageBox.Show($"获取远程文件列表失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>
        /// 后台线程安全版本的远程列表刷新，通过 CommandLock 排队等待传输完成，
        /// 然后将结果投递到 UI 线程更新显示。不会阻塞 UI 线程。
        /// </summary>
        private void RefreshRemoteListAsync()
        {
            if (_ftpClient == null) return;

            try
            {
                var path = _ftpClient.GetCurrentDirectory();
                var files = _ftpClient.ListDirectoryMlsd();

                BeginInvoke(() =>
                {
                    _currentRemotePath = path;
                    _lblRemotePath.Text = _currentRemotePath;
                    _lvRemote.Items.Clear();

                    foreach (var file in files)
                    {
                        var item = new ListViewItem(file.Name);
                        item.SubItems.Add(file.IsDirectory ? "<目录>" : FormatFileSize(file.Size));
                        item.SubItems.Add(file.LastModified.ToString("yyyy-MM-dd HH:mm"));
                        item.Tag = file;
                        _lvRemote.Items.Add(item);
                    }
                });
            }
            catch
            {
                // 后台刷新失败时静默处理，不弹窗
            }
        }

        #endregion

        #region 下载/上传 (Task 11.4, 11.5)

        private void LvLocal_SelectedIndexChanged(object? sender, EventArgs e)
        {
            UpdateSelectionStatus(_lvLocal, "本地");
        }

        private void LvRemote_SelectedIndexChanged(object? sender, EventArgs e)
        {
            UpdateSelectionStatus(_lvRemote, "远程");
        }

        /// <summary>
        /// 更新状态栏显示选中文件数量和总大小
        /// </summary>
        private void UpdateSelectionStatus(ListView listView, string panelName)
        {
            if (listView.SelectedItems.Count == 0)
            {
                // 重置面板标题
                if (panelName == "本地")
                    _lblLocalTitle.Text = "本地文件";
                else
                    _lblRemoteTitle.Text = "远程文件";
                return;
            }

            int count = listView.SelectedItems.Count;
            long totalSize = 0;

            foreach (ListViewItem item in listView.SelectedItems)
            {
                // 目录计 0 字节
                if (item.SubItems[1].Text == "<目录>")
                    continue;

                // 尝试从 Tag 获取文件大小（远程面板）
                if (item.Tag is FtpFileInfo fileInfo && !fileInfo.IsDirectory)
                {
                    totalSize += fileInfo.Size;
                }
                else
                {
                    // 本地面板 - 从文件系统获取大小
                    string fullPath = Path.Combine(_currentLocalPath, item.Text);
                    if (File.Exists(fullPath))
                    {
                        try
                        {
                            totalSize += new FileInfo(fullPath).Length;
                        }
                        catch { }
                    }
                }
            }

            string sizeText = NotificationManager.FormatFileSize(totalSize);
            if (panelName == "本地")
                _lblLocalTitle.Text = $"本地文件 - {count} 项已选中, 总大小: {sizeText}";
            else
                _lblRemoteTitle.Text = $"远程文件 - {count} 项已选中, 总大小: {sizeText}";
        }

        private async void BtnDownload_Click(object? sender, EventArgs e)
        {
            if (_ftpClient == null) return;

            if (_lvRemote.SelectedItems.Count == 0)
            {
                MessageBox.Show("请先选择要下载的文件。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // 构建 RemoteFileEntry 列表
            var entries = new List<RemoteFileEntry>();
            foreach (ListViewItem item in _lvRemote.SelectedItems)
            {
                var fileInfo = item.Tag as FtpFileInfo;
                string remotePath = _currentRemotePath.TrimEnd('/') + "/" + item.Text;

                entries.Add(new RemoteFileEntry
                {
                    FullPath = remotePath,
                    RelativePath = item.Text,
                    IsDirectory = fileInfo?.IsDirectory ?? (item.SubItems[1].Text == "<目录>"),
                    Size = fileInfo?.Size ?? 0,
                    Depth = 0
                });
            }

            // 使用 BatchTransferManager 进行批量下载
            if (_batchTransferManager != null)
            {
                try
                {
                    _btnDownload.Enabled = false;
                    _btnUpload.Enabled = false;
                    AppendLog($"开始批量下载 {entries.Count} 个项目...");

                    var result = await _batchTransferManager.StartBatchDownloadAsync(entries, _currentLocalPath);

                    AppendLog($"批量下载完成: 成功 {result.SuccessCount}, 失败 {result.FailedCount}");
                    RefreshLocalList();
                }
                catch (Exception ex)
                {
                    AppendLog($"批量下载错误: {ex.Message}");
                    MessageBox.Show($"批量下载失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    _btnDownload.Enabled = true;
                    _btnUpload.Enabled = true;
                }
            }
            else
            {
                // 回退到单文件下载（BatchTransferManager 未初始化时）
                var item = _lvRemote.SelectedItems[0];
                if (item.SubItems[1].Text == "<目录>") return;

                string remotePath = item.Text;
                string localPath = Path.Combine(_currentLocalPath, remotePath);

                var task = _transferManager.StartDownload(_ftpClient, remotePath, localPath);
                AddTransferQueueItem(task);
            }
        }

        private async void BtnUpload_Click(object? sender, EventArgs e)
        {
            if (_ftpClient == null) return;

            if (_lvLocal.SelectedItems.Count == 0)
            {
                MessageBox.Show("请先选择要上传的文件。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // 收集本地文件路径列表
            var localPaths = new List<string>();
            foreach (ListViewItem item in _lvLocal.SelectedItems)
            {
                string fullPath = Path.Combine(_currentLocalPath, item.Text);
                localPaths.Add(fullPath);
            }

            // 使用 BatchTransferManager 进行批量上传
            if (_batchTransferManager != null)
            {
                try
                {
                    _btnUpload.Enabled = false;
                    _btnDownload.Enabled = false;
                    AppendLog($"开始批量上传 {localPaths.Count} 个项目...");

                    var result = await _batchTransferManager.StartBatchUploadAsync(localPaths, _currentRemotePath);

                    AppendLog($"批量上传完成: 成功 {result.SuccessCount}, 失败 {result.FailedCount}");

                    // 上传完成后在后台刷新远程文件列表，避免UI卡死
                    if (_ftpClient != null)
                    {
                        await Task.Run(() => RefreshRemoteListAsync());
                    }
                }
                catch (Exception ex)
                {
                    AppendLog($"批量上传错误: {ex.Message}");
                    MessageBox.Show($"批量上传失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    _btnUpload.Enabled = true;
                    _btnDownload.Enabled = true;
                }
            }
            else
            {
                // 回退到单文件上传（BatchTransferManager 未初始化时）
                var item = _lvLocal.SelectedItems[0];
                if (item.SubItems[1].Text == "<目录>") return;

                string localPath = Path.Combine(_currentLocalPath, item.Text);
                string remotePath = item.Text;

                var task = _transferManager.StartUpload(_ftpClient, localPath, remotePath);
                AddTransferQueueItem(task);
            }
        }

        #endregion

        #region 取消/恢复 (Task 11.6, 11.9)

        private void BtnCancel_Click(object? sender, EventArgs e)
        {
            if (_lvTransferQueue.SelectedItems.Count == 0) return;
            var item = _lvTransferQueue.SelectedItems[0];
            if (item.Tag is TransferTask task)
            {
                _transferManager.CancelTransfer(task);
                _resumeManager?.SaveProgress(task);
                UpdateTransferQueueItem(task);
            }
        }

        private void BtnResume_Click(object? sender, EventArgs e)
        {
            if (_resumeManager == null || _ftpClient == null) return;

            try
            {
                var records = _resumeManager.LoadInterruptedRecords();
                if (records.Count == 0)
                {
                    MessageBox.Show("没有可恢复的传输任务。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                // 恢复所有中断的任务
                int resumed = 0;
                foreach (var record in records)
                {
                    try
                    {
                        // ⚠️ 先删除旧记录，再创建恢复任务。
                        // 因为 ResumeTransfer 会立即在后台线程启动传输，如果传输失败，
                        // TransferError 处理程序会根据错误类型决定是否重新保存进度。
                        // 如果先创建任务再删除，可能出现：任务失败 → SaveProgress → 然后我们删除 →
                        // 导致新保存的进度被误删。
                        _resumeManager.RemoveRecord(record.Id);

                        var task = _resumeManager.ResumeTransfer(record, _ftpClient, _transferManager);
                        AddTransferQueueItem(task);
                        resumed++;
                    }
                    catch (Exception ex)
                    {
                        AppendLog($"恢复任务失败 ({Path.GetFileName(record.LocalFilePath)}): {ex.Message}");
                        // 验证失败（如文件大小不匹配）说明记录已过期
                        // 记录已在上面的 RemoveRecord 中删除，无需再次删除
                    }
                }

                if (resumed > 0)
                {
                    AppendLog($"已恢复 {resumed} 个传输任务。");
                }
                else
                {
                    MessageBox.Show("所有任务恢复失败，请查看日志。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"恢复传输失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        #endregion

        #region 传输进度更新 (Task 11.7)

        private void TransferManager_ProgressChanged(object? sender, TransferProgressEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => TransferManager_ProgressChanged(sender, e));
                return;
            }

            // 如果任务不在传输队列中（批量操作创建的），自动添加
            bool found = false;
            foreach (ListViewItem item in _lvTransferQueue.Items)
            {
                if (item.Tag is TransferTask t && t.Id == e.Task.Id)
                {
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                AddTransferQueueItem(e.Task);
            }

            UpdateTransferQueueItem(e.Task);
        }

        private void TransferManager_TransferCompleted(object? sender, TransferCompletedEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() =>
                {
                    UpdateTransferQueueItem(e.Task);
                    RefreshLocalList();
                });
            }
            else
            {
                UpdateTransferQueueItem(e.Task);
                RefreshLocalList();
            }

            // 传输完成后执行完整性校验
            if (_transferVerifier != null && e.Task.Status == TransferStatus.Completed)
            {
                Task.Run(() =>
                {
                    try
                    {
                        var result = _transferVerifier.Verify(e.Task);
                        if (result.IsSuccess)
                        {
                            BeginInvoke(() => AppendLog($"传输校验通过 [{result.Method}]: {Path.GetFileName(e.Task.LocalPath)}"));
                        }
                        else
                        {
                            BeginInvoke(() => AppendLog($"⚠ 传输校验失败 [{result.Method}]: {Path.GetFileName(e.Task.LocalPath)} - {result.ErrorMessage}"));
                        }
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke(() => AppendLog($"传输校验异常: {Path.GetFileName(e.Task.LocalPath)} - {ex.Message}"));
                    }
                });
            }

            // 在后台线程刷新远程列表，避免阻塞 UI 和占用 CommandLock
            if (_ftpClient != null)
            {
                Task.Run(() =>
                {
                    try
                    {
                        RefreshRemoteListAsync();
                    }
                    catch { }
                });
            }
        }

        private void TransferManager_TransferError(object? sender, TransferErrorEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() =>
                {
                    UpdateTransferQueueItem(e.Task);
                    HandleTransferError(e.Task, e.Error);
                    AppendLog($"传输错误: {e.Error.Message}");
                });
            }
            else
            {
                UpdateTransferQueueItem(e.Task);
                HandleTransferError(e.Task, e.Error);
                AppendLog($"传输错误: {e.Error.Message}");
            }
        }

        /// <summary>
        /// 处理传输错误：永久性错误（如 550 文件不存在、554 REST位置超限）
        /// 删除过期记录而非重新保存，防止下次恢复时重复尝试已无效的断点。
        /// 非永久性错误仍保存进度以便后续恢复。
        /// </summary>
        private void HandleTransferError(TransferTask task, Exception error)
        {
            if (_resumeManager == null) return;

            // 判断是否为永久性错误（重试也无法恢复）
            bool isPermanent = IsPermanentTransferError(error);

            if (isPermanent && task.IsResume)
            {
                // 永久性错误 + 来自断点续传记录 → 删除过期记录
                if (task.SourceRecordId.HasValue)
                {
                    try { _resumeManager.RemoveRecord(task.SourceRecordId.Value); } catch { }
                }
                AppendLog($"  已清理过期断点记录: {Path.GetFileName(task.LocalPath)}");
            }
            else
            {
                // 非永久性错误（网络中断等）→ 保存进度以便下次恢复
                try { _resumeManager.SaveProgress(task); } catch { }
            }
        }

        /// <summary>
        /// 判断传输错误是否为永久性错误（重试不会成功）
        /// </summary>
        private static bool IsPermanentTransferError(Exception error)
        {
            string message = error.Message;
            // 550: 文件/目录不存在
            // 553: 文件名不允许
            // 554: REST位置超过文件大小（远程文件已被修改）
            return message.Contains("550") || message.Contains("553") || message.Contains("554") ||
                   error is FileNotFoundException;
        }

        /// <summary>
        /// 校正传输任务的 TransferredBytes，使其与实际文件大小一致。
        /// 断开数据连接后，部分已 Write 的数据可能仍在 TCP 缓冲区中未送达服务器，
        /// 导致 task.TransferredBytes 虚高。恢复时 REST 偏移超过服务器实际文件大小
        /// 会收到 554 错误，因此需要在保存进度前校正。
        /// - 上传任务：查询服务器上的实际文件大小（SIZE 命令）
        /// - 下载任务：查询本地文件的实际大小
        /// </summary>
        /// <param name="tasks">需要校正的传输任务列表</param>
        private void CorrectTransferredBytes(List<TransferTask> tasks)
        {
            if (_ftpClient == null) return;

            foreach (var task in tasks)
            {
                try
                {
                    if (task.Direction == TransferDirection.Upload)
                    {
                        // 上传：查询服务器上的实际文件大小
                        try
                        {
                            long serverFileSize = _ftpClient.GetFileSize(task.RemotePath);
                            if (serverFileSize < task.TransferredBytes && serverFileSize > 0)
                            {
                                long delta = task.TransferredBytes - serverFileSize;
                                task.TransferredBytes = serverFileSize;
                                AppendLog($"  进度校正 [{Path.GetFileName(task.LocalPath)}]: -{FormatFileSize(delta)} (缓冲区数据未送达)");
                            }
                        }
                        catch
                        {
                            // SIZE 命令失败（如文件不存在），不做校正
                        }
                    }
                    else
                    {
                        // 下载：使用本地文件的实际大小
                        try
                        {
                            if (File.Exists(task.LocalPath))
                            {
                                var fileInfo = new FileInfo(task.LocalPath);
                                if (fileInfo.Length < task.TransferredBytes && fileInfo.Length > 0)
                                {
                                    long delta = task.TransferredBytes - fileInfo.Length;
                                    task.TransferredBytes = fileInfo.Length;
                                    AppendLog($"  进度校正 [{Path.GetFileName(task.LocalPath)}]: -{FormatFileSize(delta)} (缓冲区数据未写入磁盘)");
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        private void AddTransferQueueItem(TransferTask task)
        {
            var item = new ListViewItem(Path.GetFileName(task.LocalPath));
            item.SubItems.Add(task.Direction == TransferDirection.Download ? "下载" : "上传");
            item.SubItems.Add("0%");
            item.SubItems.Add("--");
            item.SubItems.Add("等待中");
            item.Tag = task;
            _lvTransferQueue.Items.Add(item);
        }

        private void UpdateTransferQueueItem(TransferTask task)
        {
            foreach (ListViewItem item in _lvTransferQueue.Items)
            {
                if (item.Tag is TransferTask t && t.Id == task.Id)
                {
                    double percent = task.TotalBytes > 0 ? (double)task.TransferredBytes / task.TotalBytes * 100 : 0;
                    item.SubItems[2].Text = $"{percent:F1}%";

                    // 完成后显示平均速度，传输中显示实时速度
                    if (task.Status == TransferStatus.Completed)
                    {
                        item.SubItems[3].Text = FormatSpeed(task.AverageSpeedBytesPerSecond);
                    }
                    else
                    {
                        item.SubItems[3].Text = FormatSpeed(task.SpeedBytesPerSecond);
                    }

                    item.SubItems[4].Text = task.Status switch
                    {
                        TransferStatus.Waiting => "等待中",
                        TransferStatus.Transferring => "传输中",
                        TransferStatus.Completed => "已完成",
                        TransferStatus.Cancelled => "已取消",
                        TransferStatus.Interrupted => "已中断",
                        _ => task.Status.ToString()
                    };
                    break;
                }
            }
        }

        #endregion

        #region FTP日志 (Task 11.8)

        private void FtpClient_CommandSent(object? sender, FtpLogEventArgs e)
        {
            AppendLog($">>> {e.Message}");
        }

        private void FtpClient_ResponseReceived(object? sender, FtpLogEventArgs e)
        {
            AppendLog($"<<< {e.Message}");
        }

        private void AppendLog(string message)
        {
            if (InvokeRequired)
            {
                Invoke(() => AppendLog(message));
                return;
            }

            _rtbLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
            _rtbLog.ScrollToCaret();

            // Limit log to 1000 lines
            if (_rtbLog.Lines.Length > 1000)
            {
                _rtbLog.Select(0, _rtbLog.GetFirstCharIndexFromLine(100));
                _rtbLog.SelectedText = "";
            }
        }

        /// <summary>
        /// 导出日志按钮点击事件
        /// </summary>
        private void BtnExportLog_Click(object? sender, EventArgs e)
        {
            // 检查日志是否为空
            var logLines = _rtbLog.Lines.Where(l => !string.IsNullOrEmpty(l)).ToArray();
            if (logLines.Length == 0)
            {
                MessageBox.Show("当前没有日志条目可导出。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // 显示保存对话框
            using var saveDialog = new SaveFileDialog
            {
                Filter = "日志文件 (*.log)|*.log|所有文件 (*.*)|*.*",
                DefaultExt = "log",
                FileName = $"FTP_Log_{DateTime.Now:yyyyMMdd}.log"
            };

            if (saveDialog.ShowDialog(this) != DialogResult.OK)
            {
                return; // 用户取消，不做任何操作
            }

            try
            {
                // 将日志面板内容转换为 LogEntry 列表
                var entries = new List<LogEntry>();
                foreach (var line in logLines)
                {
                    // 解析已有的时间戳格式 [HH:mm:ss] message
                    if (line.Length > 10 && line[0] == '[' && line[9] == ']')
                    {
                        var timeStr = line.Substring(1, 8);
                        var msg = line.Substring(11);
                        if (TimeSpan.TryParse(timeStr, out var time))
                        {
                            entries.Add(new LogEntry
                            {
                                Timestamp = DateTime.Today.Add(time),
                                Message = msg
                            });
                            continue;
                        }
                    }
                    // 无法解析时间戳的行直接作为消息
                    entries.Add(new LogEntry
                    {
                        Timestamp = DateTime.Now,
                        Message = line
                    });
                }

                LogExporter.Export(saveDialog.FileName, entries);
                MessageBox.Show($"日志已成功导出到：\n{saveDialog.FileName}", "导出成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导出日志失败：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        #endregion

        #region 书签/历史管理 (Task 9.1)

        /// <summary>
        /// 刷新书签下拉列表
        /// </summary>
        private void RefreshBookmarkDropdown()
        {
            _cmbBookmarks.SelectedIndexChanged -= CmbBookmarks_SelectedIndexChanged;
            _cmbBookmarks.Items.Clear();
            var bookmarks = _bookmarkManager.GetBookmarks();
            foreach (var bm in bookmarks)
            {
                _cmbBookmarks.Items.Add(bm.Name);
            }
            _cmbBookmarks.SelectedIndex = -1;
            _cmbBookmarks.SelectedIndexChanged += CmbBookmarks_SelectedIndexChanged;
        }

        /// <summary>
        /// 刷新历史下拉列表
        /// </summary>
        private void RefreshHistoryDropdown()
        {
            _cmbHistory.SelectedIndexChanged -= CmbHistory_SelectedIndexChanged;
            _cmbHistory.Items.Clear();
            var history = _bookmarkManager.GetHistory();
            foreach (var entry in history)
            {
                _cmbHistory.Items.Add(entry.DisplayText);
            }
            _cmbHistory.SelectedIndex = -1;
            _cmbHistory.SelectedIndexChanged += CmbHistory_SelectedIndexChanged;
        }

        /// <summary>
        /// 选择书签时自动填充连接字段
        /// </summary>
        private void CmbBookmarks_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (_cmbBookmarks.SelectedIndex < 0) return;

            string name = _cmbBookmarks.SelectedItem?.ToString() ?? "";
            var bookmark = _bookmarkManager.GetBookmarkByName(name);
            if (bookmark == null) return;

            _txtHost.Text = bookmark.Host;
            _txtPort.Text = bookmark.Port.ToString();
            _txtUsername.Text = bookmark.Username;
            _txtPassword.Text = "";
            _cmbConnectionMode.SelectedIndex = bookmark.Mode == ConnectionMode.ExplicitFtps ? 1 : 0;
        }

        /// <summary>
        /// 选择历史时自动填充连接字段
        /// </summary>
        private void CmbHistory_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (_cmbHistory.SelectedIndex < 0) return;

            var history = _bookmarkManager.GetHistory();
            if (_cmbHistory.SelectedIndex >= history.Count) return;

            var entry = history[_cmbHistory.SelectedIndex];
            _txtHost.Text = entry.Host;
            _txtPort.Text = entry.Port.ToString();
            _txtUsername.Text = entry.Username;
            _txtPassword.Text = "";
            _cmbConnectionMode.SelectedIndex = entry.Mode == ConnectionMode.ExplicitFtps ? 1 : 0;
        }

        /// <summary>
        /// 保存书签按钮点击
        /// </summary>
        private void BtnSaveBookmark_Click(object? sender, EventArgs e)
        {
            string host = _txtHost.Text.Trim();
            if (string.IsNullOrEmpty(host))
            {
                MessageBox.Show("请先输入服务器地址。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // 弹出输入框要求输入书签名称
            string? bookmarkName = ShowInputDialog("保存书签", "请输入书签名称（最多50字符）:", "");
            if (string.IsNullOrWhiteSpace(bookmarkName)) return;

            if (bookmarkName.Length > 50)
            {
                bookmarkName = bookmarkName.Substring(0, 50);
            }

            // 检查重复
            bool overwrite = false;
            if (_bookmarkManager.BookmarkExists(bookmarkName))
            {
                var result = MessageBox.Show(
                    $"书签\u201C{bookmarkName}\u201D已存在，是否覆盖？",
                    "确认覆盖",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (result != DialogResult.Yes) return;
                overwrite = true;
            }

            if (!int.TryParse(_txtPort.Text, out int port)) port = 21;
            var mode = _cmbConnectionMode.SelectedIndex == 1
                ? ConnectionMode.ExplicitFtps
                : ConnectionMode.PlainFtp;

            var bookmark = new ConnectionBookmark
            {
                Name = bookmarkName,
                Host = host,
                Port = port,
                Username = _txtUsername.Text,
                Mode = mode
            };

            if (_bookmarkManager.SaveBookmark(bookmark, overwrite))
            {
                RefreshBookmarkDropdown();
                AppendLog($"书签已保存: {bookmarkName}");
            }
            else
            {
                MessageBox.Show("保存书签失败，可能已达上限（50条）。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 删除书签右键菜单点击
        /// </summary>
        private void DeleteBookmarkMenuItem_Click(object? sender, EventArgs e)
        {
            if (_cmbBookmarks.SelectedIndex < 0)
            {
                MessageBox.Show("请先选择要删除的书签。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string name = _cmbBookmarks.SelectedItem?.ToString() ?? "";
            var result = MessageBox.Show(
                $"确定要删除书签\u201C{name}\u201D吗？",
                "确认删除",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (result == DialogResult.Yes)
            {
                _bookmarkManager.DeleteBookmark(name);
                RefreshBookmarkDropdown();
                AppendLog($"书签已删除: {name}");
            }
        }

        /// <summary>
        /// 简单输入对话框
        /// </summary>
        private static string? ShowInputDialog(string title, string prompt, string defaultValue)
        {
            using var form = new Form
            {
                Text = title,
                Width = 350,
                Height = 160,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false
            };

            var lblPrompt = new Label { Text = prompt, Left = 10, Top = 15, Width = 320, AutoSize = true };
            var txtInput = new TextBox { Left = 10, Top = 40, Width = 310, Text = defaultValue, MaxLength = 50 };
            var btnOk = new Button { Text = "确定", Left = 160, Top = 80, Width = 75, DialogResult = DialogResult.OK };
            var btnCancel = new Button { Text = "取消", Left = 245, Top = 80, Width = 75, DialogResult = DialogResult.Cancel };

            form.Controls.AddRange(new Control[] { lblPrompt, txtInput, btnOk, btnCancel });
            form.AcceptButton = btnOk;
            form.CancelButton = btnCancel;

            return form.ShowDialog() == DialogResult.OK ? txtInput.Text.Trim() : null;
        }

        #endregion

        #region 远程文件管理操作 (Task 10.2)

        /// <summary>
        /// 打开目录 - 进入选中的远程目录
        /// </summary>
        private void ContextMenu_OpenDirectoryRequested(object? sender, EventArgs e)
        {
            if (_lvRemote.SelectedItems.Count == 0 || _ftpClient == null) return;
            var item = _lvRemote.SelectedItems[0];

            if (item.SubItems[1].Text == "<目录>")
            {
                try
                {
                    _ftpClient.ChangeDirectory(item.Text);
                    RefreshRemoteList();
                }
                catch (Exception ex)
                {
                    AppendLog($"打开目录错误: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 下载请求 - 触发选中项的下载
        /// </summary>
        private void ContextMenu_DownloadRequested(object? sender, string itemName)
        {
            if (_ftpClient == null) return;

            string localPath = Path.Combine(_currentLocalPath, itemName);
            var task = _transferManager.StartDownload(_ftpClient, itemName, localPath);
            AddTransferQueueItem(task);
        }

        /// <summary>
        /// 重命名请求 - 弹出重命名对话框并执行重命名
        /// </summary>
        private void ContextMenu_RenameRequested(object? sender, string itemName)
        {
            if (_ftpClient == null || _remoteFileManager == null) return;

            string? newName = ShowValidatedInputDialog("重命名", "请输入新名称:", itemName);
            if (newName == null) return;

            string currentPath = _currentRemotePath.EndsWith("/")
                ? _currentRemotePath + itemName
                : _currentRemotePath + "/" + itemName;
            string newPath = _currentRemotePath.EndsWith("/")
                ? _currentRemotePath + newName
                : _currentRemotePath + "/" + newName;

            try
            {
                var result = _remoteFileManager.Rename(currentPath, newPath);
                if (result.Success)
                {
                    AppendLog($"重命名成功: {itemName} → {newName}");
                    RefreshRemoteList();
                }
                else
                {
                    AppendLog($"重命名失败: {itemName}, 响应码: {result.ResponseCode}, {result.Message}");
                    MessageBox.Show($"重命名失败: {result.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                AppendLog($"重命名错误: {ex.Message}");
                MessageBox.Show($"重命名错误: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 删除请求 - 弹出确认对话框并执行删除
        /// </summary>
        private void ContextMenu_DeleteRequested(object? sender, string itemName)
        {
            if (_ftpClient == null || _remoteFileManager == null) return;

            // 判断选中项是文件还是目录
            bool isDirectory = false;
            if (_lvRemote.SelectedItems.Count > 0)
            {
                var selectedItem = _lvRemote.SelectedItems[0];
                var fileInfo = selectedItem.Tag as FtpFileInfo;
                isDirectory = fileInfo?.IsDirectory ?? (selectedItem.SubItems[1].Text == "<目录>");
            }

            string typeText = isDirectory ? "目录" : "文件";
            string warningText = isDirectory
                ? $"确认删除目录 '{itemName}'？\n\n警告：此操作将递归删除目录内所有内容！"
                : $"确认删除文件 '{itemName}'？";

            var dialogResult = MessageBox.Show(
                warningText,
                $"确认删除{typeText}",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (dialogResult != DialogResult.Yes) return;

            try
            {
                RemoteOperationResult result;
                if (isDirectory)
                {
                    result = _remoteFileManager.DeleteDirectoryRecursive(
                        _currentRemotePath.EndsWith("/")
                            ? _currentRemotePath + itemName
                            : _currentRemotePath + "/" + itemName);
                }
                else
                {
                    result = _remoteFileManager.DeleteFile(
                        _currentRemotePath.EndsWith("/")
                            ? _currentRemotePath + itemName
                            : _currentRemotePath + "/" + itemName);
                }

                if (result.Success)
                {
                    AppendLog($"删除成功: {itemName}");
                    RefreshRemoteList();
                }
                else
                {
                    AppendLog($"删除失败: {itemName}, 响应码: {result.ResponseCode}, {result.Message}");
                    MessageBox.Show($"删除失败: {result.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshRemoteList();
                }
            }
            catch (Exception ex)
            {
                AppendLog($"删除错误: {ex.Message}");
                MessageBox.Show($"删除错误: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                RefreshRemoteList();
            }
        }

        /// <summary>
        /// 新建文件夹请求 - 弹出输入对话框并创建目录
        /// </summary>
        private void ContextMenu_CreateDirectoryRequested(object? sender, EventArgs e)
        {
            if (_ftpClient == null || _remoteFileManager == null) return;

            string? dirName = ShowValidatedInputDialog("新建文件夹", "请输入文件夹名称:", "");
            if (dirName == null) return;

            string remotePath = _currentRemotePath.EndsWith("/")
                ? _currentRemotePath + dirName
                : _currentRemotePath + "/" + dirName;

            try
            {
                var result = _remoteFileManager.CreateDirectory(remotePath);
                if (result.Success)
                {
                    AppendLog($"创建目录成功: {dirName}");
                    RefreshRemoteList();
                }
                else
                {
                    AppendLog($"创建目录失败: {dirName}, 响应码: {result.ResponseCode}, {result.Message}");
                    MessageBox.Show($"创建目录失败: {result.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                AppendLog($"创建目录错误: {ex.Message}");
                MessageBox.Show($"创建目录错误: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 刷新请求 - 刷新远程文件列表
        /// </summary>
        private void ContextMenu_RefreshRequested(object? sender, EventArgs e)
        {
            RefreshRemoteList();
        }

        /// <summary>
        /// 带验证的输入对话框 - 名称不能为空且不能包含 / 或 \ 字符
        /// 验证失败时保持对话框打开
        /// </summary>
        /// <returns>通过验证的输入值，取消时返回 null</returns>
        private static string? ShowValidatedInputDialog(string title, string prompt, string defaultValue)
        {
            using var form = new Form
            {
                Text = title,
                Width = 380,
                Height = 180,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false
            };

            var lblPrompt = new Label { Text = prompt, Left = 10, Top = 15, Width = 340, AutoSize = true };
            var txtInput = new TextBox { Left = 10, Top = 40, Width = 340, Text = defaultValue };
            var lblError = new Label
            {
                Left = 10,
                Top = 68,
                Width = 340,
                Height = 20,
                ForeColor = Color.Red,
                Text = "",
                Visible = false
            };
            var btnOk = new Button { Text = "确定", Left = 190, Top = 95, Width = 75, Height = 28 };
            var btnCancel = new Button { Text = "取消", Left = 275, Top = 95, Width = 75, Height = 28, DialogResult = DialogResult.Cancel };

            btnOk.Click += (s, e) =>
            {
                string value = txtInput.Text.Trim();
                if (string.IsNullOrEmpty(value))
                {
                    lblError.Text = "名称不能为空";
                    lblError.Visible = true;
                    return;
                }
                if (value.Contains('/') || value.Contains('\\'))
                {
                    lblError.Text = "名称不能包含 / 或 \\ 字符";
                    lblError.Visible = true;
                    return;
                }
                form.DialogResult = DialogResult.OK;
                form.Close();
            };

            form.Controls.AddRange(new Control[] { lblPrompt, txtInput, lblError, btnOk, btnCancel });
            form.AcceptButton = btnOk;
            form.CancelButton = btnCancel;

            return form.ShowDialog() == DialogResult.OK ? txtInput.Text.Trim() : null;
        }

        #endregion



        #region 拖拽传输处理 (Task 10.3)

        /// <summary>
        /// 拖拽上传请求 - 从本地拖拽到远程
        /// </summary>
        private async void DragDrop_UploadRequested(object? sender, DragTransferEventArgs e)
        {
            if (_ftpClient == null || e.Items.Count == 0) return;

            // 构建完整的本地路径列表
            var localPaths = new List<string>();
            foreach (var item in e.Items)
            {
                string fullPath = Path.IsPathRooted(item) ? item : Path.Combine(_currentLocalPath, item);
                localPaths.Add(fullPath);
            }

            // 确保 BatchTransferManager 已初始化
            EnsureBatchTransferManager();

            if (_batchTransferManager == null) return;

            var batchId = Guid.NewGuid().ToString();
            _notificationManager?.BeginBatch(batchId);
            AppendLog($"开始批量上传: {localPaths.Count} 个项目");

            try
            {
                var result = await _batchTransferManager.StartBatchUploadAsync(localPaths, _currentRemotePath);
                AppendLog($"批量上传完成 - 成功: {result.SuccessCount}, 失败: {result.FailedCount}");

                // 刷新远程列表
                if (_ftpClient != null)
                {
                    await Task.Run(() => RefreshRemoteListAsync());
                }
            }
            catch (Exception ex)
            {
                AppendLog($"批量上传错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 拖拽下载请求 - 从远程拖拽到本地
        /// </summary>
        private async void DragDrop_DownloadRequested(object? sender, DragTransferEventArgs e)
        {
            if (_ftpClient == null || e.Items.Count == 0) return;

            // 根据拖拽项构建 RemoteFileEntry 列表
            var remoteEntries = new List<RemoteFileEntry>();
            foreach (var item in e.Items)
            {
                // 在远程 ListView 中查找对应的 FtpFileInfo
                FtpFileInfo? fileInfo = null;
                foreach (ListViewItem lvItem in _lvRemote.Items)
                {
                    if (lvItem.Tag is FtpFileInfo info && info.Name == item)
                    {
                        fileInfo = info;
                        break;
                    }
                }

                string remotePath = item.StartsWith("/")
                    ? item
                    : (_currentRemotePath.TrimEnd('/') + "/" + item);

                remoteEntries.Add(new RemoteFileEntry
                {
                    FullPath = remotePath,
                    RelativePath = Path.GetFileName(remotePath.TrimEnd('/')),
                    IsDirectory = fileInfo?.IsDirectory ?? false,
                    Size = fileInfo?.Size ?? 0,
                    Depth = 0
                });
            }

            // 确保 BatchTransferManager 已初始化
            EnsureBatchTransferManager();

            if (_batchTransferManager == null) return;

            var batchId = Guid.NewGuid().ToString();
            _notificationManager?.BeginBatch(batchId);
            AppendLog($"开始批量下载: {remoteEntries.Count} 个项目");

            try
            {
                var result = await _batchTransferManager.StartBatchDownloadAsync(remoteEntries, _currentLocalPath);
                AppendLog($"批量下载完成 - 成功: {result.SuccessCount}, 失败: {result.FailedCount}");

                // 刷新本地列表
                if (InvokeRequired)
                    BeginInvoke(RefreshLocalList);
                else
                    RefreshLocalList();
            }
            catch (Exception ex)
            {
                AppendLog($"批量下载错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 确保 BatchTransferManager 和 RemoteFileManager 已初始化（需要 FTP 连接）
        /// </summary>
        private void EnsureBatchTransferManager()
        {
            if (_batchTransferManager != null && _remoteFileManager != null) return;
            if (_ftpClient == null) return;

            _remoteFileManager ??= new RemoteFileManager(_ftpClient);
            _batchTransferManager ??= new BatchTransferManager(_ftpClient, _transferManager, _remoteFileManager);
            _batchTransferManager.BatchProgressChanged += BatchTransferManager_BatchProgressChanged;
            _batchTransferManager.BatchCompleted += BatchTransferManager_BatchCompleted;
        }

        /// <summary>
        /// 批量进度变更处理
        /// </summary>
        private void BatchTransferManager_BatchProgressChanged(object? sender, BatchProgressEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => BatchTransferManager_BatchProgressChanged(sender, e));
                return;
            }

            AppendLog($"批量进度: {e.CompletedItems}/{e.TotalItems} - {e.CurrentFileName}");
        }

        /// <summary>
        /// 批量操作完成处理
        /// </summary>
        private void BatchTransferManager_BatchCompleted(object? sender, BatchCompletedEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => BatchTransferManager_BatchCompleted(sender, e));
                return;
            }

            _notificationManager?.EndBatch(e.Result.BatchId, e.Result);
        }

        /// <summary>
        /// 传输完成通知处理（单文件通知）
        /// </summary>
        private void NotificationManager_TransferCompleted(object? sender, TransferCompletedEventArgs e)
        {
            _notificationManager?.NotifyTransferCompleted(e.Task);
        }

        #endregion

        #region 键盘快捷键处理

        /// <summary>
        /// 本地面板键盘事件 - Delete 键删除选中文件/文件夹
        /// </summary>
        private void LvLocal_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete && _lvLocal.SelectedItems.Count > 0)
            {
                e.Handled = true;
                DeleteSelectedLocalItems();
            }
            else if (e.KeyCode == Keys.F2 && _lvLocal.SelectedItems.Count == 1)
            {
                e.Handled = true;
                RenameSelectedLocalItem();
            }
        }

        /// <summary>
        /// 远程面板键盘事件 - Delete 键删除选中文件/文件夹
        /// </summary>
        private void LvRemote_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete && _lvRemote.SelectedItems.Count > 0)
            {
                e.Handled = true;
                DeleteSelectedRemoteItems();
            }
            else if (e.KeyCode == Keys.F2 && _lvRemote.SelectedItems.Count == 1)
            {
                e.Handled = true;
                var item = _lvRemote.SelectedItems[0];
                ContextMenu_RenameRequested(this, item.Text);
            }
        }

        /// <summary>
        /// 删除选中的本地文件/文件夹
        /// </summary>
        private void DeleteSelectedLocalItems()
        {
            var items = _lvLocal.SelectedItems;
            int count = items.Count;

            string message = count == 1
                ? $"确认删除 '{items[0].Text}'？"
                : $"确认删除选中的 {count} 个项目？";

            var result = MessageBox.Show(message, "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (result != DialogResult.Yes) return;

            int deleted = 0;
            foreach (ListViewItem item in items)
            {
                string fullPath = Path.Combine(_currentLocalPath, item.Text);
                try
                {
                    if (Directory.Exists(fullPath))
                    {
                        Directory.Delete(fullPath, true);
                        deleted++;
                    }
                    else if (File.Exists(fullPath))
                    {
                        File.Delete(fullPath);
                        deleted++;
                    }
                }
                catch (Exception ex)
                {
                    AppendLog($"删除失败: {item.Text} - {ex.Message}");
                }
            }

            AppendLog($"本地删除完成: {deleted}/{count} 项已删除");
            RefreshLocalList();
        }

        /// <summary>
        /// 重命名选中的本地文件/文件夹
        /// </summary>
        private void RenameSelectedLocalItem()
        {
            if (_lvLocal.SelectedItems.Count != 1) return;
            var item = _lvLocal.SelectedItems[0];
            string oldName = item.Text;
            string oldPath = Path.Combine(_currentLocalPath, oldName);

            string? newName = ShowValidatedInputDialog("重命名", "请输入新名称:", oldName);
            if (newName == null || newName == oldName) return;

            string newPath = Path.Combine(_currentLocalPath, newName);

            try
            {
                if (Directory.Exists(oldPath))
                    Directory.Move(oldPath, newPath);
                else if (File.Exists(oldPath))
                    File.Move(oldPath, newPath);

                AppendLog($"本地重命名: {oldName} → {newName}");
                RefreshLocalList();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"重命名失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 批量删除选中的远程文件/文件夹
        /// </summary>
        private void DeleteSelectedRemoteItems()
        {
            if (_ftpClient == null || _remoteFileManager == null) return;

            var items = _lvRemote.SelectedItems;
            int count = items.Count;

            string message = count == 1
                ? $"确认删除 '{items[0].Text}'？"
                : $"确认删除选中的 {count} 个项目？\n\n警告：目录将被递归删除！";

            var result = MessageBox.Show(message, "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (result != DialogResult.Yes) return;

            int deleted = 0;
            foreach (ListViewItem item in items)
            {
                var fileInfo = item.Tag as FtpFileInfo;
                bool isDir = fileInfo?.IsDirectory ?? (item.SubItems[1].Text == "<目录>");
                string remotePath = _currentRemotePath.TrimEnd('/') + "/" + item.Text;

                try
                {
                    RemoteOperationResult opResult;
                    if (isDir)
                        opResult = _remoteFileManager.DeleteDirectoryRecursive(remotePath);
                    else
                        opResult = _remoteFileManager.DeleteFile(remotePath);

                    if (opResult.Success)
                        deleted++;
                    else
                        AppendLog($"删除失败: {item.Text} - 响应码 {opResult.ResponseCode}");
                }
                catch (Exception ex)
                {
                    AppendLog($"删除错误: {item.Text} - {ex.Message}");
                }
            }

            AppendLog($"远程删除完成: {deleted}/{count} 项已删除");
            RefreshRemoteList();
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 从appsettings.json加载ResilienceSettings配置
        /// </summary>
        private static ResilienceSettings LoadResilienceSettings()
        {
            try
            {
                string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
                if (!File.Exists(configPath)) return new ResilienceSettings();

                string json = File.ReadAllText(configPath);
                using var doc = JsonDocument.Parse(json);

                if (!doc.RootElement.TryGetProperty("ResilienceSettings", out var section))
                    return new ResilienceSettings();

                var settings = new ResilienceSettings();

                if (section.TryGetProperty("AutoReconnect", out var ar))
                {
                    settings = settings with
                    {
                        AutoReconnect = new AutoReconnectSettings
                        {
                            Enabled = ar.TryGetProperty("Enabled", out var e) && e.GetBoolean(),
                            MaxRetries = ar.TryGetProperty("MaxRetries", out var mr) ? mr.GetInt32() : 3,
                            BaseDelaySeconds = ar.TryGetProperty("BaseDelaySeconds", out var bd) ? bd.GetInt32() : 2
                        }
                    };
                }

                if (section.TryGetProperty("KeepAlive", out var ka))
                {
                    settings = settings with
                    {
                        KeepAlive = new KeepAliveSettings
                        {
                            Enabled = ka.TryGetProperty("Enabled", out var e) && e.GetBoolean(),
                            IntervalSeconds = ka.TryGetProperty("IntervalSeconds", out var i) ? i.GetInt32() : 30
                        }
                    };
                }

                if (section.TryGetProperty("TransferVerification", out var tv))
                {
                    var mode = VerificationMode.HashPreferred;
                    if (tv.TryGetProperty("Mode", out var m))
                    {
                        var modeStr = m.GetString();
                        if (Enum.TryParse<VerificationMode>(modeStr, true, out var parsed))
                            mode = parsed;
                    }
                    settings = settings with
                    {
                        TransferVerification = new TransferVerificationSettings { Mode = mode }
                    };
                }

                if (section.TryGetProperty("LargeFileBuffer", out var lb))
                {
                    var bufMode = BufferMode.Dynamic;
                    if (lb.TryGetProperty("Mode", out var bm))
                    {
                        var bmStr = bm.GetString();
                        if (Enum.TryParse<BufferMode>(bmStr, true, out var parsed))
                            bufMode = parsed;
                    }
                    int? fixedSize = null;
                    if (lb.TryGetProperty("FixedBufferSizeKB", out var fs) && fs.ValueKind == JsonValueKind.Number)
                    {
                        fixedSize = fs.GetInt32();
                    }
                    settings = settings with
                    {
                        LargeFileBuffer = new LargeFileBufferSettings { Mode = bufMode, FixedBufferSizeKB = fixedSize }
                    };
                }

                return settings;
            }
            catch
            {
                return new ResilienceSettings();
            }
        }

        /// <summary>
        /// 传输校验失败事件处理 - 在日志面板中显示校验失败详情
        /// </summary>
        private void TransferVerifier_VerificationFailed(object? sender, VerificationFailedEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => TransferVerifier_VerificationFailed(sender, e));
                return;
            }

            string fileName = Path.GetFileName(e.Task.LocalPath);
            AppendLog($"⚠ 校验失败 [{e.Result.Method}] {fileName}: 期望={e.Result.ExpectedValue}, 实际={e.Result.ActualValue}");
        }

        /// <summary>
        /// 重连尝试中事件处理
        /// </summary>
        private void ResilienceManager_ReconnectAttempting(object? sender, ReconnectEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => ResilienceManager_ReconnectAttempting(sender, e));
                return;
            }

            AppendLog($"🔄 正在尝试重连... (第 {e.AttemptNumber}/{e.MaxRetries} 次)");
        }

        /// <summary>
        /// 重连成功事件处理
        /// </summary>
        private void ResilienceManager_ReconnectSucceeded(object? sender, ReconnectEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => ResilienceManager_ReconnectSucceeded(sender, e));
                return;
            }

            AppendLog($"✅ 重连成功 (第 {e.AttemptNumber} 次尝试)");
        }

        /// <summary>
        /// 重连失败事件处理
        /// </summary>
        private void ResilienceManager_ReconnectFailed(object? sender, ReconnectEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => ResilienceManager_ReconnectFailed(sender, e));
                return;
            }

            AppendLog($"❌ 重连失败，已尝试 {e.MaxRetries} 次");
        }

        /// <summary>
        /// 目录回退事件处理
        /// </summary>
        private void ResilienceManager_DirectoryFallback(object? sender, DirectoryFallbackEventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => ResilienceManager_DirectoryFallback(sender, e));
                return;
            }

            AppendLog($"⚠ 无法恢复目录 '{e.OriginalDirectory}'，已回退到 '{e.FallbackDirectory}'");
        }

        private static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} MB";
            return $"{bytes / (1024.0 * 1024 * 1024):F2} GB";
        }

        private static string FormatSpeed(double bytesPerSecond)
        {
            if (bytesPerSecond <= 0) return "--";
            if (bytesPerSecond < 1024) return $"{bytesPerSecond:F0} B/s";
            if (bytesPerSecond < 1024 * 1024) return $"{bytesPerSecond / 1024:F1} KB/s";
            return $"{bytesPerSecond / (1024 * 1024):F1} MB/s";
        }

        #endregion
    }
}
