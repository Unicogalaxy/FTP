using System.Media;
using FtpClient.Models;

namespace FtpClient.Business
{
    /// <summary>
    /// 通知管理器 - 管理传输完成的系统托盘通知和音效
    /// </summary>
    public class NotificationManager : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly Form _ownerForm;
        private string? _activeBatchId;
        private bool _disposed;

        /// <summary>
        /// 文件大小通知阈值（1MB）
        /// </summary>
        private const long NotificationThresholdBytes = 1_048_576;

        /// <summary>
        /// 通知气泡超时时间（毫秒）
        /// </summary>
        private const int BalloonTimeoutMs = 5000;

        public NotificationManager(Form ownerForm)
        {
            _ownerForm = ownerForm ?? throw new ArgumentNullException(nameof(ownerForm));
            _notifyIcon = new NotifyIcon
            {
                Icon = ownerForm.Icon ?? SystemIcons.Application,
                Visible = true,
                Text = "FTP 客户端"
            };
        }

        /// <summary>
        /// 注册批量操作开始 - 抑制该批次内的单文件通知
        /// </summary>
        public void BeginBatch(string batchId)
        {
            _activeBatchId = batchId;
        }

        /// <summary>
        /// 结束批量操作 - 发送汇总通知
        /// </summary>
        public void EndBatch(string batchId, BatchResult result)
        {
            if (_activeBatchId == batchId)
            {
                _activeBatchId = null;
            }

            try
            {
                if (!ShouldNotify())
                    return;

                var title = result.FailedCount == result.TotalFiles
                    ? "批量传输失败"
                    : "批量传输完成";

                string text;
                if (result.FailedCount == result.TotalFiles)
                {
                    // 所有任务均失败
                    text = $"共 {result.FailedCount} 个文件传输失败，请查看日志面板了解详情";
                }
                else if (result.FailedCount > 0)
                {
                    // 部分失败
                    var firstFailure = result.Failures.Count > 0
                        ? result.Failures[0].Path
                        : "未知";
                    text = $"成功: {result.SuccessCount}, 失败: {result.FailedCount}, " +
                           $"总大小: {FormatFileSize(result.TotalBytesTransferred)}\n" +
                           $"首个失败: {Path.GetFileName(firstFailure)}";
                }
                else
                {
                    // 全部成功
                    text = $"成功: {result.SuccessCount} 个文件, " +
                           $"总大小: {FormatFileSize(result.TotalBytesTransferred)}";
                }

                var icon = result.FailedCount == result.TotalFiles
                    ? ToolTipIcon.Error
                    : result.FailedCount > 0
                        ? ToolTipIcon.Warning
                        : ToolTipIcon.Info;

                _notifyIcon.ShowBalloonTip(BalloonTimeoutMs, title, text, icon);
                PlayNotificationSound();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NotificationManager] 批量通知发送失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 通知单个文件传输完成（非批量模式时调用）
        /// </summary>
        /// <param name="task">已完成的传输任务</param>
        public void NotifyTransferCompleted(TransferTask task)
        {
            try
            {
                // 文件大小不超过 1MB 时跳过通知
                if (task.TotalBytes <= NotificationThresholdBytes)
                    return;

                // 属于活跃批次时跳过单文件通知
                if (task.BatchId != null && task.BatchId == _activeBatchId)
                    return;

                // 窗口在前台时跳过通知
                if (!ShouldNotify())
                    return;

                var direction = task.Direction == TransferDirection.Upload ? "上传" : "下载";
                var fileName = Path.GetFileName(task.LocalPath);
                var title = $"文件{direction}完成";
                var text = $"{fileName} ({FormatFileSize(task.TotalBytes)})";

                _notifyIcon.ShowBalloonTip(BalloonTimeoutMs, title, text, ToolTipIcon.Info);
                PlayNotificationSound();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NotificationManager] 通知发送失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 检查是否应发送通知（窗口前台时跳过）
        /// </summary>
        private bool ShouldNotify()
        {
            return Form.ActiveForm != _ownerForm;
        }

        /// <summary>
        /// 播放系统默认通知音效
        /// </summary>
        private void PlayNotificationSound()
        {
            try
            {
                SystemSounds.Asterisk.Play();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NotificationManager] 播放音效失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 格式化文件大小为人类可读格式
        /// </summary>
        /// <param name="bytes">字节数</param>
        /// <returns>格式化后的字符串（如 "1.5 MB"）</returns>
        public static string FormatFileSize(long bytes)
        {
            if (bytes < 0)
                return "0 B";

            const long KB = 1024;
            const long MB = KB * 1024;
            const long GB = MB * 1024;

            if (bytes >= GB)
                return $"{bytes / (double)GB:F2} GB";
            if (bytes >= MB)
                return $"{bytes / (double)MB:F2} MB";
            if (bytes >= KB)
                return $"{bytes / (double)KB:F2} KB";

            return $"{bytes} B";
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _disposed = true;
            }
        }
    }
}
