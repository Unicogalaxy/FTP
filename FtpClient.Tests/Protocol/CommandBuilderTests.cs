using System.Text;
using FtpClient.Protocol;

namespace FtpClient.Tests.Protocol;

public class CommandBuilderTests
{
    private const string Crlf = "\r\n";

    // ===== Task 2.2: USER、PASS、QUIT、CWD、PWD命令 =====

    [Fact]
    public void User_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.User("anonymous");
        Assert.Equal("USER anonymous\r\n", result);
    }

    [Fact]
    public void Pass_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Pass("password123");
        Assert.Equal("PASS password123\r\n", result);
    }

    [Fact]
    public void Quit_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Quit();
        Assert.Equal("QUIT\r\n", result);
    }

    [Fact]
    public void Cwd_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Cwd("/home/user");
        Assert.Equal("CWD /home/user\r\n", result);
    }

    [Fact]
    public void Pwd_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Pwd();
        Assert.Equal("PWD\r\n", result);
    }

    // ===== Task 2.3: LIST、RETR、STOR、REST、SIZE命令 =====

    [Fact]
    public void List_WithoutPath_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.List();
        Assert.Equal("LIST\r\n", result);
    }

    [Fact]
    public void List_WithPath_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.List("/pub/files");
        Assert.Equal("LIST /pub/files\r\n", result);
    }

    [Fact]
    public void List_WithNullPath_ReturnsListOnly()
    {
        string result = CommandBuilder.List(null);
        Assert.Equal("LIST\r\n", result);
    }

    [Fact]
    public void List_WithEmptyPath_ReturnsListOnly()
    {
        string result = CommandBuilder.List("");
        Assert.Equal("LIST\r\n", result);
    }

    [Fact]
    public void Retr_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Retr("readme.txt");
        Assert.Equal("RETR readme.txt\r\n", result);
    }

    [Fact]
    public void Stor_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Stor("upload.bin");
        Assert.Equal("STOR upload.bin\r\n", result);
    }

    [Fact]
    public void Rest_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Rest(1024);
        Assert.Equal("REST 1024\r\n", result);
    }

    [Fact]
    public void Rest_WithZeroOffset_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Rest(0);
        Assert.Equal("REST 0\r\n", result);
    }

    [Fact]
    public void Rest_WithLargeOffset_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Rest(9876543210L);
        Assert.Equal("REST 9876543210\r\n", result);
    }

    [Fact]
    public void Size_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Size("bigfile.zip");
        Assert.Equal("SIZE bigfile.zip\r\n", result);
    }

    // ===== Task 2.4: TYPE、PASV、PORT、SYST、ABOR命令 =====

    [Fact]
    public void Type_BinaryMode_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Type("I");
        Assert.Equal("TYPE I\r\n", result);
    }

    [Fact]
    public void Type_AsciiMode_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Type("A");
        Assert.Equal("TYPE A\r\n", result);
    }

    [Fact]
    public void Pasv_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Pasv();
        Assert.Equal("PASV\r\n", result);
    }

    [Fact]
    public void Port_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Port("192,168,1,100,4,1");
        Assert.Equal("PORT 192,168,1,100,4,1\r\n", result);
    }

    [Fact]
    public void Syst_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Syst();
        Assert.Equal("SYST\r\n", result);
    }

    [Fact]
    public void Abor_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Abor();
        Assert.Equal("ABOR\r\n", result);
    }

    [Fact]
    public void Appe_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Appe("resume.dat");
        Assert.Equal("APPE resume.dat\r\n", result);
    }

    // ===== FTPS TLS命令：AUTH TLS、PBSZ、PROT P/C =====

    [Fact]
    public void AuthTls_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.AuthTls();
        Assert.Equal("AUTH TLS\r\n", result);
    }

    [Fact]
    public void Pbsz_WithZero_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Pbsz(0);
        Assert.Equal("PBSZ 0\r\n", result);
    }

    [Fact]
    public void Pbsz_WithNonZeroValue_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Pbsz(1024);
        Assert.Equal("PBSZ 1024\r\n", result);
    }

    [Fact]
    public void ProtP_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.ProtP();
        Assert.Equal("PROT P\r\n", result);
    }

    [Fact]
    public void ProtC_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.ProtC();
        Assert.Equal("PROT C\r\n", result);
    }

    // ===== Task 2.5: CRLF结尾且长度不超过512字节验证 =====

    [Theory]
    [InlineData("USER test")]
    [InlineData("PASS secret")]
    [InlineData("QUIT")]
    [InlineData("CWD /path")]
    [InlineData("PWD")]
    [InlineData("LIST")]
    [InlineData("RETR file.txt")]
    [InlineData("STOR file.txt")]
    [InlineData("REST 0")]
    [InlineData("TYPE I")]
    [InlineData("PASV")]
    [InlineData("PORT 1,2,3,4,5,6")]
    [InlineData("SIZE file.txt")]
    [InlineData("SYST")]
    [InlineData("ABOR")]
    [InlineData("APPE file.txt")]
    [InlineData("AUTH TLS")]
    [InlineData("PBSZ 0")]
    [InlineData("PROT P")]
    [InlineData("PROT C")]
    public void AllCommands_EndWithCrlf(string _)
    {
        // Verify all commands from the builder end with CRLF
        var commands = new[]
        {
            CommandBuilder.User("test"),
            CommandBuilder.Pass("secret"),
            CommandBuilder.Quit(),
            CommandBuilder.Cwd("/path"),
            CommandBuilder.Pwd(),
            CommandBuilder.List(),
            CommandBuilder.List("/dir"),
            CommandBuilder.Retr("file.txt"),
            CommandBuilder.Stor("file.txt"),
            CommandBuilder.Rest(0),
            CommandBuilder.Type("I"),
            CommandBuilder.Pasv(),
            CommandBuilder.Port("1,2,3,4,5,6"),
            CommandBuilder.Size("file.txt"),
            CommandBuilder.Syst(),
            CommandBuilder.Abor(),
            CommandBuilder.Appe("file.txt"),
            CommandBuilder.AuthTls(),
            CommandBuilder.Pbsz(0),
            CommandBuilder.ProtP(),
            CommandBuilder.ProtC(),
        };

        foreach (var cmd in commands)
        {
            Assert.EndsWith(Crlf, cmd);
        }
    }

    [Fact]
    public void AllCommands_DoNotExceed512Bytes()
    {
        var commands = new[]
        {
            CommandBuilder.User("test"),
            CommandBuilder.Pass("secret"),
            CommandBuilder.Quit(),
            CommandBuilder.Cwd("/very/long/path/to/some/directory"),
            CommandBuilder.Pwd(),
            CommandBuilder.List("/some/path"),
            CommandBuilder.Retr("somefile.txt"),
            CommandBuilder.Stor("somefile.txt"),
            CommandBuilder.Rest(999999999999L),
            CommandBuilder.Type("I"),
            CommandBuilder.Pasv(),
            CommandBuilder.Port("192,168,1,100,200,100"),
            CommandBuilder.Size("somefile.txt"),
            CommandBuilder.Syst(),
            CommandBuilder.Abor(),
            CommandBuilder.Appe("somefile.txt"),
            CommandBuilder.AuthTls(),
            CommandBuilder.Pbsz(0),
            CommandBuilder.ProtP(),
            CommandBuilder.ProtC(),
        };

        foreach (var cmd in commands)
        {
            int byteLength = Encoding.ASCII.GetByteCount(cmd);
            Assert.True(byteLength <= 512, $"Command '{cmd.TrimEnd()}' exceeds 512 bytes ({byteLength} bytes)");
        }
    }

    [Fact]
    public void Command_ExceedingMaxLength_ThrowsArgumentException()
    {
        // Create a filename that would exceed 512 bytes
        string longFilename = new string('a', 510);
        Assert.Throws<ArgumentException>(() => CommandBuilder.Retr(longFilename));
    }

    // ===== Task 1.1: DELE、RMD、MKD、RNFR、RNTO命令 =====

    [Fact]
    public void Dele_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Dele("test.txt");
        Assert.Equal("DELE test.txt\r\n", result);
    }

    [Fact]
    public void Rmd_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Rmd("/home/user/dir");
        Assert.Equal("RMD /home/user/dir\r\n", result);
    }

    [Fact]
    public void Mkd_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Mkd("newdir");
        Assert.Equal("MKD newdir\r\n", result);
    }

    [Fact]
    public void Rnfr_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Rnfr("oldname.txt");
        Assert.Equal("RNFR oldname.txt\r\n", result);
    }

    [Fact]
    public void Rnto_ReturnsCorrectFormat()
    {
        string result = CommandBuilder.Rnto("newname.txt");
        Assert.Equal("RNTO newname.txt\r\n", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\n")]
    public void Dele_NullOrWhitespace_ThrowsArgumentException(string? input)
    {
        Assert.Throws<ArgumentException>(() => CommandBuilder.Dele(input!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\n")]
    public void Rmd_NullOrWhitespace_ThrowsArgumentException(string? input)
    {
        Assert.Throws<ArgumentException>(() => CommandBuilder.Rmd(input!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\n")]
    public void Mkd_NullOrWhitespace_ThrowsArgumentException(string? input)
    {
        Assert.Throws<ArgumentException>(() => CommandBuilder.Mkd(input!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\n")]
    public void Rnfr_NullOrWhitespace_ThrowsArgumentException(string? input)
    {
        Assert.Throws<ArgumentException>(() => CommandBuilder.Rnfr(input!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\n")]
    public void Rnto_NullOrWhitespace_ThrowsArgumentException(string? input)
    {
        Assert.Throws<ArgumentException>(() => CommandBuilder.Rnto(input!));
    }

    [Fact]
    public void Dele_ExceedingMaxLength_ThrowsArgumentException()
    {
        string longFilename = new string('a', 510);
        Assert.Throws<ArgumentException>(() => CommandBuilder.Dele(longFilename));
    }

    [Fact]
    public void Rmd_ExceedingMaxLength_ThrowsArgumentException()
    {
        string longDir = new string('a', 510);
        Assert.Throws<ArgumentException>(() => CommandBuilder.Rmd(longDir));
    }

    [Fact]
    public void Mkd_ExceedingMaxLength_ThrowsArgumentException()
    {
        string longDir = new string('a', 510);
        Assert.Throws<ArgumentException>(() => CommandBuilder.Mkd(longDir));
    }

    [Fact]
    public void Rnfr_ExceedingMaxLength_ThrowsArgumentException()
    {
        string longPath = new string('a', 510);
        Assert.Throws<ArgumentException>(() => CommandBuilder.Rnfr(longPath));
    }

    [Fact]
    public void Rnto_ExceedingMaxLength_ThrowsArgumentException()
    {
        string longPath = new string('a', 510);
        Assert.Throws<ArgumentException>(() => CommandBuilder.Rnto(longPath));
    }
}
