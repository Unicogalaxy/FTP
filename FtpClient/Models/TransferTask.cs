namespace FtpClient.Models
{
    /// <summary>
    /// 传输任务模型 - 表示正在进行的传输任务
    /// </summary>
    public class TransferTask
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string RemotePath { get; set; } = string.Empty;
        public string LocalPath { get; set; } = string.Empty;
        public long TotalBytes { get; set; }
        public long TransferredBytes { get; set; }
        public TransferDirection Direction { get; set; }
        public TransferStatus Status { get; set; }
        public double SpeedBytesPerSecond { get; set; }
        public TimeSpan EstimatedTimeRemaining { get; set; }

        /// <summary>
        /// 如果此任务是从断点续传记录恢复的，则记录原始数据库记录ID。
        /// 用于在永久性错误时清理过期记录，避免下次恢复时重复加载。
        /// </summary>
        public int? SourceRecordId { get; set; }

        /// <summary>
        /// Whether this task was created from a resume (breakpoint) record.
        /// </summary>
        public bool IsResume => SourceRecordId.HasValue;

        /// <summary>
        /// 关联的批量操作 ID，null 表示单文件操作
        /// </summary>
        public string? BatchId { get; set; }

        /// <summary>
        /// 传输开始时间（用于计算平均速度）
        /// </summary>
        public DateTime StartTime { get; set; }

        /// <summary>
        /// 传输结束时间
        /// </summary>
        public DateTime EndTime { get; set; }

        /// <summary>
        /// 平均速度（字节/秒），传输完成后可用
        /// </summary>
        public double AverageSpeedBytesPerSecond
        {
            get
            {
                if (Status != TransferStatus.Completed || StartTime == default)
                    return 0;
                var elapsed = (EndTime - StartTime).TotalSeconds;
                return elapsed > 0 ? TransferredBytes / elapsed : 0;
            }
        }
    }

    /// <summary>
    /// 传输进度变更事件参数
    /// </summary>
    public class TransferProgressEventArgs : EventArgs
    {
        public TransferTask Task { get; set; } = null!;
    }

    /// <summary>
    /// 传输完成事件参数
    /// </summary>
    public class TransferCompletedEventArgs : EventArgs
    {
        public TransferTask Task { get; set; } = null!;
    }

    /// <summary>
    /// 传输错误事件参数
    /// </summary>
    public class TransferErrorEventArgs : EventArgs
    {
        public TransferTask Task { get; set; } = null!;
        public Exception Error { get; set; } = null!;
    }
}
