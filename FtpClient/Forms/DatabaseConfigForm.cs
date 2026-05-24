using System.Text.Json;

namespace FtpClient.Forms
{
    /// <summary>
    /// 数据库配置窗体 - 配置MySQL连接参数
    /// </summary>
    public class DatabaseConfigForm : Form
    {
        private TextBox _txtServer = null!;
        private TextBox _txtPort = null!;
        private TextBox _txtDatabase = null!;
        private TextBox _txtUsername = null!;
        private TextBox _txtPassword = null!;
        private Button _btnTest = null!;
        private Button _btnOk = null!;
        private Button _btnCancel = null!;

        public string Server => _txtServer.Text;
        public int Port => int.TryParse(_txtPort.Text, out int p) ? p : 3306;
        public string Database => _txtDatabase.Text;
        public string DbUsername => _txtUsername.Text;
        public string DbPassword => _txtPassword.Text;

        public string ConnectionString =>
            $"Server={Server};Port={Port};Database={Database};User={DbUsername};Password={DbPassword};";

        public DatabaseConfigForm()
        {
            InitializeControls();
            LoadSettings();
        }

        private void InitializeControls()
        {
            this.Text = "数据库配置";
            this.Size = new Size(400, 300);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            int y = 20;
            int labelX = 20, inputX = 110, inputWidth = 240;

            AddRow("服务器:", ref y, out _, out _txtServer, labelX, inputX, inputWidth);
            _txtServer.Text = "localhost";

            AddRow("端口:", ref y, out _, out _txtPort, labelX, inputX, inputWidth);
            _txtPort.Text = "3306";

            AddRow("数据库:", ref y, out _, out _txtDatabase, labelX, inputX, inputWidth);
            _txtDatabase.Text = "ftp_client";

            AddRow("用户名:", ref y, out _, out _txtUsername, labelX, inputX, inputWidth);
            _txtUsername.Text = "root";

            AddRow("密码:", ref y, out _, out _txtPassword, labelX, inputX, inputWidth);
            _txtPassword.PasswordChar = '*';

            y += 15;
            _btnTest = new Button { Text = "测试连接", Location = new Point(20, y), Width = 80 };
            _btnTest.Click += BtnTest_Click;

            _btnOk = new Button { Text = "确定", Location = new Point(190, y), Width = 75, DialogResult = DialogResult.OK };
            _btnOk.Click += BtnOk_Click;

            _btnCancel = new Button { Text = "取消", Location = new Point(275, y), Width = 75, DialogResult = DialogResult.Cancel };

            this.Controls.AddRange(new Control[] { _btnTest, _btnOk, _btnCancel });
            this.AcceptButton = _btnOk;
            this.CancelButton = _btnCancel;
        }

        private void AddRow(string labelText, ref int y, out Label label, out TextBox textBox, int labelX, int inputX, int inputWidth)
        {
            label = new Label { Text = labelText, Location = new Point(labelX, y + 3), AutoSize = true };
            textBox = new TextBox { Location = new Point(inputX, y), Width = inputWidth };
            this.Controls.Add(label);
            this.Controls.Add(textBox);
            y += 35;
        }

        private void BtnTest_Click(object? sender, EventArgs e)
        {
            try
            {
                using var db = new Data.DatabaseManager(ConnectionString);
                if (db.TestConnection())
                    MessageBox.Show("连接成功！", "测试连接", MessageBoxButtons.OK, MessageBoxIcon.Information);
                else
                    MessageBox.Show("连接失败。", "测试连接", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"连接失败: {ex.Message}", "测试连接", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnOk_Click(object? sender, EventArgs e)
        {
            SaveSettings();
        }

        private void LoadSettings()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    using var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("DatabaseSettings", out var db))
                    {
                        if (db.TryGetProperty("Server", out var s)) _txtServer.Text = s.GetString() ?? "localhost";
                        if (db.TryGetProperty("Port", out var p)) _txtPort.Text = p.GetInt32().ToString();
                        if (db.TryGetProperty("Database", out var d)) _txtDatabase.Text = d.GetString() ?? "ftp_client";
                        if (db.TryGetProperty("Username", out var u)) _txtUsername.Text = u.GetString() ?? "root";
                        if (db.TryGetProperty("Password", out var pw)) _txtPassword.Text = pw.GetString() ?? "";
                    }
                }
            }
            catch { /* Use defaults */ }
        }

        private void SaveSettings()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
                var settings = new
                {
                    DatabaseSettings = new
                    {
                        Server,
                        Port,
                        Database,
                        Username = DbUsername,
                        Password = DbPassword
                    }
                };
                string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(path, json);
            }
            catch { /* Ignore save errors */ }
        }
    }
}
