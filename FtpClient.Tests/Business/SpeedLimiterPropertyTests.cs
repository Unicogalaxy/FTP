// Feature: protocol-and-ux-enhancements
using System.Diagnostics;
using System.Text.Json;
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Business;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// SpeedLimiter 属性测试
    /// 验证限速器的正确性属性
    /// </summary>
    public class SpeedLimiterPropertyTests
    {
        #region Property 9: Speed limiter tolerance

        /// <summary>
        /// Property 9: Speed limiter tolerance
        /// For any target speed limit and for any simulated transfer of random-sized chunks
        /// over a 3-second sliding window, the measured effective throughput SHALL be within
        /// ±10% of the target rate.
        ///
        /// Simulation approach: call CalculateDelay repeatedly with random chunk sizes,
        /// accumulate returned delays as simulated elapsed time. The SpeedLimiter uses a
        /// token-bucket algorithm where delay = (cumulativeBytesConsumed / rate) - realElapsed.
        /// Since the test runs instantly (realElapsed ≈ 0), the last returned delay represents
        /// the total time the transfer "should" have taken. The effective throughput is then
        /// totalBytes / lastDelay, which should equal the target rate within ±10%.
        ///
        /// **Validates: Requirements 5.6**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property SpeedLimiter_Tolerance_WithinTenPercent()
        {
            // Generate a speed limit between 10 and 1000 KB/s (keeping reasonable range for simulation)
            var limitGen = Gen.Choose(10, 1000);

            // Generate direction
            var directionGen = Gen.Elements(TransferDirection.Upload, TransferDirection.Download);

            // Generate a list of random chunk sizes (1 KB to 64 KB) simulating realistic transfer blocks
            var chunkListGen = Gen.Choose(1024, 65536)
                .ListOf()
                .Where(l => l.Count >= 10); // at least 10 chunks to be meaningful

            var testGen = from limit in limitGen
                          from direction in directionGen
                          from chunks in chunkListGen
                          select (limit, direction, chunks);

            return Prop.ForAll(Arb.From(testGen), tuple =>
            {
                var (limitKBps, direction, chunks) = tuple;
                var limiter = new SpeedLimiter();

                if (direction == TransferDirection.Upload)
                    limiter.UploadLimitKBps = limitKBps;
                else
                    limiter.DownloadLimitKBps = limitKBps;

                long targetBytesPerSecond = (long)limitKBps * 1024;
                double targetWindowSeconds = 3.0;
                long targetBytesForWindow = (long)(targetBytesPerSecond * targetWindowSeconds);

                // Simulate the transfer: call CalculateDelay for each chunk.
                // The SpeedLimiter's CalculateDelay returns the cumulative delay needed
                // (requiredTime - elapsedTime). Since test runs nearly instantly,
                // the last delay value ≈ totalBytesConsumed / rate, representing
                // the total time the transfer should take.
                long totalBytes = 0;
                int lastDelayMs = 0;

                foreach (var chunkSize in chunks)
                {
                    totalBytes += chunkSize;
                    lastDelayMs = limiter.CalculateDelay(direction, chunkSize);

                    // Stop once we've simulated enough bytes for a 3-second window
                    if (totalBytes >= targetBytesForWindow)
                        break;
                }

                // If we didn't accumulate enough bytes to fill the window,
                // keep sending more chunks until we do
                var rng = new System.Random(limitKBps * 31 + chunks.Count);
                while (totalBytes < targetBytesForWindow)
                {
                    int chunkSize = rng.Next(1024, 65536);
                    totalBytes += chunkSize;
                    lastDelayMs = limiter.CalculateDelay(direction, chunkSize);
                }

                // The last delay returned is the cumulative required delay from start.
                // Since real elapsed ≈ 0, lastDelay ≈ totalBytes / rate.
                // Effective throughput = totalBytes / lastDelay
                double lastDelaySeconds = lastDelayMs / 1000.0;

                // Guard: if no delay was ever returned, the throughput would be infinite
                if (lastDelaySeconds <= 0)
                {
                    return false.Label(
                        $"No delay returned for limit={limitKBps} KB/s, totalBytes={totalBytes}. " +
                        $"Expected non-zero delay for data exceeding 3-second window.");
                }

                // Calculate effective throughput
                double effectiveBytesPerSecond = totalBytes / lastDelaySeconds;
                double effectiveKBps = effectiveBytesPerSecond / 1024.0;

                // Verify within ±10% of target
                double lowerBound = limitKBps * 0.9;
                double upperBound = limitKBps * 1.1;

                bool withinTolerance = effectiveKBps >= lowerBound && effectiveKBps <= upperBound;

                return withinTolerance.Label(
                    $"Limit={limitKBps} KB/s, Direction={direction}, " +
                    $"Effective={effectiveKBps:F2} KB/s, " +
                    $"Expected range=[{lowerBound:F2}, {upperBound:F2}] KB/s, " +
                    $"TotalBytes={totalBytes}, TotalDelay={lastDelayMs}ms");
            });
        }

        #endregion

        #region Property 8: Speed limiter throttling correctness

        /// <summary>
        /// Property 8a: When limit is 0 (unlimited), CalculateDelay returns 0 for any direction and bytes.
        /// For any transfer direction and any positive bytes transferred, when the speed limit is 0,
        /// CalculateDelay SHALL return 0.
        /// **Validates: Requirements 5.2, 5.3, 5.4**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property CalculateDelay_ReturnsZero_WhenLimitIsZero()
        {
            var directionGen = Gen.Elements(TransferDirection.Upload, TransferDirection.Download);
            var bytesGen = Gen.Choose(1, 1024 * 1024); // 1 byte to 1 MB

            var gen = from direction in directionGen
                      from bytes in bytesGen
                      select (direction, bytes);

            return Prop.ForAll(Arb.From(gen), tuple =>
            {
                var limiter = new SpeedLimiter
                {
                    UploadLimitKBps = 0,
                    DownloadLimitKBps = 0
                };

                var delay = limiter.CalculateDelay(tuple.direction, tuple.bytes);

                return (delay == 0).Label(
                    $"Direction={tuple.direction}, Bytes={tuple.bytes}: expected delay=0 (unlimited), got {delay}");
            });
        }

        /// <summary>
        /// Property 8b: When limit > 0, CalculateDelay returns a non-negative delay for any direction and bytes.
        /// For any positive speed limit (1-102400 KB/s) and any transfer direction and any chunk of bytes,
        /// CalculateDelay SHALL return a value >= 0.
        /// **Validates: Requirements 5.2, 5.3, 5.4**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property CalculateDelay_ReturnsNonNegative_WhenLimitPositive()
        {
            var limitGen = Gen.Choose(1, 102400);
            var directionGen = Gen.Elements(TransferDirection.Upload, TransferDirection.Download);
            var bytesGen = Gen.Choose(1, 1024 * 1024);

            var gen = from limit in limitGen
                      from direction in directionGen
                      from bytes in bytesGen
                      select (limit, direction, bytes);

            return Prop.ForAll(Arb.From(gen), tuple =>
            {
                var limiter = new SpeedLimiter
                {
                    UploadLimitKBps = tuple.direction == TransferDirection.Upload ? tuple.limit : 0,
                    DownloadLimitKBps = tuple.direction == TransferDirection.Download ? tuple.limit : 0
                };

                var delay = limiter.CalculateDelay(tuple.direction, tuple.bytes);

                return (delay >= 0).Label(
                    $"Direction={tuple.direction}, Limit={tuple.limit} KB/s, Bytes={tuple.bytes}: " +
                    $"expected delay >= 0, got {delay}");
            });
        }

        /// <summary>
        /// Property 8c: When limit > 0 and a sequence of chunks is transferred, the cumulative delay
        /// ensures throughput does not exceed the configured limit.
        /// The token bucket algorithm calculates: requiredTime = totalBytes / limitBytesPerSec,
        /// and delay = max(0, requiredTime - elapsedTime). Since test calls happen nearly instantly
        /// (elapsed ≈ 0), the total returned delay should approximate totalBytes / limitBytesPerSec.
        /// We verify: totalDelayMs >= (totalBytes / limitBytesPerSec * 1000) - tolerance.
        /// **Validates: Requirements 5.2, 5.3, 5.4**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property CalculateDelay_KeepsThroughputAtOrBelowLimit()
        {
            var limitGen = Gen.Choose(1, 10240); // Keep limit reasonable
            var directionGen = Gen.Elements(TransferDirection.Upload, TransferDirection.Download);
            // Generate a sequence of 5-20 chunks with sizes 4 KB to 256 KB to ensure meaningful data transfer
            var chunksGen = Gen.Choose(5, 20).SelectMany(count =>
                Gen.ListOf(count, Gen.Choose(4096, 256 * 1024)));

            var gen = from limit in limitGen
                      from direction in directionGen
                      from chunks in chunksGen
                      select (limit, direction, chunks: chunks.ToList());

            return Prop.ForAll(Arb.From(gen), tuple =>
            {
                var limiter = new SpeedLimiter
                {
                    UploadLimitKBps = tuple.direction == TransferDirection.Upload ? tuple.limit : 0,
                    DownloadLimitKBps = tuple.direction == TransferDirection.Download ? tuple.limit : 0
                };

                long totalBytes = 0;
                long totalDelayMs = 0;

                foreach (var chunk in tuple.chunks)
                {
                    var delay = limiter.CalculateDelay(tuple.direction, chunk);
                    totalBytes += chunk;
                    totalDelayMs += delay;
                }

                // The limit in bytes per second
                long limitBytesPerSecond = (long)tuple.limit * 1024;

                // The minimum delay required to keep throughput at or below the limit
                // when real elapsed time is near zero:
                // requiredTime = totalBytes / limitBytesPerSecond (seconds)
                // The algorithm returns delay in ms, truncated to int.
                // Each truncation can lose up to 1ms, so allow tolerance of N chunks * 1ms.
                double requiredDelayMs = (double)totalBytes / limitBytesPerSecond * 1000.0;

                // Allow tolerance: real elapsed time between calls (small but non-zero)
                // plus integer truncation (up to 1ms per call)
                double toleranceMs = tuple.chunks.Count * 1.0 + 5.0; // 1ms per chunk + 5ms base

                bool delayIsSufficient = totalDelayMs >= requiredDelayMs - toleranceMs;

                return delayIsSufficient.Label(
                    $"Direction={tuple.direction}, Limit={tuple.limit} KB/s, " +
                    $"TotalBytes={totalBytes}, TotalDelay={totalDelayMs}ms, " +
                    $"RequiredDelay={requiredDelayMs:F1}ms, Tolerance={toleranceMs:F1}ms");
            });
        }

        /// <summary>
        /// Property 8d: Upload and download limits are applied independently.
        /// For any positive upload limit with zero download limit, CalculateDelay for download
        /// SHALL return 0, and vice versa.
        /// **Validates: Requirements 5.2, 5.3, 5.4**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property CalculateDelay_LimitsAppliedIndependently()
        {
            var limitGen = Gen.Choose(1, 102400);
            var bytesGen = Gen.Choose(1024, 512 * 1024);

            var gen = from limit in limitGen
                      from bytes in bytesGen
                      select (limit, bytes);

            return Prop.ForAll(Arb.From(gen), tuple =>
            {
                // Upload limit set, download unlimited
                var limiter1 = new SpeedLimiter
                {
                    UploadLimitKBps = tuple.limit,
                    DownloadLimitKBps = 0
                };
                var downloadDelay = limiter1.CalculateDelay(TransferDirection.Download, tuple.bytes);

                // Download limit set, upload unlimited
                var limiter2 = new SpeedLimiter
                {
                    UploadLimitKBps = 0,
                    DownloadLimitKBps = tuple.limit
                };
                var uploadDelay = limiter2.CalculateDelay(TransferDirection.Upload, tuple.bytes);

                return (downloadDelay == 0 && uploadDelay == 0).Label(
                    $"Limit={tuple.limit} KB/s, Bytes={tuple.bytes}: " +
                    $"download delay (upload-only limit) = {downloadDelay} (expected 0), " +
                    $"upload delay (download-only limit) = {uploadDelay} (expected 0)");
            });
        }

        #endregion

        #region Property 10: Speed limit settings serialization round-trip

        /// <summary>
        /// Property 10: Speed limit settings serialization round-trip.
        /// For any valid SpeedLimitSettings (UploadLimitKBps and DownloadLimitKBps in [0, 102400]),
        /// serializing to JSON and deserializing back SHALL produce an object with identical property values.
        /// **Validates: Requirements 5.8**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property SpeedLimitSettings_SerializationRoundTrip()
        {
            var validLimitGen = Gen.Choose(0, 102400);

            var settingsGen = from upload in validLimitGen
                              from download in validLimitGen
                              select new SpeedLimitSettings
                              {
                                  UploadLimitKBps = upload,
                                  DownloadLimitKBps = download
                              };

            return Prop.ForAll(Arb.From(settingsGen), settings =>
            {
                var json = JsonSerializer.Serialize(settings);
                var deserialized = JsonSerializer.Deserialize<SpeedLimitSettings>(json);

                var uploadMatch = deserialized != null && deserialized.UploadLimitKBps == settings.UploadLimitKBps;
                var downloadMatch = deserialized != null && deserialized.DownloadLimitKBps == settings.DownloadLimitKBps;

                return (uploadMatch && downloadMatch).Label(
                    $"Original: Upload={settings.UploadLimitKBps}, Download={settings.DownloadLimitKBps} | " +
                    $"Deserialized: Upload={deserialized?.UploadLimitKBps}, Download={deserialized?.DownloadLimitKBps}");
            });
        }

        #endregion
    }
}
