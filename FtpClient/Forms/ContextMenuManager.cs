using FtpClient.Models;

namespace FtpClient.Forms
{
    /// <summary>
    /// 上下文菜单管理器 - 管理远程文件面板的右键菜单
    /// 根据点击位置（文件/目录/空白区域）动态构建菜单项
    /// </summary>
    public class ContextMenuManager
    {
        private readonly ListView _remoteListView;
        private readonly ContextMenuStrip _contextMenu;

        /// <summary>
        /// 检查 FTP 连接状态的委托，返回 false 时不显示菜单
        /// </summary>
        public Func<bool>? IsConnected { get; set; }

        // === 菜单操作事件 ===

        /// <summary>打开目录请求</summary>
        public event EventHandler? OpenDirectoryRequested;

        /// <summary>下载请求，参数为选中项名称/路径</summary>
        public event EventHandler<string>? DownloadRequested;

        /// <summary>重命名请求，参数为选中项名称/路径</summary>
        public event EventHandler<string>? RenameRequested;

        /// <summary>删除请求，参数为选中项名称/路径</summary>
        public event EventHandler<string>? DeleteRequested;

        /// <summary>新建文件夹请求</summary>
        public event EventHandler? CreateDirectoryRequested;

        /// <summary>刷新请求</summary>
        public event EventHandler? RefreshRequested;

        public ContextMenuManager(ListView remoteListView)
        {
            _remoteListView = remoteListView ?? throw new ArgumentNullException(nameof(remoteListView));
            _contextMenu = new ContextMenuStrip();
        }

        /// <summary>
        /// 初始化菜单和事件绑定
        /// </summary>
        public void Initialize()
        {
            _remoteListView.MouseClick += RemoteListView_MouseClick;
        }

        private void RemoteListView_MouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
                return;

            // 未连接时不响应右键
            if (IsConnected == null || !IsConnected())
                return;

            // 清除旧菜单项
            _contextMenu.Items.Clear();

            // 判断点击位置
            var hitTest = _remoteListView.HitTest(e.Location);

            if (hitTest.Item != null)
            {
                // 点击了某个条目
                var listItem = hitTest.Item;
                listItem.Selected = true;

                var fileInfo = listItem.Tag as FtpFileInfo;
                string itemName = listItem.Text;

                if (fileInfo != null && fileInfo.IsDirectory)
                {
                    // 目录：打开、下载、重命名、删除、新建文件夹
                    BuildDirectoryMenu(itemName);
                }
                else
                {
                    // 文件：下载、重命名、删除
                    BuildFileMenu(itemName);
                }
            }
            else
            {
                // 空白区域：新建文件夹、刷新
                BuildEmptyAreaMenu();
            }

            // 显示菜单
            _contextMenu.Show(_remoteListView, e.Location);
        }

        private void BuildFileMenu(string itemName)
        {
            var downloadItem = new ToolStripMenuItem("下载");
            downloadItem.Click += (s, e) =>
            {
                DownloadRequested?.Invoke(this, itemName);
            };

            var renameItem = new ToolStripMenuItem("重命名");
            renameItem.Click += (s, e) =>
            {
                RenameRequested?.Invoke(this, itemName);
            };

            var deleteItem = new ToolStripMenuItem("删除");
            deleteItem.Click += (s, e) =>
            {
                DeleteRequested?.Invoke(this, itemName);
            };

            _contextMenu.Items.Add(downloadItem);
            _contextMenu.Items.Add(renameItem);
            _contextMenu.Items.Add(deleteItem);
        }

        private void BuildDirectoryMenu(string itemName)
        {
            var openItem = new ToolStripMenuItem("打开");
            openItem.Click += (s, e) =>
            {
                OpenDirectoryRequested?.Invoke(this, EventArgs.Empty);
            };

            var downloadItem = new ToolStripMenuItem("下载");
            downloadItem.Click += (s, e) =>
            {
                DownloadRequested?.Invoke(this, itemName);
            };

            var renameItem = new ToolStripMenuItem("重命名");
            renameItem.Click += (s, e) =>
            {
                RenameRequested?.Invoke(this, itemName);
            };

            var deleteItem = new ToolStripMenuItem("删除");
            deleteItem.Click += (s, e) =>
            {
                DeleteRequested?.Invoke(this, itemName);
            };

            var createDirItem = new ToolStripMenuItem("新建文件夹");
            createDirItem.Click += (s, e) =>
            {
                CreateDirectoryRequested?.Invoke(this, EventArgs.Empty);
            };

            _contextMenu.Items.Add(openItem);
            _contextMenu.Items.Add(downloadItem);
            _contextMenu.Items.Add(renameItem);
            _contextMenu.Items.Add(deleteItem);
            _contextMenu.Items.Add(createDirItem);
        }

        private void BuildEmptyAreaMenu()
        {
            var createDirItem = new ToolStripMenuItem("新建文件夹");
            createDirItem.Click += (s, e) =>
            {
                CreateDirectoryRequested?.Invoke(this, EventArgs.Empty);
            };

            var refreshItem = new ToolStripMenuItem("刷新");
            refreshItem.Click += (s, e) =>
            {
                RefreshRequested?.Invoke(this, EventArgs.Empty);
            };

            _contextMenu.Items.Add(createDirItem);
            _contextMenu.Items.Add(refreshItem);
        }
    }
}
