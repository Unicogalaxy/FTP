using FtpClient.Models;

namespace FtpClient.Business
{
    /// <summary>
    /// MLSD 目录列表解析器 - 解析 RFC 3659 MLSD 命令返回的机器可读目录列表
    /// </summary>
    public static class MlsdParser
    {
        /// <summary>
        /// 解析 MLSD 响应数据为 FtpFileInfo 列表
        /// </summary>
        public static List<FtpFileInfo> Parse(string mlsdData)
        {
            var result = new List<FtpFileInfo>();

            if (string.IsNullOrWhiteSpace(mlsdData))
                return result;

            var lines = mlsdData.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed))
                    continue;

                var fileInfo = ParseLine(trimmed);
                if (fileInfo != null)
                {
                    result.Add(fileInfo);
                }
            }

            return result;
        }

        /// <summary>
        /// 解析单行 MLSD 条目
        /// 格式: fact1=value1;fact2=value2; filename
        /// 按最后一个空格分割 facts 和 name
        /// </summary>
        internal static FtpFileInfo? ParseLine(string line)
        {
            // 找到分隔 facts 和文件名的空格
            // MLSD 格式: "fact1=value1;fact2=value2; name" 或 "fact1=value1;fact2=value2;fact3=value3; name"
            // facts 部分以分号结尾，后跟一个空格，然后是文件名
            // 按照 RFC 3659，facts 和 name 之间用 " "（空格）分隔
            // 我们找第一个 "; " 或 " " 分隔符来定位文件名
            int spaceIndex = line.IndexOf(' ');
            if (spaceIndex < 0)
            {
                // 无空格分隔符，跳过该行
                return null;
            }

            string factsPart = line.Substring(0, spaceIndex);
            string name = line.Substring(spaceIndex + 1);

            // 过滤掉 "." 和 ".." 条目
            if (name == "." || name == "..")
                return null;

            // 解析 facts：分号分隔的 key=value 对
            var facts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var factTokens = factsPart.Split(';', StringSplitOptions.RemoveEmptyEntries);

            foreach (var token in factTokens)
            {
                int eqIndex = token.IndexOf('=');
                if (eqIndex > 0)
                {
                    string key = token.Substring(0, eqIndex).Trim();
                    string value = token.Substring(eqIndex + 1).Trim();
                    facts[key] = value;
                }
            }

            // 提取 type fact
            bool isDirectory = false;
            if (facts.TryGetValue("type", out string? typeValue))
            {
                var typeLower = typeValue.ToLowerInvariant();
                isDirectory = typeLower == "dir" || typeLower == "cdir" || typeLower == "pdir";
            }

            // 提取 size fact
            long size = 0;
            if (facts.TryGetValue("size", out string? sizeValue))
            {
                long.TryParse(sizeValue, out size);
            }

            // 提取 modify fact
            DateTime lastModified = DateTime.MinValue;
            if (facts.TryGetValue("modify", out string? modifyValue))
            {
                lastModified = ParseModifyTimestamp(modifyValue);
            }

            // 提取 perm fact
            string permissions = "";
            if (facts.TryGetValue("perm", out string? permValue))
            {
                permissions = permValue;
            }

            return new FtpFileInfo
            {
                Name = name,
                Size = size,
                LastModified = lastModified,
                IsDirectory = isDirectory,
                Permissions = permissions
            };
        }

        /// <summary>
        /// 解析 MLSD modify 时间戳 (YYYYMMDDHHMMSS) 为 DateTime (UTC)
        /// </summary>
        internal static DateTime ParseModifyTimestamp(string timestamp)
        {
            if (string.IsNullOrEmpty(timestamp) || timestamp.Length < 14)
                return DateTime.MinValue;

            try
            {
                // 格式: YYYYMMDDHHMMSS
                int year = int.Parse(timestamp.Substring(0, 4));
                int month = int.Parse(timestamp.Substring(4, 2));
                int day = int.Parse(timestamp.Substring(6, 2));
                int hour = int.Parse(timestamp.Substring(8, 2));
                int minute = int.Parse(timestamp.Substring(10, 2));
                int second = int.Parse(timestamp.Substring(12, 2));

                return new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc);
            }
            catch
            {
                return DateTime.MinValue;
            }
        }
    }
}
