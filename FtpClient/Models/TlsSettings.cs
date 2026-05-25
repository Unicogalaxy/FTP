using System.Security.Authentication;

namespace FtpClient.Models
{
    /// <summary>
    /// TLS连接配置
    /// </summary>
    public class TlsSettings
    {
        /// <summary>
        /// 连接模式（默认：纯文本FTP）
        /// </summary>
        public ConnectionMode Mode { get; set; } = ConnectionMode.PlainFtp;

        /// <summary>
        /// 是否接受自签名证书（默认：false）
        /// </summary>
        public bool AcceptSelfSignedCertificates { get; set; } = false;

        /// <summary>
        /// 启用的TLS协议版本（默认：TLS 1.2 | TLS 1.3）
        /// </summary>
        public SslProtocols EnabledProtocols { get; set; } = SslProtocols.Tls12 | SslProtocols.Tls13;
    }
}
