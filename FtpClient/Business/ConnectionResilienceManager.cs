using System.Net.Sockets;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Business
{
    /// <summary>
    /// 重连事件参数
    /// </summary>
    public class ReconnectEventArgs : EventArgs
    {
        /// <summary>
        /// 当前尝试次数
        /// </summary>
        public int AttemptNumber { get; init; }

        /// <summary>
        /// 最大重试次数
        /// </summary>
        public int MaxRetries { get; init; }

        /// <summary>
        /// 错误信息
        /// </summary>
        public string? ErrorMessage { get; init; }
    }

    /// <summary>
    /// 目录回退事件参数
    /// </summary>
    public class DirectoryFallbackEventArgs : EventArgs
    {
        /// <summary>
        /// 原始工作目录
        /// </summary>
        public string OriginalDirectory { get; init; } = string.Empty;

        /// <summary>
        /// 回退目录
        /// </summary>
        public string FallbackDirectory { get; init; } = "/";
    }

    /// <summary>
    /// 连接韧性管理器 - 负责自动重连与 Keep-Alive 调度
    /// </summary>
    public class ConnectionResilienceManager : IDisposable
    {
        private readonly FtpClientCore _client;
        private readonly ResilienceSettings _settings;
        private global::System.Threading.Timer? _keepAliveTimer;
        private string? _lastWorkingDirectory;
        private bool _disposed;

        /// <summary>
        /// 重连尝试中事件
        /// </summary>
        public event EventHandler<ReconnectEventArgs>? ReconnectAttempting;

        /// <summary>
        /// 重连成功事件
        /// </summary>
        public event EventHandler<ReconnectEventArgs>? ReconnectSucceeded;

        /// <summary>
        /// 重连失败事件
        /// </summary>
        public event EventHandler<ReconnectEventArgs>? ReconnectFailed;

        /// <summary>
        /// 目录回退事件
        /// </summary>
        public event EventHandler<DirectoryFallbackEventArgs>? DirectoryFallback;

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="client">FTP客户端核心实例</param>
        /// <param name="settings">韧性配置</param>
        public ConnectionResilienceManager(FtpClientCore client, ResilienceSettings settings)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// <summary>
        /// 计算第 n 次重连的延迟毫秒数（指数退避）
        /// baseDelay × 2^(n-1)，单位秒 → 毫秒
        /// </summary>
        /// <param name="baseDelaySeconds">基础延迟秒数</param>
        /// <param name="attemptNumber">尝试次数（从1开始）</param>
        /// <returns>延迟毫秒数</returns>
        public static int CalculateDelay(int baseDelaySeconds, int attemptNumber)
        {
            if (attemptNumber < 1)
                throw new ArgumentOutOfRangeException(nameof(attemptNumber), "尝试次数必须大于等于1");

            int delaySeconds = baseDelaySeconds * (1 << (attemptNumber - 1));
            return delaySeconds * 1000;
        }

        /// <summary>
        /// 判断异常是否应触发重连
        /// </summary>
        /// <param name="ex">捕获的异常</param>
        /// <returns>如果异常是 IOException 或 SocketException 则返回 true</returns>
        public static bool ShouldReconnect(Exception ex)
        {
            return ex is IOException or SocketException;
        }

        /// <summary>
        /// 判断FTP响应码是否应触发重连
        /// </summary>
        /// <param name="responseCode">FTP响应码</param>
        /// <returns>如果响应码为 421 则返回 true</returns>
        public static bool ShouldReconnect(int responseCode)
        {
            return responseCode == 421;
        }

        /// <summary>
        /// 判断当前状态是否允许发送 Keep-Alive
        /// 仅在 Authenticated 状态下允许发送
        /// </summary>
        /// <param name="state">当前FTP连接状态</param>
        /// <returns>如果状态为 Authenticated 则返回 true</returns>
        public static bool IsKeepAliveAllowed(FtpConnectionState state)
        {
            return state == FtpConnectionState.Authenticated;
        }

        /// <summary>
        /// 启动 Keep-Alive 定时器
        /// 如果 KeepAlive 未启用则直接返回
        /// </summary>
        public void StartKeepAlive()
        {
            if (!_settings.KeepAlive.Enabled) return;
            int intervalMs = _settings.KeepAlive.IntervalSeconds * 1000;
            _keepAliveTimer = new global::System.Threading.Timer(KeepAliveCallback, null, intervalMs, intervalMs);
        }

        /// <summary>
        /// 停止 Keep-Alive 定时器并释放资源
        /// </summary>
        public void StopKeepAlive()
        {
            _keepAliveTimer?.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
            _keepAliveTimer?.Dispose();
            _keepAliveTimer = null;
        }

        /// <summary>
        /// Keep-Alive 定时器回调
        /// 检查状态是否允许发送 NOOP，NOOP 响应非 200 或异常时触发重连
        /// </summary>
        private void KeepAliveCallback(object? state)
        {
            if (!IsKeepAliveAllowed(_client.State)) return;

            try
            {
                var response = _client.SendNoop();
                if (response.Code != 200)
                {
                    TryReconnect();
                }
            }
            catch (Exception ex) when (ShouldReconnect(ex))
            {
                TryReconnect();
            }
        }

        /// <summary>
        /// 执行重连流程：保存目录 → 断开 → 重连 → 登录 → 恢复目录
        /// 使用指数退避策略，重连成功后重启 Keep-Alive
        /// </summary>
        /// <returns>重连是否成功</returns>
        public bool TryReconnect()
        {
            if (!_settings.AutoReconnect.Enabled) return false;
            StopKeepAlive();

            // 保存当前工作目录
            try { _lastWorkingDirectory = _client.GetCurrentDirectory(); } catch { }

            for (int attempt = 1; attempt <= _settings.AutoReconnect.MaxRetries; attempt++)
            {
                ReconnectAttempting?.Invoke(this, new ReconnectEventArgs
                {
                    AttemptNumber = attempt,
                    MaxRetries = _settings.AutoReconnect.MaxRetries
                });

                int delay = CalculateDelay(_settings.AutoReconnect.BaseDelaySeconds, attempt);
                Thread.Sleep(delay);

                try
                {
                    _client.Disconnect();
                    _client.Connect(_client.Host!, _client.Port);
                    _client.Login(_client.StoredUsername!, _client.StoredPassword!);

                    // 恢复工作目录
                    if (!string.IsNullOrEmpty(_lastWorkingDirectory))
                    {
                        if (!_client.ChangeDirectory(_lastWorkingDirectory))
                        {
                            _client.ChangeDirectory("/");
                            DirectoryFallback?.Invoke(this, new DirectoryFallbackEventArgs
                            {
                                OriginalDirectory = _lastWorkingDirectory
                            });
                        }
                    }

                    ReconnectSucceeded?.Invoke(this, new ReconnectEventArgs
                    {
                        AttemptNumber = attempt,
                        MaxRetries = _settings.AutoReconnect.MaxRetries
                    });

                    StartKeepAlive();
                    return true;
                }
                catch { /* 继续下一次尝试 */ }
            }

            ReconnectFailed?.Invoke(this, new ReconnectEventArgs
            {
                MaxRetries = _settings.AutoReconnect.MaxRetries
            });
            return false;
        }

        /// <summary>
        /// 释放资源
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                StopKeepAlive();
                _disposed = true;
            }
        }
    }
}
