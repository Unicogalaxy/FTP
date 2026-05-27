namespace FtpClient.Models
{
    /// <summary>
    /// 远程操作结果 - 封装远程文件管理操作的返回信息
    /// </summary>
    public class RemoteOperationResult
    {
        public bool Success { get; set; }
        public int ResponseCode { get; set; }
        public string Message { get; set; } = string.Empty;
        public string FailedPath { get; set; } = string.Empty;
    }
}
