// Feature: ftps-tls-support, Property 2: TLS协议版本强制执行
using System.Security.Authentication;
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Tests.Protocol
{
    /// <summary>
    /// TlsManager属性测试
    /// 验证BuildAuthOptions方法强制仅使用TLS 1.2和/或TLS 1.3协议
    /// </summary>
    public class TlsManagerPropertyTests
    {
        // 不安全的协议版本（不应出现在输出中）
#pragma warning disable SYSLIB0039, CS0618 // 测试需要使用已弃用的协议值
        private const SslProtocols UnsafeProtocols =
            SslProtocols.Ssl2 | SslProtocols.Ssl3 |
            SslProtocols.Tls | SslProtocols.Tls11;
#pragma warning restore SYSLIB0039, CS0618

        // 安全的协议版本（仅这些可出现在输出中）
        private const SslProtocols SafeProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;

        /// <summary>
        /// **Validates: Requirements 3.4**
        /// 对任意SslProtocols枚举值作为输入，BuildAuthOptions的EnabledSslProtocols输出
        /// 仅包含Tls12和/或Tls13，不安全协议（Ssl2、Ssl3、Tls、Tls11）永远不会出现
        /// </summary>
        [Property(MaxTest = 100)]
        public Property BuildAuthOptions_EnforcesOnlyTls12AndTls13()
        {
            var arb = Arb.From(SslProtocolsGenerator());

            return Prop.ForAll(arb, inputProtocols =>
            {
                // 创建使用随机协议配置的TlsSettings
                var settings = new TlsSettings
                {
                    EnabledProtocols = inputProtocols
                };

                using var tlsManager = new TlsManager(settings);

                // 调用BuildAuthOptions获取实际配置的协议
                var authOptions = tlsManager.BuildAuthOptions("test.example.com");
                var resultProtocols = authOptions.EnabledSslProtocols;

                // 验证1：输出不包含任何不安全协议
                var containsUnsafe = (resultProtocols & UnsafeProtocols) != SslProtocols.None;

                // 验证2：输出仅为Tls12和/或Tls13的子集（或等于SafeProtocols作为默认回退）
                var isSubsetOfSafe = (resultProtocols & ~SafeProtocols) == SslProtocols.None;

                // 验证3：输出不能为None（至少有一个有效协议）
                var isNotNone = resultProtocols != SslProtocols.None;

                return (!containsUnsafe && isSubsetOfSafe && isNotNone)
                    .Label($"输入: {inputProtocols}, 输出: {resultProtocols}");
            });
        }

        /// <summary>
        /// **Validates: Requirements 3.4**
        /// 当输入仅包含不安全协议（过滤后为空）时，应回退到Tls12|Tls13
        /// </summary>
        [Property(MaxTest = 100)]
        public Property BuildAuthOptions_FallsBackToTls12Tls13_WhenAllProtocolsUnsafe()
        {
            var arb = Arb.From(UnsafeOnlySslProtocolsGenerator());

            return Prop.ForAll(arb, inputProtocols =>
            {
                var settings = new TlsSettings
                {
                    EnabledProtocols = inputProtocols
                };

                using var tlsManager = new TlsManager(settings);

                var authOptions = tlsManager.BuildAuthOptions("test.example.com");
                var resultProtocols = authOptions.EnabledSslProtocols;

                // 当输入仅含不安全协议时，输出应回退到Tls12|Tls13
                return (resultProtocols == SafeProtocols)
                    .Label($"输入: {inputProtocols}, 期望: {SafeProtocols}, 实际: {resultProtocols}");
            });
        }

        /// <summary>
        /// 生成随机SslProtocols枚举值（包括所有可能的不安全组合）
        /// </summary>
        private static Gen<SslProtocols> SslProtocolsGenerator()
        {
            // SslProtocols枚举值: None=0, Ssl2=12, Ssl3=48, Tls=192, Tls11=768, Tls12=3072, Tls13=12288
#pragma warning disable SYSLIB0039, CS0618 // 测试需要使用已弃用的协议值
            var allValues = new[]
            {
                SslProtocols.None,
                SslProtocols.Ssl2,
                SslProtocols.Ssl3,
                SslProtocols.Tls,
                SslProtocols.Tls11,
                SslProtocols.Tls12,
                SslProtocols.Tls13
            };
#pragma warning restore SYSLIB0039, CS0618

            // 生成随机的标志组合
            return from flags in Gen.SubListOf(allValues)
                   select flags.Aggregate(SslProtocols.None, (acc, p) => acc | p);
        }

        /// <summary>
        /// 生成仅包含不安全协议的SslProtocols值（用于测试回退逻辑）
        /// </summary>
        private static Gen<SslProtocols> UnsafeOnlySslProtocolsGenerator()
        {
            var unsafeValues = new[]
            {
                SslProtocols.None,
#pragma warning disable SYSLIB0039, CS0618 // 测试需要使用已弃用的协议值
                SslProtocols.Ssl2,
                SslProtocols.Ssl3,
                SslProtocols.Tls,
                SslProtocols.Tls11,
#pragma warning restore SYSLIB0039, CS0618
            };

            // 生成至少包含一个不安全协议的组合（排除空集情况也会触发回退）
            return from flags in Gen.SubListOf(unsafeValues)
                   select flags.Aggregate(SslProtocols.None, (acc, p) => acc | p);
        }
    }
}
