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
