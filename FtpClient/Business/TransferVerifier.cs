using System.IO.Hashing;
using System.Security.Cryptography;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Business
{
    /// <summary>
    /// 校验结果
    /// </summary>
    public class VerificationResult
    {
        /// <summary>
        /// 校验是否通过
        /// </summary>
        public bool IsSuccess { get; init; }

        /// <summary>
        /// 使用的校验方法（"None", "Size", "MD5", "CRC"）
        /// </summary>
        public string Method { get; init; } = string.Empty;

        /// <summary>
        /// 期望值（本地计算值）
        /// </summary>
        public string? ExpectedValue { get; init; }

        /// <summary>
        /// 实际值（远程返回值）
        /// </summary>
        public string? ActualValue { get; init; }

        /// <summary>
        /// 错误信息（校验失败时）
        /// </summary>
        public string? ErrorMessage { get; init; }
    }

    /// <summary>
    /// 校验失败事件参数
    /// </summary>
    public class VerificationFailedEventArgs : EventArgs
    {
        /// <summary>
        /// 关联的传输任务
        /// </summary>
        public TransferTask Task { get; init; } = null!;

        /// <summary>
        /// 校验结果详情
        /// </summary>
        public VerificationResult Result { get; init; } = null!;
    }

    /// <summary>
    /// 传输完整性校验器 - 在传输完成后通过大小比对或哈希比对验证文件完整性
    /// </summary>
    public class TransferVerifier
    {
        private readonly FtpClientCore _client;
        private readonly ResilienceSettings _settings;

        /// <summary>
        /// 校验失败时触发
        /// </summary>
        public event EventHandler<VerificationFailedEventArgs>? VerificationFailed;

        public TransferVerifier(FtpClientCore client, ResilienceSettings settings)
        {
            _client = client;
            _settings = settings;
        }

        /// <summary>
        /// 比对文件大小是否一致
        /// </summary>
        /// <param name="localSize">本地文件大小</param>
        /// <param name="remoteSize">远程文件大小</param>
        /// <returns>大小是否一致</returns>
        public static bool CompareSize(long localSize, long remoteSize)
        {
            return localSize == remoteSize;
        }

        /// <summary>
        /// 比对哈希值是否一致（不区分大小写）
        /// </summary>
        /// <param name="localHash">本地计算的哈希值</param>
        /// <param name="remoteHash">远程返回的哈希值</param>
        /// <returns>哈希是否一致</returns>
        public static bool CompareHash(string localHash, string remoteHash)
        {
            return string.Equals(localHash, remoteHash, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 判断响应码是否表示服务器不支持该命令（500 或 502）
        /// </summary>
        /// <param name="responseCode">FTP 响应码</param>
        /// <returns>是否为不支持命令的响应码</returns>
        public static bool IsUnsupportedCommand(int responseCode)
        {
            return responseCode == 500 || responseCode == 502;
        }

        /// <summary>
        /// 执行传输校验流程，根据 VerificationMode 选择校验策略
        /// </summary>
        /// <param name="task">已完成的传输任务</param>
        /// <returns>校验结果</returns>
        public VerificationResult Verify(TransferTask task)
        {
            if (_settings.TransferVerification.Mode == VerificationMode.None)
                return new VerificationResult { IsSuccess = true, Method = "None" };

            // 大小比对
            long localSize = new FileInfo(task.LocalPath).Length;
            long remoteSize = _client.GetFileSize(task.RemotePath);

            if (!CompareSize(localSize, remoteSize))
            {
                var result = new VerificationResult
                {
                    IsSuccess = false,
                    Method = "Size",
                    ExpectedValue = localSize.ToString(),
                    ActualValue = remoteSize.ToString(),
                    ErrorMessage = $"文件大小不一致: 本地={localSize}, 远程={remoteSize}"
                };
                OnVerificationFailed(task, result);
                return result;
            }

            // 哈希比对（仅 HashPreferred 模式）
            if (_settings.TransferVerification.Mode == VerificationMode.HashPreferred)
            {
                return TryHashVerification(task);
            }

            // SizeOnly 模式，大小比对通过即成功
            return new VerificationResult { IsSuccess = true, Method = "Size" };
        }

        /// <summary>
        /// 尝试哈希校验：XMD5 → XCRC → 回退到大小比对
        /// </summary>
        private VerificationResult TryHashVerification(TransferTask task)
        {
            lock (_client.CommandLock)
            {
                // 尝试 XMD5
                _client.SendCommand(CommandBuilder.Xmd5(task.RemotePath));
                var md5Response = _client.ReadResponse();

                if (!IsUnsupportedCommand(md5Response.Code))
                {
                    // 服务器支持 XMD5
                    string remoteHash = md5Response.Message.Trim();
                    string localHash = ComputeLocalMd5(task.LocalPath);
                    if (!CompareHash(localHash, remoteHash))
                    {
                        var result = new VerificationResult
                        {
                            IsSuccess = false,
                            Method = "MD5",
                            ExpectedValue = localHash,
                            ActualValue = remoteHash,
                            ErrorMessage = $"MD5哈希不一致: 本地={localHash}, 远程={remoteHash}"
                        };
                        OnVerificationFailed(task, result);
                        return result;
                    }
                    return new VerificationResult { IsSuccess = true, Method = "MD5" };
                }

                // XMD5 不支持，尝试 XCRC
                _client.SendCommand(CommandBuilder.Xcrc(task.RemotePath));
                var crcResponse = _client.ReadResponse();

                if (!IsUnsupportedCommand(crcResponse.Code))
                {
                    // 服务器支持 XCRC
                    string remoteHash = crcResponse.Message.Trim();
                    string localHash = ComputeLocalCrc(task.LocalPath);
                    if (!CompareHash(localHash, remoteHash))
                    {
                        var result = new VerificationResult
                        {
                            IsSuccess = false,
                            Method = "CRC",
                            ExpectedValue = localHash,
                            ActualValue = remoteHash,
                            ErrorMessage = $"CRC32哈希不一致: 本地={localHash}, 远程={remoteHash}"
                        };
                        OnVerificationFailed(task, result);
                        return result;
                    }
                    return new VerificationResult { IsSuccess = true, Method = "CRC" };
                }
            }

            // 两个哈希命令都不支持，回退到大小比对（已通过）
            return new VerificationResult { IsSuccess = true, Method = "Size" };
        }

        /// <summary>
        /// 计算本地文件的 MD5 哈希值
        /// </summary>
        /// <param name="filePath">本地文件路径</param>
        /// <returns>小写十六进制哈希字符串</returns>
        internal static string ComputeLocalMd5(string filePath)
        {
            using var md5 = MD5.Create();
            using var stream = File.OpenRead(filePath);
            byte[] hash = md5.ComputeHash(stream);
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>
        /// 计算本地文件的 CRC32 哈希值
        /// </summary>
        /// <param name="filePath">本地文件路径</param>
        /// <returns>大写十六进制哈希字符串（大端序）</returns>
        internal static string ComputeLocalCrc(string filePath)
        {
            using var stream = File.OpenRead(filePath);
            var crc = new Crc32();
            crc.Append(stream);
            byte[] hash = crc.GetCurrentHash();
            // CRC32 是 4 字节，GetCurrentHash 返回小端序，转换为大端序十六进制
            Array.Reverse(hash);
            return BitConverter.ToString(hash).Replace("-", "").ToUpperInvariant();
        }

        /// <summary>
        /// 触发校验失败事件
        /// </summary>
        private void OnVerificationFailed(TransferTask task, VerificationResult result)
        {
            VerificationFailed?.Invoke(this, new VerificationFailedEventArgs
            {
                Task = task,
                Result = result
            });
        }
    }
}
