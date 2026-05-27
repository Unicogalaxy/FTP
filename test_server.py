#!/usr/bin/env python3
"""
FTP/FTPS 测试服务器
用于 FtpClient 项目的本地开发和测试

功能：
- 普通 FTP 模式（端口 2121）
- FTPS 显式加密模式（端口 2122，自签名证书）
- 预置测试目录结构和文件
- 支持断点续传（REST）
- 支持主动/被动模式
- 详细日志输出

使用方法：
    pip install pyftpdlib
    python test_server.py [--plain] [--tls] [--both]

默认同时启动 plain 和 tls 两个服务器。
"""

import os
import sys
import ssl
import argparse
import logging
import multiprocessing
import tempfile
import shutil
from pathlib import Path

from pyftpdlib.authorizers import DummyAuthorizer
from pyftpdlib.handlers import FTPHandler
from pyftpdlib.handlers.ftps.control import TLS_FTPHandler
from pyftpdlib.servers import FTPServer

# ============================================================
# 配置区
# ============================================================

PLAIN_PORT = 2121       # 普通 FTP 端口
TLS_PORT = 2122         # FTPS（显式 TLS）端口
PASSIVE_RANGE = (60000, 60100)  # 被动模式端口范围

# 测试账号
USERS = [
    {"username": "testuser", "password": "testpass", "perm": "elradfmw"},
    {"username": "readonly", "password": "readonly", "perm": "elr"},
    {"username": "upload",   "password": "upload",   "perm": "elradfmw"},
]

# 匿名访问（只读）
ALLOW_ANONYMOUS = True

# ============================================================
# 测试目录和文件生成
# ============================================================

def create_test_files(root_dir: str):
    """在 FTP 根目录下创建测试用的目录结构和文件"""
    root = Path(root_dir)

    # 目录结构
    dirs = [
        "documents",
        "documents/reports",
        "images",
        "data",
        "empty_folder",
    ]
    for d in dirs:
        (root / d).mkdir(parents=True, exist_ok=True)

    # 测试文件
    files = {
        "welcome.txt": "欢迎使用 FTP 测试服务器！\nWelcome to the FTP test server!\n",
        "documents/readme.md": "# 测试文档\n\n这是一个 Markdown 测试文件。\n",
        "documents/reports/2024-report.txt": "2024 年度报告\n" + "数据行\n" * 100,
        "data/sample.csv": "id,name,value\n" + "\n".join(
            f"{i},item_{i},{i * 3.14:.2f}" for i in range(1, 101)
        ) + "\n",
    }

    for filepath, content in files.items():
        (root / filepath).write_text(content, encoding="utf-8")

    # 生成一个较大的二进制文件（1MB），用于测试断点续传
    big_file = root / "data" / "bigfile.bin"
    if not big_file.exists():
        with open(big_file, "wb") as f:
            # 写入 1MB 的重复模式数据
            pattern = bytes(range(256)) * 4  # 1024 bytes
            for _ in range(1024):  # 1024 * 1024 = 1MB
                f.write(pattern)

    # 生成一个中等大小的文件（100KB）
    medium_file = root / "data" / "medium.dat"
    if not medium_file.exists():
        with open(medium_file, "wb") as f:
            f.write(os.urandom(100 * 1024))

    print(f"[Setup] 测试文件已创建于: {root_dir}")
    print(f"[Setup] 目录结构:")
    for d in sorted(root.rglob("*")):
        rel = d.relative_to(root)
        if d.is_file():
            size = d.stat().st_size
            print(f"  {rel}  ({size} bytes)")
        else:
            print(f"  {rel}/")


# ============================================================
# 自签名证书生成
# ============================================================

