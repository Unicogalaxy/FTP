using System.Net.Security;
using System.Security.Authentication;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Tests.Protocol
{
    /// <summary>
    /// TlsManager单元测试
    /// 验证严格模式下证书验证、BuildAuthOptions协议过滤和构造函数参数校验
    /// </summary>
    public class TlsManagerTests
    {
        // ===== 构造函数测试 =====

        [Fact]
        public void Constructor_NullSettings_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => new TlsManager(null!));
        }

        // ===== 严格模式证书验证测试（AcceptSelfSignedCertificates=false） =====

        [Fact]
        public void ValidateServerCertificate_StrictMode_NoErrors_ReturnsTrue()
        {
            // 无任何策略错误时应通过验证
            var settings = new TlsSettings { AcceptSelfSignedCertificates = false };
            using var tlsManager = new TlsManager(settings);

            var result = tlsManager.ValidateServerCertificate(
                sender: new object(),
                certificate: null,
                chain: null,
                sslPolicyErrors: SslPolicyErrors.None);

            Assert.True(result);
        }

        [Fact]
        public void ValidateServerCertificate_StrictMode_NameMismatch_ReturnsFalse()
        {
            // 证书名称不匹配时应拒绝
            var settings = new TlsSettings { AcceptSelfSignedCertificates = false };
            using var tlsManager = new TlsManager(settings);

            var result = tlsManager.ValidateServerCertificate(
                sender: new object(),
                certificate: null,
                chain: null,
                sslPolicyErrors: SslPolicyErrors.RemoteCertificateNameMismatch);

            Assert.False(result);
        }

        [Fact]
        public void ValidateServerCertificate_StrictMode_ChainErrors_ReturnsFalse()
        {
            // 证书链错误时应拒绝
            var settings = new TlsSettings { AcceptSelfSignedCertificates = false };
            using var tlsManager = new TlsManager(settings);

            var result = tlsManager.ValidateServerCertificate(
                sender: new object(),
                certificate: null,
                chain: null,
                sslPolicyErrors: SslPolicyErrors.RemoteCertificateChainErrors);

            Assert.False(result);
        }

        [Fact]
        public void ValidateServerCertificate_StrictMode_NotAvailable_ReturnsFalse()
        {
            // 远程证书不可用时应拒绝
            var settings = new TlsSettings { AcceptSelfSignedCertificates = false };
            using var tlsManager = new TlsManager(settings);

            var result = tlsManager.ValidateServerCertificate(
                sender: new object(),
                certificate: null,
                chain: null,
                sslPolicyErrors: SslPolicyErrors.RemoteCertificateNotAvailable);

            Assert.False(result);
        }

        [Fact]
        public void ValidateServerCertificate_StrictMode_CombinedErrors_ReturnsFalse()
        {
            // 多个策略错误组合时应拒绝
            var settings = new TlsSettings { AcceptSelfSignedCertificates = false };
            using var tlsManager = new TlsManager(settings);

            var combinedErrors = SslPolicyErrors.RemoteCertificateNameMismatch
                               | SslPolicyErrors.RemoteCertificateChainErrors;

            var result = tlsManager.ValidateServerCertificate(
                sender: new object(),
                certificate: null,
                chain: null,
                sslPolicyErrors: combinedErrors);

            Assert.False(result);
        }

        // ===== 接受自签名模式测试（AcceptSelfSignedCertificates=true） =====

        [Theory]
        [InlineData(SslPolicyErrors.None)]
        [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch)]
        [InlineData(SslPolicyErrors.RemoteCertificateChainErrors)]
        [InlineData(SslPolicyErrors.RemoteCertificateNotAvailable)]
        [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors)]
        [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateNotAvailable)]
        [InlineData(SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNotAvailable)]
        [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNotAvailable)]
        public void ValidateServerCertificate_AcceptSelfSigned_AnyErrors_ReturnsTrue(SslPolicyErrors errors)
        {
            // 接受自签名模式下所有证书均应通过验证
            var settings = new TlsSettings { AcceptSelfSignedCertificates = true };
            using var tlsManager = new TlsManager(settings);

            var result = tlsManager.ValidateServerCertificate(
                sender: new object(),
                certificate: null,
                chain: null,
                sslPolicyErrors: errors);

            Assert.True(result);
        }

        // ===== BuildAuthOptions测试 =====

        [Fact]
        public void BuildAuthOptions_UnsafeProtocols_OnlyContainsTls12AndTls13()
        {
            // 即使配置了不安全协议，输出应仅包含Tls12和/或Tls13
            var settings = new TlsSettings
            {
#pragma warning disable SYSLIB0039 // 用于测试过滤逻辑
                EnabledProtocols = SslProtocols.Tls | SslProtocols.Tls11 | SslProtocols.Tls12 | SslProtocols.Tls13
#pragma warning restore SYSLIB0039
            };
            using var tlsManager = new TlsManager(settings);

            var options = tlsManager.BuildAuthOptions("ftp.example.com");

            // 验证仅包含安全协议
            var allowedProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
            Assert.Equal(allowedProtocols, options.EnabledSslProtocols);
        }

        [Fact]
        public void BuildAuthOptions_OnlyUnsafeProtocols_DefaultsToTls12AndTls13()
        {
            // 如果只配置了不安全协议，应回退到默认的Tls12|Tls13
            var settings = new TlsSettings
            {
#pragma warning disable SYSLIB0039 // 用于测试过滤逻辑
                EnabledProtocols = SslProtocols.Tls | SslProtocols.Tls11
#pragma warning restore SYSLIB0039
            };
            using var tlsManager = new TlsManager(settings);

            var options = tlsManager.BuildAuthOptions("ftp.example.com");

            var expectedProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
            Assert.Equal(expectedProtocols, options.EnabledSslProtocols);
        }

        [Fact]
        public void BuildAuthOptions_TargetHost_SetCorrectly()
        {
            // 验证TargetHost正确设置
            var settings = new TlsSettings();
            using var tlsManager = new TlsManager(settings);

            var options = tlsManager.BuildAuthOptions("ftp.myserver.com");

            Assert.Equal("ftp.myserver.com", options.TargetHost);
        }

        [Fact]
        public void BuildAuthOptions_SafeProtocols_PreservedAsIs()
        {
            // 如果只配置了安全协议（Tls12），应保持原样
            var settings = new TlsSettings
            {
                EnabledProtocols = SslProtocols.Tls12
            };
            using var tlsManager = new TlsManager(settings);

            var options = tlsManager.BuildAuthOptions("ftp.example.com");

            Assert.Equal(SslProtocols.Tls12, options.EnabledSslProtocols);
        }
    }
}
