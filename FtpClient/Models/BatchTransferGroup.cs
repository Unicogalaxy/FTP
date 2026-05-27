namespace FtpClient.Models
{
    /// <summary>
    /// 批量传输组 - 跟踪一次批量操作中的所有任务
    /// </summary>
    public class BatchTransferGroup
    {
        public string BatchId { get; set; } = Guid.NewGuid().ToString();
        public List<string> TaskIds { get; set; } = new();
        public int TotalFiles { get; set; }
        public int CompletedFiles { get; set; }
        public int FailedFiles { get; set; }
        public long TotalBytes { get; set; }
        public DateTime StartTime { get; set; }

        /// <summary>
        /// 是否已完成（已完成数 + 失败数 >= 总数）
        /// </summary>
        public bool IsComplete => CompletedFiles + FailedFiles >= TotalFiles;
    }
}
