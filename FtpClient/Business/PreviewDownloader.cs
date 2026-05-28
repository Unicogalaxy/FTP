using System.Diagnostics;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Business
{
    /// <summary>
    /// 预览下载器 - 双击远程文件时下载到临时目录并用系统默认应用打开
    /// </summary>
    public class PreviewDownloader
    {
        /// <summary>
        /// 获取预览临时目录路径
        /// </summary>
        /// <returns>预览目录的完整路径（Path.GetTempPath()/FtpClientPreview）</returns>
        public static string GetPreviewDirectory()
        {
            return Path.Combine(Path.GetTempPath(), "FtpClientPreview");
        }

        /// <summary>
        /// 下载远程文件到临时预览目录并返回本地路径
        /// </summary>
        /// <param name="client">已连接并认证的FTP客户端</param>
        /// <param name="transferManager">传输管理器</param>
        /// <param name="remotePath">远程文件完整路径</param>
        /// <param name="fileName">文件名</param>
        /// <returns>下载完成后的本地文件路径</returns>
        public async Task<string> DownloadForPreview(
            FtpClientCore client,
            TransferManager transferManager,
            string remotePath,
            string fileName)
        {
            if (client == null) throw new ArgumentNullException(nameof(client));
            if (transferManager == null) throw new ArgumentNullException(nameof(transferManager));
            if (string.IsNullOrEmpty(remotePath)) throw new ArgumentException("远程路径不能为空", nameof(remotePath));
            if (string.IsNullOrEmpty(fileName)) throw new ArgumentException("文件名不能为空", nameof(fileName));

            string previewDir = GetPreviewDirectory();
            Directory.CreateDirectory(previewDir);

            string localPath = Path.Combine(previewDir, fileName);

            // 已有文件则覆盖：先删除旧文件
            if (File.Exists(localPath))
            {
                File.Delete(localPath);
            }

            var tcs = new TaskCompletionSource<string>();

            void OnCompleted(object? sender, TransferCompletedEventArgs e)
            {
                if (e.Task.LocalPath == localPath)
                {
                    transferManager.TransferCompleted -= OnCompleted;
                    transferManager.TransferError -= OnError;
                    tcs.TrySetResult(localPath);
                }
            }

            void OnError(object? sender, TransferErrorEventArgs e)
            {
                if (e.Task.LocalPath == localPath)
                {
                    transferManager.TransferCompleted -= OnCompleted;
                    transferManager.TransferError -= OnError;

                    // 下载失败时删除不完整临时文件
                    try
                    {
                        if (File.Exists(localPath))
                        {
                            File.Delete(localPath);
                        }
                    }
                    catch
                    {
                        // 删除失败时忽略，不影响异常传播
                    }

                    tcs.TrySetException(new IOException(
                        $"预览下载失败: {e.Error.Message}", e.Error));
                }
            }

            transferManager.TransferCompleted += OnCompleted;
            transferManager.TransferError += OnError;

            try
            {
                transferManager.StartDownload(client, remotePath, localPath);
            }
            catch (Exception ex)
            {
                transferManager.TransferCompleted -= OnCompleted;
                transferManager.TransferError -= OnError;

                // 下载失败时删除不完整临时文件
                try
                {
                    if (File.Exists(localPath))
                    {
                        File.Delete(localPath);
                    }
                }
                catch
                {
                    // 删除失败时忽略
                }

                throw new IOException($"预览下载失败: {ex.Message}", ex);
            }

            return await tcs.Task;
        }

        /// <summary>
        /// 使用系统默认应用打开文件
        /// </summary>
        /// <param name="localPath">本地文件路径</param>
        public static void OpenWithDefaultApp(string localPath)
        {
            if (string.IsNullOrEmpty(localPath))
                throw new ArgumentException("文件路径不能为空", nameof(localPath));

            if (!File.Exists(localPath))
                throw new FileNotFoundException($"文件不存在: {localPath}", localPath);

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = localPath,
                    UseShellExecute = true
                });
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // 无默认应用时捕获异常并显示提示
                throw new InvalidOperationException(
                    $"无法打开此类型文件，系统没有关联的默认应用程序: {Path.GetExtension(localPath)}");
            }
        }
    }
}
