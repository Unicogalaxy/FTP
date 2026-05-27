using System.Text.Json;
using System.Text.Json.Serialization;
using FtpClient.Models;

namespace FtpClient.Business
{
    /// <summary>
    /// 连接书签管理器 - 管理书签和历史记录的 CRUD 及 JSON 持久化
    /// </summary>
    public class ConnectionBookmarkManager
    {
        private const int MaxBookmarks = 50;
        private const int MaxHistory = 10;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly string _configFilePath;
        private ConnectionConfig _config;

        public ConnectionBookmarkManager(string configFilePath)
        {
            _configFilePath = configFilePath ?? throw new ArgumentNullException(nameof(configFilePath));
            _config = new ConnectionConfig();
            LoadConfig();
        }

        // --- 书签操作 ---

        /// <summary>
        /// 获取所有书签
        /// </summary>
        public IReadOnlyList<ConnectionBookmark> GetBookmarks()
        {
            return _config.Bookmarks.AsReadOnly();
        }

        /// <summary>
        /// 保存书签。如果名称已存在且 overwrite 为 false，则返回 false。
        /// 如果书签数量已达上限 50 且为新增操作，返回 false。
        /// </summary>
        public bool SaveBookmark(ConnectionBookmark bookmark, bool overwrite = false)
        {
            if (bookmark == null)
                throw new ArgumentNullException(nameof(bookmark));

            var existingIndex = _config.Bookmarks.FindIndex(
                b => string.Equals(b.Name, bookmark.Name, StringComparison.OrdinalIgnoreCase));

            if (existingIndex >= 0)
            {
                if (!overwrite)
                    return false;

                _config.Bookmarks[existingIndex] = bookmark;
            }
            else
            {
                if (_config.Bookmarks.Count >= MaxBookmarks)
                    return false;

                _config.Bookmarks.Add(bookmark);
            }

            return SaveConfig();
        }

        /// <summary>
        /// 删除指定名称的书签
        /// </summary>
        public bool DeleteBookmark(string name)
        {
            var index = _config.Bookmarks.FindIndex(
                b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));

            if (index < 0)
                return false;

            _config.Bookmarks.RemoveAt(index);
            return SaveConfig();
        }

        /// <summary>
        /// 按名称获取书签
        /// </summary>
        public ConnectionBookmark? GetBookmarkByName(string name)
        {
            return _config.Bookmarks.FirstOrDefault(
                b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 检查指定名称的书签是否存在
        /// </summary>
        public bool BookmarkExists(string name)
        {
            return _config.Bookmarks.Any(
                b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        // --- 历史记录操作 ---

        /// <summary>
        /// 获取历史记录（按 ConnectedAt 降序排列）
        /// </summary>
        public IReadOnlyList<ConnectionHistoryEntry> GetHistory()
        {
            return _config.History
                .OrderByDescending(h => h.ConnectedAt)
                .ToList()
                .AsReadOnly();
        }

        /// <summary>
        /// 记录一次连接。按 (Host, Port, Username) 去重，已存在则更新时间戳，否则新增。
        /// 超过 10 条时移除最早的记录。
        /// </summary>
        public void RecordConnection(string host, int port, string username, ConnectionMode mode)
        {
            var existing = _config.History.FirstOrDefault(h =>
                string.Equals(h.Host, host, StringComparison.OrdinalIgnoreCase) &&
                h.Port == port &&
                string.Equals(h.Username, username, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                existing.ConnectedAt = DateTime.Now;
                existing.Mode = mode;
            }
            else
            {
                _config.History.Add(new ConnectionHistoryEntry
                {
                    Host = host,
                    Port = port,
                    Username = username,
                    Mode = mode,
                    ConnectedAt = DateTime.Now
                });
            }

            // 按时间降序排列后，保留前 MaxHistory 条
            _config.History = _config.History
                .OrderByDescending(h => h.ConnectedAt)
                .Take(MaxHistory)
                .ToList();

            SaveConfig();
        }

        // --- 持久化 ---

        /// <summary>
        /// 从 JSON 文件加载配置。读取失败时使用空列表。
        /// </summary>
        private void LoadConfig()
        {
            try
            {
                if (!File.Exists(_configFilePath))
                {
                    _config = new ConnectionConfig();
                    return;
                }

                var json = File.ReadAllText(_configFilePath);
                var config = JsonSerializer.Deserialize<ConnectionConfig>(json, JsonOptions);
                _config = config ?? new ConnectionConfig();
            }
            catch
            {
                // 配置文件读取失败时使用空列表
                _config = new ConnectionConfig();
            }
        }

        /// <summary>
        /// 将配置序列化为 JSON 并写入文件。写入失败返回 false。
        /// </summary>
        private bool SaveConfig()
        {
            try
            {
                var directory = Path.GetDirectoryName(_configFilePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var json = JsonSerializer.Serialize(_config, JsonOptions);
                File.WriteAllText(_configFilePath, json);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
