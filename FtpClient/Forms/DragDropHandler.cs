using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace FtpClient.Forms
{
    /// <summary>
    /// 拖拽传输事件参数
    /// </summary>
    public class DragTransferEventArgs : EventArgs
    {
        public List<string> Items { get; set; } = new();
    }

    /// <summary>
    /// 拖拽处理器 - 管理 Local_Panel 和 Remote_Panel 之间的拖拽上传/下载
    /// </summary>
    public class DragDropHandler
    {
        private readonly ListView _localListView;
        private readonly ListView _remoteListView;
        private readonly Color _highlightColor = Color.FromArgb(230, 240, 255);

        private Color _localOriginalBackColor;
        private Color _remoteOriginalBackColor;

        /// <summary>
        /// 拖拽上传请求事件（从 Local 到 Remote）
        /// </summary>
        public event EventHandler<DragTransferEventArgs>? UploadRequested;

        /// <summary>
        /// 拖拽下载请求事件（从 Remote 到 Local）
        /// </summary>
        public event EventHandler<DragTransferEventArgs>? DownloadRequested;

        /// <summary>
        /// 检查 FTP 连接状态的委托（由 MainForm 设置）
        /// </summary>
        public Func<bool>? IsConnected { get; set; }

        public DragDropHandler(ListView localListView, ListView remoteListView)
        {
            _localListView = localListView ?? throw new ArgumentNullException(nameof(localListView));
            _remoteListView = remoteListView ?? throw new ArgumentNullException(nameof(remoteListView));
        }

        /// <summary>
        /// 初始化拖拽事件绑定
        /// </summary>
        public void Initialize()
        {
            // Store original background colors
            _localOriginalBackColor = _localListView.BackColor;
            _remoteOriginalBackColor = _remoteListView.BackColor;

            // Enable AllowDrop on both ListViews
            _localListView.AllowDrop = true;
            _remoteListView.AllowDrop = true;

            // Local ListView: ItemDrag to start drag with local file paths
            _localListView.ItemDrag += LocalListView_ItemDrag;

            // Remote ListView: handle DragEnter, DragOver, DragLeave, DragDrop for receiving uploads
            _remoteListView.DragEnter += RemoteListView_DragEnter;
            _remoteListView.DragOver += RemoteListView_DragOver;
            _remoteListView.DragLeave += RemoteListView_DragLeave;
            _remoteListView.DragDrop += RemoteListView_DragDrop;

            // Remote ListView: ItemDrag to start drag with remote paths
            _remoteListView.ItemDrag += RemoteListView_ItemDrag;

            // Local ListView: handle DragEnter, DragOver, DragLeave, DragDrop for receiving downloads
            _localListView.DragEnter += LocalListView_DragEnter;
            _localListView.DragOver += LocalListView_DragOver;
            _localListView.DragLeave += LocalListView_DragLeave;
            _localListView.DragDrop += LocalListView_DragDrop;
        }

        #region Local → Remote (Upload)

        private void LocalListView_ItemDrag(object? sender, ItemDragEventArgs e)
        {
            if (_localListView.SelectedItems.Count == 0)
                return;

            var filePaths = new List<string>();
            foreach (ListViewItem item in _localListView.SelectedItems)
            {
                // Use the Tag property if available, otherwise use item text
                string path = item.Tag as string ?? item.Text;
                filePaths.Add(path);
            }

            var dataObject = new DataObject("LocalFiles", filePaths);
            _localListView.DoDragDrop(dataObject, DragDropEffects.Copy);
        }

        private void RemoteListView_DragEnter(object? sender, DragEventArgs e)
        {
            if (!CheckConnected(e))
                return;

            if (e.Data?.GetDataPresent("LocalFiles") == true)
            {
                e.Effect = DragDropEffects.Copy;
                _remoteListView.BackColor = _highlightColor;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void RemoteListView_DragOver(object? sender, DragEventArgs e)
        {
            if (!CheckConnected(e))
                return;

            if (e.Data?.GetDataPresent("LocalFiles") == true)
            {
                e.Effect = DragDropEffects.Copy;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void RemoteListView_DragLeave(object? sender, EventArgs e)
        {
            _remoteListView.BackColor = _remoteOriginalBackColor;
        }

        private void RemoteListView_DragDrop(object? sender, DragEventArgs e)
        {
            _remoteListView.BackColor = _remoteOriginalBackColor;

            if (!(IsConnected?.Invoke() ?? false))
                return;

            if (e.Data?.GetDataPresent("LocalFiles") == true)
            {
                var filePaths = e.Data.GetData("LocalFiles") as List<string>;
                if (filePaths != null && filePaths.Count > 0)
                {
                    UploadRequested?.Invoke(this, new DragTransferEventArgs { Items = filePaths });
                }
            }
        }

        #endregion

        #region Remote → Local (Download)

        private void RemoteListView_ItemDrag(object? sender, ItemDragEventArgs e)
        {
            if (_remoteListView.SelectedItems.Count == 0)
                return;

            var remotePaths = new List<string>();
            foreach (ListViewItem item in _remoteListView.SelectedItems)
            {
                // Use the Tag property if available, otherwise use item text
                string path = item.Tag as string ?? item.Text;
                remotePaths.Add(path);
            }

            var dataObject = new DataObject("RemoteFiles", remotePaths);
            _remoteListView.DoDragDrop(dataObject, DragDropEffects.Copy);
        }

        private void LocalListView_DragEnter(object? sender, DragEventArgs e)
        {
            if (!CheckConnected(e))
                return;

            if (e.Data?.GetDataPresent("RemoteFiles") == true)
            {
                e.Effect = DragDropEffects.Copy;
                _localListView.BackColor = _highlightColor;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void LocalListView_DragOver(object? sender, DragEventArgs e)
        {
            if (!CheckConnected(e))
                return;

            if (e.Data?.GetDataPresent("RemoteFiles") == true)
            {
                e.Effect = DragDropEffects.Copy;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void LocalListView_DragLeave(object? sender, EventArgs e)
        {
            _localListView.BackColor = _localOriginalBackColor;
        }

        private void LocalListView_DragDrop(object? sender, DragEventArgs e)
        {
            _localListView.BackColor = _localOriginalBackColor;

            if (!(IsConnected?.Invoke() ?? false))
                return;

            if (e.Data?.GetDataPresent("RemoteFiles") == true)
            {
                var remotePaths = e.Data.GetData("RemoteFiles") as List<string>;
                if (remotePaths != null && remotePaths.Count > 0)
                {
                    DownloadRequested?.Invoke(this, new DragTransferEventArgs { Items = remotePaths });
                }
            }
        }

        #endregion

        #region Helpers

        /// <summary>
        /// 检查连接状态，未连接时设置 no-drop 效果
        /// </summary>
        private bool CheckConnected(DragEventArgs e)
        {
            if (!(IsConnected?.Invoke() ?? false))
            {
                e.Effect = DragDropEffects.None;
                return false;
            }
            return true;
        }

        #endregion
    }
}
