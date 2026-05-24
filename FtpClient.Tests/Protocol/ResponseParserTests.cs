using System.Text;
using FtpClient.Models;
using FtpClient.Protocol;

namespace FtpClient.Tests.Protocol;

public class ResponseParserTests
{
    // ===== Task 3.2: Parse() 单行响应解析 =====

    [Fact]
    public void Parse_SimpleWelcomeResponse_ReturnsCorrectCodeAndMessage()
    {
        var result = ResponseParser.Parse("220 Welcome to FTP server\r\n");

        Assert.Equal(220, result.Code);
        Assert.Equal("Welcome to FTP server", result.Message);
        Assert.False(result.IsMultiLine);
    }

    [Fact]
    public void Parse_LoginSuccess_ReturnsCode230()
    {
        var result = ResponseParser.Parse("230 Login successful.\r\n");

        Assert.Equal(230, result.Code);
        Assert.Equal("Login successful.", result.Message);
        Assert.False(result.IsMultiLine);
    }

    [Fact]
    public void Parse_AuthenticationFailed_ReturnsCode530()
    {
        var result = ResponseParser.Parse("530 Login incorrect.\r\n");

        Assert.Equal(530, result.Code);
        Assert.Equal("Login incorrect.", result.Message);
        Assert.False(result.IsMultiLine);
    }

    [Fact]
    public void Parse_MultiLineFirstLine_SetsIsMultiLine()
    {
        var result = ResponseParser.Parse("220-Welcome\r\n");

        Assert.Equal(220, result.Code);
        Assert.Equal("Welcome", result.Message);
        Assert.True(result.IsMultiLine);
    }

    [Fact]
    public void Parse_CodeOnly_ReturnsEmptyMessage()
    {
        var result = ResponseParser.Parse("200 \r\n");

        Assert.Equal(200, result.Code);
        Assert.Equal("", result.Message);
        Assert.False(result.IsMultiLine);
    }

    [Fact]
    public void Parse_MinimalCodeNoExtra_ReturnsCodeOnly()
    {
        // Just the 3 digits without space or message
        var result = ResponseParser.Parse("200");

        Assert.Equal(200, result.Code);
        Assert.Equal(string.Empty, result.Message);
        Assert.False(result.IsMultiLine);
    }

