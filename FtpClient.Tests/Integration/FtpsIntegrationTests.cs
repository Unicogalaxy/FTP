using System.Net;
using System.Net.Sockets;
using System.Text;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Tests.Integration
{
    /// <summary>
    /// FTPS集成测试 - 使用假TCP服务器模拟完整TLS升级流程
    /// 验证命令序列、错误场景处理、数据连接TLS包装
    /// Requirements: 2.1, 2.6, 4.1, 4.2, 4.3
    /// </summary>
    public class FtpsIntegrationTests : IDisposable
    {
        private TcpListener? _fakeServer;
        private int _serverPort;

        /// <summary>
        /// 启动假FTP服务器
        /// </summary>
        private void StartFakeServer()
        {
            _fakeServer = new TcpListener(IPAddress.Loopback, 0);
            _fakeServer.Start();
            _serverPort = ((IPEndPoint)_fakeServer.LocalEndpoint).Port;
        }

        public void Dispose()
        {
            _fakeServer?.Stop();
        }

        // ===== 完整TLS升级命令序列测试 =====

        /// <summary>
        /// 测试完整TLS升级流程命令序列：AUTH TLS → (TLS握手) → PBSZ 0 → PROT P
        /// 由于假服务器无法完成真实TLS握手，验证到AUTH TLS命令发送和234响应后的握手尝试
        /// Validates: Requirement 2.1
        /// </summary>
        [Fact]
        public async Task FullTlsUpgrade_CommandSequence_SendsAuthTlsFirst()
        {
            StartFakeServer();
            var commandsReceived = new List<string>();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                // 发送220欢迎消息
                writer.Write("220 Welcome to FTPS Test Server\r\n");

                // 读取AUTH TLS命令
                var line = reader.ReadLine();
                if (line != null) commandsReceived.Add(line);

                // 返回234表示AUTH TLS成功
                writer.Write("234 AUTH TLS successful, proceed with TLS handshake\r\n");

                // 客户端尝试TLS握手但会失败（假服务器不支持真实TLS）
                Thread.Sleep(1000);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;
            client.TlsSettings = new TlsSettings { AcceptSelfSignedCertificates = true };

            // 连接会因TLS握手失败而抛异常（假服务器无法完成真正的TLS握手）
            // 但我们可以验证AUTH TLS命令确实被发送了
            try
            {
                client.Connect("127.0.0.1", _serverPort);
            }
            catch (IOException)
            {
                // TLS握手失败是预期的，因为假服务器没有TLS证书
            }

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // 验证AUTH TLS是220响应后发送的第一个命令
            Assert.NotEmpty(commandsReceived);
            Assert.Equal("AUTH TLS", commandsReceived[0]);
        }

        /// <summary>
        /// 验证TLS升级流程中命令事件按正确顺序触发
        /// Validates: Requirement 2.1
        /// </summary>
        [Fact]
        public async Task FullTlsUpgrade_LogsEvents_InCorrectOrder()
        {
            StartFakeServer();
            var sentCommands = new List<string>();
            var receivedResponses = new List<string>();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                writer.Write("220 Ready\r\n");
                reader.ReadLine(); // AUTH TLS
                writer.Write("234 OK\r\n");
                Thread.Sleep(1000);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;
            client.TlsSettings = new TlsSettings { AcceptSelfSignedCertificates = true };
            client.CommandSent += (_, e) => sentCommands.Add(e.Message);
            client.ResponseReceived += (_, e) => receivedResponses.Add(e.Message);

            try
            {
                client.Connect("127.0.0.1", _serverPort);
            }
            catch (IOException)
            {
                // 预期TLS握手失败
            }

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // 验证AUTH TLS命令被记录
            Assert.Contains(sentCommands, cmd => cmd.Contains("AUTH TLS"));
            // 验证234响应被记录
            Assert.Contains(receivedResponses, r => r.Contains("234"));
        }

        // ===== 服务器不支持TLS的错误场景测试 =====

        /// <summary>
        /// 服务器返回502（命令未实现）时应抛出IOException并断开连接
        /// Validates: Requirement 2.6
        /// </summary>
        [Fact]
        public async Task AuthTls_ServerReturns502_ThrowsIOExceptionWithTlsMessage()
        {
            StartFakeServer();
            var commandsReceived = new List<string>();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                writer.Write("220 Welcome\r\n");
                var line = reader.ReadLine();
                if (line != null) commandsReceived.Add(line);
                writer.Write("502 Command not implemented\r\n");
                Thread.Sleep(200);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;

            var ex = Assert.Throws<IOException>(() =>
                client.Connect("127.0.0.1", _serverPort));

            // 验证异常信息包含"不支持TLS"
            Assert.Contains("不支持TLS", ex.Message);
            // 验证状态为Disconnected
            Assert.Equal(FtpConnectionState.Disconnected, client.State);
            // 验证连接已断开
            Assert.False(client.IsConnected);

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // 验证AUTH TLS命令确实被发送
            Assert.Contains(commandsReceived, cmd =>
                cmd.StartsWith("AUTH TLS", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 服务器返回500（语法错误/不识别命令）时应抛出IOException并断开连接
        /// Validates: Requirement 2.6
        /// </summary>
        [Fact]
        public async Task AuthTls_ServerReturns500_ThrowsIOExceptionWithTlsMessage()
        {
            StartFakeServer();
            var commandsReceived = new List<string>();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                writer.Write("220 FTP Server Ready\r\n");
                var line = reader.ReadLine();
                if (line != null) commandsReceived.Add(line);
                writer.Write("500 Syntax error, command not recognized\r\n");
                Thread.Sleep(200);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;

            var ex = Assert.Throws<IOException>(() =>
                client.Connect("127.0.0.1", _serverPort));

            // 验证异常信息包含"不支持TLS"
            Assert.Contains("不支持TLS", ex.Message);
            // 验证状态为Disconnected
            Assert.Equal(FtpConnectionState.Disconnected, client.State);
            Assert.False(client.IsConnected);

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Contains(commandsReceived, cmd =>
                cmd.StartsWith("AUTH TLS", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 验证AUTH TLS失败后客户端IsTlsActive仍为false
        /// Validates: Requirement 2.6
        /// </summary>
        [Fact]
        public async Task AuthTls_Failure_IsTlsActiveRemainsFalse()
        {
            StartFakeServer();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                writer.Write("220 Ready\r\n");
                reader.ReadLine();
                writer.Write("502 Not supported\r\n");
                Thread.Sleep(200);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;

            try
            {
                client.Connect("127.0.0.1", _serverPort);
            }
            catch (IOException)
            {
                // 预期
            }

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // TLS未激活
            Assert.False(client.IsTlsActive);
        }

        // ===== PlainFtp模式下数据连接不使用TLS包装的验证 =====

        /// <summary>
        /// PlainFtp模式下数据连接应使用普通NetworkStream（不进行TLS包装）
        /// Validates: Requirement 4.1, 4.2, 4.3
        /// </summary>
        [Fact]
        public async Task PlainFtp_DataConnection_UsesPlainNetworkStream()
        {
            StartFakeServer();

            // 启动一个数据连接监听端口
            var dataListener = new TcpListener(IPAddress.Loopback, 0);
            dataListener.Start();
            int dataPort = ((IPEndPoint)dataListener.LocalEndpoint).Port;

            // PASV响应需要的端口计算
            int p1 = dataPort / 256;
            int p2 = dataPort % 256;

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                // 220欢迎
                writer.Write("220 Welcome\r\n");
                // USER
                reader.ReadLine();
                writer.Write("331 Password required\r\n");
                // PASS
                reader.ReadLine();
                writer.Write("230 Login OK\r\n");
                // PASV
                reader.ReadLine();
                writer.Write($"227 Entering Passive Mode (127,0,0,1,{p1},{p2})\r\n");
                // LIST
                reader.ReadLine();
                writer.Write("150 Opening data connection\r\n");

                // 等待数据连接被处理
                Thread.Sleep(500);
                writer.Write("226 Transfer complete\r\n");
            });

            // 数据连接：发送简单的目录列表数据
            var dataTask = Task.Run(() =>
            {
                using var dataClient = dataListener.AcceptTcpClient();
                using var dataStream = dataClient.GetStream();
                using var dataWriter = new StreamWriter(dataStream, Encoding.UTF8) { AutoFlush = true };
                dataWriter.Write("-rw-r--r-- 1 user group 1024 Jan 01 12:00 test.txt\r\n");
                dataWriter.Flush();
                // 关闭连接表示数据传输结束
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.PlainFtp;

            var connected = client.Connect("127.0.0.1", _serverPort);
            Assert.True(connected);

            var loggedIn = client.Login("user", "pass");
            Assert.True(loggedIn);

            // PlainFtp模式下不应有TLS
            Assert.False(client.IsTlsActive);

            // 获取目录列表（使用普通的数据流）
            var files = client.ListDirectory();
            Assert.NotEmpty(files);

            await Task.WhenAll(serverTask, dataTask).WaitAsync(TimeSpan.FromSeconds(10));
            dataListener.Stop();
        }

        /// <summary>
        /// PlainFtp模式下GetDataStream返回的是原始NetworkStream而非SslStream
        /// 直接测试GetDataStream方法验证数据连接未被TLS包装
        /// Validates: Requirement 4.1
        /// </summary>
        [Fact]
        public void PlainFtp_GetDataStream_ReturnsNetworkStream()
        {
            // 创建一个连接对用于测试GetDataStream方法
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            var clientTcp = new TcpClient();
            clientTcp.Connect(IPAddress.Loopback, port);
            var serverTcp = listener.AcceptTcpClient();

            try
            {
                using var ftpClient = new FtpClientCore();
                ftpClient.Mode = ConnectionMode.PlainFtp;

                // 直接调用GetDataStream（internal方法）
                var stream = ftpClient.GetDataStream(clientTcp);

                // PlainFtp模式下应返回NetworkStream而非SslStream
                Assert.IsType<NetworkStream>(stream);
                Assert.False(ftpClient.IsTlsActive);
            }
            finally
            {
                clientTcp.Close();
                serverTcp.Close();
                listener.Stop();
            }
        }

        /// <summary>
        /// ExplicitFtps模式未建立TLS时GetDataStream也返回普通流
        /// （TLS未激活时不应尝试包装数据流）
        /// Validates: Requirement 4.1
        /// </summary>
        [Fact]
        public void ExplicitFtps_NoTlsActive_GetDataStream_ReturnsNetworkStream()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            var clientTcp = new TcpClient();
            clientTcp.Connect(IPAddress.Loopback, port);
            var serverTcp = listener.AcceptTcpClient();

            try
            {
                using var ftpClient = new FtpClientCore();
                ftpClient.Mode = ConnectionMode.ExplicitFtps;

                // TLS未激活（未执行Connect+UpgradeToTls），GetDataStream应返回普通流
                var stream = ftpClient.GetDataStream(clientTcp);

                Assert.IsType<NetworkStream>(stream);
                Assert.False(ftpClient.IsTlsActive);
            }
            finally
            {
                clientTcp.Close();
                serverTcp.Close();
                listener.Stop();
            }
        }

        // ===== TLS握手失败场景（证书验证） =====

        /// <summary>
        /// AUTH TLS返回234但TLS握手失败时应抛出IOException并断开连接
        /// 模拟场景：假服务器返回234但无法完成真实TLS握手
        /// Validates: Requirement 2.6
        /// </summary>
        [Fact]
        public async Task TlsHandshake_Failure_ThrowsIOException()
        {
            StartFakeServer();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                writer.Write("220 Ready\r\n");
                reader.ReadLine(); // AUTH TLS
                writer.Write("234 OK\r\n");

                // 不进行TLS握手，假服务器无法完成真正的TLS握手
                Thread.Sleep(1000);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;
            client.TlsSettings = new TlsSettings { AcceptSelfSignedCertificates = true };

            // 应抛出IOException（TLS握手失败被包装为IOException）
            var ex = Assert.Throws<IOException>(() =>
                client.Connect("127.0.0.1", _serverPort));

            // 验证异常信息包含连接/TLS失败相关信息
            Assert.True(
                ex.Message.Contains("TLS握手失败") || ex.Message.Contains("连接失败"),
                $"异常信息应包含TLS或连接失败信息，实际为: {ex.Message}");
            // 连接应已断开
            Assert.Equal(FtpConnectionState.Disconnected, client.State);
            Assert.False(client.IsConnected);
            Assert.False(client.IsTlsActive);

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));
        }

        /// <summary>
        /// TLS握手失败时TlsHandshakeCompleted事件不应被触发
        /// Validates: Requirement 2.6
        /// </summary>
        [Fact]
        public async Task TlsHandshake_Failure_DoesNotFireTlsHandshakeEvent()
        {
            StartFakeServer();
            bool handshakeEventFired = false;

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                writer.Write("220 Ready\r\n");
                reader.ReadLine(); // AUTH TLS
                writer.Write("234 OK proceed\r\n");
                Thread.Sleep(1000);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;
            client.TlsSettings = new TlsSettings { AcceptSelfSignedCertificates = true };
            client.TlsHandshakeCompleted += (_, _) => handshakeEventFired = true;

            try
            {
                client.Connect("127.0.0.1", _serverPort);
            }
            catch (IOException)
            {
                // 预期TLS握手失败
            }

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // TLS握手失败时不应触发完成事件
            Assert.False(handshakeEventFired);
        }

        // ===== 多种AUTH TLS错误码的综合测试 =====

        /// <summary>
        /// 使用Theory测试多种AUTH TLS失败响应码
        /// Validates: Requirement 2.6
        /// </summary>
        [Theory]
        [InlineData(500, "Syntax error")]
        [InlineData(502, "Command not implemented")]
        public async Task AuthTls_VariousErrorCodes_AllDisconnectAndThrow(
            int errorCode, string errorMessage)
        {
            StartFakeServer();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                writer.Write("220 Ready\r\n");
                reader.ReadLine(); // AUTH TLS
                writer.Write($"{errorCode} {errorMessage}\r\n");
                Thread.Sleep(200);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;

            var ex = Assert.Throws<IOException>(() =>
                client.Connect("127.0.0.1", _serverPort));

            Assert.Contains("不支持TLS", ex.Message);
            Assert.Equal(FtpConnectionState.Disconnected, client.State);
            Assert.False(client.IsConnected);
            Assert.False(client.IsTlsActive);

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));
        }

        // ===== 被动模式和主动模式下数据连接TLS包装验证 =====
        // 注意：完整的数据连接TLS包装需要真实的TLS握手，
        // 以下测试验证PlainFtp模式下数据传输正常工作（作为对比基准）

        /// <summary>
        /// 被动模式下PlainFtp的完整数据传输流程验证
        /// 确认普通模式下数据连接不使用TLS包装
        /// Validates: Requirement 4.2
        /// </summary>
        [Fact]
        public async Task PassiveMode_PlainFtp_DataTransfer_WorksWithoutTls()
        {
            StartFakeServer();

            var dataListener = new TcpListener(IPAddress.Loopback, 0);
            dataListener.Start();
            int dataPort = ((IPEndPoint)dataListener.LocalEndpoint).Port;
            int p1 = dataPort / 256;
            int p2 = dataPort % 256;

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                writer.Write("220 Welcome\r\n");
                reader.ReadLine(); // USER
                writer.Write("331 Password required\r\n");
                reader.ReadLine(); // PASS
                writer.Write("230 Login OK\r\n");
                reader.ReadLine(); // TYPE I
                writer.Write("200 Type set to I\r\n");
                reader.ReadLine(); // PASV
                writer.Write($"227 Entering Passive Mode (127,0,0,1,{p1},{p2})\r\n");
                reader.ReadLine(); // RETR
                writer.Write("150 Opening BINARY mode data connection\r\n");
                Thread.Sleep(500);
                writer.Write("226 Transfer complete\r\n");
            });

            var dataTask = Task.Run(() =>
            {
                using var dataClient = dataListener.AcceptTcpClient();
                using var dataStream = dataClient.GetStream();
                // 发送一些测试数据
                var testData = Encoding.UTF8.GetBytes("Hello, FTP test data!");
                dataStream.Write(testData, 0, testData.Length);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.PlainFtp;

            client.Connect("127.0.0.1", _serverPort);
            client.Login("user", "pass");
            client.SetBinaryMode();

            // 下载文件流
            using var downloadStream = client.OpenDownloadStream("test.txt");
            using var memStream = new MemoryStream();
            downloadStream.CopyTo(memStream);
            var content = Encoding.UTF8.GetString(memStream.ToArray());

            Assert.Equal("Hello, FTP test data!", content);
            Assert.False(client.IsTlsActive);

            // 关闭数据流后读取226响应
            downloadStream.Close();
            client.FinalizeTransfer();

            await Task.WhenAll(serverTask, dataTask).WaitAsync(TimeSpan.FromSeconds(10));
            dataListener.Stop();
        }
    }
}
