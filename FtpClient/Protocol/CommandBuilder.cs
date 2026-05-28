using System.Text;

namespace FtpClient.Protocol
{
    /// <summary>
    /// FTP命令构造器 - 构造符合RFC 959规范的FTP命令字符串
    /// 所有命令以CRLF(\r\n)结尾，总长度不超过512字节
    /// </summary>
    public static class CommandBuilder
    {
        private const string Crlf = "\r\n";
        private const int MaxCommandLength = 512;

        /// <summary>
        /// 构造USER命令 - 发送用户名
        /// </summary>
        public static string User(string username)
        {
            return BuildCommand("USER", username);
        }

        /// <summary>
        /// 构造PASS命令 - 发送密码
        /// </summary>
        public static string Pass(string password)
        {
            return BuildCommand("PASS", password);
        }

        /// <summary>
        /// 构造QUIT命令 - 断开连接
        /// </summary>
        public static string Quit()
        {
            return BuildCommand("QUIT");
        }

        /// <summary>
        /// 构造CWD命令 - 切换工作目录
        /// </summary>
        public static string Cwd(string directory)
        {
            return BuildCommand("CWD", directory);
        }

        /// <summary>
        /// 构造PWD命令 - 获取当前工作目录
        /// </summary>
        public static string Pwd()
        {
            return BuildCommand("PWD");
        }

        /// <summary>
        /// 构造LIST命令 - 获取目录列表
        /// </summary>
        /// <param name="path">可选的目录路径，null时列出当前目录</param>
        public static string List(string? path = null)
        {
            return string.IsNullOrEmpty(path)
                ? BuildCommand("LIST")
                : BuildCommand("LIST", path);
        }

        /// <summary>
        /// 构造RETR命令 - 下载文件
        /// </summary>
        public static string Retr(string filename)
        {
            return BuildCommand("RETR", filename);
        }

        /// <summary>
        /// 构造STOR命令 - 上传文件
        /// </summary>
        public static string Stor(string filename)
        {
            return BuildCommand("STOR", filename);
        }

        /// <summary>
        /// 构造REST命令 - 设置传输偏移量（用于断点续传）
        /// </summary>
        public static string Rest(long offset)
        {
            return BuildCommand("REST", offset.ToString());
        }

        /// <summary>
        /// 构造TYPE命令 - 设置传输模式
        /// </summary>
        /// <param name="mode">传输模式，如"I"表示二进制，"A"表示ASCII</param>
        public static string Type(string mode)
        {
            return BuildCommand("TYPE", mode);
        }

        /// <summary>
        /// 构造PASV命令 - 进入被动模式
        /// </summary>
        public static string Pasv()
        {
            return BuildCommand("PASV");
        }

        /// <summary>
        /// 构造PORT命令 - 进入主动模式
        /// </summary>
        /// <param name="hostPort">格式为 h1,h2,h3,h4,p1,p2</param>
        public static string Port(string hostPort)
        {
            return BuildCommand("PORT", hostPort);
        }

        /// <summary>
        /// 构造SIZE命令 - 获取文件大小
        /// </summary>
        public static string Size(string filename)
        {
            return BuildCommand("SIZE", filename);
        }

        /// <summary>
        /// 构造SYST命令 - 获取服务器系统类型
        /// </summary>
        public static string Syst()
        {
            return BuildCommand("SYST");
        }

        /// <summary>
        /// 构造ABOR命令 - 中止当前传输
        /// </summary>
        public static string Abor()
        {
            return BuildCommand("ABOR");
        }

        /// <summary>
        /// 构造APPE命令 - 追加上传（断点续传备选方案）
        /// </summary>
        public static string Appe(string filename)
        {
            return BuildCommand("APPE", filename);
        }

        /// <summary>
        /// 构造AUTH TLS命令 - 请求升级为TLS连接
        /// </summary>
        public static string AuthTls()
        {
            return BuildCommand("AUTH TLS");
        }

        /// <summary>
        /// 构造PBSZ命令 - 设置保护缓冲区大小
        /// </summary>
        /// <param name="size">缓冲区大小（TLS模式下通常为0）</param>
        public static string Pbsz(int size)
        {
            return BuildCommand("PBSZ", size.ToString());
        }

        /// <summary>
        /// 构造PROT P命令 - 设置数据通道保护级别为Private（加密）
        /// </summary>
        public static string ProtP()
        {
            return BuildCommand("PROT P");
        }

