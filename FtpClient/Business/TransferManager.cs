using System.Collections.Concurrent;
using System.Diagnostics;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Business
{
    /// <summary>
    /// 传输管理器 - 管理文件上传和下载任务，支持后台传输、进度报告、速度计算和取消操作
    /// </summary>
    public class TransferManager
    {
        private const int BufferSize = 8192;
        private const int ProgressUpdateIntervalMs = 500; // 进度更新最小间隔（毫秒），避免UI闪烁

        private readonly ConcurrentDictionary<string, CancellationTokenSource> _cancellationTokens = new();
        private readonly ConcurrentDictionary<string, TransferTask> _activeTasks = new();

        /// <summary>
        /// 传输进度变更事件
        /// </summary>
        public event EventHandler<TransferProgressEventArgs>? ProgressChanged;

        /// <summary>
        /// 传输完成事件
        /// </summary>
        public event EventHandler<TransferCompletedEventArgs>? TransferCompleted;

        /// <summary>
        /// 传输错误事件
        /// </summary>
        public event EventHandler<TransferErrorEventArgs>? TransferError;

        /// <summary>
        /// 获取所有活跃传输任务
        /// </summary>
        public IReadOnlyCollection<TransferTask> ActiveTasks => _activeTasks.Values.ToList().AsReadOnly();

        /// <summary>
        /// 开始下载文件（后台线程执行）
        /// </summary>
        /// <param name="client">已连接并认证的FTP客户端</param>
        /// <param name="remotePath">远程文件路径</param>
        /// <param name="localPath">本地保存路径</param>
        /// <returns>传输任务对象</returns>
        public TransferTask StartDownload(FtpClientCore client, string remotePath, string localPath)
        {
            if (client == null) throw new ArgumentNullException(nameof(client));
            if (string.IsNullOrEmpty(remotePath)) throw new ArgumentException("远程路径不能为空", nameof(remotePath));
            if (string.IsNullOrEmpty(localPath)) throw new ArgumentException("本地路径不能为空", nameof(localPath));

            var task = new TransferTask
            {
                RemotePath = remotePath,
                LocalPath = localPath,
                Direction = TransferDirection.Download,
                Status = TransferStatus.Waiting
            };

            var cts = new CancellationTokenSource();
            _cancellationTokens[task.Id] = cts;
            _activeTasks[task.Id] = task;

            Task.Run(() => ExecuteDownload(client, task, 0, cts.Token), cts.Token);

            return task;
        }

        /// <summary>
        /// 开始上传文件（后台线程执行）
        /// </summary>
        /// <param name="client">已连接并认证的FTP客户端</param>
        /// <param name="localPath">本地文件路径</param>
        /// <param name="remotePath">远程目标路径</param>
        /// <returns>传输任务对象</returns>
        public TransferTask StartUpload(FtpClientCore client, string localPath, string remotePath)
        {
            if (client == null) throw new ArgumentNullException(nameof(client));
            if (string.IsNullOrEmpty(localPath)) throw new ArgumentException("本地路径不能为空", nameof(localPath));
            if (string.IsNullOrEmpty(remotePath)) throw new ArgumentException("远程路径不能为空", nameof(remotePath));

            var task = new TransferTask
            {
                RemotePath = remotePath,
                LocalPath = localPath,
                Direction = TransferDirection.Upload,
                Status = TransferStatus.Waiting
            };

            var cts = new CancellationTokenSource();
            _cancellationTokens[task.Id] = cts;
            _activeTasks[task.Id] = task;

            Task.Run(() => ExecuteUpload(client, task, 0, cts.Token), cts.Token);

            return task;
        }

        /// <summary>
        /// 恢复中断的传输任务
        /// </summary>
        /// <param name="record">传输记录</param>
        /// <param name="client">已连接并认证的FTP客户端</param>
        /// <returns>传输任务对象</returns>
        public TransferTask ResumeTransfer(TransferRecord record, FtpClientCore client)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            if (client == null) throw new ArgumentNullException(nameof(client));

            var task = new TransferTask
            {
                RemotePath = record.RemoteFilePath,
                LocalPath = record.LocalFilePath,
                TotalBytes = record.FileSize,
                TransferredBytes = record.TransferredBytes,
                Direction = record.Direction,
                Status = TransferStatus.Waiting
            };

            var cts = new CancellationTokenSource();
            _cancellationTokens[task.Id] = cts;
            _activeTasks[task.Id] = task;

            if (record.Direction == TransferDirection.Download)
            {
                Task.Run(() => ExecuteDownload(client, task, record.TransferredBytes, cts.Token), cts.Token);
            }
            else
            {
                Task.Run(() => ExecuteUpload(client, task, record.TransferredBytes, cts.Token), cts.Token);
            }

            return task;
        }

        /// <summary>
        /// 取消传输任务（调用Abort，保存进度）
        /// </summary>
        /// <param name="task">要取消的传输任务</param>
        public void CancelTransfer(TransferTask task)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));

            if (_cancellationTokens.TryRemove(task.Id, out var cts))
            {
                cts.Cancel();
                cts.Dispose();
            }

            task.Status = TransferStatus.Cancelled;
            task.SpeedBytesPerSecond = 0;
            task.EstimatedTimeRemaining = TimeSpan.Zero;
        }

        /// <summary>
        /// 执行下载操作（后台线程）
        /// </summary>
        private void ExecuteDownload(FtpClientCore client, TransferTask task, long offset, CancellationToken cancellationToken)
        {
            try
            {
                task.Status = TransferStatus.Transferring;
                task.StartTime = DateTime.Now;

                // 持有命令锁，确保整个传输流程不会被其他命令打断
                lock (client.CommandLock)
                {
                    // Set binary mode and get file size
                    client.SetBinaryMode();
                    long fileSize = client.GetFileSize(task.RemotePath);
                    task.TotalBytes = fileSize;

                    // Open download stream with offset for resume
                    using var networkStream = client.OpenDownloadStream(task.RemotePath, offset);

                    // Open local file for writing (append if resuming)
                    using var fileStream = offset > 0
                        ? new FileStream(task.LocalPath, FileMode.Open, FileAccess.Write, FileShare.None)
                        : new FileStream(task.LocalPath, FileMode.Create, FileAccess.Write, FileShare.None);

                    if (offset > 0)
                    {
                        fileStream.Seek(offset, SeekOrigin.Begin);
                    }

                    task.TransferredBytes = offset;

                    // Transfer data with progress reporting and speed calculation
                    TransferData(networkStream, fileStream, task, cancellationToken);

                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    // Finalize transfer - read 226 response
                    client.FinalizeTransfer();
                }

                // 在锁外触发完成事件，避免死锁
                task.EndTime = DateTime.Now;
                task.Status = TransferStatus.Completed;
                task.SpeedBytesPerSecond = task.AverageSpeedBytesPerSecond;
                task.EstimatedTimeRemaining = TimeSpan.Zero;

                OnTransferCompleted(task);
            }
            catch (OperationCanceledException)
            {
                try { client.Abort(); } catch { }
                task.Status = TransferStatus.Cancelled;
                task.SpeedBytesPerSecond = 0;
                task.EstimatedTimeRemaining = TimeSpan.Zero;
            }
            catch (Exception ex)
            {
                task.Status = TransferStatus.Interrupted;
                task.SpeedBytesPerSecond = 0;
                task.EstimatedTimeRemaining = TimeSpan.Zero;
                OnTransferError(task, ex);
            }
            finally
            {
                _cancellationTokens.TryRemove(task.Id, out _);
                _activeTasks.TryRemove(task.Id, out _);
            }
        }

        /// <summary>
        /// 执行上传操作（后台线程）
        /// </summary>
        private void ExecuteUpload(FtpClientCore client, TransferTask task, long offset, CancellationToken cancellationToken)
        {
            try
            {
                task.Status = TransferStatus.Transferring;
                task.StartTime = DateTime.Now;

                // Get local file size
                var fileInfo = new FileInfo(task.LocalPath);
                if (!fileInfo.Exists)
                    throw new FileNotFoundException($"本地文件不存在: {task.LocalPath}");

                task.TotalBytes = fileInfo.Length;

                // 持有命令锁，确保整个传输流程不会被其他命令打断
                lock (client.CommandLock)
                {
                    // Set binary mode
                    client.SetBinaryMode();

                    // Open upload stream with offset for resume
                    using var networkStream = client.OpenUploadStream(task.RemotePath, offset);

                    // Open local file for reading
                    using var fileStream = new FileStream(task.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read);

                    if (offset > 0)
                    {
                        fileStream.Seek(offset, SeekOrigin.Begin);
                    }

                    task.TransferredBytes = offset;

                    // Transfer data with progress reporting and speed calculation
                    TransferData(fileStream, networkStream, task, cancellationToken);

                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    // 上传完成后正确关闭数据连接
                    networkStream.Flush();

                    // 对于 FTPS 的 SslStream，需要显式发送 TLS close_notify
                    if (networkStream is System.Net.Security.SslStream sslDataStream)
                    {
                        sslDataStream.ShutdownAsync().GetAwaiter().GetResult();
                    }

                    networkStream.Close();
                    client.CloseDataConnection();

                    // Finalize transfer - read 226 response
                    client.FinalizeTransfer();
                }

                // 在锁外触发完成事件，避免死锁
                task.EndTime = DateTime.Now;
                task.Status = TransferStatus.Completed;
                task.SpeedBytesPerSecond = task.AverageSpeedBytesPerSecond;
                task.EstimatedTimeRemaining = TimeSpan.Zero;

                OnTransferCompleted(task);
            }
            catch (OperationCanceledException)
            {
                try { client.Abort(); } catch { }
                task.Status = TransferStatus.Cancelled;
                task.SpeedBytesPerSecond = 0;
                task.EstimatedTimeRemaining = TimeSpan.Zero;
            }
            catch (Exception ex)
            {
                task.Status = TransferStatus.Interrupted;
                task.SpeedBytesPerSecond = 0;
                task.EstimatedTimeRemaining = TimeSpan.Zero;
                OnTransferError(task, ex);
            }
            finally
            {
                _cancellationTokens.TryRemove(task.Id, out _);
                _activeTasks.TryRemove(task.Id, out _);
            }
        }

        /// <summary>
        /// 在两个流之间传输数据，同时计算速度和报告进度
        /// </summary>
        /// <param name="source">源数据流</param>
        /// <param name="destination">目标数据流</param>
        /// <param name="task">传输任务</param>
        /// <param name="cancellationToken">取消令牌</param>
        private void TransferData(Stream source, Stream destination, TransferTask task, CancellationToken cancellationToken)
        {
            var buffer = new byte[BufferSize];
            var speedTracker = new SpeedTracker();
            long lastProgressUpdateTick = Environment.TickCount64;

            int bytesRead;
            while ((bytesRead = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                destination.Write(buffer, 0, bytesRead);
                task.TransferredBytes += bytesRead;

                // Update speed calculation
                speedTracker.AddBytes(bytesRead);
                task.SpeedBytesPerSecond = speedTracker.GetCurrentSpeed();

                // Calculate ETA
                long remainingBytes = task.TotalBytes - task.TransferredBytes;
                if (task.SpeedBytesPerSecond > 0)
                {
                    double secondsRemaining = remainingBytes / task.SpeedBytesPerSecond;
                    task.EstimatedTimeRemaining = TimeSpan.FromSeconds(secondsRemaining);
                }
                else
                {
                    task.EstimatedTimeRemaining = TimeSpan.MaxValue;
                }

                // 限制进度更新频率，避免UI闪烁
                long now = Environment.TickCount64;
                if (now - lastProgressUpdateTick >= ProgressUpdateIntervalMs)
                {
                    lastProgressUpdateTick = now;
                    OnProgressChanged(task);
                }
            }

            // 传输结束后最后更新一次进度（确保100%被显示）
            OnProgressChanged(task);
        }

        /// <summary>
        /// 触发ProgressChanged事件
        /// </summary>
        private void OnProgressChanged(TransferTask task)
        {
            ProgressChanged?.Invoke(this, new TransferProgressEventArgs { Task = task });
        }

        /// <summary>
        /// 触发TransferCompleted事件
        /// </summary>
        private void OnTransferCompleted(TransferTask task)
        {
            TransferCompleted?.Invoke(this, new TransferCompletedEventArgs { Task = task });
        }

        /// <summary>
        /// 触发TransferError事件
        /// </summary>
        private void OnTransferError(TransferTask task, Exception error)
        {
            TransferError?.Invoke(this, new TransferErrorEventArgs { Task = task, Error = error });
        }
    }

    /// <summary>
    /// 速度跟踪器 - 基于时间窗口计算传输速度
    /// </summary>
    internal class SpeedTracker
    {
        private readonly Stopwatch _stopwatch;
        private readonly Queue<(long timestamp, long bytes)> _samples;
        private const int WindowMs = 3000; // 3-second sliding window for smoothing
        private long _totalBytesInWindow;

        public SpeedTracker()
        {
            _stopwatch = Stopwatch.StartNew();
            _samples = new Queue<(long, long)>();
            _totalBytesInWindow = 0;
        }

        /// <summary>
        /// 添加已传输字节数样本
        /// </summary>
        /// <param name="bytes">本次传输的字节数</param>
        public void AddBytes(long bytes)
        {
            long now = _stopwatch.ElapsedMilliseconds;
            _samples.Enqueue((now, bytes));
            _totalBytesInWindow += bytes;

            // Remove samples outside the window
            PruneOldSamples(now);
        }

        /// <summary>
        /// 获取当前传输速度（字节/秒）
        /// </summary>
        /// <returns>每秒传输字节数</returns>
        public double GetCurrentSpeed()
        {
            long now = _stopwatch.ElapsedMilliseconds;
            PruneOldSamples(now);

            if (_samples.Count == 0)
                return 0;

            long oldestTimestamp = _samples.Peek().timestamp;
            long elapsed = now - oldestTimestamp;

            if (elapsed <= 0)
                return 0;

            return _totalBytesInWindow * 1000.0 / elapsed;
        }

        /// <summary>
        /// 移除超出时间窗口的旧样本
        /// </summary>
        private void PruneOldSamples(long now)
        {
            long cutoff = now - WindowMs;
            while (_samples.Count > 0 && _samples.Peek().timestamp < cutoff)
            {
                var old = _samples.Dequeue();
                _totalBytesInWindow -= old.bytes;
            }
        }
    }
}
