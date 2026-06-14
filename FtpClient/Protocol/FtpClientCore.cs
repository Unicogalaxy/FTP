using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using FtpClient.Business;
using FtpClient.Models;

namespace FtpClient.Protocol
{
    /// <summary>
    /// FTP日志事件参数
    /// </summary>
    public class FtpLogEventArgs : EventArgs
    {
        public string Message { get; set; } = string.Empty;
    }

    /// <summary>
    /// TLS握手完成事件参数 - 携带TLS版本和密码套件信息
    /// </summary>
    public class TlsHandshakeEventArgs : EventArgs
    {
        /// <summary>
        /// 协商的TLS协议版本
        /// </summary>
        public SslProtocols TlsVersion { get; set; }

        /// <summary>
        /// 协商的密码套件
        /// </summary>
        public string? CipherSuite { get; set; }

        /// <summary>
        /// 描述信息
        /// </summary>
        public string Message { get; set; } = string.Empty;
    }

    /// <summary>
    /// FTP客户端核心类 - 集成CommandBuilder、ResponseParser、DataConnectionManager和FileListParser
    /// 实现完整的FTP协议交互，使用状态机管理连接生命周期
    /// </summary>
    public class FtpClientCore : IDisposable
    {
        private TcpClient? _controlClient;
        private StreamReader? _reader;
        private StreamWriter? _writer;
        private readonly DataConnectionManager _dataConnectionManager;
        private TlsManager? _tlsManager;
        private string? _host;
        private string? _username;
        private string? _password;
        private int _port;
        private bool _disposed;
        private readonly object _commandLock = new object();

        /// <summary>
        /// 控制连接命令锁 - 确保同一时间只有一个线程可以发送命令和读取响应。
        /// 调用方在需要原子执行多个命令序列时应使用此锁（如完整的传输流程）。
        /// </summary>
        public object CommandLock => _commandLock;

        /// <summary>
        /// 当前连接的主机地址
        /// </summary>
        public string? Host => _host;

        /// <summary>
        /// 当前连接的端口号
        /// </summary>
        public int Port => _port;

        /// <summary>
        /// 存储的用户名（供重连使用）
        /// </summary>
        internal string? StoredUsername => _username;

        /// <summary>
        /// 存储的密码（供重连使用）
        /// </summary>
        internal string? StoredPassword => _password;

        /// <summary>
        /// 当前连接状态
        /// </summary>
        public FtpConnectionState State { get; private set; } = FtpConnectionState.Disconnected;

        /// <summary>
        /// 控制连接是否已建立
        /// </summary>
        public bool IsConnected => _controlClient?.Connected ?? false;

        /// <summary>
        /// FTP连接模式（纯文本或FTPS）
        /// </summary>
        public ConnectionMode Mode { get; set; } = ConnectionMode.PlainFtp;

        /// <summary>
        /// TLS配置
        /// </summary>
        public TlsSettings TlsSettings { get; set; } = new TlsSettings();

        /// <summary>
        /// 当前TLS是否已激活（控制连接已加密）
        /// </summary>
        public bool IsTlsActive => _tlsManager?.IsTlsActive ?? false;

        /// <summary>
        /// UTF-8 编码是否已协商激活
        /// </summary>
        public bool IsUtf8Active { get; private set; }

        /// <summary>
        /// 命令编码（UTF-8 协商成功时为 UTF-8，否则为 ASCII）
        /// 影响后续所有命令发送和数据通道读取
        /// </summary>
        public Encoding CommandEncoding { get; private set; } = Encoding.ASCII;

        /// <summary>
        /// FTP命令发送事件（用于日志记录）
        /// </summary>
        public event EventHandler<FtpLogEventArgs>? CommandSent;

        /// <summary>
        /// FTP响应接收事件（用于日志记录）
        /// </summary>
        public event EventHandler<FtpLogEventArgs>? ResponseReceived;

        /// <summary>
        /// TLS握手完成事件（携带TLS版本和密码套件信息）
        /// </summary>
        public event EventHandler<TlsHandshakeEventArgs>? TlsHandshakeCompleted;

        public FtpClientCore()
        {
            _dataConnectionManager = new DataConnectionManager();
        }