        /// <summary>
        /// 构造PROT C命令 - 设置数据通道保护级别为Clear（明文）
        /// </summary>
        public static string ProtC()
        {
            return BuildCommand("PROT C");
        }

        /// <summary>
        /// 构造DELE命令 - 删除远程文件
        /// </summary>
        /// <exception cref="ArgumentException">filename 为 null 或空白时抛出</exception>
        public static string Dele(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename))
                throw new ArgumentException("文件名不能为空", nameof(filename));
            return BuildCommand("DELE", filename);
        }

        /// <summary>
        /// 构造RMD命令 - 删除远程目录
        /// </summary>
        /// <exception cref="ArgumentException">directory 为 null 或空白时抛出</exception>
        public static string Rmd(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("目录名不能为空", nameof(directory));
            return BuildCommand("RMD", directory);
        }

        /// <summary>
        /// 构造MKD命令 - 创建远程目录
        /// </summary>
        /// <exception cref="ArgumentException">directory 为 null 或空白时抛出</exception>
        public static string Mkd(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("目录名不能为空", nameof(directory));
            return BuildCommand("MKD", directory);
        }

        /// <summary>
        /// 构造RNFR命令 - 重命名源路径
        /// </summary>
        /// <exception cref="ArgumentException">fromPath 为 null 或空白时抛出</exception>
        public static string Rnfr(string fromPath)
        {
            if (string.IsNullOrWhiteSpace(fromPath))
                throw new ArgumentException("源路径不能为空", nameof(fromPath));
            return BuildCommand("RNFR", fromPath);
        }

        /// <summary>
        /// 构造RNTO命令 - 重命名目标路径
        /// </summary>
        /// <exception cref="ArgumentException">toPath 为 null 或空白时抛出</exception>
        public static string Rnto(string toPath)
        {
            if (string.IsNullOrWhiteSpace(toPath))
                throw new ArgumentException("目标路径不能为空", nameof(toPath));
            return BuildCommand("RNTO", toPath);
        }

        /// <summary>
        /// 构造NOOP命令 - 空操作，用于Keep-Alive
        /// </summary>
        public static string Noop()
        {
            return BuildCommand("NOOP");
        }

        /// <summary>
        /// 构造OPTS UTF8 ON命令 - 请求服务器启用UTF-8编码
        /// </summary>
        public static string OptsUtf8On()
        {
            return BuildCommand("OPTS UTF8 ON");
        }

        /// <summary>
        /// 构造MLSD命令 - 获取机器可读目录列表（RFC 3659）
        /// </summary>
        /// <param name="path">可选的目录路径，null时列出当前目录</param>
        public static string Mlsd(string? path = null)
        {
            return string.IsNullOrEmpty(path)
                ? BuildCommand("MLSD")
                : BuildCommand("MLSD", path);
        }

        /// <summary>
        /// 构造XMD5命令 - 获取远程文件MD5哈希（非标准扩展）
        /// </summary>
        public static string Xmd5(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename))
                throw new ArgumentException("文件名不能为空", nameof(filename));
            return BuildCommand("XMD5", filename);
        }

        /// <summary>
        /// 构造XCRC命令 - 获取远程文件CRC32哈希（非标准扩展）
        /// </summary>
        public static string Xcrc(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename))
                throw new ArgumentException("文件名不能为空", nameof(filename));
            return BuildCommand("XCRC", filename);
        }

        /// <summary>
        /// 构造无参数FTP命令
        /// </summary>
        private static string BuildCommand(string command)
        {
            string result = command + Crlf;
            ValidateLength(result);
            return result;
        }

        /// <summary>
        /// 构造带参数的FTP命令
        /// </summary>
        private static string BuildCommand(string command, string argument)
        {
            string result = command + " " + argument + Crlf;
            ValidateLength(result);
            return result;
        }

        /// <summary>
        /// 验证命令长度不超过RFC 959规定的512字节
        /// </summary>
        private static void ValidateLength(string command)
        {
            int byteLength = Encoding.ASCII.GetByteCount(command);
            if (byteLength > MaxCommandLength)
            {
                throw new ArgumentException(
                    $"FTP命令长度({byteLength}字节)超过RFC 959规定的最大长度({MaxCommandLength}字节)");
            }
        }
    }
}
