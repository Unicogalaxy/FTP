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
}