        /// <summary>
        /// 连接到FTP服务器（TCP连接，读取220欢迎消息）
        /// </summary>
        /// <param name="host">服务器地址</param>
        /// <param name="port">服务器端口</param>
        /// <param name="timeoutMs">连接超时（毫秒），默认10000</param>
        /// <returns>连接是否成功</returns>
        public bool Connect(string host, int port, int timeoutMs = 10000)
        {
            if (State != FtpConnectionState.Disconnected)
                throw new InvalidOperationException("已经存在活跃连接，请先断开。");

            State = FtpConnectionState.Connecting;
            _host = host;
            _port = port;

            try
            {
                _controlClient = new TcpClient();
                var connectTask = _controlClient.ConnectAsync(host, port);
                if (!connectTask.Wait(TimeSpan.FromMilliseconds(timeoutMs)))
                {
                    CleanupConnection();
                    State = FtpConnectionState.Disconnected;
                    throw new TimeoutException($"连接服务器超时（{timeoutMs}毫秒）");
                }

                // 隐式 FTPS：TCP 连接后直接进行 TLS 握手，不读取明文欢迎消息
                if (Mode == ConnectionMode.ImplicitFtps)
                {
                    UpgradeToImplicitTls();
                    State = FtpConnectionState.Connected;
                    return true;
                }

                var stream = _controlClient.GetStream();
                _reader = new StreamReader(stream, Encoding.ASCII);
                _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };

                // Read the 220 welcome message
                var response = ReadResponse();
                if (response.Code != 220)
                {
                    CleanupConnection();
                    State = FtpConnectionState.Disconnected;
                    return false;
                }

                // 若模式为ExplicitFtps，执行TLS升级
                if (Mode == ConnectionMode.ExplicitFtps)
                {
                    UpgradeToTls();
                }

                State = FtpConnectionState.Connected;
                return true;
            }
            catch (TimeoutException)
            {
                State = FtpConnectionState.Disconnected;
                throw;
            }
            catch (AuthenticationException ex)
            {
                // TLS握手异常：关闭连接并传播错误信息
                CleanupConnection();
                State = FtpConnectionState.Disconnected;
                throw new IOException($"TLS握手失败: {ex.Message}", ex);
            }
            catch (Exception ex) when (ex is not IOException || !ex.Message.StartsWith("服务器不支持TLS"))
            {
                CleanupConnection();
                State = FtpConnectionState.Disconnected;
                throw new IOException($"连接失败: {ex.Message}", ex);
            }
            catch
            {
                CleanupConnection();
                State = FtpConnectionState.Disconnected;
                throw;
            }
        }

        /// <summary>
        /// 登录FTP服务器（USER + PASS命令）
        /// </summary>
        /// <param name="username">用户名</param>
        /// <param name="password">密码</param>
        /// <returns>登录是否成功</returns>
        public bool Login(string username, string password)
        {
            lock (_commandLock)
            {
                if (State != FtpConnectionState.Connected)
                    throw new InvalidOperationException("未连接到服务器，请先调用Connect。");

                State = FtpConnectionState.Authenticating;

                // Send USER command
                SendCommand(CommandBuilder.User(username));
                var userResponse = ReadResponse();

                if (userResponse.Code == 230)
                {
                    State = FtpConnectionState.Authenticated;
                    _username = username;
                    _password = password;
                    NegotiateUtf8Internal();
                    return true;
                }

                if (userResponse.Code != 331)
                {
                    State = FtpConnectionState.Connected;
                    return false;
                }

                // Send PASS command
                SendCommand(CommandBuilder.Pass(password));
                var passResponse = ReadResponse();

                if (passResponse.Code == 230)
                {
                    State = FtpConnectionState.Authenticated;
                    _username = username;
                    _password = password;
                    NegotiateUtf8Internal();
                    return true;
                }

                if (passResponse.Code == 530)
                {
                    State = FtpConnectionState.Connected;
                    return false;
                }

                State = FtpConnectionState.Connected;
                return false;
            }
        }

