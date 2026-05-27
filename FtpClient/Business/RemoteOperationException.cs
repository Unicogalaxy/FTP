using System.IO;

namespace FtpClient.Business
{
    /// <summary>
    /// 远程操作异常 - 表示远程 FTP 文件操作失败（非传输类）
    /// </summary>
    public class RemoteOperationException : IOException
    {
        /// <summary>
        /// FTP 服务器响应码
        /// </summary>
        public int ResponseCode { get; }

        /// <summary>
        /// 操作失败时的远程路径
        /// </summary>
        public string RemotePath { get; }

        public RemoteOperationException(string message, int responseCode, string remotePath)
            : base(message)
        {
            ResponseCode = responseCode;
            RemotePath = remotePath;
        }
    }
}
