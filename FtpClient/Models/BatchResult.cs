namespace FtpClient.Models
{
    /// <summary>
    /// 批量传输操作结果
    /// </summary>
    public class BatchResult
    {
        public string BatchId { get; set; } = string.Empty;
        public int TotalFiles { get; set; }
        public int SuccessCount { get; set; }
        public int FailedCount { get; set; }
        public int SkippedDirectories { get; set; }
        public long TotalBytesTransferred { get; set; }
        public List<BatchFailureEntry> Failures { get; set; } = new();
        public TimeSpan Duration { get; set; }
    }

    /// <summary>
    /// 批量传输失败条目
    /// </summary>
    public class BatchFailureEntry
    {
        public string Path { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
    }
}
