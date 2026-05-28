using System;
using System.Diagnostics;
using FtpClient.Models;

namespace FtpClient.Business
{
    /// <summary>
    /// 传输限速器，使用令牌桶算法控制上传/下载带宽
    /// </summary>
    public class SpeedLimiter
    {
        /// <summary>
        /// 有效限速值的最大值（KB/s）
        /// </summary>
        public const int MaxLimitKBps = 102400;

        /// <summary>
        /// 上传速度限制（KB/s），0 表示无限制
        /// </summary>
        public int UploadLimitKBps { get; set; }

        /// <summary>
        /// 下载速度限制（KB/s），0 表示无限制
        /// </summary>
        public int DownloadLimitKBps { get; set; }

        // 令牌桶内部状态：分别跟踪上传和下载
        private long _uploadBytesConsumed;
        private long _downloadBytesConsumed;
        private long _uploadStartTicks;
        private long _downloadStartTicks;
        private bool _uploadInitialized;
        private bool _downloadInitialized;

        /// <summary>
        /// 根据传输方向和已传输字节数计算需要等待的毫秒数
        /// 使用令牌桶算法：跟踪时间窗口内消耗的字节数与允许的字节数，
        /// 如果消耗超过允许量则返回需要延迟的时间
        /// </summary>
        /// <param name="direction">传输方向（上传或下载）</param>
        /// <param name="bytesTransferred">本次传输的字节数</param>
        /// <returns>需要等待的毫秒数，0 表示无需等待</returns>
        public int CalculateDelay(TransferDirection direction, int bytesTransferred)
        {
            int limitKBps = direction == TransferDirection.Upload ? UploadLimitKBps : DownloadLimitKBps;

            // 限制值为 0 时无限速
            if (limitKBps <= 0)
                return 0;

            long currentTicks = Stopwatch.GetTimestamp();
            long bytesConsumed;
            long startTicks;

            if (direction == TransferDirection.Upload)
            {
                if (!_uploadInitialized)
                {
                    _uploadStartTicks = currentTicks;
                    _uploadBytesConsumed = 0;
                    _uploadInitialized = true;
                }
                _uploadBytesConsumed += bytesTransferred;
                bytesConsumed = _uploadBytesConsumed;
                startTicks = _uploadStartTicks;
            }
            else
            {
                if (!_downloadInitialized)
                {
                    _downloadStartTicks = currentTicks;
                    _downloadBytesConsumed = 0;
                    _downloadInitialized = true;
                }
                _downloadBytesConsumed += bytesTransferred;
                bytesConsumed = _downloadBytesConsumed;
                startTicks = _downloadStartTicks;
            }

            // 计算从开始到现在经过的时间（秒）
            double elapsedSeconds = (double)(currentTicks - startTicks) / Stopwatch.Frequency;

            // 计算在当前限速下，传输已消耗字节数所需的最小时间（秒）
            long limitBytesPerSecond = (long)limitKBps * 1024;
            double requiredSeconds = (double)bytesConsumed / limitBytesPerSecond;

            // 如果实际用时少于所需时间，需要延迟
            double delaySeconds = requiredSeconds - elapsedSeconds;

            if (delaySeconds <= 0)
                return 0;

            int delayMs = (int)(delaySeconds * 1000);
            return delayMs > 0 ? delayMs : 0;
        }

        /// <summary>
        /// 重置内部计时器（新传输开始时调用）
        /// </summary>
        public void Reset()
        {
            _uploadBytesConsumed = 0;
            _downloadBytesConsumed = 0;
            _uploadStartTicks = 0;
            _downloadStartTicks = 0;
            _uploadInitialized = false;
            _downloadInitialized = false;
        }

        /// <summary>
        /// 验证限速值是否在有效范围内 [0, 102400]
        /// </summary>
        /// <param name="value">待验证的限速值（KB/s）</param>
        /// <returns>true 表示有效，false 表示无效</returns>
        public static bool IsValidLimit(int value)
        {
            return value >= 0 && value <= MaxLimitKBps;
        }
    }
}
