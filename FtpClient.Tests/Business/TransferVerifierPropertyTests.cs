// Feature: connection-resilience
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Business;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// TransferVerifier 纯函数属性测试
    /// 验证传输大小校验与哈希比对的正确性
    /// </summary>
    public class TransferVerifierPropertyTests
    {
        #region Property 5: 传输大小校验正确性

        /// <summary>
        /// Property 5a: CompareSize 返回 true 当且仅当两者相等
        /// 对于任意 (localSize, remoteSize) 对，CompareSize 返回 true ⟺ localSize == remoteSize
        /// **Validates: Requirements 3.1, 3.5**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property CompareSize_ReturnsTrue_IfAndOnlyIf_SizesAreEqual(long localSize, long remoteSize)
        {
            bool result = TransferVerifier.CompareSize(localSize, remoteSize);
            bool expected = localSize == remoteSize;
            return (result == expected).Label(
                $"CompareSize({localSize}, {remoteSize}): expected={expected}, actual={result}");
        }

        /// <summary>
        /// Property 5b: CompareSize 对相同值总是返回 true（自反性）
        /// **Validates: Requirements 3.1, 3.5**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property CompareSize_SameValue_AlwaysReturnsTrue(long size)
        {
            bool result = TransferVerifier.CompareSize(size, size);
            return result.Label($"CompareSize({size}, {size}) should always be true");
        }

        /// <summary>
        /// Property 5c: CompareHash 不区分大小写
        /// 对于任意哈希字符串，CompareHash 应忽略大小写差异
        /// **Validates: Requirements 3.1, 3.5**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property CompareHash_IsCaseInsensitive()
        {
            var nonNullStringGen = Arb.Default.NonEmptyString().Generator
                .Select(s => s.Get);

            return Prop.ForAll(Arb.From(nonNullStringGen), hash =>
            {
                bool upperVsLower = TransferVerifier.CompareHash(hash.ToUpperInvariant(), hash.ToLowerInvariant());
                return upperVsLower.Label(
                    $"CompareHash(\"{hash.ToUpperInvariant()}\", \"{hash.ToLowerInvariant()}\") should be true");
            });
        }

        /// <summary>
        /// Property 5d: CompareHash 对相同字符串总是返回 true（自反性）
        /// **Validates: Requirements 3.1, 3.5**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property CompareHash_SameString_AlwaysReturnsTrue()
        {
            var nonNullStringGen = Arb.Default.NonEmptyString().Generator
                .Select(s => s.Get);

            return Prop.ForAll(Arb.From(nonNullStringGen), hash =>
            {
                bool result = TransferVerifier.CompareHash(hash, hash);
                return result.Label($"CompareHash(\"{hash}\", \"{hash}\") should always be true");
            });
        }

        /// <summary>
        /// Property 5e: CompareHash 返回 true 当且仅当两字符串忽略大小写相等
        /// 对于任意哈希字符串对，CompareHash 等价于 OrdinalIgnoreCase 比较
        /// **Validates: Requirements 3.1, 3.5**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property CompareHash_EquivalentTo_OrdinalIgnoreCaseComparison()
        {
            var nonNullStringGen = Arb.Default.NonEmptyString().Generator
                .Select(s => s.Get);

            return Prop.ForAll(Arb.From(nonNullStringGen), Arb.From(nonNullStringGen), (hash1, hash2) =>
            {
                bool result = TransferVerifier.CompareHash(hash1, hash2);
                bool expected = string.Equals(hash1, hash2, StringComparison.OrdinalIgnoreCase);
                return (result == expected).Label(
                    $"CompareHash(\"{hash1}\", \"{hash2}\"): expected={expected}, actual={result}");
            });
        }

        /// <summary>
        /// Property 5f: IsUnsupportedCommand 仅对 500 和 502 返回 true
        /// 对于任意 FTP 响应码，IsUnsupportedCommand 返回 true 当且仅当 code == 500 或 code == 502
        /// **Validates: Requirements 3.1, 3.5**
        /// </summary>
        [Property(MaxTest = 300)]
        public Property IsUnsupportedCommand_ReturnsTrue_OnlyFor500And502()
        {
            var responseCodeGen = Gen.Choose(100, 599);

            return Prop.ForAll(Arb.From(responseCodeGen), code =>
            {
                bool result = TransferVerifier.IsUnsupportedCommand(code);
                bool expected = code == 500 || code == 502;
                return (result == expected).Label(
                    $"IsUnsupportedCommand({code}): expected={expected}, actual={result}");
            });
        }

        #endregion
    }
}
