using System.Text.Json;
using FtpClient.Models;

namespace FtpClient.Business
{
    /// <summary>
    /// 管理 UI 状态的持久化（窗口布局、分割器比例、目录路径）
    /// 状态保存在 %APPDATA%/FtpClient/ui_state.json
    /// </summary>
    public class UiStateManager
    {
        private static readonly string StateDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "FtpClient");

        private static readonly string StateFilePath = Path.Combine(StateDirectory, "ui_state.json");

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        /// <summary>
        /// 从 JSON 文件加载 UI 状态。
        /// 文件缺失、JSON 无效或值超出范围时返回默认值，不报错。
        /// </summary>
        public UiState Load()
        {
            try
            {
                if (!File.Exists(StateFilePath))
                    return new UiState();

                var json = File.ReadAllText(StateFilePath);
                var state = JsonSerializer.Deserialize<UiState>(json, JsonOptions);

                if (state == null)
                    return new UiState();

                // 修正分割器比例到合法范围
                state.MainSplitterRatio = ClampRatio(state.MainSplitterRatio);
                state.FileSplitterRatio = ClampRatio(state.FileSplitterRatio);
                state.BottomSplitterRatio = ClampRatio(state.BottomSplitterRatio);

                // 修正窗口尺寸（必须为正数）
                if (state.WindowWidth <= 0)
                    state.WindowWidth = 1200;
                if (state.WindowHeight <= 0)
                    state.WindowHeight = 800;

                return state;
            }
            catch
            {
                // JSON 无效或其他 I/O 错误，静默返回默认值
                return new UiState();
            }
        }

        /// <summary>
        /// 保存 UI 状态到 JSON 文件。
        /// 如果目录不存在则自动创建。
        /// </summary>
        public void Save(UiState state)
        {
            try
            {
                if (!Directory.Exists(StateDirectory))
                    Directory.CreateDirectory(StateDirectory);

                var json = JsonSerializer.Serialize(state, JsonOptions);
                File.WriteAllText(StateFilePath, json);
            }
            catch
            {
                // 保存失败时静默忽略，不抛出异常
            }
        }

        /// <summary>
        /// 验证窗口位置是否在可用显示器范围内。
        /// 如果窗口矩形与任一显示器工作区至少有 100px 的交集面积，则返回 true。
        /// </summary>
        public static bool IsPositionVisible(int x, int y, int width, int height)
        {
            var windowRect = new Rectangle(x, y, width, height);
            const int minVisiblePixels = 100;

            foreach (var screen in Screen.AllScreens)
            {
                var intersection = Rectangle.Intersect(windowRect, screen.WorkingArea);
                if (intersection.Width > 0 && intersection.Height > 0)
                {
                    int visibleArea = intersection.Width * intersection.Height;
                    if (visibleArea >= minVisiblePixels)
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 将分割器比例限制在 [0.1, 0.9] 范围内。
        /// 小于 0.1 的值映射为 0.1，大于 0.9 的值映射为 0.9。
        /// </summary>
        public static double ClampRatio(double ratio)
        {
            if (double.IsNaN(ratio) || ratio < 0.1)
                return 0.1;
            if (ratio > 0.9)
                return 0.9;
            return ratio;
        }
    }
}
