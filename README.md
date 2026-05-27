# FTP 客户端

基于 Socket 编程从零实现 FTP/FTPS 协议的 Windows 图形化客户端，支持文件上传、下载、断点续传和 TLS 加密传输。

## 项目简介

本项目使用 C# 语言开发，运行于 Windows 平台（WinForms 图形界面），从底层 Socket 创建、TCP 连接建立开始，完整实现了 FTP 协议的控制连接和数据连接机制，**不依赖任何现有 FTP 库**。支持显式 FTPS（AUTH TLS）加密模式，保障传输安全。传输记录使用 MySQL 数据库进行持久化存储，支持程序重启后恢复中断的传输任务。

## 功能特性

- **FTP 协议原生实现** — 基于 Socket/TcpClient 手动实现 RFC 959 协议，包括命令构造、响应解析、多行响应处理
- **FTPS 加密传输** — 支持显式 TLS（AUTH TLS → PBSZ 0 → PROT P），控制连接和数据连接均加密，支持自签名证书
- **服务器连接管理** — 支持地址/端口/用户名/密码认证，连接超时控制，状态机驱动连接生命周期
- **双面板文件浏览** — 左侧本地文件系统，右侧远程 FTP 目录，支持双击导航、返回上级
- **文件上传/下载** — 二进制模式传输，后台线程执行，实时显示进度、速度和预计剩余时间
- **断点续传** — 通过 REST 命令实现断点恢复，传输进度持久化存储到 MySQL 数据库，关闭客户端时自动保存
- **被动/主动模式** — 默认使用 PASV 被动模式，失败自动回退到 PORT 主动模式
- **传输队列管理** — 多文件顺序传输，显示任务状态和平均速度，支持取消和恢复操作
- **并发安全** — 控制连接命令锁确保多任务顺序执行，不会出现命令错位
- **FTP 日志** — 实时显示 FTP 命令和服务器响应的完整交互记录

## 技术栈

| 项目 | 技术选型 |
|------|----------|
| 语言/框架 | C# / .NET 9.0 |
| GUI | Windows Forms |
| 网络 | System.Net.Sockets (TcpClient) + System.Net.Security (SslStream) |
| 加密 | TLS 1.2 / TLS 1.3 (SslStream + SslClientAuthenticationOptions) |
| 数据库 | MySQL (MySqlConnector 2.5.0) |
| 并发 | Task + lock + CancellationToken |
| 测试 | xUnit 2.9.2 + coverlet |

## 项目结构

```
FtpClient/
├── Protocol/                     # 协议层 — FTP/FTPS 协议核心实现
│   ├── FtpClientCore.cs          # FTP 客户端核心类，状态机 + 命令锁 + TLS 升级
│   ├── CommandBuilder.cs         # 命令构造器，生成符合 RFC 959 的 FTP 命令
│   ├── ResponseParser.cs         # 响应解析器，解析单行/多行响应、PASV/PWD 响应
│   ├── DataConnectionManager.cs  # 数据连接管理器，PASV/PORT 模式切换
│   └── TlsManager.cs            # TLS 管理器，控制/数据连接的 SslStream 包装
├── Business/                     # 业务逻辑层
│   ├── TransferManager.cs        # 传输管理器，后台传输、进度节流、速度跟踪
│   ├── ResumeManager.cs          # 断点续传管理器，进度持久化与恢复
│   └── FileListParser.cs         # 目录列表解析器，支持 Unix/Windows 两种格式
├── Data/                         # 数据层
│   └── DatabaseManager.cs        # MySQL 数据库管理器，自动建表和 CRUD 操作
├── Models/                       # 数据模型
│   ├── Enums.cs                  # 枚举定义（传输方向、状态、连接状态、传输模式）
│   ├── FtpFileInfo.cs            # FTP 文件信息实体
│   ├── FtpResponse.cs            # FTP 响应实体
│   ├── TlsSettings.cs           # TLS 配置模型
│   ├── TransferRecord.cs         # 传输记录实体（数据库持久化）
│   └── TransferTask.cs           # 传输任务实体（运行时状态 + 平均速度）
├── Forms/                        # 表现层
│   ├── MainForm.cs               # 主窗口，双面板文件浏览 + 传输队列 + 日志
│   └── DatabaseConfigForm.cs     # 数据库连接配置对话框
├── Program.cs                    # 程序入口
├── appsettings.json              # 应用配置（数据库 + TLS）
└── FtpClient.csproj              # 项目文件

FtpClient.Tests/                  # 单元测试 + 集成测试
├── Business/
│   └── FileListParserTests.cs
├── Protocol/
│   ├── CommandBuilderTests.cs
│   ├── ResponseParserTests.cs
│   ├── TlsManagerTests.cs
│   └── FtpClientCoreTlsTests.cs
├── Integration/
│   └── FtpsIntegrationTests.cs
└── Models/
    └── TlsSettingsPropertyTests.cs

test_server.py                    # 本地 FTP/FTPS 测试服务器（pyftpdlib）
```

