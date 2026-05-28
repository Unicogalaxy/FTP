namespace FtpClient.Models
{
    /// <summary>
    /// UI 状态持久化模型，用于记忆窗口布局信息
    /// </summary>
    public class UiState
    {
        /// <summary>
        /// 窗口宽度（像素）
        /// </summary>
        public int WindowWidth { get; set; } = 1200;

        /// <summary>
        /// 窗口高度（像素）
        /// </summary>
        public int WindowHeight { get; set; } = 800;

        /// <summary>
        /// 窗口左上角 X 坐标（屏幕坐标）
        /// </summary>
        public int WindowX { get; set; }

        /// <summary>
        /// 窗口左上角 Y 坐标（屏幕坐标）
        /// </summary>
        public int WindowY { get; set; }

        /// <summary>
        /// 主水平分割器比例（0.0 ~ 1.0）
        /// </summary>
        public double MainSplitterRatio { get; set; } = 0.5;

        /// <summary>
        /// 文件面板垂直分割器比例（0.0 ~ 1.0）
        /// </summary>
        public double FileSplitterRatio { get; set; } = 0.5;

        /// <summary>
        /// 底部面板垂直分割器比例（0.0 ~ 1.0）
        /// </summary>
        public double BottomSplitterRatio { get; set; } = 0.5;

        /// <summary>
        /// 上次访问的本地目录路径
        /// </summary>
        public string LastLocalDirectory { get; set; } = "";

        /// <summary>
        /// 上次访问的远程目录路径
        /// </summary>
        public string LastRemoteDirectory { get; set; } = "/";
    }
}
