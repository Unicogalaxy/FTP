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
        private ResumeManager? _resumeManager;
        private DatabaseManager? _dbManager;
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

        public MainForm()
        {
            InitializeControls();
            SetConnectedState(false);
            InitializeBusinessLogic();
            InitializeEventHandlers();
            RefreshLocalList();
            this.Load += (s, e) => AdjustSplitters();
        }

        private void AdjustSplitters()
        {
            // Set splitter distances after the form has its final size
            foreach (Control c in this.Controls)
            {
                SetSplitterDistances(c);
            }
        }

        private void SetSplitterDistances(Control control)
        {
            if (control is SplitContainer sc)
            {
                try
                {
                    if (sc.Orientation == Orientation.Horizontal)
                        sc.SplitterDistance = (int)(sc.Height * 0.6);
                    else
                        sc.SplitterDistance = (int)(sc.Width * 0.5);
                }
                catch { }

                SetSplitterDistances(sc.Panel1);
                SetSplitterDistances(sc.Panel2);
            }
            else
            {
                foreach (Control child in control.Controls)
                    SetSplitterDistances(child);
            }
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
                Height = 45,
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
            _cmbConnectionMode.Items.AddRange(new object[] { "FTP（明文）", "FTPS（显式TLS）" });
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

            // === 主体区域：使用SplitContainer分上下两部分 ===
            var mainSplitter = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                Panel1MinSize = 50,
                Panel2MinSize = 50
            };

            // === 上半部分：本地 | 操作按钮 | 远程 ===
            var fileSplitter = new SplitContainer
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
                GridLines = true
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
                GridLines = true
            };
            _lvRemote.Columns.Add("文件名", 200);
            _lvRemote.Columns.Add("大小", 80, HorizontalAlignment.Right);
            _lvRemote.Columns.Add("修改时间", 130);

            remotePanel.Controls.Add(_lvRemote);
            remotePanel.Controls.Add(remotePathPanel);
            remotePanel.Controls.Add(_lblRemoteTitle);

            fileSplitter.Panel1.Controls.Add(leftPanel);
            fileSplitter.Panel2.Controls.Add(remotePanel);

            mainSplitter.Panel1.Controls.Add(fileSplitter);

            // === 下半部分：传输队列 | 日志 (Task 10.6, 10.7) ===
            var bottomSplitter = new SplitContainer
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

            _rtbLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BackColor = Color.White,
                Font = new Font("Consolas", 9)
            };

            logPanel.Controls.Add(_rtbLog);
            logPanel.Controls.Add(lblLogTitle);

            bottomSplitter.Panel1.Controls.Add(transferPanel);
            bottomSplitter.Panel2.Controls.Add(logPanel);

            mainSplitter.Panel2.Controls.Add(bottomSplitter);

            // === 将控件添加到窗体 ===
            this.Controls.Add(mainSplitter);
            this.Controls.Add(_connectionPanel);
        }

        #region 业务逻辑初始化

        private void InitializeBusinessLogic()
        {
            _transferManager = new TransferManager();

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
                        _cmbConnectionMode.SelectedIndex = modeStr == "ExplicitFtps" ? 1 : 0;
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
                string modeStr = _cmbConnectionMode.SelectedIndex == 1 ? "ExplicitFtps" : "PlainFtp";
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
            _btnRemoteUp.Click += BtnRemoteUp_Click;
            _lvRemote.DoubleClick += LvRemote_DoubleClick;
            _btnDownload.Click += BtnDownload_Click;
            _btnUpload.Click += BtnUpload_Click;
            _btnCancel.Click += BtnCancel_Click;
            _btnResume.Click += BtnResume_Click;
            _chkAcceptSelfSigned.CheckedChanged += ChkAcceptSelfSigned_CheckedChanged;

            _transferManager.ProgressChanged += TransferManager_ProgressChanged;
            _transferManager.TransferCompleted += TransferManager_TransferCompleted;
            _transferManager.TransferError += TransferManager_TransferError;
        }

        #endregion

        #region 连接事件处理 (Task 11.1)

        /// <summary>
        /// 连接模式下拉框选择变更事件 - 选择FTPS时显示复选框，选择FTP时隐藏
        /// </summary>
        private void CmbConnectionMode_SelectedIndexChanged(object? sender, EventArgs e)
        {
            bool isFtps = _cmbConnectionMode.SelectedIndex == 1;
            _chkAcceptSelfSigned.Visible = isFtps;

            // 若非FTPS模式，隐藏加密状态标签
            if (!isFtps)
            {
                _lblEncryptionStatus.Visible = false;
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
                var connectionMode = _cmbConnectionMode.SelectedIndex == 1
                    ? ConnectionMode.ExplicitFtps
                    : ConnectionMode.PlainFtp;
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

                SetConnectedState(true);

                // 若FTPS模式连接成功，显示加密状态标签
                if (connectionMode == ConnectionMode.ExplicitFtps && _ftpClient.IsTlsActive)
                {
                    var tlsVersion = _ftpClient.TlsSettings.EnabledProtocols.HasFlag(
                        System.Security.Authentication.SslProtocols.Tls13)
                        ? "1.3" : "1.2";
                    // 优先使用实际协商的TLS版本（通过事件获取）
                    _lblEncryptionStatus.Text = $"🔒 已加密 (TLS)";
                    _lblEncryptionStatus.Visible = true;
                    AppendLog($"连接模式: FTPS - 已加密");
                }
                else
                {
                    _lblEncryptionStatus.Visible = false;
                    AppendLog("连接模式: 纯文本FTP");
                }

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
                _ftpClient?.Disconnect();
            }
            catch { }
            finally
            {
                _ftpClient?.Dispose();
                _ftpClient = null;
                SetConnectedState(false);
                _lvRemote.Items.Clear();
                _lblRemotePath.Text = "/";
                _currentRemotePath = "/";
                // 断开连接时隐藏加密状态标签
                _lblEncryptionStatus.Visible = false;
                _lblEncryptionStatus.Text = "";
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

        private void LvRemote_DoubleClick(object? sender, EventArgs e)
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
                    AppendLog($"错误: {ex.Message}");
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

                var files = _ftpClient.ListDirectory();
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

        #endregion

        #region 下载/上传 (Task 11.4, 11.5)

        private void BtnDownload_Click(object? sender, EventArgs e)
        {
            if (_lvRemote.SelectedItems.Count == 0 || _ftpClient == null) return;
            var item = _lvRemote.SelectedItems[0];
            if (item.SubItems[1].Text == "<目录>") return;

            string remotePath = item.Text;
            string localPath = Path.Combine(_currentLocalPath, remotePath);

            var task = _transferManager.StartDownload(_ftpClient, remotePath, localPath);
            AddTransferQueueItem(task);
        }

        private void BtnUpload_Click(object? sender, EventArgs e)
        {
            if (_lvLocal.SelectedItems.Count == 0 || _ftpClient == null) return;
            var item = _lvLocal.SelectedItems[0];
            if (item.SubItems[1].Text == "<目录>") return;

            string localPath = Path.Combine(_currentLocalPath, item.Text);
            string remotePath = item.Text;

            var task = _transferManager.StartUpload(_ftpClient, localPath, remotePath);
            AddTransferQueueItem(task);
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

                // Resume the first interrupted record
                var record = records[0];
                var task = _resumeManager.ResumeTransfer(record, _ftpClient, _transferManager);
                AddTransferQueueItem(task);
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
                Invoke(() => UpdateTransferQueueItem(e.Task));
            }
            else
            {
                UpdateTransferQueueItem(e.Task);
            }
        }

        private void TransferManager_TransferCompleted(object? sender, TransferCompletedEventArgs e)
        {
            if (InvokeRequired)
            {
                Invoke(() =>
                {
                    UpdateTransferQueueItem(e.Task);
                    RefreshLocalList();
                    if (_ftpClient != null) RefreshRemoteList();
                });
            }
            else
            {
                UpdateTransferQueueItem(e.Task);
                RefreshLocalList();
            }
        }

        private void TransferManager_TransferError(object? sender, TransferErrorEventArgs e)
        {
            if (InvokeRequired)
            {
                Invoke(() =>
                {
                    UpdateTransferQueueItem(e.Task);
                    _resumeManager?.SaveProgress(e.Task);
                    AppendLog($"传输错误: {e.Error.Message}");
                });
            }
            else
            {
                UpdateTransferQueueItem(e.Task);
                AppendLog($"传输错误: {e.Error.Message}");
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
                    item.SubItems[3].Text = FormatSpeed(task.SpeedBytesPerSecond);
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

        #endregion

        #region 辅助方法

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
