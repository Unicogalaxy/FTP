namespace FtpClient.Models
{
    /// <summary>
    /// 传输限速配置
    /// </summary>
    public class SpeedLimitSettings
    {
        /// <summary>
        /// 上传速度限制（KB/s），0 表示无限制
        /// </summary>
        public int UploadLimitKBps { get; set; } = 0;

        /// <summary>
        /// 下载速度限制（KB/s），0 表示无限制
        /// </summary>
        public int DownloadLimitKBps { get; set; } = 0;
    }
}