def generate_self_signed_cert(cert_dir: str):
    """生成自签名证书用于 FTPS 测试"""
    cert_file = os.path.join(cert_dir, "server.crt")
    key_file = os.path.join(cert_dir, "server.key")

    if os.path.exists(cert_file) and os.path.exists(key_file):
        print(f"[TLS] 使用已有证书: {cert_file}")
        return cert_file, key_file

    try:
        from cryptography import x509
        from cryptography.x509.oid import NameOID
        from cryptography.hazmat.primitives import hashes, serialization
        from cryptography.hazmat.primitives.asymmetric import rsa
        import datetime

        # 生成私钥
        key = rsa.generate_private_key(public_exponent=65537, key_size=2048)

        # 生成自签名证书
        subject = issuer = x509.Name([
            x509.NameAttribute(NameOID.COUNTRY_NAME, "CN"),
            x509.NameAttribute(NameOID.ORGANIZATION_NAME, "FTP Test"),
            x509.NameAttribute(NameOID.COMMON_NAME, "localhost"),
        ])

        cert = (
            x509.CertificateBuilder()
            .subject_name(subject)
            .issuer_name(issuer)
            .public_key(key.public_key())
            .serial_number(x509.random_serial_number())
            .not_valid_before(datetime.datetime.utcnow())
            .not_valid_after(datetime.datetime.utcnow() + datetime.timedelta(days=365))
            .add_extension(
                x509.SubjectAlternativeName([
                    x509.DNSName("localhost"),
                    x509.IPAddress(ipaddress_from_string("127.0.0.1")),
                ]),
                critical=False,
            )
            .sign(key, hashes.SHA256())
        )

        # 写入文件
        with open(key_file, "wb") as f:
            f.write(key.private_bytes(
                encoding=serialization.Encoding.PEM,
                format=serialization.PrivateFormat.TraditionalOpenSSL,
                encryption_algorithm=serialization.NoEncryption(),
            ))

        with open(cert_file, "wb") as f:
            f.write(cert.public_bytes(serialization.Encoding.PEM))

        print(f"[TLS] 自签名证书已生成: {cert_file}")
        return cert_file, key_file

    except ImportError:
        # 如果没有 cryptography 库，使用 openssl 命令行
        print("[TLS] 未安装 cryptography 库，尝试使用 openssl CLI...")
        import subprocess
        result = subprocess.run(
            [
                "openssl", "req", "-x509", "-newkey", "rsa:2048",
                "-keyout", key_file, "-out", cert_file,
                "-days", "365", "-nodes",
                "-subj", "/CN=localhost/O=FTP Test/C=CN",
            ],
            capture_output=True, text=True
        )
        if result.returncode == 0:
            print(f"[TLS] 自签名证书已生成（openssl）: {cert_file}")
            return cert_file, key_file
        else:
            print(f"[TLS] 错误: 无法生成证书。请安装 cryptography 库:")
            print(f"      pip install cryptography")
            print(f"      openssl 输出: {result.stderr}")
            return None, None


def ipaddress_from_string(addr: str):
    """辅助函数：将字符串转为 ipaddress 对象"""
    import ipaddress
    return ipaddress.IPv4Address(addr)


# ============================================================
# 服务器构建
# ============================================================

def build_authorizer(ftp_root: str) -> DummyAuthorizer:
    """构建用户授权器"""
    authorizer = DummyAuthorizer()

    for user in USERS:
        authorizer.add_user(
            user["username"],
            user["password"],
            ftp_root,
            perm=user["perm"],
        )

    if ALLOW_ANONYMOUS:
        authorizer.add_anonymous(ftp_root, perm="elr")

    return authorizer


def start_plain_server(ftp_root: str, port: int):
    """启动普通 FTP 服务器"""
    authorizer = build_authorizer(ftp_root)

    handler = FTPHandler
    handler.authorizer = authorizer
    handler.banner = "220 FTP Test Server (Plain) Ready"
    handler.passive_ports = range(*PASSIVE_RANGE)
    handler.permit_foreign_addresses = True

    server = FTPServer(("0.0.0.0", port), handler)
    server.max_cons = 50
    server.max_cons_per_ip = 10

    print(f"\n{'='*60}")
    print(f"  [Plain FTP] 启动于端口 {port}")
    print(f"  地址: ftp://localhost:{port}")
    print(f"  账号: testuser / testpass")
    print(f"        readonly / readonly  (只读)")
    print(f"        upload / upload")
    if ALLOW_ANONYMOUS:
        print(f"        anonymous (无密码，只读)")
    print(f"{'='*60}\n")

    server.serve_forever()


