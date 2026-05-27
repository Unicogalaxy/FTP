namespace FtpClient.Models
{
    /// <summary>
    /// 连接配置（JSON 持久化根对象）
    /// </summary>
    public class ConnectionConfig
    {
        public List<ConnectionBookmark> Bookmarks { get; set; } = new();
        public List<ConnectionHistoryEntry> History { get; set; } = new();
    }
}
