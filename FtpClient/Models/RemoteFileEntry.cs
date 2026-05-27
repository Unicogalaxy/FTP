namespace FtpClient.Models
{
    /// <summary>
    /// 远程文件条目 - 递归遍历远程目录时的文件/目录信息
    /// </summary>
    public class RemoteFileEntry
    {
        public string FullPath { get; set; } = string.Empty;
        public string RelativePath { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
        public long Size { get; set; }
        public int Depth { get; set; }
    }
}
