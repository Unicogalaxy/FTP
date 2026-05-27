using System.Diagnostics;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Business
{
    /// <summary>
    /// 批量传输管理器 - 管理多文件/文件夹批量上传下载
    /// </summary>
    public class BatchTransferManager
    {
        private const int MaxRecursiveDepth = 20;

        private readonly FtpClientCore _client;
        private readonly TransferManager _transferManager;
        private readonly RemoteFileManager _remoteFileManager;

        private CancellationTokenSource? _batchCts;
        private string? _activeBatchId;

        /// <summary>
        /// 批量进度变更事件
        /// </summary>
        public event EventHandler<BatchProgressEventArgs>? BatchProgressChanged;

        /// <summary>
        /// 批量操作完成事件
        /// </summary>
        public event EventHandler<BatchCompletedEventArgs>? BatchCompleted;

        public BatchTransferManager(
            FtpClientCore client,
            TransferManager transferManager,
            RemoteFileManager remoteFileManager)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _transferManager = transferManager ?? throw new ArgumentNullException(nameof(transferManager));
            _remoteFileManager = remoteFileManager ?? throw new ArgumentNullException(nameof(remoteFileManager));
        }

        /// <summary>
        /// 获取当前活跃的批次 ID
        /// </summary>
        public string? ActiveBatchId => _activeBatchId;

        /// <summary>
        /// 取消当前批次
        /// </summary>
        public void CancelBatch()
        {
            _batchCts?.Cancel();
        }

        /// <summary>
        /// 启动批量上传（支持文件和文件夹混合）
        /// </summary>
        /// <param name="localItems">本地文件/文件夹路径列表</param>
        /// <param name="remoteBasePath">远程目标基础路径</param>
        /// <param name="cancellationToken">取消令牌</param>
        public async Task<BatchResult> StartBatchUploadAsync(
            IReadOnlyList<string> localItems,
            string remoteBasePath,
            CancellationToken cancellationToken = default)
        {
            if (localItems == null) throw new ArgumentNullException(nameof(localItems));
            if (string.IsNullOrWhiteSpace(remoteBasePath)) throw new ArgumentException("远程基础路径不能为空", nameof(remoteBasePath));

            var batchId = Guid.NewGuid().ToString();
            _activeBatchId = batchId;
            _batchCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var linkedToken = _batchCts.Token;

            var stopwatch = Stopwatch.StartNew();
            var failures = new List<BatchFailureEntry>();
            int successCount = 0;
            int skippedDirectories = 0;
            long totalBytesTransferred = 0;

            try
            {
                // 递归展开本地目录树
                var entries = ExpandLocalItems(localItems, remoteBasePath);
                int totalItems = entries.Count(e => !e.IsDirectory);

                // 分离目录和文件，目录按深度升序（parent-before-child），文件在后
                var directories = entries.Where(e => e.IsDirectory).OrderBy(e => e.Depth).ToList();
                var files = entries.Where(e => !e.IsDirectory).ToList();

                // 跟踪被跳过的目录路径前缀
                var skippedPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int completedItems = 0;

                // 第一步：创建远程目录（parent-before-child 顺序）
                foreach (var dir in directories)
                {
                    linkedToken.ThrowIfCancellationRequested();

                    // 检查此目录是否在已跳过的子树中
                    if (IsInSkippedSubtree(dir.RemotePath, skippedPrefixes))
                    {
                        skippedDirectories++;
                        continue;
                    }

                    try
                    {
                        var result = _remoteFileManager.CreateDirectory(dir.RemotePath, ignoreExisting: true);
                        if (!result.Success && result.ResponseCode != 550)
                        {
                            // 标记此目录子树为跳过
                            skippedPrefixes.Add(NormalizePathPrefix(dir.RemotePath));
                            skippedDirectories++;
                            failures.Add(new BatchFailureEntry
                            {
                                Path = dir.RemotePath,
                                ErrorMessage = $"创建目录失败: 响应码 {result.ResponseCode} - {result.Message}"
                            });
                        }
                    }
                    catch (Exception ex)
                    {
                        skippedPrefixes.Add(NormalizePathPrefix(dir.RemotePath));
                        skippedDirectories++;
                        failures.Add(new BatchFailureEntry
                        {
                            Path = dir.RemotePath,
                            ErrorMessage = $"创建目录异常: {ex.Message}"
                        });
                    }
                }

                // 第二步：上传文件
                foreach (var file in files)
                {
                    linkedToken.ThrowIfCancellationRequested();

                    // 检查此文件是否在已跳过的子树中
                    if (IsInSkippedSubtree(file.RemotePath, skippedPrefixes))
                    {
                        failures.Add(new BatchFailureEntry
                        {
                            Path = file.LocalPath,
                            ErrorMessage = "父目录创建失败，文件被跳过"
                        });
                        completedItems++;
                        OnBatchProgressChanged(batchId, completedItems, totalItems, Path.GetFileName(file.LocalPath));
                        continue;
                    }

                    try
                    {
                        var transferTask = _transferManager.StartUpload(_client, file.LocalPath, file.RemotePath);
                        transferTask.BatchId = batchId;

                        // 等待传输完成
                        await WaitForTransferCompletion(transferTask, linkedToken);

                        if (transferTask.Status == TransferStatus.Completed)
                        {
                            successCount++;
                            totalBytesTransferred += transferTask.TransferredBytes;
                        }
                        else
                        {
                            failures.Add(new BatchFailureEntry
                            {
                                Path = file.LocalPath,
                                ErrorMessage = $"上传失败: 状态 {transferTask.Status}"
                            });
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        failures.Add(new BatchFailureEntry
                        {
                            Path = file.LocalPath,
                            ErrorMessage = ex.Message
                        });
                    }

                    completedItems++;
                    OnBatchProgressChanged(batchId, completedItems, totalItems, Path.GetFileName(file.LocalPath));
                }

                stopwatch.Stop();

                var batchResult = new BatchResult
                {
                    BatchId = batchId,
                    TotalFiles = totalItems,
                    SuccessCount = successCount,
                    FailedCount = failures.Count,
                    SkippedDirectories = skippedDirectories,
                    TotalBytesTransferred = totalBytesTransferred,
                    Failures = failures,
                    Duration = stopwatch.Elapsed
                };

                OnBatchCompleted(batchResult);
                return batchResult;
            }
            catch (OperationCanceledException)
            {
                stopwatch.Stop();
                var cancelResult = new BatchResult
                {
                    BatchId = batchId,
                    TotalFiles = 0,
                    SuccessCount = successCount,
                    FailedCount = failures.Count,
                    SkippedDirectories = skippedDirectories,
                    TotalBytesTransferred = totalBytesTransferred,
                    Failures = failures,
                    Duration = stopwatch.Elapsed
                };
                OnBatchCompleted(cancelResult);
                return cancelResult;
            }
            finally
            {
                _activeBatchId = null;
                _batchCts?.Dispose();
                _batchCts = null;
            }
        }

        /// <summary>
        /// 启动批量下载（支持文件和文件夹混合）
        /// </summary>
        /// <param name="remoteItems">远程文件条目列表</param>
        /// <param name="localBasePath">本地目标基础路径</param>
        /// <param name="cancellationToken">取消令牌</param>
        public async Task<BatchResult> StartBatchDownloadAsync(
            IReadOnlyList<RemoteFileEntry> remoteItems,
            string localBasePath,
            CancellationToken cancellationToken = default)
        {
            if (remoteItems == null) throw new ArgumentNullException(nameof(remoteItems));
            if (string.IsNullOrWhiteSpace(localBasePath)) throw new ArgumentException("本地基础路径不能为空", nameof(localBasePath));

            var batchId = Guid.NewGuid().ToString();
            _activeBatchId = batchId;
            _batchCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var linkedToken = _batchCts.Token;

            var stopwatch = Stopwatch.StartNew();
            var failures = new List<BatchFailureEntry>();
            int successCount = 0;
            int skippedDirectories = 0;
            long totalBytesTransferred = 0;

            try
            {
                // 展开远程项（文件夹需要递归列出）
                var entries = await Task.Run(() => ExpandRemoteItems(remoteItems), linkedToken);
                int totalItems = entries.Count(e => !e.IsDirectory);

                // 分离目录和文件
                var directories = entries.Where(e => e.IsDirectory).OrderBy(e => e.Depth).ToList();
                var files = entries.Where(e => !e.IsDirectory).ToList();

                var skippedPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int completedItems = 0;

                // 第一步：创建本地目录结构
                foreach (var dir in directories)
                {
                    linkedToken.ThrowIfCancellationRequested();

                    string localDirPath = Path.Combine(localBasePath, dir.RelativePath.Replace('/', Path.DirectorySeparatorChar));

                    if (IsInSkippedSubtree(dir.RelativePath, skippedPrefixes))
                    {
                        skippedDirectories++;
                        continue;
                    }

                    try
                    {
                        Directory.CreateDirectory(localDirPath);
                    }
                    catch (Exception ex)
                    {
                        skippedPrefixes.Add(NormalizePathPrefix(dir.RelativePath));
                        skippedDirectories++;
                        failures.Add(new BatchFailureEntry
                        {
                            Path = localDirPath,
                            ErrorMessage = $"创建本地目录失败: {ex.Message}"
                        });
                    }
                }

                // 第二步：下载文件
                foreach (var file in files)
                {
                    linkedToken.ThrowIfCancellationRequested();

                    if (IsInSkippedSubtree(file.RelativePath, skippedPrefixes))
                    {
                        failures.Add(new BatchFailureEntry
                        {
                            Path = file.FullPath,
                            ErrorMessage = "父目录创建失败，文件被跳过"
                        });
                        completedItems++;
                        OnBatchProgressChanged(batchId, completedItems, totalItems, Path.GetFileName(file.FullPath));
                        continue;
                    }

                    string localFilePath = Path.Combine(localBasePath, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));

                    try
                    {
                        // 确保文件的父目录存在
                        string? parentDir = Path.GetDirectoryName(localFilePath);
                        if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                        {
                            Directory.CreateDirectory(parentDir);
                        }

                        var transferTask = _transferManager.StartDownload(_client, file.FullPath, localFilePath);
                        transferTask.BatchId = batchId;

                        // 等待传输完成
                        await WaitForTransferCompletion(transferTask, linkedToken);

                        if (transferTask.Status == TransferStatus.Completed)
                        {
                            successCount++;
                            totalBytesTransferred += transferTask.TransferredBytes;
                        }
                        else
                        {
                            failures.Add(new BatchFailureEntry
                            {
                                Path = file.FullPath,
                                ErrorMessage = $"下载失败: 状态 {transferTask.Status}"
                            });
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        failures.Add(new BatchFailureEntry
                        {
                            Path = file.FullPath,
                            ErrorMessage = ex.Message
                        });
                    }

                    completedItems++;
                    OnBatchProgressChanged(batchId, completedItems, totalItems, Path.GetFileName(file.FullPath));
                }

                stopwatch.Stop();

                var batchResult = new BatchResult
                {
                    BatchId = batchId,
                    TotalFiles = totalItems,
                    SuccessCount = successCount,
                    FailedCount = failures.Count,
                    SkippedDirectories = skippedDirectories,
                    TotalBytesTransferred = totalBytesTransferred,
                    Failures = failures,
                    Duration = stopwatch.Elapsed
                };

                OnBatchCompleted(batchResult);
                return batchResult;
            }
            catch (OperationCanceledException)
            {
                stopwatch.Stop();
                var cancelResult = new BatchResult
                {
                    BatchId = batchId,
                    TotalFiles = 0,
                    SuccessCount = successCount,
                    FailedCount = failures.Count,
                    SkippedDirectories = skippedDirectories,
                    TotalBytesTransferred = totalBytesTransferred,
                    Failures = failures,
                    Duration = stopwatch.Elapsed
                };
                OnBatchCompleted(cancelResult);
                return cancelResult;
            }
            finally
            {
                _activeBatchId = null;
                _batchCts?.Dispose();
                _batchCts = null;
            }
        }

        #region Private Helpers

        /// <summary>
        /// 递归展开本地路径列表为扁平化的条目列表
        /// </summary>
        private List<LocalBatchEntry> ExpandLocalItems(IReadOnlyList<string> localItems, string remoteBasePath)
        {
            var entries = new List<LocalBatchEntry>();

            foreach (var item in localItems)
            {
                if (File.Exists(item))
                {
                    // 单个文件
                    string fileName = Path.GetFileName(item);
                    string remotePath = CombineRemotePath(remoteBasePath, fileName);
                    entries.Add(new LocalBatchEntry
                    {
                        LocalPath = item,
                        RemotePath = remotePath,
                        IsDirectory = false,
                        Depth = 0
                    });
                }
                else if (Directory.Exists(item))
                {
                    // 目录 - 递归展开
                    string dirName = Path.GetFileName(item.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    string remoteDir = CombineRemotePath(remoteBasePath, dirName);

                    // 添加目录本身
                    entries.Add(new LocalBatchEntry
                    {
                        LocalPath = item,
                        RemotePath = remoteDir,
                        IsDirectory = true,
                        Depth = 1
                    });

                    // 递归展开子内容
                    ExpandLocalDirectory(item, remoteDir, 2, entries);
                }
            }

            return entries;
        }

        /// <summary>
        /// 递归展开本地目录
        /// </summary>
        private void ExpandLocalDirectory(string localDir, string remoteDir, int currentDepth, List<LocalBatchEntry> entries)
        {
            if (currentDepth > MaxRecursiveDepth)
                return;

            try
            {
                // 添加子目录
                foreach (var subDir in Directory.EnumerateDirectories(localDir))
                {
                    string subDirName = Path.GetFileName(subDir);
                    string remoteSubDir = CombineRemotePath(remoteDir, subDirName);

                    entries.Add(new LocalBatchEntry
                    {
                        LocalPath = subDir,
                        RemotePath = remoteSubDir,
                        IsDirectory = true,
                        Depth = currentDepth
                    });

                    ExpandLocalDirectory(subDir, remoteSubDir, currentDepth + 1, entries);
                }

                // 添加文件
                foreach (var file in Directory.EnumerateFiles(localDir))
                {
                    string fileName = Path.GetFileName(file);
                    string remotePath = CombineRemotePath(remoteDir, fileName);

                    entries.Add(new LocalBatchEntry
                    {
                        LocalPath = file,
                        RemotePath = remotePath,
                        IsDirectory = false,
                        Depth = currentDepth
                    });
                }
            }
            catch
            {
                // 如果枚举目录失败（权限问题等），静默跳过
            }
        }

        /// <summary>
        /// 展开远程文件条目列表（文件夹项递归列出内容）
        /// </summary>
        private List<RemoteBatchEntry> ExpandRemoteItems(IReadOnlyList<RemoteFileEntry> remoteItems)
        {
            var entries = new List<RemoteBatchEntry>();

            foreach (var item in remoteItems)
            {
                if (!item.IsDirectory)
                {
                    // 单个文件
                    string relativePath = Path.GetFileName(item.FullPath.TrimEnd('/'));
                    entries.Add(new RemoteBatchEntry
                    {
                        FullPath = item.FullPath,
                        RelativePath = relativePath,
                        IsDirectory = false,
                        Depth = 0
                    });
                }
                else
                {
                    // 目录 - 使用 ListRecursive 递归列出
                    string dirName = GetRemoteFileName(item.FullPath);

                    // 添加目录本身
                    entries.Add(new RemoteBatchEntry
                    {
                        FullPath = item.FullPath,
                        RelativePath = dirName,
                        IsDirectory = true,
                        Depth = 1
                    });

                    try
                    {
                        var children = _remoteFileManager.ListRecursive(item.FullPath, MaxRecursiveDepth);
                        foreach (var child in children)
                        {
                            entries.Add(new RemoteBatchEntry
                            {
                                FullPath = child.FullPath,
                                RelativePath = dirName + "/" + child.RelativePath,
                                IsDirectory = child.IsDirectory,
                                Depth = child.Depth + 1
                            });
                        }
                    }
                    catch
                    {
                        // 列出失败时静默跳过
                    }
                }
            }

            return entries;
        }

        /// <summary>
        /// 等待传输任务完成
        /// </summary>
        private async Task WaitForTransferCompletion(TransferTask task, CancellationToken cancellationToken)
        {
            // 轮询等待传输完成
            while (task.Status == TransferStatus.Waiting || task.Status == TransferStatus.Transferring)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(100, cancellationToken);
            }
        }

        /// <summary>
        /// 检查路径是否在已跳过的子树中
        /// </summary>
        private static bool IsInSkippedSubtree(string path, HashSet<string> skippedPrefixes)
        {
            foreach (var prefix in skippedPrefixes)
            {
                if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 标准化路径前缀（确保以 / 结尾用于前缀匹配）
        /// </summary>
        private static string NormalizePathPrefix(string path)
        {
            if (!path.EndsWith("/") && !path.EndsWith("\\"))
                return path + "/";
            return path;
        }

        /// <summary>
        /// 组合远程路径
        /// </summary>
        private static string CombineRemotePath(string basePath, string name)
        {
            string normalizedBase = basePath.TrimEnd('/');
            return normalizedBase + "/" + name;
        }

        /// <summary>
        /// 从远程路径获取文件/目录名
        /// </summary>
        private static string GetRemoteFileName(string remotePath)
        {
            string trimmed = remotePath.TrimEnd('/');
            int lastSlash = trimmed.LastIndexOf('/');
            return lastSlash >= 0 ? trimmed.Substring(lastSlash + 1) : trimmed;
        }

        /// <summary>
        /// 触发 BatchProgressChanged 事件
        /// </summary>
        private void OnBatchProgressChanged(string batchId, int completedItems, int totalItems, string currentFileName)
        {
            BatchProgressChanged?.Invoke(this, new BatchProgressEventArgs
            {
                BatchId = batchId,
                CompletedItems = completedItems,
                TotalItems = totalItems,
                CurrentFileName = currentFileName
            });
        }

        /// <summary>
        /// 触发 BatchCompleted 事件
        /// </summary>
        private void OnBatchCompleted(BatchResult result)
        {
            BatchCompleted?.Invoke(this, new BatchCompletedEventArgs
            {
                Result = result
            });
        }

        #endregion
    }

    #region Internal Entry Types

    /// <summary>
    /// 本地批量条目（用于展开后的扁平列表）
    /// </summary>
    internal class LocalBatchEntry
    {
        public string LocalPath { get; set; } = string.Empty;
        public string RemotePath { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
        public int Depth { get; set; }
    }

    /// <summary>
    /// 远程批量条目（用于展开后的扁平列表）
    /// </summary>
    internal class RemoteBatchEntry
    {
        public string FullPath { get; set; } = string.Empty;
        public string RelativePath { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
        public int Depth { get; set; }
    }

    #endregion

    #region Event Args & Result Classes

    /// <summary>
    /// 批量操作结果
    /// </summary>
    public class BatchResult
    {
        public string BatchId { get; set; } = string.Empty;
        public int TotalFiles { get; set; }
        public int SuccessCount { get; set; }
        public int FailedCount { get; set; }
        public int SkippedDirectories { get; set; }
        public long TotalBytesTransferred { get; set; }
        public List<BatchFailureEntry> Failures { get; set; } = new();
        public TimeSpan Duration { get; set; }
    }

    /// <summary>
    /// 批量失败条目
    /// </summary>
    public class BatchFailureEntry
    {
        public string Path { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
    }

    /// <summary>
    /// 批量进度变更事件参数
    /// </summary>
    public class BatchProgressEventArgs : EventArgs
    {
        public string BatchId { get; set; } = string.Empty;
        public int CompletedItems { get; set; }
        public int TotalItems { get; set; }
        public string CurrentFileName { get; set; } = string.Empty;
    }

    /// <summary>
    /// 批量操作完成事件参数
    /// </summary>
    public class BatchCompletedEventArgs : EventArgs
    {
        public BatchResult Result { get; set; } = null!;
    }

    #endregion
}
