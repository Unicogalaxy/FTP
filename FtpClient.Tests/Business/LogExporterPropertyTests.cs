// Feature: protocol-and-ux-enhancements, Property 11: Log entry formatting
using System.Text;
using System.Text.RegularExpressions;
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Business;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// LogExporter 属性测试
    /// 验证日志格式化的正确性属性
    /// </summary>
    public class LogExporterPropertyTests
    {
        #region Generators

        /// <summary>
        /// 生成非 null 的任意字符串作为日志消息
        /// </summary>
        private static Gen<string> NonNullMessageGen()
        {
            return Arb.Default.NonNull<string>().Generator.Select(s => s.Get);
        }

        /// <summary>
        /// 生成任意有效 DateTime
        /// </summary>
        private static Gen<DateTime> ArbitraryDateTimeGen()
        {
            return from year in Gen.Choose(1, 9999)
                   from month in Gen.Choose(1, 12)
                   from day in Gen.Choose(1, 28) // 避免无效日期
                   from hour in Gen.Choose(0, 23)
                   from minute in Gen.Choose(0, 59)
                   from second in Gen.Choose(0, 59)
                   select new DateTime(year, month, day, hour, minute, second);
        }

        #endregion

        #region Property 11: Log entry formatting

        /// <summary>
        /// Property 11a: FormatEntry output matches the pattern [yyyy-MM-dd HH:mm:ss] {message}.
        /// For any valid DateTime timestamp and any non-null message string,
        /// LogExporter.FormatEntry SHALL produce a string matching the expected pattern.
        /// **Validates: Requirements 6.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property FormatEntry_MatchesExpectedPattern()
        {
            var gen = from timestamp in ArbitraryDateTimeGen()
                      from message in NonNullMessageGen()
                      select new LogEntry { Timestamp = timestamp, Message = message };

            return Prop.ForAll(Arb.From(gen), entry =>
            {
                var result = LogExporter.FormatEntry(entry);

                // 验证输出以 [yyyy-MM-dd HH:mm:ss] 开头（19字符时间戳 + 方括号 + 空格）
                var expectedPrefix = $"[{entry.Timestamp:yyyy-MM-dd HH:mm:ss}] ";
                var expectedFull = $"[{entry.Timestamp:yyyy-MM-dd HH:mm:ss}] {entry.Message}";

                return (result == expectedFull).Label(
                    $"Expected: \"{expectedFull}\", Got: \"{result}\"");
            });
        }

        /// <summary>
        /// Property 11b: FormatEntry output starts with a valid timestamp bracket pattern.
        /// For any LogEntry, the output SHALL start with a bracket-enclosed timestamp
        /// matching the regex pattern \[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\]
        /// **Validates: Requirements 6.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property FormatEntry_StartsWithValidTimestampPattern()
        {
            var gen = from timestamp in ArbitraryDateTimeGen()
                      from message in NonNullMessageGen()
                      select new LogEntry { Timestamp = timestamp, Message = message };

            var pattern = new Regex(@"^\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\] ");

            return Prop.ForAll(Arb.From(gen), entry =>
            {
                var result = LogExporter.FormatEntry(entry);
                return pattern.IsMatch(result).Label(
                    $"Output \"{result}\" does not match timestamp pattern [yyyy-MM-dd HH:mm:ss] ");
            });
        }

        /// <summary>
        /// Property 11c: FormatEntry output is valid UTF-8.
        /// For any LogEntry, the formatted string SHALL be encodable as valid UTF-8
        /// and decodable back to the same string (round-trip).
        /// **Validates: Requirements 6.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property FormatEntry_IsValidUtf8()
        {
            var gen = from timestamp in ArbitraryDateTimeGen()
                      from message in NonNullMessageGen()
                      select new LogEntry { Timestamp = timestamp, Message = message };

            return Prop.ForAll(Arb.From(gen), entry =>
            {
                var result = LogExporter.FormatEntry(entry);

                // 编码为 UTF-8 字节再解码回来应与原字符串相同
                var utf8Bytes = Encoding.UTF8.GetBytes(result);
                var decoded = Encoding.UTF8.GetString(utf8Bytes);

                return (decoded == result).Label(
                    $"UTF-8 round-trip failed for: \"{result}\"");
            });
        }

        /// <summary>
        /// Property 11d: FormatEntry preserves message content after the timestamp prefix.
        /// For any LogEntry, the substring after "[yyyy-MM-dd HH:mm:ss] " SHALL equal the original message.
        /// **Validates: Requirements 6.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property FormatEntry_PreservesMessageContent()
        {
            var gen = from timestamp in ArbitraryDateTimeGen()
                      from message in NonNullMessageGen()
                      select new LogEntry { Timestamp = timestamp, Message = message };

            return Prop.ForAll(Arb.From(gen), entry =>
            {
                var result = LogExporter.FormatEntry(entry);

                // 时间戳前缀为 "[yyyy-MM-dd HH:mm:ss] " = 22 字符
                var prefixLength = "[yyyy-MM-dd HH:mm:ss] ".Length;
                var messagePart = result.Substring(prefixLength);

                return (messagePart == entry.Message).Label(
                    $"Expected message: \"{entry.Message}\", Got: \"{messagePart}\"");
            });
        }

        #endregion
    }
}