## 架构设计

```
┌─────────────────────────────────────────┐
│         表现层 (Forms)                   │
│   MainForm · DatabaseConfigForm         │
├─────────────────────────────────────────┤
│       业务逻辑层 (Business)              │
│  TransferManager · ResumeManager        │
│  FileListParser                         │
├─────────────────────────────────────────┤
│         协议层 (Protocol)                │
│  FtpClientCore · CommandBuilder         │
│  ResponseParser · DataConnectionManager │
│  TlsManager                             │
├─────────────────────────────────────────┤
│         数据层 (Data)                    │
│  DatabaseManager · TransferRecord       │
└─────────────────────────────────────────┘
```

## 环境要求

- Windows 10/11
- .NET 9.0 SDK
- MySQL 5.7+ 或 MariaDB 10.3+（用于断点续传记录，非必须）

## 快速开始

### 1. 克隆项目

```bash
git clone <repository-url>
cd FTP
```

### 2. 配置数据库（可选）

编辑 `FtpClient/appsettings.json`：

```json
{
  "DatabaseSettings": {
    "Server": "localhost",
    "Port": 3306,
    "Database": "ftp_client",
    "Username": "root",
    "Password": ""
  },
  "TlsSettings": {
    "Mode": "PlainFtp",
    "AcceptSelfSignedCertificates": false
  }
}
```

程序首次启动会自动创建所需的数据表。如果数据库连接失败，程序仍可正常使用 FTP 功能，只是断点续传记录不会被持久化。

### 3. 编译运行

```bash
dotnet build FtpClient.sln
dotnet run --project FtpClient
```

### 4. 运行测试

```bash
dotnet test FtpClient.Tests
```

## 本地测试服务器

项目包含一个基于 pyftpdlib 的测试服务器脚本，方便开发和调试：

```bash
# 安装依赖
pip install pyftpdlib pyopenssl cryptography

# 同时启动 Plain FTP (端口 2121) + FTPS (端口 2122)
python test_server.py

# 仅普通 FTP
python test_server.py --plain

# 仅 FTPS
python test_server.py --tls
```

测试账号：

| 账号 | 密码 | 权限 |
|------|------|------|
| testuser | testpass | 读写 |
| readonly | readonly | 只读 |
| upload | upload | 读写 |
| anonymous | (无) | 只读 |

测试服务器会自动生成目录结构和文件（含 1MB 大文件用于断点续传测试），FTPS 模式自动生成自签名证书。

## 使用说明

1. **连接服务器** — 输入地址/端口/用户名/密码，选择连接模式（FTP 明文 或 FTPS 显式TLS），点击"连接"
2. **浏览文件** — 左侧浏览本地文件，右侧浏览远程文件，双击进入子目录
3. **下载文件** — 选中远程文件，点击"← 下载"
4. **上传文件** — 选中本地文件，点击"上传 →"
5. **断点续传** — 传输中断后重新连接同一服务器，点击"恢复"按钮从断点继续
6. **取消传输** — 选中传输队列中的任务，点击"取消"

### 断点续传说明

- 传输中点击「取消」或传输出错时，进度自动保存到数据库
- 关闭客户端窗口时，所有进行中/等待中的任务进度会自动保存
- 下次连接同一服务器后，点击「恢复」按钮即可从断点继续
- 需要 MySQL 数据库可用才能使用此功能

## 支持的 FTP 命令

| 命令 | 用途 |
|------|------|
| USER / PASS | 身份验证 |
| QUIT | 断开连接 |
| CWD / PWD | 目录导航 |
| LIST | 获取目录列表 |
| RETR / STOR | 下载/上传文件 |
| REST | 设置传输偏移量（断点续传） |
| TYPE I | 设置二进制传输模式 |
| PASV / PORT | 被动/主动数据连接模式 |
| SIZE | 获取文件大小 |
| ABOR | 中止传输 |
| SYST | 查询服务器系统类型 |
| APPE | 追加上传（REST 不可用时的备选方案） |
| AUTH TLS | 请求升级为 TLS 加密连接 |
| PBSZ 0 | 设置保护缓冲区大小 |
| PROT P | 设置数据通道为加密模式 |

## 许可证

本项目仅用于学习和教学目的。
