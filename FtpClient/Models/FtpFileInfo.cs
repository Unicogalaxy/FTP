namespace FtpClient.Models
{
    /// <summary>
    /// FTP文件信息模型 - 表示远程文件或目录的元数据
    /// </summary>
    public class FtpFileInfo
    {
        public string Name { get; set; } = string.Empty;
        public long Size { get; set; }
        public DateTime LastModified { get; set; }
        public bool IsDirectory { get; set; }
        public string Permissions { get; set; } = string.Empty;
    }
}
