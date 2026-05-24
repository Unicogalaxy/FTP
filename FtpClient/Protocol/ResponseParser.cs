using System.Text.RegularExpressions;
using FtpClient.Models;

namespace FtpClient.Protocol
{
    /// <summary>
    /// FTP响应解析器 - 解析FTP服务器返回的响应
    /// </summary>
    public static class ResponseParser
    {
        private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

        /// <summary>
        /// 解析单行FTP响应，提取响应码和消息文本。
        /// 格式: "NNN message\r\n" 或多行首行 "NNN-message\r\n"
        /// </summary>
        public static FtpResponse Parse(string rawResponse)
        {
            if (string.IsNullOrEmpty(rawResponse))
            {
                throw new ArgumentException("Response cannot be null or empty.", nameof(rawResponse));
            }

            // Remove trailing CRLF
            string line = rawResponse.TrimEnd('\r', '\n');

            if (line.Length < 3)
            {
                throw new FormatException($"Invalid FTP response: too short. Raw: '{rawResponse}'");
            }

            string codeStr = line.Substring(0, 3);
            if (!int.TryParse(codeStr, out int code) || code < 100 || code > 599)
            {
                throw new FormatException($"Invalid FTP response code: '{codeStr}'. Raw: '{rawResponse}'");
            }

            bool isMultiLine = false;
            string message = string.Empty;

            if (line.Length > 3)
            {
                char separator = line[3];
                if (separator == '-')
                {
                    isMultiLine = true;
                    message = line.Substring(4);
                }
                else if (separator == ' ')
                {
                    message = line.Substring(4);
                }
                else
                {
                    throw new FormatException($"Invalid FTP response separator: '{separator}'. Raw: '{rawResponse}'");
                }
            }

            return new FtpResponse
            {
                Code = code,
                Message = message,
                IsMultiLine = isMultiLine
            };
        }

        /// <summary>
        /// 从StreamReader中读取完整的FTP响应，处理多行响应。
        /// 多行响应以 "NNN-" 开头，以 "NNN " 结尾。
        /// </summary>
        public static FtpResponse ReadResponse(StreamReader reader)
        {
            if (reader == null)
            {
                throw new ArgumentNullException(nameof(reader));
            }

            string? firstLine = ReadLineWithTimeout(reader);
            if (string.IsNullOrEmpty(firstLine))
            {
                throw new IOException("No response received from server.");
            }

            FtpResponse response = Parse(firstLine);

            if (!response.IsMultiLine)
            {
                return response;
            }

            // Multi-line response: read until we find "NNN " (code followed by space)
            string endMarker = $"{response.Code} ";
            var messageLines = new List<string> { response.Message };

            while (true)
            {
                string? line = ReadLineWithTimeout(reader);
                if (line == null)
                {
                    throw new IOException("Unexpected end of stream while reading multi-line response.");
                }

                string trimmedLine = line.TrimEnd('\r', '\n');

                // Check if this is the terminating line
                if (trimmedLine.StartsWith(endMarker))
                {
                    // Add the message portion of the final line
                    string finalMessage = trimmedLine.Substring(endMarker.Length);
                    if (!string.IsNullOrEmpty(finalMessage))
                    {
                        messageLines.Add(finalMessage);
                    }
                    break;
                }

                // Intermediate line - strip leading "NNN-" if present
                if (trimmedLine.Length >= 4 &&
                    trimmedLine.Substring(0, 3) == response.Code.ToString() &&
                    trimmedLine[3] == '-')
                {
                    messageLines.Add(trimmedLine.Substring(4));
                }
                else
                {
                    messageLines.Add(trimmedLine);
                }
            }

            response.Message = string.Join("\r\n", messageLines);
            return response;
        }

        /// <summary>
        /// 解析PASV响应中的IP和端口。
        /// 格式: "227 Entering Passive Mode (h1,h2,h3,h4,p1,p2)"
        /// 端口计算: port = p1 * 256 + p2
        /// </summary>
        public static (string ip, int port) ParsePasvResponse(string response)
        {
            if (string.IsNullOrEmpty(response))
            {
                throw new ArgumentException("PASV response cannot be null or empty.", nameof(response));
            }

            // Match the (h1,h2,h3,h4,p1,p2) pattern
            var match = Regex.Match(response, @"\((\d+),(\d+),(\d+),(\d+),(\d+),(\d+)\)");
            if (!match.Success)
            {
                throw new FormatException($"Invalid PASV response format: '{response}'");
            }

            int h1 = int.Parse(match.Groups[1].Value);
            int h2 = int.Parse(match.Groups[2].Value);
            int h3 = int.Parse(match.Groups[3].Value);
            int h4 = int.Parse(match.Groups[4].Value);
            int p1 = int.Parse(match.Groups[5].Value);
            int p2 = int.Parse(match.Groups[6].Value);

            string ip = $"{h1}.{h2}.{h3}.{h4}";
            int port = p1 * 256 + p2;

            return (ip, port);
        }

        /// <summary>
        /// 解析PWD响应中的目录路径。
        /// 格式: "257 "/home/user" is current directory"
        /// 提取引号之间的路径。
        /// </summary>
        public static string ParsePwdResponse(string response)
        {
            if (string.IsNullOrEmpty(response))
            {
                throw new ArgumentException("PWD response cannot be null or empty.", nameof(response));
            }

            // Find content between double quotes
            int firstQuote = response.IndexOf('"');
            if (firstQuote < 0)
            {
                throw new FormatException($"Invalid PWD response format (no opening quote): '{response}'");
            }

            int secondQuote = response.IndexOf('"', firstQuote + 1);
            if (secondQuote < 0)
            {
                throw new FormatException($"Invalid PWD response format (no closing quote): '{response}'");
            }

            // Handle escaped quotes ("") within the path
            string path = response.Substring(firstQuote + 1, secondQuote - firstQuote - 1);
            path = path.Replace("\"\"", "\"");

            return path;
        }

        /// <summary>
        /// 从StreamReader读取一行，带30秒超时。
        /// </summary>
        private static string? ReadLineWithTimeout(StreamReader reader)
        {
            var readTask = Task.Run(() => reader.ReadLine());
            if (readTask.Wait(ReadTimeout))
            {
                return readTask.Result;
            }
            throw new TimeoutException("Timed out waiting for FTP response (30 seconds).");
        }
    }
}