def start_tls_server(ftp_root: str, port: int, cert_file: str, key_file: str):
    """启动 FTPS（显式 TLS）服务器"""
    authorizer = build_authorizer(ftp_root)

    handler = TLS_FTPHandler
    handler.authorizer = authorizer
    handler.banner = "220 FTPS Test Server (Explicit TLS) Ready"
    handler.passive_ports = range(*PASSIVE_RANGE)
    handler.permit_foreign_addresses = True

    # TLS 配置
    handler.certfile = cert_file
    handler.keyfile = key_file
    handler.tls_control_required = False  # 不强制控制连接 TLS（允许测试 AUTH TLS 流程）
    handler.tls_data_required = False     # 不强制数据连接 TLS

    server = FTPServer(("0.0.0.0", port), handler)
    server.max_cons = 50
    server.max_cons_per_ip = 10

    print(f"\n{'='*60}")
    print(f"  [FTPS] 启动于端口 {port}")
    print(f"  地址: ftps://localhost:{port}")
    print(f"  模式: 显式 TLS (AUTH TLS)")
    print(f"  证书: {cert_file}")
    print(f"  账号: 同 Plain FTP")
    print(f"{'='*60}\n")

    server.serve_forever()


# ============================================================
# 入口
# ============================================================

def main():
    parser = argparse.ArgumentParser(description="FTP/FTPS 测试服务器")
    parser.add_argument("--plain", action="store_true", help="仅启动普通 FTP")
    parser.add_argument("--tls", action="store_true", help="仅启动 FTPS")
    parser.add_argument("--both", action="store_true", default=True, help="同时启动 (默认)")
    parser.add_argument("--port", type=int, default=PLAIN_PORT, help=f"普通 FTP 端口 (默认 {PLAIN_PORT})")
    parser.add_argument("--tls-port", type=int, default=TLS_PORT, help=f"FTPS 端口 (默认 {TLS_PORT})")
    parser.add_argument("--root", type=str, default=None, help="FTP 根目录 (默认使用临时目录)")
    parser.add_argument("--keep-root", action="store_true", help="退出时不删除 FTP 根目录")
    args = parser.parse_args()

    # 如果指定了 --plain 或 --tls，关闭 --both
    if args.plain or args.tls:
        args.both = False

    # 设置日志
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(message)s")

    # 准备 FTP 根目录
    if args.root:
        ftp_root = os.path.abspath(args.root)
        os.makedirs(ftp_root, exist_ok=True)
        cleanup_root = False
    else:
        ftp_root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "ftp_test_root")
        os.makedirs(ftp_root, exist_ok=True)
        cleanup_root = not args.keep_root

    # 创建测试文件
    create_test_files(ftp_root)

    # 证书目录
    cert_dir = os.path.join(os.path.dirname(os.path.abspath(__file__)), "certs")
    os.makedirs(cert_dir, exist_ok=True)

    run_plain = args.plain or args.both
    run_tls = args.tls or args.both

    # 如果需要 TLS，生成证书
    cert_file = key_file = None
    if run_tls:
        cert_file, key_file = generate_self_signed_cert(cert_dir)
        if not cert_file:
            print("[错误] 无法生成 TLS 证书，FTPS 服务器将不会启动。")
            run_tls = False

    threads = []

    try:
        if run_plain and run_tls:
            # 两个服务器用子进程分别启动（pyftpdlib 2.x 不支持同一进程多个 IOLoop）
            p_plain = multiprocessing.Process(
                target=start_plain_server,
                args=(ftp_root, args.port),
                daemon=True,
            )
            p_tls = multiprocessing.Process(
                target=start_tls_server,
                args=(ftp_root, args.tls_port, cert_file, key_file),
                daemon=True,
            )
            p_plain.start()
            p_tls.start()

            print("\n[提示] 按 Ctrl+C 停止所有服务器\n")

            p_plain.join()
            p_tls.join()

        elif run_plain:
            start_plain_server(ftp_root, args.port)

        elif run_tls:
            start_tls_server(ftp_root, args.tls_port, cert_file, key_file)

    except KeyboardInterrupt:
        print("\n\n[停止] 服务器已关闭。")
    finally:
        if cleanup_root and not args.keep_root and args.root is None:
            # 默认不清理，方便反复使用
            pass


if __name__ == "__main__":
    main()