        /// <summary>
        /// 协商 UTF-8 编码：发送 OPTS UTF8 ON 命令
        /// 响应 200 则激活 UTF-8 编码，否则回退到系统默认编码并发出警告
        /// </summary>
        /// <returns>UTF-8 是否协商成功</returns>
        public bool NegotiateUtf8()
        {
            lock (_commandLock)
            {
                EnsureAuthenticated();

                SendCommand(CommandBuilder.OptsUtf8On());
                var response = ReadResponse();

                if (response.Code == 200)
                {
                    CommandEncoding = new UTF8Encoding(false);
                    IsUtf8Active = true;
                    RebuildStreamReaderWriter(new UTF8Encoding(false));
                    return true;
                }

                // 500/502: 服务器不支持该命令，回退到系统默认编码
                if (response.Code == 500 || response.Code == 502)
                {
                    CommandEncoding = Encoding.Default;
                    IsUtf8Active = false;
                    OnResponseReceived($"[警告] UTF-8 协商被服务器拒绝 (响应码 {response.Code})，回退到系统默认编码");
                    return false;
                }

                // 其他响应码：同样回退并警告
                CommandEncoding = Encoding.Default;
                IsUtf8Active = false;
                OnResponseReceived($"[警告] UTF-8 协商收到意外响应 (响应码 {response.Code})，回退到系统默认编码");
                return false;
            }
        }

        /// <summary>
        /// 断开FTP连接（发送QUIT命令，关闭所有连接）
        /// </summary>
        public void Disconnect()
        {
            lock (_commandLock)
            {
                try
                {
                    if (IsConnected && _writer != null)
                    {
                        SendCommand(CommandBuilder.Quit());
                        try
                        {
                            ReadResponse();
                        }
                        catch
                        {
                            // Ignore response errors during disconnect
                        }
                    }
                }
                catch
                {
                    // Ignore errors during disconnect
                }
                finally
                {
                    _dataConnectionManager.CloseDataConnection();
                    CleanupConnection();
                    State = FtpConnectionState.Disconnected;
                }
            }
        }

        /// <summary>
        /// 获取当前工作目录（PWD命令）
        /// </summary>
        /// <returns>当前目录路径</returns>
        public string GetCurrentDirectory()
        {
            lock (_commandLock)
            {
                EnsureAuthenticated();

                SendCommand(CommandBuilder.Pwd());
                var response = ReadResponse();

                if (response.Code != 257)
                    throw new IOException($"PWD命令失败: {response.Code} {response.Message}");

                return ResponseParser.ParsePwdResponse(response.Message);
            }
        }

        /// <summary>
        /// 切换工作目录（CWD命令）
        /// </summary>
        /// <param name="path">目标目录路径</param>
        /// <returns>切换是否成功</returns>
        public bool ChangeDirectory(string path)
        {
            lock (_commandLock)
            {
                EnsureAuthenticated();

                SendCommand(CommandBuilder.Cwd(path));
                var response = ReadResponse();

                return response.Code == 250;
            }
        }

        /// <summary>
        /// 获取当前目录的文件列表（PASV + LIST命令）
        /// </summary>
        /// <returns>文件信息列表</returns>
        public List<FtpFileInfo> ListDirectory()
        {
            lock (_commandLock)
            {
                EnsureAuthenticated();

                // Establish data connection
                var dataClient = EstablishDataConnection();

                // Send LIST command
                SendCommand(CommandBuilder.List());
                var response = ReadResponse();

                if (!response.IsPositivePreliminary && !response.IsSuccess)
                {
                    _dataConnectionManager.CloseDataConnection();
                    throw new IOException($"LIST命令失败: {response.Code} {response.Message}");
                }

                // Read data from data connection（使用GetDataStream支持TLS包装）
                string listData;
                try
                {
                    using (var dataStream = GetDataStream(dataClient))
                    using (var dataReader = new StreamReader(dataStream, CommandEncoding))
                    {
                        listData = dataReader.ReadToEnd();
                    }
                }
                catch (AuthenticationException ex)
                {
                    _dataConnectionManager.CloseDataConnection();
                    throw new IOException($"数据通道加密握手失败：{ex.Message}", ex);
                }

                // Close data connection
                _dataConnectionManager.CloseDataConnection();

                // Read the transfer complete response (226)
                var completeResponse = ReadResponse();

                // Parse the directory listing
                return FileListParser.Parse(listData);
            }
        }

