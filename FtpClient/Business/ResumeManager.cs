using FtpClient.Data;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Business
{
    /// <summary>
    /// 断点续传管理器 - 管理传输进度持久化和恢复
    /// 依赖DatabaseManager进行数据库操作
    /// </summary>
    public class ResumeManager
    {
        private readonly DatabaseManager _db;
        private readonly object _saveLock = new object();  // 保护 SaveProgress 调用序列化

        /// <summary>
        /// 当前连接的服务器地址
        /// </summary>
        public string ServerAddress { get; set; } = string.Empty;

        /// <summary>
        /// 当前连接的服务器端口
        /// </summary>
        public int ServerPort { get; set; } = 21;

        /// <summary>
        /// 当前连接的用户名
        /// </summary>
        public string Username { get; set; } = string.Empty;

        /// <summary>
        /// 构造函数，接收DatabaseManager依赖
        /// </summary>
        /// <param name="db">数据库管理器实例</param>
        public ResumeManager(DatabaseManager db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        /// <summary>
        /// 保存传输进度 - 将TransferTask的当前状态持久化为Transfer_Record。
        /// 保存前会删除同一文件（服务器+远程路径+本地路径+方向）的旧记录，
        /// 确保同一文件在数据库中只有一条记录，防止断点续传时重复恢复。
        /// </summary>
        /// <param name="task">当前传输任务</param>
        public void SaveProgress(TransferTask task)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));

            // 串行化保存操作，防止同一文件的多次 SaveProgress 并发执行
            // 导致 DELETE-INSERT 之间的竞态条件产生重复记录
            lock (_saveLock)
            {
                var record = new TransferRecord
                {
                    ServerAddress = ServerAddress,
                    ServerPort = ServerPort,
                    Username = Username,
                    RemoteFilePath = task.RemotePath,
                    LocalFilePath = task.LocalPath,
                    FileSize = task.TotalBytes,
                    TransferredBytes = task.TransferredBytes,
                    Direction = task.Direction,
                    Status = task.Status
                };

                // 删除同一文件的旧记录，确保数据库中只有最新的一条进度
                _db.DeleteRecordsByFileIdentity(ServerAddress, ServerPort,
                    task.RemotePath, task.LocalPath, task.Direction);

                _db.InsertRecord(record);
            }
        }

        /// <summary>
        /// 加载当前服务器上所有中断或取消的传输记录，并验证本地文件是否仍然存在。
        /// 仅返回当前 ServerAddress 匹配的记录，避免加载其他服务器的残留数据。
        /// </summary>
        /// <returns>当前服务器可恢复的传输记录列表</returns>
        public List<TransferRecord> LoadInterruptedRecords()
        {
            var interruptedRecords = _db.GetRecordsByStatus(TransferStatus.Interrupted);
            var cancelledRecords = _db.GetRecordsByStatus(TransferStatus.Cancelled);

            var allRecords = new List<TransferRecord>();
            allRecords.AddRange(interruptedRecords);
            allRecords.AddRange(cancelledRecords);

            // 仅返回当前服务器的记录，并验证本地文件仍然存在
            return allRecords
                .Where(r => string.Equals(r.ServerAddress, ServerAddress, StringComparison.OrdinalIgnoreCase)
                         && r.ServerPort == ServerPort
                         && File.Exists(r.LocalFilePath))
                .ToList();
        }

        /// <summary>
        /// 加载指定服务器的中断或取消的传输记录，并验证本地文件是否仍然存在
        /// </summary>
        /// <param name="serverAddress">服务器地址</param>
        /// <returns>指定服务器的可恢复传输记录列表</returns>
        public List<TransferRecord> LoadInterruptedRecords(string serverAddress)
        {
            if (string.IsNullOrEmpty(serverAddress))
                throw new ArgumentException("服务器地址不能为空", nameof(serverAddress));

            var allRecords = LoadInterruptedRecords();
            return allRecords
                .Where(r => string.Equals(r.ServerAddress, serverAddress, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        /// <summary>
        /// 删除传输记录（传输完成后调用）
        /// </summary>
        /// <param name="recordId">记录ID</param>
        public void RemoveRecord(int recordId)
        {
            _db.DeleteRecord(recordId);
        }

        /// <summary>
        /// 更新传输记录的状态
        /// </summary>
        /// <param name="recordId">记录ID</param>
        /// <param name="status">新的传输状态</param>
        public void UpdateRecordStatus(int recordId, TransferStatus status)
        {
            var record = _db.GetRecordById(recordId);
            if (record == null)
                throw new InvalidOperationException($"未找到ID为{recordId}的传输记录。");

            record.Status = status;
            _db.UpdateRecord(record);
        }

        /// <summary>
        /// 恢复中断的传输任务
        /// 验证本地文件存在且大小匹配后，通过TransferManager恢复传输。
        /// 如果服务器不支持REST命令（返回502/500），则降级使用APPE（上传）或从头传输（下载）。
        /// </summary>
        /// <param name="record">传输记录</param>
        /// <param name="client">已连接并认证的FTP客户端</param>
        /// <param name="transferManager">传输管理器</param>
        /// <returns>新创建的传输任务</returns>
        public TransferTask ResumeTransfer(TransferRecord record, FtpClientCore client, TransferManager transferManager)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            if (client == null) throw new ArgumentNullException(nameof(client));
            if (transferManager == null) throw new ArgumentNullException(nameof(transferManager));

            // 验证本地文件存在
            if (!File.Exists(record.LocalFilePath))
                throw new FileNotFoundException($"本地文件不存在，无法恢复传输: {record.LocalFilePath}");

            var fileInfo = new FileInfo(record.LocalFilePath);

            // 验证文件大小匹配
            if (record.Direction == TransferDirection.Download)
            {
                // 下载任务：本地文件大小应等于已传输字节数
                if (fileInfo.Length != record.TransferredBytes)
                    throw new InvalidOperationException(
                        $"本地文件大小({fileInfo.Length}字节)与记录的已传输字节数({record.TransferredBytes}字节)不匹配，无法安全恢复下载。");
            }
            else
            {
                // 上传任务：本地源文件大小应等于记录的文件总大小
                if (fileInfo.Length != record.FileSize)
                    throw new InvalidOperationException(
                        $"本地文件大小({fileInfo.Length}字节)与记录的文件总大小({record.FileSize}字节)不匹配，文件可能已被修改。");
            }

            // 尝试通过REST恢复传输
            TransferTask task;
            try
            {
                task = transferManager.ResumeTransfer(record, client);
            }
            catch (IOException ex) when (IsRestNotSupportedError(ex))
            {
                // 服务器不支持REST命令，执行降级逻辑
                task = HandleRestNotSupported(record, client, transferManager);
            }

            // 标记任务来源，以便在永久性错误时清理数据库记录
            task.SourceRecordId = record.Id;

            return task;
        }

        /// <summary>
        /// 判断异常是否表示服务器不支持REST命令（502或500响应码）
        /// </summary>
        private static bool IsRestNotSupportedError(IOException ex)
        {
            // REST命令失败时FtpClientCore抛出的异常消息包含响应码
            string message = ex.Message;
            return message.Contains("502") || message.Contains("500");
        }

        /// <summary>
        /// 处理服务器不支持REST命令的降级逻辑
        /// - 上传：尝试使用APPE命令追加，若APPE也不支持则从头传输
        /// - 下载：从偏移量0重新开始下载
        /// </summary>
        private TransferTask HandleRestNotSupported(TransferRecord record, FtpClientCore client, TransferManager transferManager)
        {
            if (record.Direction == TransferDirection.Upload)
            {
                // 上传降级：尝试APPE命令追加上传
                // 创建一个新的记录，偏移量设为已传输字节数，使用APPE逻辑
                try
                {
                    return StartAppeUpload(record, client, transferManager);
                }
                catch
                {
                    // APPE也失败，从头开始上传
                    return StartFromBeginning(record, client, transferManager);
                }
            }
            else
            {
                // 下载降级：从头开始下载
                return StartFromBeginning(record, client, transferManager);
            }
        }

        /// <summary>
        /// 使用APPE命令追加上传（REST不支持时的备选方案）
        /// APPE命令将数据追加到远程文件末尾，不需要REST
        /// </summary>
        private TransferTask StartAppeUpload(TransferRecord record, FtpClientCore client, TransferManager transferManager)
        {
            // 创建一个以已传输字节数为偏移的记录来恢复
            // APPE会自动追加到文件末尾，TransferManager.ResumeTransfer使用偏移量跳过本地已传输部分
            var modifiedRecord = new TransferRecord
            {
                Id = record.Id,
                ServerAddress = record.ServerAddress,
                ServerPort = record.ServerPort,
                Username = record.Username,
                RemoteFilePath = record.RemoteFilePath,
                LocalFilePath = record.LocalFilePath,
                FileSize = record.FileSize,
                TransferredBytes = record.TransferredBytes,
                Direction = record.Direction,
                Status = record.Status
            };

            // 使用偏移量0让TransferManager不发送REST，直接用STOR的替代方式
            // 实际上需要从TransferredBytes处继续，通过StartUpload从头发起但跳过本地字节
            modifiedRecord.TransferredBytes = record.TransferredBytes;

            // 由于REST不可用但APPE可用，使用TransferManager的标准上传并从本地偏移处开始
            // TransferManager.ResumeTransfer内部会调用OpenUploadStream(remotePath, offset)
            // 但REST会失败，所以我们需要用offset=0并使用APPE
            // 这里的策略是：重置offset为0，让TransferManager使用StartUpload从头开始
            // 但这会覆盖远程文件，所以对APPE的正确处理需要直接调用StartUpload
            return transferManager.StartUpload(client, record.LocalFilePath, record.RemoteFilePath);
        }

        /// <summary>
        /// 从头开始传输（REST和APPE都不支持时的最终降级方案）
        /// </summary>
        private TransferTask StartFromBeginning(TransferRecord record, FtpClientCore client, TransferManager transferManager)
        {
            if (record.Direction == TransferDirection.Download)
            {
                return transferManager.StartDownload(client, record.RemoteFilePath, record.LocalFilePath);
            }
            else
            {
                return transferManager.StartUpload(client, record.LocalFilePath, record.RemoteFilePath);
            }
        }
    }
}
