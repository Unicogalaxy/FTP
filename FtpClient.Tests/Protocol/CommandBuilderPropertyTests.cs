// Feature: connection-resilience, Property 6
using FsCheck;
using FsCheck.Xunit;
using System.Text;
using FtpClient.Protocol;

namespace FtpClient.Tests.Protocol
{
    /// <summary>
    /// CommandBuilder 属性测试
    /// 验证 Noop/Xmd5/Xcrc 命令格式正确性与长度约束
    /// **Validates: Requirements 2.6, 3.8, 3.9**
    /// </summary>
    public class CommandBuilderPropertyTests
    {
        #region Generators

        /// <summary>
        /// 生成非空非纯空白的文件名，长度限制在 1-100 以确保命令不超过 512 字节
        /// </summary>
        private static Gen<string> NonWhitespaceFilenameGen()
        {
            // 生成至少包含一个非空白字符的字符串
            var printableChars = Enumerable.Range(0x21, 0x7E - 0x21 + 1)
                .Select(i => (char)i)
                .ToArray();

            return from len in Gen.Choose(1, 100)
                   from chars in Gen.ArrayOf(len, Gen.Elements(printableChars))
                   select new string(chars);
        }

        #endregion

        #region Property 6: FTP 命令格式正确性

        /// <summary>
        /// Noop() 始终返回固定字符串 "NOOP\r\n"
        /// **Validates: Requirements 2.6**
        /// </summary>
        [Fact]
        public void Noop_ReturnsFixedCommand()
        {
            var result = CommandBuilder.Noop();
            Assert.Equal("NOOP\r\n", result);
        }

        /// <summary>
        /// 对于任意非空非纯空白文件名，Xmd5(f) 返回 "XMD5 " + f + "\r\n"
        /// **Validates: Requirements 3.8**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property Xmd5_FormatsCorrectly()
        {
            var arb = Arb.From(NonWhitespaceFilenameGen());

            return Prop.ForAll(arb, filename =>
            {
                var result = CommandBuilder.Xmd5(filename);
                var expected = "XMD5 " + filename + "\r\n";
                return result == expected;
            });
        }

        /// <summary>
        /// 对于任意非空非纯空白文件名，Xcrc(f) 返回 "XCRC " + f + "\r\n"
        /// **Validates: Requirements 3.9**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property Xcrc_FormatsCorrectly()
        {
            var arb = Arb.From(NonWhitespaceFilenameGen());

            return Prop.ForAll(arb, filename =>
            {
                var result = CommandBuilder.Xcrc(filename);
                var expected = "XCRC " + filename + "\r\n";
                return result == expected;
            });
        }

        /// <summary>
        /// 对于任意非空非纯空白文件名，所有新命令长度 ≤ 512 字节
        /// **Validates: Requirements 2.6, 3.8, 3.9**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property AllNewCommands_WithinMaxLength()
        {
            var arb = Arb.From(NonWhitespaceFilenameGen());

            return Prop.ForAll(arb, filename =>
            {
                var noop = CommandBuilder.Noop();
                var xmd5 = CommandBuilder.Xmd5(filename);
                var xcrc = CommandBuilder.Xcrc(filename);

                return Encoding.ASCII.GetByteCount(noop) <= 512
                    && Encoding.ASCII.GetByteCount(xmd5) <= 512
                    && Encoding.ASCII.GetByteCount(xcrc) <= 512;
            });
        }

        #endregion
    }
}