        /// <summary>
        /// 获取当前目录的文件列表（MLSD 优先，失败回退 LIST）
        /// 先尝试 MLSD 命令通过数据连接读取并用 MlsdParser 解析；
        /// 若服务器返回 5xx 错误则自动回退到现有 LIST + FileListParser
        /// </summary>
        /// <returns>文件信息列表</returns>
        public List<FtpFileInfo> ListDirectoryMlsd()
        {
            lock (_commandLock)
            {
                EnsureAuthenticated();

                // Establish data connection for MLSD
                var dataClient = EstablishDataConnection();

                // Send MLSD command
                SendCommand(CommandBuilder.Mlsd());
                var response = ReadResponse();

                // If server returns 5xx (permanent error), fall back to LIST
                if (response.IsPermanentError)
                {
                    _dataConnectionManager.CloseDataConnection();
                    return ListDirectoryInternal();
                }

                if (!response.IsPositivePreliminary && !response.IsSuccess)
                {
                    _dataConnectionManager.CloseDataConnection();
                    throw new IOException($"MLSD命令失败: {response.Code} {response.Message}");
                }

                // Read data from data connection using CommandEncoding
                string mlsdData;
                try
                {
                    using (var dataStream = GetDataStream(dataClient))
                    using (var dataReader = new StreamReader(dataStream, CommandEncoding))
                    {
                        mlsdData = dataReader.ReadToEnd();
                    }
                }
                catch (AuthenticationException ex)
                {
                    _dataConnectionManager.CloseDataConnection();
                    throw new IOException($"数据通道加密握手失败：{ex.Message}", ex);
                }

                // Close data connection
                _dataConnectionManager.CloseDataConnection();

                // Read the transfer complete response (226)
                var completeResponse = ReadResponse();

                // Parse the MLSD response
                return MlsdParser.Parse(mlsdData);
            }
        }

        /// <summary>
        /// 内部 LIST 目录列表方法（已在 _commandLock 内，无需再次加锁）
        /// </summary>
        private List<FtpFileInfo> ListDirectoryInternal()
        {
            // Establish data connection
            var dataClient = EstablishDataConnection();

            // Send LIST command
            SendCommand(CommandBuilder.List());
            var response = ReadResponse();

            if (!response.IsPositivePreliminary && !response.IsSuccess)
            {
                _dataConnectionManager.CloseDataConnection();
                throw new IOException($"LIST命令失败: {response.Code} {response.Message}");
            }

            // Read data from data connection using CommandEncoding
            string listData;
            try
            {
                using (var dataStream = GetDataStream(dataClient))
                using (var dataReader = new StreamReader(dataStream, CommandEncoding))
                {
                    listData = dataReader.ReadToEnd();
                }
            }
            catch (AuthenticationException ex)
            {
                _dataConnectionManager.CloseDataConnection();
                throw new IOException($"数据通道加密握手失败：{ex.Message}", ex);
            }

            // Close data connection
            _dataConnectionManager.CloseDataConnection();

            // Read the transfer complete response (226)
            var completeResponse = ReadResponse();

            // Parse the directory listing
            return FileListParser.Parse(listData);
        }

        /// <summary>
        /// 获取远程文件大小（SIZE命令）
        /// </summary>
        /// <param name="remoteFile">远程文件路径</param>
        /// <returns>文件大小（字节）</returns>
        public long GetFileSize(string remoteFile)
        {
            lock (_commandLock)
            {
                EnsureAuthenticated();

                SendCommand(CommandBuilder.Size(remoteFile));
                var response = ReadResponse();

                if (response.Code != 213)
                    throw new IOException($"SIZE命令失败: {response.Code} {response.Message}");

                if (!long.TryParse(response.Message.Trim(), out long size))
                    throw new FormatException($"无法解析文件大小: '{response.Message}'");

                return size;
            }
        }

        /// <summary>
        /// 设置二进制传输模式（TYPE I命令）
        /// </summary>
        public void SetBinaryMode()
        {
            lock (_commandLock)
            {
                EnsureAuthenticated();

                SendCommand(CommandBuilder.Type("I"));
                var response = ReadResponse();

                if (response.Code != 200)
                    throw new IOException($"TYPE I命令失败: {response.Code} {response.Message}");
            }
        }

