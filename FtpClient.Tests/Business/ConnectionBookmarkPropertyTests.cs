// Feature: file-operations-enhancement, Property 12, 13, 14, 15
using FsCheck;
using FsCheck.Xunit;
using System.Text.Json;
using System.Text.Json.Serialization;
using FtpClient.Business;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// ConnectionBookmarkManager 属性测试
    /// 验证连接配置序列化往返、书签不存储密码、书签容量上限、历史去重/容量/排序
    /// </summary>
    public class ConnectionBookmarkPropertyTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        #region Generators

        private static Gen<ConnectionMode> ConnectionModeGen()
        {
            return Gen.Elements(ConnectionMode.PlainFtp, ConnectionMode.ExplicitFtps);
        }

        private static Gen<string> NonEmptyAlphaNumGen()
        {
            return from len in Gen.Choose(1, 20)
                   from chars in Gen.ArrayOf(len, Gen.Elements(
                       "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".ToCharArray()))
                   select new string(chars);
        }

        private static Gen<ConnectionBookmark> BookmarkGen()
        {
            return from name in NonEmptyAlphaNumGen()
                   from host in NonEmptyAlphaNumGen()
                   from port in Gen.Choose(1, 65535)
                   from username in NonEmptyAlphaNumGen()
                   from mode in ConnectionModeGen()
                   select new ConnectionBookmark
                   {
                       Name = name,
                       Host = host,
                       Port = port,
                       Username = username,
                       Mode = mode
                   };
        }

        private static Gen<ConnectionHistoryEntry> HistoryEntryGen()
        {
            return from host in NonEmptyAlphaNumGen()
                   from port in Gen.Choose(1, 65535)
                   from username in NonEmptyAlphaNumGen()
                   from mode in ConnectionModeGen()
                   from year in Gen.Choose(2020, 2025)
                   from month in Gen.Choose(1, 12)
                   from day in Gen.Choose(1, 28)
                   from hour in Gen.Choose(0, 23)
                   from minute in Gen.Choose(0, 59)
                   select new ConnectionHistoryEntry
                   {
                       Host = host,
                       Port = port,
                       Username = username,
                       Mode = mode,
                       ConnectedAt = new DateTime(year, month, day, hour, minute, 0)
                   };
        }

        private static Gen<ConnectionConfig> ConnectionConfigGen()
        {
            return from bookmarkCount in Gen.Choose(0, 10)
                   from bookmarks in Gen.ListOf(bookmarkCount, BookmarkGen())
                   from historyCount in Gen.Choose(0, 5)
                   from history in Gen.ListOf(historyCount, HistoryEntryGen())
                   select new ConnectionConfig
                   {
                       Bookmarks = bookmarks.ToList(),
                       History = history.ToList()
                   };
        }

        #endregion

        #region Property 12: 连接配置序列化往返

        /// <summary>
        /// Property 12: 连接配置序列化往返
        /// For any valid ConnectionConfig (containing bookmarks and history with non-null fields),
        /// serializing to JSON and deserializing produces structurally equivalent object.
        /// **Validates: Requirements 13.2, 15.4**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Config_SerializationRoundtrip()
        {
            var arb = Arb.From(ConnectionConfigGen());

            return Prop.ForAll(arb, config =>
            {
                var json = JsonSerializer.Serialize(config, JsonOptions);
                var deserialized = JsonSerializer.Deserialize<ConnectionConfig>(json, JsonOptions);

                if (deserialized == null)
                    return false;

                if (deserialized.Bookmarks.Count != config.Bookmarks.Count)
                    return false;

                if (deserialized.History.Count != config.History.Count)
                    return false;

                for (int i = 0; i < config.Bookmarks.Count; i++)
                {
                    var original = config.Bookmarks[i];
                    var restored = deserialized.Bookmarks[i];
                    if (original.Name != restored.Name ||
                        original.Host != restored.Host ||
                        original.Port != restored.Port ||
                        original.Username != restored.Username ||
                        original.Mode != restored.Mode)
                        return false;
                }

                for (int i = 0; i < config.History.Count; i++)
                {
                    var original = config.History[i];
                    var restored = deserialized.History[i];
                    if (original.Host != restored.Host ||
                        original.Port != restored.Port ||
                        original.Username != restored.Username ||
                        original.Mode != restored.Mode ||
                        original.ConnectedAt != restored.ConnectedAt)
                        return false;
                }

                return true;
            });
        }

        #endregion

        #region Property 13: 书签不存储密码

        /// <summary>
        /// Property 13: 书签不存储密码
        /// For any ConnectionBookmark serialized to JSON, the JSON string does NOT contain "Password" property.
        /// **Validates: Requirements 13.3**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Bookmark_DoesNotStorePassword()
        {
            var arb = Arb.From(BookmarkGen());

            return Prop.ForAll(arb, bookmark =>
            {
                var json = JsonSerializer.Serialize(bookmark, JsonOptions);
                return !json.Contains("\"Password\"", StringComparison.OrdinalIgnoreCase)
                    && !json.Contains("\"password\"", StringComparison.OrdinalIgnoreCase);
            });
        }

        #endregion

        #region Property 14: 书签容量上限

        /// <summary>
        /// Property 14: 书签容量上限
        /// For any sequence of 50+ bookmark save operations, the stored bookmark count never exceeds 50.
        /// **Validates: Requirements 13.4**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Bookmarks_NeverExceedCapacity()
        {
            var arb = Arb.From(Gen.ListOf(65, BookmarkGen()));

            return Prop.ForAll(arb, bookmarks =>
            {
                var tempFile = Path.Combine(Path.GetTempPath(), $"bookmark_cap_test_{Guid.NewGuid()}.json");
                try
                {
                    var manager = new ConnectionBookmarkManager(tempFile);

                    foreach (var bookmark in bookmarks)
                    {
                        manager.SaveBookmark(bookmark, overwrite: false);
                    }

                    var stored = manager.GetBookmarks();
                    return stored.Count <= 50;
                }
                finally
                {
                    if (File.Exists(tempFile))
                        File.Delete(tempFile);
                }
            });
        }

        #endregion

        #region Property 15: 连接历史去重、容量与排序

        /// <summary>
        /// Property 15: 连接历史去重、容量与排序
        /// For any sequence of RecordConnection calls:
        /// (a) History has at most 10 entries
        /// (b) No duplicates by (Host, Port, Username) tuple
        /// (c) Sorted by ConnectedAt descending (most recent first)
        /// **Validates: Requirements 15.1, 15.2, 15.3, 15.5**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property History_Dedup_Capacity_Sorting()
        {
            var connectionGen = from host in NonEmptyAlphaNumGen()
                                from port in Gen.Choose(1, 65535)
                                from username in NonEmptyAlphaNumGen()
                                from mode in ConnectionModeGen()
                                select (host, port, username, mode);

            var arb = Arb.From(Gen.ListOf(20, connectionGen));

            return Prop.ForAll(arb, connections =>
            {
                var tempFile = Path.Combine(Path.GetTempPath(), $"history_test_{Guid.NewGuid()}.json");
                try
                {
                    var manager = new ConnectionBookmarkManager(tempFile);

                    foreach (var (host, port, username, mode) in connections)
                    {
                        manager.RecordConnection(host, port, username, mode);
                    }

                    var history = manager.GetHistory();

                    // (a) At most 10 entries
                    if (history.Count > 10)
                        return false;

                    // (b) No duplicates by (Host, Port, Username)
                    var keys = history.Select(h => (h.Host.ToLowerInvariant(), h.Port, h.Username.ToLowerInvariant())).ToList();
                    if (keys.Distinct().Count() != keys.Count)
                        return false;

                    // (c) Sorted by ConnectedAt descending
                    for (int i = 1; i < history.Count; i++)
                    {
                        if (history[i].ConnectedAt > history[i - 1].ConnectedAt)
                            return false;
                    }

                    return true;
                }
                finally
                {
                    if (File.Exists(tempFile))
                        File.Delete(tempFile);
                }
            });
        }

        #endregion
    }
}
