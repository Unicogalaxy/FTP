// Feature: ftps-tls-support, Property 4: TlsSettings序列化往返一致性
using System.Security.Authentication;
using System.Text.Json;
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Models;

namespace FtpClient.Tests.Models
{
    /// <summary>
    /// TlsSettings序列化往返属性测试
    /// 验证任意有效TlsSettings对象经JSON序列化/反序列化后与原始对象相等
    /// </summary>
    public class TlsSettingsPropertyTests
    {
        /// <summary>
        /// **Validates: Requirements 5.1**
        /// 对任意有效的TlsSettings对象，JSON序列化后再反序列化，所有属性值应与原始对象一致
        /// </summary>
        [Property(MaxTest = 100)]
        public Property TlsSettings_JsonRoundTrip_PreservesAllProperties()
        {
            var arb = Arb.From(TlsSettingsGenerator());

            return Prop.ForAll(arb, settings =>
            {
                // 序列化为JSON
                var json = JsonSerializer.Serialize(settings);

                // 反序列化回TlsSettings对象
                var deserialized = JsonSerializer.Deserialize<TlsSettings>(json);

                // 验证反序列化后的对象与原始对象所有属性相等
                return deserialized != null
                    && deserialized.Mode == settings.Mode
                    && deserialized.AcceptSelfSignedCertificates == settings.AcceptSelfSignedCertificates
                    && deserialized.EnabledProtocols == settings.EnabledProtocols;
            });
        }

        /// <summary>
        /// 生成随机TlsSettings对象的生成器
        /// </summary>
        private static Gen<TlsSettings> TlsSettingsGenerator()
        {
            // 仅生成有效的TLS协议组合（TLS 1.2和/或TLS 1.3）
            var validProtocols = new[]
            {
                SslProtocols.Tls12,
                SslProtocols.Tls13,
                SslProtocols.Tls12 | SslProtocols.Tls13
            };

            return from mode in Gen.Elements(ConnectionMode.PlainFtp, ConnectionMode.ExplicitFtps)
                   from acceptSelfSigned in Arb.Generate<bool>()
                   from protocols in Gen.Elements(validProtocols)
                   select new TlsSettings
                   {
                       Mode = mode,
                       AcceptSelfSignedCertificates = acceptSelfSigned,
                       EnabledProtocols = protocols
                   };
        }
    }
}
