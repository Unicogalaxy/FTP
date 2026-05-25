using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using FtpClient.Models;

namespace FtpClient.Protocol
{
    /// <summary>
    /// TLS管理器 - 负责SslStream的创建、TLS握手和证书验证
    /// </summary>
    public class TlsManager : IDisposable
    {
        private readonly TlsSettings _settings;
        private SslStream? _controlSslStream;
        private bool _disposed;

        /// <summary>
        /// 构造函数，接收TLS配置
        /// </summary>
        /// <param name="settings">TLS连接配置</param>
        public TlsManager(TlsSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// <summary>
        /// 当前TLS是否已激活（控制连接已加密）
        /// </summary>
        public bool IsTlsActive { get; private set; }

        /// <summary>
        /// 协商的TLS版本（握手成功后可用）
        /// </summary>
        public SslProtocols NegotiatedProtocol { get; private set; }

        /// <summary>
        /// 协商的密码套件（握手成功后可用）
        /// </summary>
        public string? NegotiatedCipherSuite { get; private set; }

        /// <summary>
        /// 包装控制连接流为SslStream并完成TLS握手
        /// </summary>
        /// <param name="innerStream">底层NetworkStream</param>
        /// <param name="targetHost">目标服务器主机名（用于证书验证）</param>
        /// <returns>已完成握手的SslStream</returns>
        /// <exception cref="AuthenticationException">TLS握手失败</exception>
        public SslStream WrapControlStream(Stream innerStream, string targetHost)
        {
            if (innerStream == null)
                throw new ArgumentNullException(nameof(innerStream));
            if (string.IsNullOrEmpty(targetHost))
                throw new ArgumentException("目标主机名不能为空", nameof(targetHost));

            var sslStream = new SslStream(
                innerStream,
                leaveInnerStreamOpen: false,
                userCertificateValidationCallback: ValidateServerCertificate);

            var authOptions = BuildAuthOptions(targetHost);
            sslStream.AuthenticateAsClient(authOptions);

            // 握手成功，记录协商结果
            _controlSslStream = sslStream;
            IsTlsActive = true;
            NegotiatedProtocol = sslStream.SslProtocol;
            NegotiatedCipherSuite = sslStream.NegotiatedCipherSuite.ToString();

            return sslStream;
        }

        /// <summary>
        /// 包装数据连接流为SslStream并完成TLS握手
        /// </summary>
        /// <param name="innerStream">底层NetworkStream</param>
        /// <param name="targetHost">目标服务器主机名</param>
        /// <returns>已完成握手的SslStream</returns>
        /// <exception cref="AuthenticationException">TLS握手失败</exception>
        public SslStream WrapDataStream(Stream innerStream, string targetHost)
        {
            if (innerStream == null)
                throw new ArgumentNullException(nameof(innerStream));
            if (string.IsNullOrEmpty(targetHost))
                throw new ArgumentException("目标主机名不能为空", nameof(targetHost));

            var sslStream = new SslStream(
                innerStream,
                leaveInnerStreamOpen: false,
                userCertificateValidationCallback: ValidateServerCertificate);

            var authOptions = BuildAuthOptions(targetHost);
            sslStream.AuthenticateAsClient(authOptions);

            return sslStream;
        }

        /// <summary>
        /// 证书验证回调 - 根据配置决定是否接受服务器证书
        /// </summary>
        /// <param name="sender">发送者</param>
        /// <param name="certificate">服务器证书</param>
        /// <param name="chain">证书链</param>
        /// <param name="sslPolicyErrors">SSL策略错误</param>
        /// <returns>是否接受证书</returns>
        internal bool ValidateServerCertificate(
            object sender,
            X509Certificate? certificate,
            X509Chain? chain,
            SslPolicyErrors sslPolicyErrors)
        {
            // 如果配置为接受自签名证书，则始终返回true
            if (_settings.AcceptSelfSignedCertificates)
            {
                return true;
            }

            // 严格模式：仅当没有任何策略错误时才接受
            return sslPolicyErrors == SslPolicyErrors.None;
        }

        /// <summary>
        /// 构建SslClientAuthenticationOptions - 配置TLS握手参数
        /// 强制使用TLS 1.2+，过滤掉不安全的协议版本
        /// </summary>
        /// <param name="targetHost">目标主机名</param>
        /// <returns>认证选项</returns>
        internal SslClientAuthenticationOptions BuildAuthOptions(string targetHost)
        {
            // 从配置中获取启用的协议，但强制过滤掉TLS 1.2以下的不安全协议
            var requestedProtocols = _settings.EnabledProtocols;
            var safeProtocols = requestedProtocols & (SslProtocols.Tls12 | SslProtocols.Tls13);

            // 如果过滤后没有有效协议，默认使用TLS 1.2 | TLS 1.3
            if (safeProtocols == SslProtocols.None)
            {
                safeProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
            }

            return new SslClientAuthenticationOptions
            {
                TargetHost = targetHost,
                EnabledSslProtocols = safeProtocols,
                RemoteCertificateValidationCallback = ValidateServerCertificate
            };
        }

        /// <summary>
        /// 释放资源
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// 释放托管和非托管资源
        /// </summary>
        /// <param name="disposing">是否释放托管资源</param>
        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    _controlSslStream?.Dispose();
                    _controlSslStream = null;
                }

                IsTlsActive = false;
                _disposed = true;
            }
        }
    }
}
