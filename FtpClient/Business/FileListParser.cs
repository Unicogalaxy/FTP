using FtpClient.Models;

namespace FtpClient.Business
{
    /// <summary>
    /// 目录列表解析器 - 解析FTP LIST命令返回的目录列表
    /// </summary>
    public static class FileListParser
    {
        /// <summary>
        /// 自动检测格式并解析LIST命令返回的目录列表
        /// </summary>
        public static List<FtpFileInfo> Parse(string rawList)
        {
            if (string.IsNullOrWhiteSpace(rawList))
                return new List<FtpFileInfo>();

            // Find the first non-empty, non-"total" line to detect format
            var lines = rawList.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed))
                    continue;
                if (trimmed.StartsWith("total ", StringComparison.OrdinalIgnoreCase))
                    continue;

                char firstChar = trimmed[0];
                // Unix format starts with 'd', '-', or 'l' (directory, file, or link)
                if (firstChar == 'd' || firstChar == '-' || firstChar == 'l')
                {
                    return ParseUnixList(rawList);
                }
                // Windows format starts with a digit (date like 01-15-24)
                if (char.IsDigit(firstChar))
                {
                    return ParseWindowsList(rawList);
                }

                break;
            }

            return new List<FtpFileInfo>();
        }

        /// <summary>
        /// 解析Unix格式的LIST目录列表
        /// </summary>
        public static List<FtpFileInfo> ParseUnixList(string rawList)
        {
            var result = new List<FtpFileInfo>();

            if (string.IsNullOrWhiteSpace(rawList))
                return result;

            var lines = rawList.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed))
                    continue;

                // Skip "total NNN" line
                if (trimmed.StartsWith("total ", StringComparison.OrdinalIgnoreCase))
                    continue;

                var fileInfo = ParseUnixLine(trimmed);
                if (fileInfo != null && fileInfo.Name != "." && fileInfo.Name != "..")
                {
                    result.Add(fileInfo);
                }
            }

            return result;
        }

        /// <summary>
        /// 解析Windows格式的LIST目录列表
        /// </summary>
        public static List<FtpFileInfo> ParseWindowsList(string rawList)
        {
            var result = new List<FtpFileInfo>();

            if (string.IsNullOrWhiteSpace(rawList))
                return result;

            var lines = rawList.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed))
                    continue;

                var fileInfo = ParseWindowsLine(trimmed);
                if (fileInfo != null && fileInfo.Name != "." && fileInfo.Name != "..")
                {
                    result.Add(fileInfo);
                }
            }

            return result;
        }

        /// <summary>
        /// 解析单行Unix格式目录条目
        /// 格式: drwxr-xr-x   2 user group     4096 Jan 15 10:30 documents
        /// </summary>
        private static FtpFileInfo? ParseUnixLine(string line)
        {
            // Unix LIST format has at least 9 fields:
            // permissions links owner group size month day time/year name
            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length < 9)
                return null;

            var permissions = parts[0];
            bool isDirectory = permissions.Length > 0 && permissions[0] == 'd';

            // Size is at index 4
            if (!long.TryParse(parts[4], out long size))
                size = 0;

            // Date components: month(5) day(6) time-or-year(7)
            string month = parts[5];
            string day = parts[6];
            string timeOrYear = parts[7];
            DateTime lastModified = ParseUnixDate(month, day, timeOrYear);

            // Name is everything from index 8 onwards (may contain spaces)
            string name = string.Join(" ", parts.Skip(8));

            // For symbolic links, strip the " -> target" part
            if (permissions.Length > 0 && permissions[0] == 'l')
            {
                int arrowIndex = name.IndexOf(" -> ");
                if (arrowIndex >= 0)
                {
                    name = name.Substring(0, arrowIndex);
                }
            }

            return new FtpFileInfo
            {
                Name = name,
                Size = isDirectory ? 0 : size,
                LastModified = lastModified,
                IsDirectory = isDirectory,
                Permissions = permissions
            };
        }

        /// <summary>
        /// 解析Unix日期格式 (如 "Jan 15 10:30" 或 "Jan 15 2023")
        /// </summary>
        private static DateTime ParseUnixDate(string month, string day, string timeOrYear)
        {
            try
            {
                int dayNum = int.Parse(day);
                int monthNum = GetMonthNumber(month);

                if (timeOrYear.Contains(':'))
                {
                    // Format: HH:mm - assume current year or previous year
                    var timeParts = timeOrYear.Split(':');
                    int hour = int.Parse(timeParts[0]);
                    int minute = int.Parse(timeParts[1]);
                    int year = DateTime.Now.Year;

                    var date = new DateTime(year, monthNum, dayNum, hour, minute, 0);
                    // If the date is in the future, it's from last year
                    if (date > DateTime.Now)
                    {
                        date = date.AddYears(-1);
                    }
                    return date;
                }
                else
                {
                    // Format: year
                    int year = int.Parse(timeOrYear);
                    return new DateTime(year, monthNum, dayNum);
                }
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        /// <summary>
        /// 将月份缩写转换为月份数字
        /// </summary>
        private static int GetMonthNumber(string month)
        {
            return month.ToLower() switch
            {
                "jan" => 1,
                "feb" => 2,
                "mar" => 3,
                "apr" => 4,
                "may" => 5,
                "jun" => 6,
                "jul" => 7,
                "aug" => 8,
                "sep" => 9,
                "oct" => 10,
                "nov" => 11,
                "dec" => 12,
                _ => 1
            };
        }

        /// <summary>
        /// 解析单行Windows格式目录条目
        /// 格式: 01-15-24  10:30AM       <DIR>          documents
        ///        12-20-23  02:15PM              123456 readme.txt
        /// </summary>
        private static FtpFileInfo? ParseWindowsLine(string line)
        {
            // Windows LIST format: date time <DIR>/size name
            // Example: 01-15-24  10:30AM       <DIR>          documents
            //          12-20-23  02:15PM              123456 readme.txt

            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length < 4)
                return null;

            // Parse date (MM-DD-YY)
            string dateStr = parts[0];
            // Parse time (HH:MMAM/PM)
            string timeStr = parts[1];
            DateTime lastModified = ParseWindowsDate(dateStr, timeStr);

            // Determine if directory or file
            bool isDirectory = false;
            long size = 0;
            int nameStartIndex;

            if (parts[2].Equals("<DIR>", StringComparison.OrdinalIgnoreCase))
            {
                isDirectory = true;
                nameStartIndex = 3;
            }
            else
            {
                if (!long.TryParse(parts[2], out size))
                    size = 0;
                nameStartIndex = 3;
            }

            // Name is everything from nameStartIndex onwards
            if (nameStartIndex >= parts.Length)
                return null;

            string name = string.Join(" ", parts.Skip(nameStartIndex));

            return new FtpFileInfo
            {
                Name = name,
                Size = size,
                LastModified = lastModified,
                IsDirectory = isDirectory,
                Permissions = isDirectory ? "d---------" : "----------"
            };
        }

        /// <summary>
        /// 解析Windows日期时间格式 (如 "01-15-24 10:30AM")
        /// </summary>
        private static DateTime ParseWindowsDate(string dateStr, string timeStr)
        {
            try
            {
                // Date format: MM-DD-YY
                var dateParts = dateStr.Split('-');
                if (dateParts.Length != 3)
                    return DateTime.MinValue;

                int month = int.Parse(dateParts[0]);
                int day = int.Parse(dateParts[1]);
                int year = int.Parse(dateParts[2]);

                // Handle 2-digit year
                if (year < 100)
                {
                    year += year >= 70 ? 1900 : 2000;
                }

                // Time format: HH:MMAM or HH:MMPM
                string timePart = timeStr.ToUpper();
                bool isPM = timePart.EndsWith("PM");
                bool isAM = timePart.EndsWith("AM");

                string timeNumeric = timePart;
                if (isPM || isAM)
                {
                    timeNumeric = timePart.Substring(0, timePart.Length - 2);
                }

                var timeParts = timeNumeric.Split(':');
                int hour = int.Parse(timeParts[0]);
                int minute = int.Parse(timeParts[1]);

                // Convert 12-hour to 24-hour format
                if (isPM && hour != 12)
                    hour += 12;
                else if (isAM && hour == 12)
                    hour = 0;

                return new DateTime(year, month, day, hour, minute, 0);
            }
            catch
            {
                return DateTime.MinValue;
            }
        }
    }
}
