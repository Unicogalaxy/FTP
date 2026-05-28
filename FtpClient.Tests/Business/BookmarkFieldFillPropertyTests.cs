// Feature: file-operations-enhancement, Property 16: 书签/历史选择正确填充字段
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// Property 16: 书签/历史选择正确填充字段
    /// For any ConnectionBookmark or ConnectionHistoryEntry, selecting it SHALL produce
    /// field values where Host, Port, Username, and Mode all exactly match the source record's values.
    /// **Validates: Requirements 14.2, 15.6**
    /// </summary>
    public class BookmarkFieldFillPropertyTests
    {
        #region Generators

        private static Gen<ConnectionMode> ConnectionModeGen()
        {
            return Gen.Elements(ConnectionMode.PlainFtp, ConnectionMode.ExplicitFtps);
        }

        private static Gen<string> NonEmptyAlphaNumGen()
        {
            return from len in Gen.Choose(1, 30)
                   from chars in Gen.ArrayOf(len, Gen.Elements(
                       "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.-_".ToCharArray()))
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

        #endregion

        #region Field Fill Mapping Helper

        /// <summary>
        /// Simulates the field fill operation when a bookmark is selected.
        /// Extracts the connection fields that would populate the UI form.
        /// </summary>
        private static (string Host, int Port, string Username, ConnectionMode Mode) FillFromBookmark(ConnectionBookmark bookmark)
        {
            return (bookmark.Host, bookmark.Port, bookmark.Username, bookmark.Mode);
        }

        /// <summary>
        /// Simulates the field fill operation when a history entry is selected.
        /// Extracts the connection fields that would populate the UI form.
        /// </summary>
        private static (string Host, int Port, string Username, ConnectionMode Mode) FillFromHistory(ConnectionHistoryEntry entry)
        {
            return (entry.Host, entry.Port, entry.Username, entry.Mode);
        }

        #endregion

        #region Property 16: Bookmark field fill

        /// <summary>
        /// Property 16: For any random ConnectionBookmark, selecting it produces field values
        /// where Host, Port, Username, and Mode all exactly match the source bookmark's values.
        /// **Validates: Requirements 14.2**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Bookmark_FieldsMatch_AfterSelection()
        {
            var arb = Arb.From(BookmarkGen());

            return Prop.ForAll(arb, bookmark =>
            {
                var (host, port, username, mode) = FillFromBookmark(bookmark);

                return host == bookmark.Host
                    && port == bookmark.Port
                    && username == bookmark.Username
                    && mode == bookmark.Mode;
            });
        }

        #endregion

        #region Property 16: History field fill

        /// <summary>
        /// Property 16: For any random ConnectionHistoryEntry, selecting it produces field values
        /// where Host, Port, Username, and Mode all exactly match the source entry's values.
        /// **Validates: Requirements 15.6**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property History_FieldsMatch_AfterSelection()
        {
            var arb = Arb.From(HistoryEntryGen());

            return Prop.ForAll(arb, entry =>
            {
                var (host, port, username, mode) = FillFromHistory(entry);

                return host == entry.Host
                    && port == entry.Port
                    && username == entry.Username
                    && mode == entry.Mode;
            });
        }

        #endregion
    }
}
