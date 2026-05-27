namespace FtpClient.Models
{
    /// <summary>
    /// 连接书签 - 保存的服务器连接信息记录
    /// </summary>
    public class ConnectionBookmark
    {
        public string Name { get; set; } = string.Empty;
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 21;
        public string Username { get; set; } = string.Empty;
        public ConnectionMode Mode { get; set; } = ConnectionMode.PlainFtp;
    }
}