        /// <summary>
        /// 打开下载流（可选REST偏移 + RETR命令）
        /// </summary>
        /// <param name="remoteFile">远程文件路径</param>
        /// <param name="offset">断点偏移量，0表示从头开始</param>
        /// <returns>数据连接的Stream（FTPS模式下为TLS加密流）</returns>
        public Stream OpenDownloadStream(string remoteFile, long offset = 0)
        {
            EnsureAuthenticated();
            State = FtpConnectionState.Transferring;

            try
            {
                // Establish data connection
                var dataClient = EstablishDataConnection();

                // Send REST if offset > 0
                if (offset > 0)
                {
                    SendCommand(CommandBuilder.Rest(offset));
                    var restResponse = ReadResponse();
                    if (restResponse.Code != 350)
                        throw new IOException($"REST命令失败: {restResponse.Code} {restResponse.Message}");
                }

                // Send RETR command
                SendCommand(CommandBuilder.Retr(remoteFile));
                var response = ReadResponse();

                if (!response.IsPositivePreliminary)
                {
                    _dataConnectionManager.CloseDataConnection();
                    State = FtpConnectionState.Authenticated;
                    throw new IOException($"RETR命令失败: {response.Code} {response.Message}");
                }

                // 使用GetDataStream支持TLS包装
                return GetDataStream(dataClient);
            }
            catch (AuthenticationException ex)
            {
                // 数据连接TLS握手失败：关闭数据连接，记录错误
                _dataConnectionManager.CloseDataConnection();
                State = FtpConnectionState.Authenticated;
                throw new IOException($"数据通道加密握手失败：{ex.Message}", ex);
            }
            catch
            {
                State = FtpConnectionState.Authenticated;
                throw;
            }
        }

        /// <summary>
        /// 打开上传流（可选REST偏移 + STOR命令）
        /// </summary>
        /// <param name="remoteFile">远程文件路径</param>
        /// <param name="offset">断点偏移量，0表示从头开始</param>
        /// <returns>数据连接的Stream（FTPS模式下为TLS加密流）</returns>
        public Stream OpenUploadStream(string remoteFile, long offset = 0)
        {
            EnsureAuthenticated();
            State = FtpConnectionState.Transferring;

            try
            {
                // Establish data connection
                var dataClient = EstablishDataConnection();

                // Send REST if offset > 0
                if (offset > 0)
                {
                    SendCommand(CommandBuilder.Rest(offset));
                    var restResponse = ReadResponse();
                    if (restResponse.Code != 350)
                        throw new IOException($"REST命令失败: {restResponse.Code} {restResponse.Message}");
                }

                // Send STOR command
                SendCommand(CommandBuilder.Stor(remoteFile));
                var response = ReadResponse();

                if (!response.IsPositivePreliminary)
                {
                    _dataConnectionManager.CloseDataConnection();
                    State = FtpConnectionState.Authenticated;
                    throw new IOException($"STOR命令失败: {response.Code} {response.Message}");
                }

                // 使用GetDataStream支持TLS包装
                return GetDataStream(dataClient);
            }
            catch (AuthenticationException ex)
            {
                // 数据连接TLS握手失败：关闭数据连接，记录错误
                _dataConnectionManager.CloseDataConnection();
                State = FtpConnectionState.Authenticated;
                throw new IOException($"数据通道加密握手失败：{ex.Message}", ex);
            }
            catch
            {
                State = FtpConnectionState.Authenticated;
                throw;
            }
        }

        /// <summary>
        /// 中止当前传输（ABOR命令）
        /// 使用 CommandLock 确保 ABOR 命令/响应序列不会与 SIZE 等其他控制连接操作交错
        /// </summary>
        public void Abort()
        {
            lock (_commandLock)
            {
                if (!IsConnected)
                    return;

                SendCommand(CommandBuilder.Abor());
                var response = ReadResponse();

                // ABOR may return 426 (transfer aborted) followed by 226, or just 226
                if (response.Code == 426)
                {
                    // Read the follow-up 226 response
                    ReadResponse();
                }

                _dataConnectionManager.CloseDataConnection();
                State = FtpConnectionState.Authenticated;
            }
        }

        /// <summary>
        /// 完成传输后读取服务器的226完成响应，并将状态从Transferring恢复为Authenticated
        /// </summary>
        public FtpResponse FinalizeTransfer()
        {
            var response = ReadResponse();
            _dataConnectionManager.CloseDataConnection();
            State = FtpConnectionState.Authenticated;
            return response;
        }

        /// <summary>
        /// 发送NOOP命令（Keep-Alive心跳）
        /// </summary>
        /// <returns>服务器响应</returns>
        public FtpResponse SendNoop()
        {
            lock (_commandLock)
            {
                EnsureAuthenticated();
                SendCommand(CommandBuilder.Noop());
                return ReadResponse();
            }
        }

        /// <summary>
        /// 关闭当前数据连接（TcpClient），确保 TCP FIN 被发送到服务器
        /// </summary>
        public void CloseDataConnection()
        {
            _dataConnectionManager.CloseDataConnection();
        }

        #region Helper Methods