    [Fact]
    public void Parse_NullInput_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => ResponseParser.Parse(null!));
    }

    [Fact]
    public void Parse_EmptyInput_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => ResponseParser.Parse(""));
    }

    [Fact]
    public void Parse_TooShort_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => ResponseParser.Parse("22"));
    }

    [Fact]
    public void Parse_InvalidCode_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => ResponseParser.Parse("abc Invalid\r\n"));
    }

    [Fact]
    public void Parse_IsSuccess_TrueForCodes200to399()
    {
        var result200 = ResponseParser.Parse("200 OK\r\n");
        var result250 = ResponseParser.Parse("250 Directory changed\r\n");
        var result350 = ResponseParser.Parse("350 Restarting at offset\r\n");

        Assert.True(result200.IsSuccess);
        Assert.True(result250.IsSuccess);
        Assert.True(result350.IsSuccess);
    }

    [Fact]
    public void Parse_IsSuccess_FalseForErrorCodes()
    {
        var result450 = ResponseParser.Parse("450 File unavailable\r\n");
        var result550 = ResponseParser.Parse("550 No such file\r\n");

        Assert.False(result450.IsSuccess);
        Assert.False(result550.IsSuccess);
    }

    [Fact]
    public void Parse_IsPositivePreliminary_TrueForCodes100to199()
    {
        var result = ResponseParser.Parse("150 Opening data connection\r\n");
        Assert.True(result.IsPositivePreliminary);
    }

    [Fact]
    public void Parse_IsTransientError_TrueForCodes400to499()
    {
        var result = ResponseParser.Parse("421 Service not available\r\n");
        Assert.True(result.IsTransientError);
    }

    [Fact]
    public void Parse_IsPermanentError_TrueForCodes500to599()
    {
        var result = ResponseParser.Parse("550 File not found\r\n");
        Assert.True(result.IsPermanentError);
    }

    // ===== Task 3.3: ReadResponse() 多行响应处理 =====

    [Fact]
    public void ReadResponse_SingleLine_ReturnsResponse()
    {
        var reader = CreateReader("220 Welcome\r\n");

        var result = ResponseParser.ReadResponse(reader);

        Assert.Equal(220, result.Code);
        Assert.Equal("Welcome", result.Message);
        Assert.False(result.IsMultiLine);
    }

    [Fact]
    public void ReadResponse_MultiLine_ReadsUntilEndMarker()
    {
        string multiLineResponse =
            "220-Welcome to FTP server\r\n" +
            "220-Please login\r\n" +
            "220 Ready\r\n";

        var reader = CreateReader(multiLineResponse);
        var result = ResponseParser.ReadResponse(reader);

        Assert.Equal(220, result.Code);
        Assert.True(result.IsMultiLine);
        Assert.Contains("Welcome to FTP server", result.Message);
        Assert.Contains("Please login", result.Message);
        Assert.Contains("Ready", result.Message);
    }

    [Fact]
    public void ReadResponse_MultiLineWithIntermediateLines_ParsesCorrectly()
    {
        // Multi-line where intermediate lines don't start with the code
        string multiLineResponse =
            "211-Features:\r\n" +
            " EPRT\r\n" +
            " EPSV\r\n" +
            " MDTM\r\n" +
            "211 End\r\n";

        var reader = CreateReader(multiLineResponse);
        var result = ResponseParser.ReadResponse(reader);

        Assert.Equal(211, result.Code);
        Assert.True(result.IsMultiLine);
        Assert.Contains("Features:", result.Message);
        Assert.Contains("EPRT", result.Message);
        Assert.Contains("EPSV", result.Message);
        Assert.Contains("MDTM", result.Message);
        Assert.Contains("End", result.Message);
    }

    [Fact]
    public void ReadResponse_NullReader_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ResponseParser.ReadResponse(null!));
    }

    [Fact]
    public void ReadResponse_EmptyStream_ThrowsIOException()
    {
        var reader = CreateReader("");

        Assert.Throws<IOException>(() => ResponseParser.ReadResponse(reader));
    }

    [Fact]
    public void ReadResponse_MultiLineUnexpectedEndOfStream_ThrowsIOException()
    {
        // Multi-line response that ends abruptly without the terminating line
        string incompleteResponse =
            "220-Welcome\r\n" +
            "Some text\r\n";

        var reader = CreateReader(incompleteResponse);

        Assert.Throws<IOException>(() => ResponseParser.ReadResponse(reader));
    }

    // ===== Task 3.4: ParsePasvResponse() PASV响应解析 =====

    [Fact]
    public void ParsePasvResponse_StandardFormat_ReturnsCorrectIpAndPort()
    {
        string response = "227 Entering Passive Mode (192,168,1,100,4,1)";

        var (ip, port) = ResponseParser.ParsePasvResponse(response);

        Assert.Equal("192.168.1.100", ip);
        Assert.Equal(4 * 256 + 1, port); // 1025
    }

    [Fact]
    public void ParsePasvResponse_HighPort_CalculatesCorrectly()
    {
        // port = 200*256 + 100 = 51300
        string response = "227 Entering Passive Mode (10,0,0,1,200,100)";

        var (ip, port) = ResponseParser.ParsePasvResponse(response);

        Assert.Equal("10.0.0.1", ip);
        Assert.Equal(51300, port);
    }

    [Fact]
    public void ParsePasvResponse_Port21_CalculatesCorrectly()
    {
        // port = 0*256 + 21 = 21
        string response = "227 Entering Passive Mode (127,0,0,1,0,21)";

        var (ip, port) = ResponseParser.ParsePasvResponse(response);

        Assert.Equal("127.0.0.1", ip);
        Assert.Equal(21, port);
    }

    [Fact]
    public void ParsePasvResponse_MaxPort_CalculatesCorrectly()
    {
        // port = 255*256 + 255 = 65535
        string response = "227 Entering Passive Mode (192,168,0,1,255,255)";

        var (ip, port) = ResponseParser.ParsePasvResponse(response);

        Assert.Equal("192.168.0.1", ip);
        Assert.Equal(65535, port);
    }

    [Fact]
    public void ParsePasvResponse_NullInput_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => ResponseParser.ParsePasvResponse(null!));
    }

    [Fact]
    public void ParsePasvResponse_InvalidFormat_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => ResponseParser.ParsePasvResponse("227 No parentheses here"));
    }

    [Fact]
    public void ParsePasvResponse_EmptyInput_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => ResponseParser.ParsePasvResponse(""));
    }

    // ===== Task 3.5: ParsePwdResponse() PWD响应解析 =====

    [Fact]
    public void ParsePwdResponse_StandardFormat_ReturnsPath()
    {
        string response = "257 \"/home/user\" is current directory";

        string path = ResponseParser.ParsePwdResponse(response);

        Assert.Equal("/home/user", path);
    }

    [Fact]
    public void ParsePwdResponse_RootDirectory_ReturnsSlash()
    {
        string response = "257 \"/\" is current directory";

        string path = ResponseParser.ParsePwdResponse(response);

        Assert.Equal("/", path);
    }

    [Fact]
    public void ParsePwdResponse_WindowsPath_ReturnsPath()
    {
        string response = "257 \"C:\\Users\\test\" is current directory";

        string path = ResponseParser.ParsePwdResponse(response);

        Assert.Equal("C:\\Users\\test", path);
    }

    [Fact]
    public void ParsePwdResponse_PathWithSpaces_ReturnsPath()
    {
        string response = "257 \"/home/my folder/docs\" is current directory";

        string path = ResponseParser.ParsePwdResponse(response);

        Assert.Equal("/home/my folder/docs", path);
    }

    [Fact]
    public void ParsePwdResponse_NullInput_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => ResponseParser.ParsePwdResponse(null!));
    }

    [Fact]
    public void ParsePwdResponse_EmptyInput_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => ResponseParser.ParsePwdResponse(""));
    }

    [Fact]
    public void ParsePwdResponse_NoQuotes_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => ResponseParser.ParsePwdResponse("257 /home/user"));
    }

    [Fact]
    public void ParsePwdResponse_OnlyOpeningQuote_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => ResponseParser.ParsePwdResponse("257 \"/home/user"));
    }

    // ===== Helper Methods =====

    private static StreamReader CreateReader(string content)
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        return new StreamReader(stream);
    }
}
