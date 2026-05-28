namespace FtpClient.Models
{
    /// <summary>
    /// 传输方向枚举
    /// </summary>
    public enum TransferDirection
    {
        Download,
        Upload
    }

    /// <summary>
    /// 传输状态枚举
    /// </summary>
    public enum TransferStatus
    {
        Waiting,
        Transferring,
        Completed,
        Cancelled,
        Interrupted
    }

    /// <summary>
    /// FTP连接状态枚举
    /// </summary>
    public enum FtpConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
        Authenticating,
        Authenticated,
        Transferring
    }

    /// <summary>
    /// 数据传输模式枚举
    /// </summary>
    public enum TransferMode
    {
        Passive,
        Active
    }

    /// <summary>
    /// FTP连接模式枚举
    /// </summary>
    public enum ConnectionMode
    {
        /// <summary>
        /// 纯文本FTP（不加密）
        /// </summary>
        PlainFtp,

        /// <summary>
        /// Explicit FTPS（显式TLS，先TCP后AUTH TLS升级）
        /// </summary>
        ExplicitFtps,

        /// <summary>
        /// Implicit FTPS（隐式TLS，连接后直接TLS握手，默认端口990）
        /// </summary>
        ImplicitFtps
    }
}
