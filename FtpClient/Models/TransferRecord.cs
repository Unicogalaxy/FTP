namespace FtpClient.Models
{
    /// <summary>
    /// 传输记录实体 - 对应数据库Transfer_Record表
    /// </summary>
    public class TransferRecord
    {
        public int Id { get; set; }
        public string ServerAddress { get; set; } = string.Empty;
        public int ServerPort { get; set; } = 21;
        public string Username { get; set; } = string.Empty;
        public string RemoteFilePath { get; set; } = string.Empty;
        public string LocalFilePath { get; set; } = string.Empty;
        public long FileSize { get; set; }
        public long TransferredBytes { get; set; }
        public TransferDirection Direction { get; set; }
        public TransferStatus Status { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
