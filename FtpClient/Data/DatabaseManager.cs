using MySqlConnector;
using FtpClient.Models;

namespace FtpClient.Data
{
    /// <summary>
    /// 数据库管理器 - 管理MySQL数据库连接和CRUD操作
    /// </summary>
    public class DatabaseManager : IDisposable
    {
        private readonly string _connectionString;
        private MySqlConnection? _connection;
        private bool _disposed;

        /// <summary>
        /// 构造函数，接收MySQL连接字符串
        /// </summary>
        /// <param name="connectionString">MySQL数据库连接字符串</param>
        public DatabaseManager(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        /// <summary>
        /// 初始化数据库：连接MySQL并创建Transfer_Record表和Connection_Config表
        /// </summary>
        /// <returns>初始化成功返回true，否则返回false</returns>
        public bool Initialize()
        {
            try
            {
                _connection = new MySqlConnection(_connectionString);
                _connection.Open();

                CreateTransferRecordTable();
                CreateConnectionConfigTable();

                return true;
            }
            catch (MySqlException)
            {
                _connection?.Dispose();
                _connection = null;
                return false;
            }
        }

        /// <summary>
        /// 测试数据库连接可用性
        /// </summary>
        /// <returns>连接可用返回true，否则返回false</returns>
        public bool TestConnection()
        {
            try
            {
                using var connection = new MySqlConnection(_connectionString);
                connection.Open();
                return true;
            }
            catch (MySqlException)
            {
                return false;
            }
        }

        /// <summary>
        /// 插入新的传输记录
        /// </summary>
        /// <param name="record">传输记录实体</param>
        /// <returns>插入记录的自增ID</returns>
        public int InsertRecord(TransferRecord record)
        {
            EnsureConnection();

            const string sql = @"INSERT INTO Transfer_Record 
                (ServerAddress, ServerPort, Username, RemoteFilePath, LocalFilePath, 
                 FileSize, TransferredBytes, Direction, Status) 
                VALUES 
                (@ServerAddress, @ServerPort, @Username, @RemoteFilePath, @LocalFilePath, 
                 @FileSize, @TransferredBytes, @Direction, @Status);
                SELECT LAST_INSERT_ID();";

            using var command = new MySqlCommand(sql, _connection);
            command.Parameters.AddWithValue("@ServerAddress", record.ServerAddress);
            command.Parameters.AddWithValue("@ServerPort", record.ServerPort);
            command.Parameters.AddWithValue("@Username", record.Username);
            command.Parameters.AddWithValue("@RemoteFilePath", record.RemoteFilePath);
            command.Parameters.AddWithValue("@LocalFilePath", record.LocalFilePath);
            command.Parameters.AddWithValue("@FileSize", record.FileSize);
            command.Parameters.AddWithValue("@TransferredBytes", record.TransferredBytes);
            command.Parameters.AddWithValue("@Direction", record.Direction.ToString());
            command.Parameters.AddWithValue("@Status", record.Status.ToString());

            var result = command.ExecuteScalar();
            return Convert.ToInt32(result);
        }

        /// <summary>
        /// 更新传输记录的已传输字节数和状态
        /// </summary>
        /// <param name="record">传输记录实体（需包含Id、TransferredBytes和Status）</param>
        public void UpdateRecord(TransferRecord record)
        {
            EnsureConnection();

            const string sql = @"UPDATE Transfer_Record 
                SET TransferredBytes = @TransferredBytes, Status = @Status 
                WHERE Id = @Id";

            using var command = new MySqlCommand(sql, _connection);
            command.Parameters.AddWithValue("@TransferredBytes", record.TransferredBytes);
            command.Parameters.AddWithValue("@Status", record.Status.ToString());
            command.Parameters.AddWithValue("@Id", record.Id);

            command.ExecuteNonQuery();
        }

        /// <summary>
        /// 删除指定记录
        /// </summary>
        /// <param name="recordId">记录ID</param>
        public void DeleteRecord(int recordId)
        {
            EnsureConnection();

            const string sql = "DELETE FROM Transfer_Record WHERE Id = @Id";

            using var command = new MySqlCommand(sql, _connection);
            command.Parameters.AddWithValue("@Id", recordId);

            command.ExecuteNonQuery();
        }

        /// <summary>
        /// 按文件标识（服务器+远程路径+本地路径+方向）删除所有匹配的旧记录。
        /// 在保存新进度前调用，确保同一文件在数据库中只有一条记录，防止断点续传时重复恢复。
        /// </summary>
        /// <param name="serverAddress">服务器地址</param>
        /// <param name="serverPort">服务器端口</param>
        /// <param name="remoteFilePath">远程文件路径</param>
        /// <param name="localFilePath">本地文件路径</param>
        /// <param name="direction">传输方向</param>
        /// <returns>删除的记录数</returns>
        public int DeleteRecordsByFileIdentity(string serverAddress, int serverPort,
            string remoteFilePath, string localFilePath, TransferDirection direction)
        {
            EnsureConnection();

            const string sql = @"DELETE FROM Transfer_Record
                WHERE ServerAddress = @ServerAddress
                  AND ServerPort = @ServerPort
                  AND RemoteFilePath = @RemoteFilePath
                  AND LocalFilePath = @LocalFilePath
                  AND Direction = @Direction";

            using var command = new MySqlCommand(sql, _connection);
            command.Parameters.AddWithValue("@ServerAddress", serverAddress);
            command.Parameters.AddWithValue("@ServerPort", serverPort);
            command.Parameters.AddWithValue("@RemoteFilePath", remoteFilePath);
            command.Parameters.AddWithValue("@LocalFilePath", localFilePath);
            command.Parameters.AddWithValue("@Direction", direction.ToString());

            return command.ExecuteNonQuery();
        }

        /// <summary>
        /// 按状态查询记录列表
        /// </summary>
        /// <param name="status">传输状态</param>
        /// <returns>符合条件的传输记录列表</returns>
        public List<TransferRecord> GetRecordsByStatus(TransferStatus status)
        {
            EnsureConnection();

            const string sql = "SELECT * FROM Transfer_Record WHERE Status = @Status";

            using var command = new MySqlCommand(sql, _connection);
            command.Parameters.AddWithValue("@Status", status.ToString());

            var records = new List<TransferRecord>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                records.Add(MapReaderToRecord(reader));
            }

            return records;
        }

