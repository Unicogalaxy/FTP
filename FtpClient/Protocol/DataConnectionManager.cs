using System.Net;
using System.Net.Sockets;
using FtpClient.Models;

namespace FtpClient.Protocol
{
    /// <summary>
    /// 数据连接管理器 - 管理FTP数据连接（被动模式和主动模式）
    /// </summary>
    public class DataConnectionManager : IDisposable
    {
        private TcpClient? _dataClient;
        private TcpListener? _activeListener;
        private bool _disposed;

        /// <summary>
        /// 当前数据连接是否已建立
        /// </summary>
        public bool IsDataConnected => _dataClient?.Connected ?? false;

        /// <summary>
        /// 当前传输模式
        /// </summary>
        public TransferMode CurrentMode { get; private set; }

        /// <summary>
        /// 建立被动模式数据连接（连接到PASV返回的IP:端口，15秒超时）
        /// </summary>
        /// <param name="host">服务器IP地址</param>
        /// <param name="port">服务器数据端口</param>
        /// <returns>已连接的TcpClient</returns>
        public TcpClient ConnectPassive(string host, int port)
        {
            CloseDataConnection();

            _dataClient = new TcpClient();

            try
            {
                var connectTask = _dataClient.ConnectAsync(host, port);
                if (!connectTask.Wait(TimeSpan.FromSeconds(15)))
                {
                    _dataClient.Close();
                    _dataClient = null;
                    throw new TimeoutException("被动模式数据连接超时（15秒）");
                }

                CurrentMode = TransferMode.Passive;
                return _dataClient;
            }
            catch (TimeoutException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _dataClient?.Close();
                _dataClient = null;
                throw new IOException($"被动模式数据连接失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 建立主动模式数据连接（创建本地监听Socket，等待服务器连接，15秒超时）
        /// </summary>
        /// <param name="localPort">本地监听端口</param>
        /// <param name="timeoutMs">超时时间（毫秒），默认15000</param>
        /// <returns>已连接的TcpClient</returns>
        public TcpClient ListenActive(int localPort, int timeoutMs = 15000)
        {
            CloseDataConnection();

            _activeListener = new TcpListener(IPAddress.Any, localPort);

            try
            {
                _activeListener.Start();

                var acceptTask = _activeListener.AcceptTcpClientAsync();
                if (!acceptTask.Wait(TimeSpan.FromMilliseconds(timeoutMs)))
                {
                    _activeListener.Stop();
                    _activeListener = null;
                    throw new TimeoutException($"主动模式等待服务器连接超时（{timeoutMs}毫秒）");
                }

                _dataClient = acceptTask.Result;
                CurrentMode = TransferMode.Active;

                // 停止监听，已经接受了连接
                _activeListener.Stop();

                return _dataClient;
            }
            catch (TimeoutException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _activeListener?.Stop();
                _activeListener = null;
                _dataClient?.Close();
                _dataClient = null;
                throw new IOException($"主动模式数据连接失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 生成PORT命令参数格式(h1,h2,h3,h4,p1,p2)
        /// 例如：IP "192.168.1.100" 端口 1025 → "192,168,1,100,4,1"
        /// 端口计算: port = p1*256 + p2, 即 p1 = port/256, p2 = port%256
        /// </summary>
        /// <param name="localIp">本地IP地址</param>
        /// <param name="localPort">本地端口号</param>
        /// <returns>PORT命令参数字符串</returns>
        public string GetPortArgument(string localIp, int localPort)
        {
            var ipParts = localIp.Split('.');
            if (ipParts.Length != 4)
            {
                throw new ArgumentException($"无效的IP地址格式: {localIp}", nameof(localIp));
            }

            int p1 = localPort / 256;
            int p2 = localPort % 256;

            return $"{ipParts[0]},{ipParts[1]},{ipParts[2]},{ipParts[3]},{p1},{p2}";
        }

        /// <summary>
        /// 关闭数据连接，释放TcpClient和TcpListener资源
        /// </summary>
        public void CloseDataConnection()
        {
            if (_dataClient != null)
            {
                try
                {
                    _dataClient.Close();
                }
                catch
                {
                    // 忽略关闭时的异常
                }
                _dataClient = null;
            }

            if (_activeListener != null)
            {
                try
                {
                    _activeListener.Stop();
                }
                catch
                {
                    // 忽略关闭时的异常
                }
                _activeListener = null;
            }
        }

        /// <summary>
        /// 释放所有资源
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// 释放资源的实现
        /// </summary>
        /// <param name="disposing">是否正在释放托管资源</param>
        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    CloseDataConnection();
                }
                _disposed = true;
            }
        }
    }
}
