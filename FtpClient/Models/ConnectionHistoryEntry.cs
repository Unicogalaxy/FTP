namespace FtpClient.Models
{
    /// <summary>
    /// 连接历史记录条目
    /// </summary>
    public class ConnectionHistoryEntry
    {
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 21;
        public string Username { get; set; } = string.Empty;
        public ConnectionMode Mode { get; set; } = ConnectionMode.PlainFtp;
        public DateTime ConnectedAt { get; set; }

        /// <summary>
        /// 显示格式："host:port - username"
        /// </summary>
        public string DisplayText => $"{Host}:{Port} - {Username}";
    }
}
