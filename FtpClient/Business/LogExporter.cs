using System.Text;

namespace FtpClient.Business
{
    /// <summary>
    /// 日志条目数据传输对象
    /// </summary>
    public class LogEntry
    {
        public DateTime Timestamp { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    /// <summary>
    /// 日志导出器 - 将 FTP 交互日志导出为带时间戳的文本文件
    /// </summary>
    public static class LogExporter
    {
        /// <summary>
        /// 格式化单条日志为导出字符串
        /// 格式: [yyyy-MM-dd HH:mm:ss] {message}
        /// </summary>
        public static string FormatEntry(LogEntry entry)
        {
            return $"[{entry.Timestamp:yyyy-MM-dd HH:mm:ss}] {entry.Message}";
        }

        /// <summary>
        /// 将日志条目列表导出为 UTF-8 编码的文本文件
        /// 每行格式: [yyyy-MM-dd HH:mm:ss] message
        /// </summary>
        public static void Export(string filePath, IReadOnlyList<LogEntry> entries)
        {
            using var writer = new StreamWriter(filePath, false, new UTF8Encoding(false));
            foreach (var entry in entries)
            {
                writer.WriteLine(FormatEntry(entry));
            }
        }
    }
}
