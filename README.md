# FTP 客户端

基于 Socket 编程从零实现 FTP 协议的 Windows 图形化客户端，支持文件上传、下载和断点续传。

## 项目简介

本项目使用 C# 语言开发，运行于 Windows 平台（WinForms 图形界面），从底层 Socket 创建、TCP 连接建立开始，完整实现了 FTP 协议的控制连接和数据连接机制，**不依赖任何现有 FTP 库**。传输记录使用 MySQL 数据库进行持久化存储，支持程序重启后恢复中断的传输任务。

## 功能特性

- **FTP 协议原生实现** — 基于 Socket/TcpClient 手动实现 RFC 959 协议，包括命令构造、响应解析、多行响应处理
- **服务器连接管理** — 支持地址/端口/用户名/密码认证，连接超时控制，状态机驱动连接生命周期
- **双面板文件浏览** — 左侧本地文件系统，右侧远程 FTP 目录，支持双击导航、返回上级
- **文件上传/下载** — 二进制模式传输，后台线程执行，实时显示进度、速度和预计剩余时间
- **断点续传** — 通过 REST 命令实现断点恢复，传输进度持久化存储到 MySQL 数据库
- **被动/主动模式** — 默认使用 PASV 被动模式，失败自动回退到 PORT 主动模式
- **传输队列管理** — 显示任务状态（等待/传输中/已完成/已取消/已中断），支持取消和恢复操作
- **FTP 日志** — 实时显示 FTP 命令和服务器响应的完整交互记录

## 技术栈

| 项目 | 技术选型 |
|------|----------|
| 语言/框架 | C# / .NET 9.0 |
| GUI | Windows Forms |
| 网络 | System.Net.Sockets (TcpClient / Socket) |
| 数据库 | MySQL (MySqlConnector 2.5.0) |
| 并发 | Task + async/await + CancellationToken |
| 测试 | xUnit 2.9.2 + coverlet |

## 项目结构

```
FtpClient/
├── Protocol/                 # 协议层 — FTP 协议核心实现
│   ├── FtpClientCore.cs      # FTP 客户端核心类，状态机管理连接生命周期
│   ├── CommandBuilder.cs     # 命令构造器，生成符合 RFC 959 的 FTP 命令
│   ├── ResponseParser.cs     # 响应解析器，解析单行/多行响应、PASV/PWD 响应
│   └── DataConnectionManager.cs  # 数据连接管理器，PASV/PORT 模式切换
├── Business/                 # 业务逻辑层
│   ├── TransferManager.cs    # 传输管理器，后台下载/上传、进度计算、速度跟踪
│   ├── ResumeManager.cs      # 断点续传管理器，进度持久化与恢复
│   └── FileListParser.cs     # 目录列表解析器，支持 Unix/Windows 两种格式
├── Data/                     # 数据层
│   └── DatabaseManager.cs    # MySQL 数据库管理器，自动建表和 CRUD 操作
├── Models/                   # 数据模型
│   ├── Enums.cs              # 枚举定义（传输方向、状态、连接状态、传输模式）
│   ├── FtpFileInfo.cs        # FTP 文件信息实体
│   ├── FtpResponse.cs        # FTP 响应实体
│   ├── TransferRecord.cs     # 传输记录实体（数据库持久化）
│   └── TransferTask.cs       # 传输任务实体（运行时状态）
├── Forms/                    # 表现层
│   ├── MainForm.cs           # 主窗口，双面板文件浏览 + 传输队列 + 日志
│   └── DatabaseConfigForm.cs # 数据库连接配置对话框
├── Program.cs                # 程序入口
├── appsettings.json          # 数据库连接配置
└── FtpClient.csproj          # 项目文件

FtpClient.Tests/              # 单元测试项目
├── Business/
│   └── FileListParserTests.cs
└── Protocol/
    └── ResponseParserTests.cs
```

## 架构设计

系统采用四层分层架构：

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

编辑 `FtpClient/appsettings.json` 配置 MySQL 连接信息：

```json
{
  "DatabaseSettings": {
    "Server": "localhost",
    "Port": 3306,
    "Database": "ftp_client",
    "Username": "root",
    "Password": ""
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

## 使用说明

1. **连接服务器** — 在顶部输入 FTP 服务器地址、端口、用户名和密码，点击"连接"按钮
2. **浏览文件** — 左侧面板浏览本地文件，右侧面板浏览远程文件，双击进入子目录
3. **下载文件** — 选中远程文件，点击"← 下载"按钮，文件下载到当前本地目录
4. **上传文件** — 选中本地文件，点击"上传 →"按钮，文件上传到当前远程目录
5. **断点续传** — 传输中断后，点击"恢复"按钮可从断点处继续传输
6. **取消传输** — 选中传输队列中的任务，点击"取消"按钮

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

## 许可证

本项目仅用于学习和教学目的。
