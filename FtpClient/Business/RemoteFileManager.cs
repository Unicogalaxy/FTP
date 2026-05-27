using System.Net.Sockets;
using System.Text;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Business
{
    /// <summary>
    /// 远程文件管理器 - 封装远程文件的删除、重命名、创建目录操作
    /// </summary>
    public class RemoteFileManager
    {
        private readonly FtpClientCore _client;

        public RemoteFileManager(FtpClientCore client)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
        }

        /// <summary>
        /// 删除远程文件
        /// </summary>
        /// <returns>操作结果，包含成功标志和服务器响应码</returns>
        public RemoteOperationResult DeleteFile(string remotePath)
        {
            lock (_client.CommandLock)
            {
                _client.EnsureAuthenticated();

                _client.SendCommand(CommandBuilder.Dele(remotePath));
                var response = _client.ReadResponse();

                return new RemoteOperationResult
                {
                    Success = response.Code == 250,
                    ResponseCode = response.Code,
                    Message = response.Message,
                    FailedPath = response.Code != 250 ? remotePath : string.Empty
                };
            }
        }

        /// <summary>
        /// 删除远程目录（空目录）
        /// </summary>
        public RemoteOperationResult DeleteDirectory(string remotePath)
        {
            lock (_client.CommandLock)
            {
                _client.EnsureAuthenticated();

                _client.SendCommand(CommandBuilder.Rmd(remotePath));
                var response = _client.ReadResponse();

                return new RemoteOperationResult
                {
                    Success = response.Code == 250,
                    ResponseCode = response.Code,
                    Message = response.Message,
                    FailedPath = response.Code != 250 ? remotePath : string.Empty
                };
            }
        }

        /// <summary>
        /// 递归删除远程目录及其所有内容
        /// 按深度降序处理：先删除最深层文件，再逐层删除目录
        /// </summary>
        public RemoteOperationResult DeleteDirectoryRecursive(string remotePath)
        {
            // 递归列出目录内容
            var entries = ListRecursive(remotePath);

            // 按深度降序排列（最深的先处理）
            var sortedEntries = entries.OrderByDescending(e => e.Depth).ToList();

            // 先删除所有文件（按深度降序）
            foreach (var entry in sortedEntries.Where(e => !e.IsDirectory))
            {
                var result = DeleteFile(entry.FullPath);
                if (!result.Success)
                {
                    return result;
                }
            }

            // 再删除所有子目录（按深度降序，最深的先删除）
            foreach (var entry in sortedEntries.Where(e => e.IsDirectory))
            {
                var result = DeleteDirectory(entry.FullPath);
                if (!result.Success)
                {
                    return result;
                }
            }

            // 最后删除目标目录本身
            return DeleteDirectory(remotePath);
        }

        /// <summary>
        /// 重命名远程文件或目录
        /// </summary>
        public RemoteOperationResult Rename(string currentPath, string newPath)
        {
            lock (_client.CommandLock)
            {
                _client.EnsureAuthenticated();

                // 发送 RNFR 命令
                _client.SendCommand(CommandBuilder.Rnfr(currentPath));
                var rnfrResponse = _client.ReadResponse();

                if (rnfrResponse.Code != 350)
                {
                    return new RemoteOperationResult
                    {
                        Success = false,
                        ResponseCode = rnfrResponse.Code,
                        Message = rnfrResponse.Message,
                        FailedPath = currentPath
                    };
                }

                // 发送 RNTO 命令
                _client.SendCommand(CommandBuilder.Rnto(newPath));
                var rntoResponse = _client.ReadResponse();

                return new RemoteOperationResult
                {
                    Success = rntoResponse.Code == 250,
                    ResponseCode = rntoResponse.Code,
                    Message = rntoResponse.Message,
                    FailedPath = rntoResponse.Code != 250 ? currentPath : string.Empty
                };
            }
        }

        /// <summary>
        /// 创建远程目录
        /// </summary>
        /// <param name="remotePath">要创建的目录路径</param>
        /// <param name="ignoreExisting">true 时忽略 550 (已存在) 错误</param>
        public RemoteOperationResult CreateDirectory(string remotePath, bool ignoreExisting = false)
        {
            lock (_client.CommandLock)
            {
                _client.EnsureAuthenticated();

                _client.SendCommand(CommandBuilder.Mkd(remotePath));
                var response = _client.ReadResponse();

                bool success = response.Code == 257;

                // 如果 ignoreExisting=true 且响应码为 550，视为成功
                if (!success && ignoreExisting && response.Code == 550)
                {
                    success = true;
                }

                return new RemoteOperationResult
                {
                    Success = success,
                    ResponseCode = response.Code,
                    Message = response.Message,
                    FailedPath = success ? string.Empty : remotePath
                };
            }
        }

        /// <summary>
        /// 递归列出远程目录内容
        /// </summary>
        /// <param name="remotePath">远程目录路径</param>
        /// <param name="maxDepth">最大递归深度，默认20</param>
        /// <returns>扁平化的文件条目列表</returns>
        public List<RemoteFileEntry> ListRecursive(string remotePath, int maxDepth = 20)
        {
            var result = new List<RemoteFileEntry>();
            ListRecursiveInternal(remotePath, remotePath, 1, maxDepth, result);
            return result;
        }

        /// <summary>
        /// 递归列出远程目录的内部实现
        /// </summary>
        private void ListRecursiveInternal(string currentPath, string basePath, int currentDepth, int maxDepth, List<RemoteFileEntry> result)
        {
            if (currentDepth > maxDepth)
                return;

            // 列出当前目录内容
            var entries = ListDirectoryWithPath(currentPath);

            foreach (var entry in entries)
            {
                string fullPath = NormalizePath(currentPath + "/" + entry.Name);
                string relativePath = GetRelativePath(fullPath, basePath);

                var remoteEntry = new RemoteFileEntry
                {
                    FullPath = fullPath,
                    RelativePath = relativePath,
                    IsDirectory = entry.IsDirectory,
                    Size = entry.Size,
                    Depth = currentDepth
                };

                result.Add(remoteEntry);

                // 如果是目录，递归列出
                if (entry.IsDirectory)
                {
                    ListRecursiveInternal(fullPath, basePath, currentDepth + 1, maxDepth, result);
                }
            }
        }

        /// <summary>
        /// 列出指定路径的目录内容（使用 PASV + LIST path）
        /// </summary>
        private List<FtpFileInfo> ListDirectoryWithPath(string path)
        {
            lock (_client.CommandLock)
            {
                _client.EnsureAuthenticated();

                // 建立数据连接
                var dataClient = _client.EstablishDataConnection();

                // 发送 LIST 命令（带路径参数）
                _client.SendCommand(CommandBuilder.List(path));
                var response = _client.ReadResponse();

                if (!response.IsPositivePreliminary && !response.IsSuccess)
                {
                    dataClient.Close();
                    return new List<FtpFileInfo>();
                }

                // 从数据连接读取
                string listData;
                try
                {
                    using (var dataStream = _client.GetDataStream(dataClient))
                    using (var dataReader = new StreamReader(dataStream, Encoding.UTF8))
                    {
                        listData = dataReader.ReadToEnd();
                    }
                }
                catch
                {
                    dataClient.Close();
                    return new List<FtpFileInfo>();
                }

                // 关闭数据连接
                dataClient.Close();

                // 读取传输完成响应(226)
                _client.ReadResponse();

                // 解析目录列表
                return FileListParser.Parse(listData);
            }
        }

        /// <summary>
        /// 标准化路径（去除多余斜杠）
        /// </summary>
        private static string NormalizePath(string path)
        {
            // 将连续的 / 替换为单个 /
            while (path.Contains("//"))
            {
                path = path.Replace("//", "/");
            }
            return path;
        }

        /// <summary>
        /// 获取相对路径
        /// </summary>
        private static string GetRelativePath(string fullPath, string basePath)
        {
            string normalizedBase = NormalizePath(basePath);
            string normalizedFull = NormalizePath(fullPath);

            if (normalizedFull.StartsWith(normalizedBase))
            {
                string relative = normalizedFull.Substring(normalizedBase.Length);
                if (relative.StartsWith("/"))
                    relative = relative.Substring(1);
                return relative;
            }

            return normalizedFull;
        }
    }
}