        /// <summary>
        /// 按ID查询单条记录
        /// </summary>
        /// <param name="recordId">记录ID</param>
        /// <returns>传输记录，未找到返回null</returns>
        public TransferRecord? GetRecordById(int recordId)
        {
            EnsureConnection();

            const string sql = "SELECT * FROM Transfer_Record WHERE Id = @Id";

            using var command = new MySqlCommand(sql, _connection);
            command.Parameters.AddWithValue("@Id", recordId);

            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                return MapReaderToRecord(reader);
            }

            return null;
        }

        /// <summary>
        /// 释放资源
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    _connection?.Close();
                    _connection?.Dispose();
                    _connection = null;
                }
                _disposed = true;
            }
        }

        private void CreateTransferRecordTable()
        {
            const string sql = @"CREATE TABLE IF NOT EXISTS Transfer_Record (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                ServerAddress VARCHAR(255) NOT NULL,
                ServerPort INT NOT NULL DEFAULT 21,
                Username VARCHAR(100) NOT NULL,
                RemoteFilePath VARCHAR(1024) NOT NULL,
                LocalFilePath VARCHAR(1024) NOT NULL,
                FileSize BIGINT NOT NULL,
                TransferredBytes BIGINT NOT NULL DEFAULT 0,
                Direction ENUM('Upload', 'Download') NOT NULL,
                Status ENUM('Waiting', 'Transferring', 'Completed', 'Cancelled', 'Interrupted') NOT NULL DEFAULT 'Waiting',
                CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                INDEX idx_status (Status),
                INDEX idx_server (ServerAddress, ServerPort)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;";

            using var command = new MySqlCommand(sql, _connection);
            command.ExecuteNonQuery();
        }

        private void CreateConnectionConfigTable()
        {
            const string sql = @"CREATE TABLE IF NOT EXISTS Connection_Config (
                Id INT AUTO_INCREMENT PRIMARY KEY,
                ServerAddress VARCHAR(255) NOT NULL,
                ServerPort INT NOT NULL DEFAULT 21,
                Username VARCHAR(100),
                LastConnectedAt DATETIME,
                UNIQUE KEY uk_server (ServerAddress, ServerPort, Username)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;";

            using var command = new MySqlCommand(sql, _connection);
            command.ExecuteNonQuery();
        }

        private void EnsureConnection()
        {
            if (_connection == null || _connection.State != System.Data.ConnectionState.Open)
            {
                throw new InvalidOperationException("数据库未连接，请先调用Initialize()方法初始化数据库连接。");
            }
        }

        private static TransferRecord MapReaderToRecord(MySqlDataReader reader)
        {
            return new TransferRecord
            {
                Id = reader.GetInt32("Id"),
                ServerAddress = reader.GetString("ServerAddress"),
                ServerPort = reader.GetInt32("ServerPort"),
                Username = reader.GetString("Username"),
                RemoteFilePath = reader.GetString("RemoteFilePath"),
                LocalFilePath = reader.GetString("LocalFilePath"),
                FileSize = reader.GetInt64("FileSize"),
                TransferredBytes = reader.GetInt64("TransferredBytes"),
                Direction = Enum.Parse<TransferDirection>(reader.GetString("Direction")),
                Status = Enum.Parse<TransferStatus>(reader.GetString("Status")),
                CreatedAt = reader.GetDateTime("CreatedAt"),
                UpdatedAt = reader.GetDateTime("UpdatedAt")
            };
        }
    }
}
