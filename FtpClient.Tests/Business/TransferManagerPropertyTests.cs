// Feature: connection-resilience
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Business;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// TransferManager 属性测试
    /// 验证动态缓冲区大小选择逻辑
    /// </summary>
    public class TransferManagerPropertyTests
    {
        private const long TenMB = 10L * 1024 * 1024;       // 10485760
        private const long HundredMB = 100L * 1024 * 1024;  // 104857600

        #region Property 7: 动态缓冲区大小选择

        /// <summary>
        /// Property 7a: Dynamic 模式下，fileSize &lt; 10MB 时返回 8192
        /// **Validates: Requirements 4.1, 4.2**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property Dynamic_SmallFile_Returns8192()
        {
            var fileSizeGen = Gen.Choose(0, (int)(TenMB - 1));
            var arb = Arb.From(fileSizeGen.Select(x => (long)x));

            var settings = new LargeFileBufferSettings { Mode = BufferMode.Dynamic };

            return Prop.ForAll(arb, fileSize =>
            {
                int result = TransferManager.CalculateBufferSize(fileSize, settings);
                return (result == 8192).Label(
                    $"fileSize={fileSize} (<10MB): expected=8192, actual={result}");
            });
        }

        /// <summary>
        /// Property 7b: Dynamic 模式下，10MB ≤ fileSize ≤ 100MB 时返回 65536
        /// **Validates: Requirements 4.1, 4.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property Dynamic_MediumFile_Returns65536()
        {
            var fileSizeGen = Gen.Choose((int)TenMB, (int)HundredMB);
            var arb = Arb.From(fileSizeGen.Select(x => (long)x));

            var settings = new LargeFileBufferSettings { Mode = BufferMode.Dynamic };

            return Prop.ForAll(arb, fileSize =>
            {
                int result = TransferManager.CalculateBufferSize(fileSize, settings);
                return (result == 65536).Label(
                    $"fileSize={fileSize} (10MB-100MB): expected=65536, actual={result}");
            });
        }

        /// <summary>
        /// Property 7c: Dynamic 模式下，fileSize &gt; 100MB 时返回 262144
        /// **Validates: Requirements 4.1, 4.4**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property Dynamic_LargeFile_Returns262144()
        {
            // Generate file sizes from 100MB+1 up to ~1GB
            var fileSizeGen = Gen.Choose((int)HundredMB + 1, 1_073_741_824);
            var arb = Arb.From(fileSizeGen.Select(x => (long)x));

            var settings = new LargeFileBufferSettings { Mode = BufferMode.Dynamic };

            return Prop.ForAll(arb, fileSize =>
            {
                int result = TransferManager.CalculateBufferSize(fileSize, settings);
                return (result == 262144).Label(
                    $"fileSize={fileSize} (>100MB): expected=262144, actual={result}");
            });
        }

        /// <summary>
        /// Property 7d: Fixed 模式下，返回 K × 1024
        /// 对于任意正整数 K，CalculateBufferSize 返回 K*1024
        /// **Validates: Requirements 4.1, 4.2, 4.3, 4.4**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property Fixed_ReturnsKTimes1024()
        {
            var kGen = Gen.Choose(1, 10240); // 1KB to 10MB in KB
            var fileSizeGen = Gen.Choose(0, int.MaxValue).Select(x => (long)x);

            return Prop.ForAll(
                Arb.From(kGen),
                Arb.From(fileSizeGen),
                (k, fileSize) =>
                {
                    var settings = new LargeFileBufferSettings
                    {
                        Mode = BufferMode.Fixed,
                        FixedBufferSizeKB = k
                    };

                    int result = TransferManager.CalculateBufferSize(fileSize, settings);
                    int expected = k * 1024;
                    return (result == expected).Label(
                        $"Fixed mode K={k}, fileSize={fileSize}: expected={expected}, actual={result}");
                });
        }

        #endregion
    }
}
