using System.Net;
using System.Net.Sockets;
using System.Text;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Tests.Protocol
{
    /// <summary>
    /// FtpClientCore TLS升级流程单元测试
    /// 验证PlainFtp模式不触发TLS、ExplicitFtps模式的命令序列、以及AUTH TLS失败时的断开行为
    /// </summary>
    public class FtpClientCoreTlsTests : IDisposable
    {
        private TcpListener? _fakeServer;
        private int _serverPort;

        /// <summary>
        /// 启动一个假FTP服务器，监听本地可用端口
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

        // ===== PlainFtp模式测试 =====

        [Fact]
        public void PlainFtp_Mode_IsTlsActive_DefaultsFalse()
        {
            // PlainFtp模式下IsTlsActive应为false
            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.PlainFtp;

            Assert.False(client.IsTlsActive);
        }

        [Fact]
        public void PlainFtp_Mode_IsDefault()
        {
            // 默认模式应为PlainFtp
            using var client = new FtpClientCore();

            Assert.Equal(ConnectionMode.PlainFtp, client.Mode);
        }

        [Fact]
        public async Task PlainFtp_Connect_DoesNotSendAuthTls()
        {
            // PlainFtp模式连接时不应发送AUTH TLS命令
            StartFakeServer();
            var commandsReceived = new List<string>();

            // 启动假服务器线程，模拟FTP服务器交互
            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                // 发送220欢迎消息
                writer.Write("220 Welcome to FTP Server\r\n");

                // 读取USER命令
                var line = reader.ReadLine();
                if (line != null) commandsReceived.Add(line);
                writer.Write("331 Password required\r\n");

                // 读取PASS命令
                line = reader.ReadLine();
                if (line != null) commandsReceived.Add(line);
                writer.Write("230 Login successful\r\n");

                // 读取OPTS UTF8 ON命令（Login成功后自动发送）
                line = reader.ReadLine();
                if (line != null) commandsReceived.Add(line);
                writer.Write("200 UTF8 set to on\r\n");
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.PlainFtp;

            var connected = client.Connect("127.0.0.1", _serverPort);
            Assert.True(connected);

            // 登录以验证后续命令正常工作
            var loggedIn = client.Login("user", "pass");
            Assert.True(loggedIn);

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // 验证没有收到AUTH TLS命令
            Assert.DoesNotContain(commandsReceived, cmd =>
                cmd.StartsWith("AUTH TLS", StringComparison.OrdinalIgnoreCase));
            Assert.False(client.IsTlsActive);
        }

        // ===== ExplicitFtps模式测试 =====

        [Fact]
        public void ExplicitFtps_Mode_CanBeSet()
        {
            // 连接前设置Mode为ExplicitFtps不应抛出异常
            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;

            Assert.Equal(ConnectionMode.ExplicitFtps, client.Mode);
        }

        [Fact]
        public void ExplicitFtps_TlsSettings_DefaultsCorrectly()
        {
            // TlsSettings应有合理的默认值
            using var client = new FtpClientCore();

            Assert.NotNull(client.TlsSettings);
            Assert.Equal(ConnectionMode.PlainFtp, client.TlsSettings.Mode);
            Assert.False(client.TlsSettings.AcceptSelfSignedCertificates);
        }

        [Fact]
        public void ExplicitFtps_TlsSettings_CanBeConfigured()
        {
            // 验证TlsSettings属性可设置
            using var client = new FtpClientCore();
            var customSettings = new TlsSettings
            {
                Mode = ConnectionMode.ExplicitFtps,
                AcceptSelfSignedCertificates = true
            };
            client.TlsSettings = customSettings;

            Assert.True(client.TlsSettings.AcceptSelfSignedCertificates);
            Assert.Equal(ConnectionMode.ExplicitFtps, client.TlsSettings.Mode);
        }

        [Fact]
        public async Task ExplicitFtps_Connect_SendsAuthTlsFirst()
        {
            // ExplicitFtps模式连接后应首先发送AUTH TLS命令
            StartFakeServer();
            var commandsReceived = new List<string>();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                // 发送220欢迎消息
                writer.Write("220 Welcome to FTP Server\r\n");

                // 读取AUTH TLS命令
                var line = reader.ReadLine();
                if (line != null) commandsReceived.Add(line);

                // 返回234 AUTH TLS成功 - 但不真正建立TLS
                // 客户端会尝试TLS握手，然后失败，这是预期的
                writer.Write("234 AUTH TLS successful\r\n");

                // 客户端会尝试SslStream握手，这里直接关闭连接即可
                // TLS握手会失败因为服务器端没有证书
                Thread.Sleep(500);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;
            client.TlsSettings = new TlsSettings { AcceptSelfSignedCertificates = true };

            // 连接会失败（因为假服务器无法完成TLS握手），但我们验证了命令被发送
            try
            {
                client.Connect("127.0.0.1", _serverPort);
            }
            catch
            {
                // TLS握手失败是预期的
            }

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // 验证AUTH TLS是连接后发送的第一个命令
            Assert.NotEmpty(commandsReceived);
            Assert.StartsWith("AUTH TLS", commandsReceived[0]);
        }

        [Fact]
        public async Task ExplicitFtps_AuthTls502_DisconnectsAndThrowsIOException()
        {
            // AUTH TLS返回502时应断开连接并抛出IOException
            StartFakeServer();
            var commandsReceived = new List<string>();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                // 发送220欢迎消息
                writer.Write("220 Welcome to FTP Server\r\n");

                // 读取AUTH TLS命令
                var line = reader.ReadLine();
                if (line != null) commandsReceived.Add(line);

                // 返回502表示服务器不支持TLS
                writer.Write("502 Command not implemented\r\n");

                Thread.Sleep(200);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;

            // 验证抛出IOException且消息包含"不支持TLS"
            var ex = Assert.Throws<IOException>(() =>
                client.Connect("127.0.0.1", _serverPort));

            Assert.Contains("不支持TLS", ex.Message);

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // 验证AUTH TLS确实被发送了
            Assert.Contains(commandsReceived, cmd =>
                cmd.StartsWith("AUTH TLS", StringComparison.OrdinalIgnoreCase));

            // 验证连接已断开
            Assert.False(client.IsConnected);
            Assert.Equal(FtpConnectionState.Disconnected, client.State);
        }

        [Fact]
        public async Task ExplicitFtps_AuthTls500_DisconnectsAndThrowsIOException()
        {
            // AUTH TLS返回500时也应断开连接并抛出IOException
            StartFakeServer();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                // 发送220欢迎消息
                writer.Write("220 Ready\r\n");

                // 读取AUTH TLS并返回500
                reader.ReadLine();
                writer.Write("500 Syntax error, command not recognized\r\n");

                Thread.Sleep(200);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;

            var ex = Assert.Throws<IOException>(() =>
                client.Connect("127.0.0.1", _serverPort));

            Assert.Contains("不支持TLS", ex.Message);
            Assert.False(client.IsConnected);

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));
        }

        [Fact]
        public void ExplicitFtps_IsTlsActive_FalseWhenNotConnected()
        {
            // 未连接时IsTlsActive应为false
            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;

            Assert.False(client.IsTlsActive);
        }

        [Fact]
        public async Task ExplicitFtps_CommandSequence_LogsEvents()
        {
            // 验证ExplicitFtps模式下的命令事件按正确顺序触发
            StartFakeServer();
            var sentCommands = new List<string>();

            var serverTask = Task.Run(() =>
            {
                using var serverClient = _fakeServer!.AcceptTcpClient();
                using var stream = serverClient.GetStream();
                using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                using var reader = new StreamReader(stream, Encoding.ASCII);

                // 发送220欢迎消息
                writer.Write("220 Welcome\r\n");

                // 读取AUTH TLS并返回502让测试快速完成
                reader.ReadLine();
                writer.Write("502 Not implemented\r\n");

                Thread.Sleep(200);
            });

            using var client = new FtpClientCore();
            client.Mode = ConnectionMode.ExplicitFtps;
            client.CommandSent += (_, e) => sentCommands.Add(e.Message);

            try
            {
                client.Connect("127.0.0.1", _serverPort);
            }
            catch (IOException)
            {
                // 预期的异常
            }

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // 验证AUTH TLS命令被发送并记录到事件
            Assert.Contains(sentCommands, cmd =>
                cmd.Contains("AUTH TLS", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task ExplicitFtps_StateIsDisconnected_AfterAuthTlsFailure()
        {
            // AUTH TLS失败后状态应回退为Disconnected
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
                // 预期的
            }

            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            // 验证状态已回退
            Assert.Equal(FtpConnectionState.Disconnected, client.State);
            Assert.False(client.IsTlsActive);
            Assert.False(client.IsConnected);
        }
    }
}
