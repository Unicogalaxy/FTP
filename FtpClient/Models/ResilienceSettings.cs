namespace FtpClient.Models
{
    /// <summary>
    /// 传输完整性校验模式
    /// </summary>
    public enum VerificationMode
    {
        /// <summary>
        /// 不进行校验
        /// </summary>
        None,

        /// <summary>
        /// 仅比对文件大小
        /// </summary>
        SizeOnly,

        /// <summary>
        /// 优先使用哈希校验，不支持时回退到大小比对
        /// </summary>
        HashPreferred
    }

    /// <summary>
    /// 缓冲区模式
    /// </summary>
    public enum BufferMode
    {
        /// <summary>
        /// 根据文件大小动态选择缓冲区
        /// </summary>
        Dynamic,

        /// <summary>
        /// 使用固定缓冲区大小
        /// </summary>
        Fixed
    }

    /// <summary>
    /// 自动重连配置
    /// </summary>
    public record AutoReconnectSettings
    {
        /// <summary>
        /// 是否启用自动重连
        /// </summary>
        public bool Enabled { get; init; } = true;

        /// <summary>
        /// 最大重试次数
        /// </summary>
        public int MaxRetries { get; init; } = 3;

        /// <summary>
        /// 基础延迟秒数（指数退避基数）
        /// </summary>
        public int BaseDelaySeconds { get; init; } = 2;
    }

    /// <summary>
    /// Keep-Alive 心跳配置
    /// </summary>
    public record KeepAliveSettings
    {
        /// <summary>
        /// 是否启用 Keep-Alive
        /// </summary>
        public bool Enabled { get; init; } = true;

        /// <summary>
        /// 心跳间隔秒数
        /// </summary>
        public int IntervalSeconds { get; init; } = 30;
    }

    /// <summary>
    /// 传输完整性校验配置
    /// </summary>
    public record TransferVerificationSettings
    {
        /// <summary>
        /// 校验模式
        /// </summary>
        public VerificationMode Mode { get; init; } = VerificationMode.HashPreferred;
    }

    /// <summary>
    /// 超大文件缓冲区配置
    /// </summary>
    public record LargeFileBufferSettings
    {
        /// <summary>
        /// 缓冲区模式
        /// </summary>
        public BufferMode Mode { get; init; } = BufferMode.Dynamic;

        /// <summary>
        /// 固定缓冲区大小（KB），仅在 Fixed 模式下生效
        /// </summary>
        public int? FixedBufferSizeKB { get; init; }
    }

    /// <summary>
    /// 连接韧性顶层配置
    /// </summary>
    public record ResilienceSettings
    {
        /// <summary>
        /// 自动重连配置
        /// </summary>
        public AutoReconnectSettings AutoReconnect { get; init; } = new();

        /// <summary>
        /// Keep-Alive 心跳配置
        /// </summary>
        public KeepAliveSettings KeepAlive { get; init; } = new();

        /// <summary>
        /// 传输完整性校验配置
        /// </summary>
        public TransferVerificationSettings TransferVerification { get; init; } = new();

        /// <summary>
        /// 超大文件缓冲区配置
        /// </summary>
        public LargeFileBufferSettings LargeFileBuffer { get; init; } = new();
    }
}
