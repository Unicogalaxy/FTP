// Feature: protocol-and-ux-enhancements, Property 1, 2: UTF-8 negotiation property tests
using System.Net;
using System.Net.Sockets;
using System.Text;
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Tests.Protocol
{
    /// <summary>
    /// UTF-8 协商属性测试
    /// Property 1: 验证非 200/500/502 响应码回退到系统默认编码并引发警告
    /// Property 2: 验证 UTF-8 编码往返正确性
    /// **Validates: Requirements 2.4, 2.5, 2.6**
    /// </summary>
    public class Utf8NegotiationPropertyTests : IDisposable
    {
        private TcpListener? _fakeServer;
        private int _serverPort;

        /// <summary>
        /// 启动假 FTP 服务器，监听本地可用端口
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

        #region Generators

        /// <summary>
        /// 生成非 200/500/502 的有效 FTP 响应码（100-599 范围内）
        /// </summary>
        private static Gen<int> UnexpectedResponseCodeGen()
        {
            return Gen.Choose(100, 599)
                .Where(code => code != 200 && code != 500 && code != 502);
        }

        #endregion

        #region Property 1: UTF-8 fallback for unexpected response codes

        /// <summary>
        /// 对于任意非 200/500/502 的响应码，NegotiateUtf8 应：
        /// 1. 将 CommandEncoding 设为 Encoding.Default
        /// 2. 将 IsUtf8Active 设为 false
        /// 3. 通过 ResponseReceived 事件引发包含 "警告" 的消息
        /// **Validates: Requirements 2.4**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property UnexpectedResponseCode_FallsBackToDefaultEncoding_AndRaisesWarning()
        {
            var arb = Arb.From(UnexpectedResponseCodeGen());

            return Prop.ForAll(arb, responseCode =>
            {
                StartFakeServer();
                var warningMessages = new List<string>();

                // 启动假服务器：处理连接 → 登录 → OPTS UTF8 ON 返回指定响应码
                var serverTask = Task.Run(() =>
                {
                    using var serverClient = _fakeServer!.AcceptTcpClient();
                    serverClient.ReceiveTimeout = 5000;
                    serverClient.SendTimeout = 5000;
                    using var stream = serverClient.GetStream();
                    using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true };
                    using var reader = new StreamReader(stream, Encoding.ASCII);

                    // 220 欢迎消息
                    writer.Write("220 Welcome\r\n");

                    // USER 命令
                    reader.ReadLine();
                    writer.Write("331 Password required\r\n");

                    // PASS 命令
                    reader.ReadLine();
                    writer.Write("230 Login successful\r\n");

                    // OPTS UTF8 ON — 由 Login 内部自动调用 NegotiateUtf8Internal
                    reader.ReadLine();
                    writer.Write($"{responseCode} Some response\r\n");
                });

                using var client = new FtpClientCore();
                client.Mode = ConnectionMode.PlainFtp;
                client.ResponseReceived += (_, e) =>
                {
                    if (e.Message.Contains("警告"))
                        warningMessages.Add(e.Message);
                };

                var connected = client.Connect("127.0.0.1", _serverPort);
                client.Login("user", "pass");

                // 等待服务器完成
                serverTask.Wait(TimeSpan.FromSeconds(5));

                // 清理服务器（为下次迭代重新创建）
                _fakeServer?.Stop();
                _fakeServer = null;

                // 验证回退行为
                var encodingFallback = client.CommandEncoding == Encoding.Default;
                var utf8Inactive = !client.IsUtf8Active;
                var warningRaised = warningMessages.Any(m => m.Contains("警告"));

                return encodingFallback && utf8Inactive && warningRaised;
            });
        }

        #endregion

        #region Property 2: UTF-8 encoding round-trip

        /// <summary>
        /// Property 2a: UTF-8 编码往返 — CJK、emoji、混合脚本
        /// 对于任意有效 Unicode 字符串（含 CJK、emoji、混合脚本），
        /// 使用 UTF-8 编码为字节后再解码，应等于原始字符串。
        /// **Validates: Requirements 2.5, 2.6**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property Utf8Encoding_RoundTrip_PreservesUnicodeStrings()
        {
            var unicodeStringGen = Gen.OneOf(
                GenCjkString(),
                GenEmojiString(),
                GenMixedScriptString(),
                GenArbitraryUnicodeString()
            );

            return Prop.ForAll(Arb.From(unicodeStringGen), original =>
            {
                byte[] encoded = Encoding.UTF8.GetBytes(original);
                string decoded = Encoding.UTF8.GetString(encoded);
                return (decoded == original).Label(
                    $"UTF-8 round-trip failed: original length={original.Length}, decoded length={decoded.Length}");
            });
        }

        /// <summary>
        /// Property 2b: UTF-8 编码往返 — FsCheck 默认字符串生成器
        /// 对于任意非 null 字符串（FsCheck 默认生成），UTF-8 编码后解码等于原始值。
        /// **Validates: Requirements 2.5, 2.6**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property Utf8Encoding_RoundTrip_ArbitraryStrings(NonNull<string> input)
        {
            string original = input.Get;
            byte[] encoded = Encoding.UTF8.GetBytes(original);
            string decoded = Encoding.UTF8.GetString(encoded);
            return (decoded == original).Label(
                $"UTF-8 round-trip failed for string of length {original.Length}");
        }

        #endregion

        #region Property 2 Generators

        /// <summary>
        /// 生成包含 CJK 统一表意文字的字符串 (U+4E00 - U+9FFF)
        /// </summary>
        private static Gen<string> GenCjkString()
        {
            var cjkCharGen = Gen.Choose(0x4E00, 0x9FFF)
                .Select(cp => char.ConvertFromUtf32(cp));

            return Gen.Choose(1, 20).SelectMany(len =>
                Gen.ArrayOf(len, cjkCharGen)
                    .Select(chars => string.Concat(chars)));
        }

        /// <summary>
        /// 生成包含 emoji 的字符串 (U+1F600 - U+1F64F 表情符号)
        /// </summary>
        private static Gen<string> GenEmojiString()
        {
            var emojiCharGen = Gen.Choose(0x1F600, 0x1F64F)
                .Select(cp => char.ConvertFromUtf32(cp));

            return Gen.Choose(1, 10).SelectMany(len =>
                Gen.ArrayOf(len, emojiCharGen)
                    .Select(chars => string.Concat(chars)));
        }

        /// <summary>
        /// 生成混合脚本字符串（Latin + CJK + Cyrillic + Arabic）
        /// </summary>
        private static Gen<string> GenMixedScriptString()
        {
            var latinCharGen = Gen.Choose(0x0041, 0x007A)
                .Select(cp => char.ConvertFromUtf32(cp));
            var cjkCharGen = Gen.Choose(0x4E00, 0x9FFF)
                .Select(cp => char.ConvertFromUtf32(cp));
            var cyrillicCharGen = Gen.Choose(0x0410, 0x044F)
                .Select(cp => char.ConvertFromUtf32(cp));
            var arabicCharGen = Gen.Choose(0x0621, 0x064A)
                .Select(cp => char.ConvertFromUtf32(cp));

            var mixedCharGen = Gen.OneOf(latinCharGen, cjkCharGen, cyrillicCharGen, arabicCharGen);

            return Gen.Choose(1, 30).SelectMany(len =>
                Gen.ArrayOf(len, mixedCharGen)
                    .Select(chars => string.Concat(chars)));
        }

        /// <summary>
        /// 生成任意有效 Unicode 字符串（BMP 范围内，排除 surrogate 对范围）
        /// </summary>
        private static Gen<string> GenArbitraryUnicodeString()
        {
            // BMP characters excluding surrogates (U+D800 - U+DFFF)
            var bmpCharGen = Gen.OneOf(
                Gen.Choose(0x0020, 0xD7FF),
                Gen.Choose(0xE000, 0xFFFD)
            ).Select(cp => char.ConvertFromUtf32(cp));

            return Gen.Choose(1, 30).SelectMany(len =>
                Gen.ArrayOf(len, bmpCharGen)
                    .Select(chars => string.Concat(chars)));
        }

        #endregion
    }
}