        /// <summary>
        /// 内部 UTF-8 协商方法（Login 中调用，已在 _commandLock 内，无需再次加锁）
        /// </summary>
        private void NegotiateUtf8Internal()
        {
            SendCommand(CommandBuilder.OptsUtf8On());
            var response = ReadResponse();

            if (response.Code == 200)
            {
                CommandEncoding = new UTF8Encoding(false);
                IsUtf8Active = true;
                RebuildStreamReaderWriter(new UTF8Encoding(false));
                return;
            }

            // 500/502: 服务器不支持该命令，回退到系统默认编码
            if (response.Code == 500 || response.Code == 502)
            {
                CommandEncoding = Encoding.Default;
                IsUtf8Active = false;
                OnResponseReceived($"[警告] UTF-8 协商被服务器拒绝 (响应码 {response.Code})，回退到系统默认编码");
                return;
            }

            // 其他响应码：同样回退并警告
            CommandEncoding = Encoding.Default;
            IsUtf8Active = false;
            OnResponseReceived($"[警告] UTF-8 协商收到意外响应 (响应码 {response.Code})，回退到系统默认编码");
        }

        /// <summary>
        /// 使用指定编码重建控制连接的 StreamReader 和 StreamWriter
        /// 不关闭底层流（leaveOpen: true），以保持 TCP/TLS 连接
        /// </summary>
        private void RebuildStreamReaderWriter(Encoding encoding)
        {
            if (_controlClient == null) return;

            // 获取底层流（可能是 NetworkStream 或 SslStream）
            Stream baseStream;
            if (_reader != null)
            {
                baseStream = _reader.BaseStream;
            }
            else
            {
                baseStream = _controlClient.GetStream();
            }

            // 用 leaveOpen: true 创建新的 Reader/Writer，不关闭底层流
            _reader = new StreamReader(baseStream, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
            _writer = new StreamWriter(baseStream, encoding, bufferSize: 1024, leaveOpen: true) { AutoFlush = true };
        }

        /// <summary>
        /// 执行隐式TLS升级流程：TCP连接后直接TLS握手 → PBSZ 0 → PROT P
        /// 不读取明文欢迎消息，不发送AUTH TLS命令
        /// </summary>
        /// <exception cref="IOException">TLS握手失败或PBSZ/PROT P失败</exception>
        /// <exception cref="AuthenticationException">TLS握手失败</exception>
        private void UpgradeToImplicitTls()
        {
            // 初始化TlsManager（复用现有证书验证逻辑）
            _tlsManager = new TlsManager(TlsSettings);

            // 直接对TCP流进行TLS握手，10秒超时
            var networkStream = _controlClient!.GetStream();
            SslStream sslStream;
            try
            {
                var tlsTask = Task.Run(() => _tlsManager.WrapControlStream(networkStream, _host!));
                if (!tlsTask.Wait(TimeSpan.FromSeconds(10)))
                {
                    CleanupConnection();
                    throw new TimeoutException("隐式FTPS TLS握手超时（10秒）");
                }
                sslStream = tlsTask.Result;
            }
            catch (AggregateException ae) when (ae.InnerException is AuthenticationException authEx)
            {
                CleanupConnection();
                throw new AuthenticationException($"隐式FTPS TLS握手失败: {authEx.Message}", authEx);
            }
            catch (AggregateException ae)
            {
                CleanupConnection();
                throw new IOException($"隐式FTPS TLS握手失败: {ae.InnerException?.Message ?? ae.Message}", ae.InnerException ?? ae);
            }
            catch (AuthenticationException ex)
            {
                CleanupConnection();
                throw new AuthenticationException($"隐式FTPS TLS握手失败: {ex.Message}", ex);
            }
            catch (TimeoutException)
            {
                throw;
            }
            catch (Exception ex)
            {
                CleanupConnection();
                throw new IOException($"隐式FTPS TLS握手失败: {ex.Message}", ex);
            }

            // 使用加密后的SslStream重建StreamReader和StreamWriter
            _reader = new StreamReader(sslStream, Encoding.ASCII);
            _writer = new StreamWriter(sslStream, new UTF8Encoding(false)) { AutoFlush = true };

            // 触发TLS握手完成事件
            OnTlsHandshakeCompleted(new TlsHandshakeEventArgs
            {
                TlsVersion = _tlsManager.NegotiatedProtocol,
                CipherSuite = _tlsManager.NegotiatedCipherSuite,
                Message = $"隐式FTPS TLS握手成功 - 版本: {_tlsManager.NegotiatedProtocol}, 密码套件: {_tlsManager.NegotiatedCipherSuite}"
            });

            // 读取加密后的220欢迎消息
            var welcomeResponse = ReadResponse();
            // 欢迎消息非220也不阻止连接，但记录日志

            // 发送PBSZ 0命令保护数据通道
            SendCommand(CommandBuilder.Pbsz(0));
            var pbszResponse = ReadResponse();
            if (pbszResponse.Code != 200)
            {
                CleanupConnection();
                throw new IOException($"数据通道保护协商失败：PBSZ 0命令失败 ({pbszResponse.Code} {pbszResponse.Message})");
            }

            // 发送PROT P命令
            SendCommand(CommandBuilder.ProtP());
            var protResponse = ReadResponse();
            if (protResponse.Code != 200)
            {
                CleanupConnection();
                throw new IOException($"数据通道保护协商失败：PROT P命令失败 ({protResponse.Code} {protResponse.Message})");
            }
        }

        /// <summary>
        /// 执行TLS升级流程：AUTH TLS → SslStream包装 → PBSZ 0 → PROT P
        /// </summary>
        /// <exception cref="IOException">服务器不支持TLS或TLS协商失败</exception>
        /// <exception cref="AuthenticationException">TLS握手失败</exception>
        private void UpgradeToTls()
        {
            // 初始化TlsManager
            _tlsManager = new TlsManager(TlsSettings);

            // 发送AUTH TLS命令
            SendCommand(CommandBuilder.AuthTls());
            var authResponse = ReadResponse();

            // 检查AUTH TLS响应
            if (authResponse.Code == 500 || authResponse.Code == 502)
            {
                // 服务器不支持TLS，断开并抛出异常
                CleanupConnection();
                throw new IOException("服务器不支持TLS加密，请使用纯文本FTP模式");
            }

            if (authResponse.Code != 234)
            {
                CleanupConnection();
                throw new IOException($"AUTH TLS命令失败: {authResponse.Code} {authResponse.Message}");
            }

            // 调用TlsManager.WrapControlStream进行TLS握手
            var networkStream = _controlClient!.GetStream();
            SslStream sslStream;
            try
            {
                sslStream = _tlsManager.WrapControlStream(networkStream, _host!);
            }
            catch (AuthenticationException ex)
            {
                // TLS握手异常：关闭连接并传播错误
                CleanupConnection();
                throw new AuthenticationException($"TLS握手失败: {ex.Message}", ex);
            }

            // 使用加密后的SslStream重建StreamReader和StreamWriter
            _reader = new StreamReader(sslStream, Encoding.ASCII);
            _writer = new StreamWriter(sslStream, new UTF8Encoding(false)) { AutoFlush = true };

            // 触发TLS握手完成事件
            OnTlsHandshakeCompleted(new TlsHandshakeEventArgs
            {
                TlsVersion = _tlsManager.NegotiatedProtocol,
                CipherSuite = _tlsManager.NegotiatedCipherSuite,
                Message = $"TLS握手成功 - 版本: {_tlsManager.NegotiatedProtocol}, 密码套件: {_tlsManager.NegotiatedCipherSuite}"
            });

            // 发送PBSZ 0命令
            SendCommand(CommandBuilder.Pbsz(0));
            var pbszResponse = ReadResponse();
            if (pbszResponse.Code != 200)
            {
                CleanupConnection();
                throw new IOException($"TLS通道协商未完成：PBSZ命令失败 ({pbszResponse.Code} {pbszResponse.Message})");
            }

            // 发送PROT P命令
            SendCommand(CommandBuilder.ProtP());
            var protResponse = ReadResponse();
            if (protResponse.Code != 200)
            {
                CleanupConnection();
                throw new IOException($"TLS通道协商未完成：PROT P命令失败 ({protResponse.Code} {protResponse.Message})");
            }
        }

        /// <summary>
        /// 发送FTP命令到服务器并触发CommandSent事件
        /// </summary>
        internal void SendCommand(string command)
        {
            if (_writer == null)
                throw new InvalidOperationException("控制连接未建立。");

            // Write command (already has CRLF from CommandBuilder)
            _writer.Write(command);

            // Raise event - mask password for logging
            string logMessage = command.TrimEnd('\r', '\n');
            if (logMessage.StartsWith("PASS ", StringComparison.OrdinalIgnoreCase))
            {
                logMessage = "PASS ****";
            }
            OnCommandSent(logMessage);
        }

        /// <summary>
        /// 从服务器读取响应并触发ResponseReceived事件
        /// </summary>
        internal FtpResponse ReadResponse()
        {
            if (_reader == null)
                throw new InvalidOperationException("控制连接未建立。");

            var response = ResponseParser.ReadResponse(_reader);

            OnResponseReceived($"{response.Code} {response.Message}");

            return response;
        }

        /// <summary>
        /// 获取数据连接流：FTPS模式（显式或隐式）下使用TLS包装，否则返回原始NetworkStream
        /// </summary>
        /// <param name="dataClient">已建立的数据连接TcpClient</param>
        /// <returns>用于数据传输的Stream</returns>
        /// <exception cref="AuthenticationException">数据连接TLS握手失败</exception>
        internal Stream GetDataStream(TcpClient dataClient)
        {
            var networkStream = dataClient.GetStream();
            if ((Mode == ConnectionMode.ExplicitFtps || Mode == ConnectionMode.ImplicitFtps)
                && _tlsManager != null && _tlsManager.IsTlsActive)
            {
                return _tlsManager.WrapDataStream(networkStream, _host!);
            }
            return networkStream;
        }

        /// <summary>
        /// 建立数据连接（先尝试PASV，失败则切换PORT模式）
        /// </summary>
        internal TcpClient EstablishDataConnection()
        {
            // Try PASV mode first
            try
            {
                SendCommand(CommandBuilder.Pasv());
                var pasvResponse = ReadResponse();

                if (pasvResponse.Code == 227)
                {
                    var (ip, port) = ResponseParser.ParsePasvResponse(pasvResponse.Message);
                    return _dataConnectionManager.ConnectPassive(ip, port);
                }
            }
            catch
            {
                // PASV failed, try PORT mode
            }

            // Fallback to PORT (active) mode
            return EstablishActiveConnection();
        }

        /// <summary>
        /// 建立主动模式数据连接
        /// </summary>
        private TcpClient EstablishActiveConnection()
        {
            // Get local IP from the control connection
            if (_controlClient?.Client.LocalEndPoint is not IPEndPoint localEndPoint)
                throw new IOException("无法获取本地IP地址。");

            string localIp = localEndPoint.Address.ToString();

            // Find an available port
            int localPort = GetAvailablePort();

            // Send PORT command
            string portArg = _dataConnectionManager.GetPortArgument(localIp, localPort);
            SendCommand(CommandBuilder.Port(portArg));
            var portResponse = ReadResponse();

            if (portResponse.Code != 200)
                throw new IOException($"PORT命令失败: {portResponse.Code} {portResponse.Message}");

            // Listen for server connection
            return _dataConnectionManager.ListenActive(localPort);
        }

        /// <summary>
        /// 查找可用的本地端口
        /// </summary>
        private static int GetAvailablePort()
        {
            var listener = new TcpListener(IPAddress.Any, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        /// <summary>
        /// 确保已经通过认证
        /// </summary>
        internal void EnsureAuthenticated()
        {
            if (State != FtpConnectionState.Authenticated && State != FtpConnectionState.Transferring)
                throw new InvalidOperationException("未认证，请先登录。");
        }

        /// <summary>
        /// 清理控制连接资源
        /// </summary>
        private void CleanupConnection()
        {
            _reader?.Dispose();
            _reader = null;

            _writer?.Dispose();
            _writer = null;

            _controlClient?.Close();
            _controlClient = null;
        }

        /// <summary>
        /// 触发CommandSent事件
        /// </summary>
        private void OnCommandSent(string message)
        {
            CommandSent?.Invoke(this, new FtpLogEventArgs { Message = message });
        }

        /// <summary>
        /// 触发ResponseReceived事件
        /// </summary>
        private void OnResponseReceived(string message)
        {
            ResponseReceived?.Invoke(this, new FtpLogEventArgs { Message = message });
        }

        /// <summary>
        /// 触发TlsHandshakeCompleted事件
        /// </summary>
        private void OnTlsHandshakeCompleted(TlsHandshakeEventArgs args)
        {
            TlsHandshakeCompleted?.Invoke(this, args);
        }

        #endregion

        #region IDisposable

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    _dataConnectionManager.CloseDataConnection();
                    _dataConnectionManager.Dispose();
                    _tlsManager?.Dispose();
                    _tlsManager = null;
                    CleanupConnection();
                }
                _disposed = true;
            }
        }

        #endregion
    }
}
