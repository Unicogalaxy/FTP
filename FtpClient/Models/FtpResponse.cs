namespace FtpClient.Models
{
    /// <summary>
    /// FTP响应模型 - 表示FTP服务器返回的响应
    /// </summary>
    public class FtpResponse
    {
        public int Code { get; set; }
        public string Message { get; set; } = string.Empty;
        public bool IsMultiLine { get; set; }
        public bool IsSuccess => Code >= 200 && Code < 400;
        public bool IsPositivePreliminary => Code >= 100 && Code < 200;
        public bool IsTransientError => Code >= 400 && Code < 500;
        public bool IsPermanentError => Code >= 500;
    }
}
