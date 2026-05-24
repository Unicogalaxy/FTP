using FtpClient.Business;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    public class FileListParserTests
    {
        #region ParseUnixList Tests

        [Fact]
        public void ParseUnixList_EmptyInput_ReturnsEmptyList()
        {
            var result = FileListParser.ParseUnixList("");
            Assert.Empty(result);
        }

        [Fact]
        public void ParseUnixList_NullInput_ReturnsEmptyList()
        {
            var result = FileListParser.ParseUnixList(null!);
            Assert.Empty(result);
        }

        [Fact]
        public void ParseUnixList_WhitespaceOnly_ReturnsEmptyList()
        {
            var result = FileListParser.ParseUnixList("   \n   ");
            Assert.Empty(result);
        }

        [Fact]
        public void ParseUnixList_SkipsTotalLine()
        {
            var input = "total 4096\n-rw-r--r--   1 user group   123456 Dec 20 14:15 readme.txt";
            var result = FileListParser.ParseUnixList(input);
            Assert.Single(result);
            Assert.Equal("readme.txt", result[0].Name);
        }

        [Fact]
        public void ParseUnixList_ParsesFileEntry()
        {
            var input = "-rw-r--r--   1 user group   123456 Dec 20 14:15 readme.txt";
            var result = FileListParser.ParseUnixList(input);

            Assert.Single(result);
            var file = result[0];
            Assert.Equal("readme.txt", file.Name);
            Assert.Equal(123456, file.Size);
            Assert.False(file.IsDirectory);
            Assert.Equal("-rw-r--r--", file.Permissions);
            Assert.Equal(12, file.LastModified.Month);
            Assert.Equal(20, file.LastModified.Day);
        }

        [Fact]
        public void ParseUnixList_ParsesDirectoryEntry()
        {
            var input = "drwxr-xr-x   2 user group     4096 Jan 15 10:30 documents";
            var result = FileListParser.ParseUnixList(input);

            Assert.Single(result);
            var dir = result[0];
            Assert.Equal("documents", dir.Name);
            Assert.Equal(0, dir.Size); // Directories report size as 0
            Assert.True(dir.IsDirectory);
            Assert.Equal("drwxr-xr-x", dir.Permissions);
        }

        [Fact]
        public void ParseUnixList_ParsesMultipleEntries()
        {
            var input = "drwxr-xr-x   2 user group     4096 Jan 15 10:30 documents\n" +
                        "-rw-r--r--   1 user group   123456 Dec 20 14:15 readme.txt";
            var result = FileListParser.ParseUnixList(input);

            Assert.Equal(2, result.Count);
            Assert.True(result[0].IsDirectory);
            Assert.False(result[1].IsDirectory);
        }

        [Fact]
        public void ParseUnixList_FiltersDotEntries()
        {
            var input = "drwxr-xr-x   2 user group     4096 Jan 15 10:30 .\n" +
                        "drwxr-xr-x   2 user group     4096 Jan 15 10:30 ..\n" +
                        "-rw-r--r--   1 user group   123456 Dec 20 14:15 readme.txt";
            var result = FileListParser.ParseUnixList(input);

            Assert.Single(result);
            Assert.Equal("readme.txt", result[0].Name);
        }

        [Fact]
        public void ParseUnixList_ParsesSymbolicLink()
        {
            var input = "lrwxrwxrwx   1 user group       11 Jan 10 08:00 link -> target.txt";
            var result = FileListParser.ParseUnixList(input);

            Assert.Single(result);
            Assert.Equal("link", result[0].Name);
        }

        [Fact]
        public void ParseUnixList_ParsesDateWithYear()
        {
            var input = "-rw-r--r--   1 user group   5000 Mar  5  2023 old_file.txt";
            var result = FileListParser.ParseUnixList(input);

            Assert.Single(result);
            Assert.Equal(2023, result[0].LastModified.Year);
            Assert.Equal(3, result[0].LastModified.Month);
            Assert.Equal(5, result[0].LastModified.Day);
        }

        [Fact]
        public void ParseUnixList_HandlesFileNameWithSpaces()
        {
            var input = "-rw-r--r--   1 user group   1024 Jun  1 12:00 my file name.txt";
            var result = FileListParser.ParseUnixList(input);

            Assert.Single(result);
            Assert.Equal("my file name.txt", result[0].Name);
        }

        [Fact]
        public void ParseUnixList_HandlesCRLFLineEndings()
        {
            var input = "drwxr-xr-x   2 user group     4096 Jan 15 10:30 docs\r\n" +
                        "-rw-r--r--   1 user group   100 Feb 20 09:00 file.txt\r\n";
            var result = FileListParser.ParseUnixList(input);

            Assert.Equal(2, result.Count);
        }

        #endregion

        #region ParseWindowsList Tests

        [Fact]
        public void ParseWindowsList_EmptyInput_ReturnsEmptyList()
        {
            var result = FileListParser.ParseWindowsList("");
            Assert.Empty(result);
        }

        [Fact]
        public void ParseWindowsList_NullInput_ReturnsEmptyList()
        {
            var result = FileListParser.ParseWindowsList(null!);
            Assert.Empty(result);
        }

        [Fact]
        public void ParseWindowsList_ParsesDirectoryEntry()
        {
            var input = "01-15-24  10:30AM       <DIR>          documents";
            var result = FileListParser.ParseWindowsList(input);

            Assert.Single(result);
            var dir = result[0];
            Assert.Equal("documents", dir.Name);
            Assert.True(dir.IsDirectory);
            Assert.Equal(0, dir.Size);
            Assert.Equal(2024, dir.LastModified.Year);
            Assert.Equal(1, dir.LastModified.Month);
            Assert.Equal(15, dir.LastModified.Day);
            Assert.Equal(10, dir.LastModified.Hour);
            Assert.Equal(30, dir.LastModified.Minute);
        }

        [Fact]
        public void ParseWindowsList_ParsesFileEntry()
        {
            var input = "12-20-23  02:15PM              123456 readme.txt";
            var result = FileListParser.ParseWindowsList(input);

            Assert.Single(result);
            var file = result[0];
            Assert.Equal("readme.txt", file.Name);
            Assert.False(file.IsDirectory);
            Assert.Equal(123456, file.Size);
            Assert.Equal(2023, file.LastModified.Year);
            Assert.Equal(12, file.LastModified.Month);
            Assert.Equal(20, file.LastModified.Day);
            Assert.Equal(14, file.LastModified.Hour); // 2:15PM = 14:15
            Assert.Equal(15, file.LastModified.Minute);
        }

        [Fact]
        public void ParseWindowsList_ParsesMultipleEntries()
        {
            var input = "01-15-24  10:30AM       <DIR>          documents\n" +
                        "12-20-23  02:15PM              123456 readme.txt";
            var result = FileListParser.ParseWindowsList(input);

            Assert.Equal(2, result.Count);
            Assert.True(result[0].IsDirectory);
            Assert.False(result[1].IsDirectory);
        }

        [Fact]
        public void ParseWindowsList_FiltersDotEntries()
        {
            var input = "01-15-24  10:30AM       <DIR>          .\n" +
                        "01-15-24  10:30AM       <DIR>          ..\n" +
                        "12-20-23  02:15PM              123456 readme.txt";
            var result = FileListParser.ParseWindowsList(input);

            Assert.Single(result);
            Assert.Equal("readme.txt", result[0].Name);
        }

        [Fact]
        public void ParseWindowsList_Handles12AM()
        {
            var input = "06-01-24  12:00AM       <DIR>          midnight_folder";
            var result = FileListParser.ParseWindowsList(input);

            Assert.Single(result);
            Assert.Equal(0, result[0].LastModified.Hour); // 12:00AM = 0:00
        }

        [Fact]
        public void ParseWindowsList_Handles12PM()
        {
            var input = "06-01-24  12:00PM       <DIR>          noon_folder";
            var result = FileListParser.ParseWindowsList(input);

            Assert.Single(result);
            Assert.Equal(12, result[0].LastModified.Hour); // 12:00PM = 12:00
        }

        [Fact]
        public void ParseWindowsList_HandlesFileNameWithSpaces()
        {
            var input = "03-10-24  09:45AM              2048 my document file.txt";
            var result = FileListParser.ParseWindowsList(input);

            Assert.Single(result);
            Assert.Equal("my document file.txt", result[0].Name);
        }

        #endregion

        #region Parse (Auto-detect) Tests

        [Fact]
        public void Parse_EmptyInput_ReturnsEmptyList()
        {
            var result = FileListParser.Parse("");
            Assert.Empty(result);
        }

        [Fact]
        public void Parse_NullInput_ReturnsEmptyList()
        {
            var result = FileListParser.Parse(null!);
            Assert.Empty(result);
        }

        [Fact]
        public void Parse_DetectsUnixFormat_FileStarting()
        {
            var input = "-rw-r--r--   1 user group   123456 Dec 20 14:15 readme.txt";
            var result = FileListParser.Parse(input);

            Assert.Single(result);
            Assert.Equal("readme.txt", result[0].Name);
            Assert.False(result[0].IsDirectory);
        }

        [Fact]
        public void Parse_DetectsUnixFormat_DirectoryStarting()
        {
            var input = "drwxr-xr-x   2 user group     4096 Jan 15 10:30 documents";
            var result = FileListParser.Parse(input);

            Assert.Single(result);
            Assert.Equal("documents", result[0].Name);
            Assert.True(result[0].IsDirectory);
        }

        [Fact]
        public void Parse_DetectsUnixFormat_LinkStarting()
        {
            var input = "lrwxrwxrwx   1 user group       11 Jan 10 08:00 link -> target";
            var result = FileListParser.Parse(input);

            Assert.Single(result);
            Assert.Equal("link", result[0].Name);
        }

        [Fact]
        public void Parse_DetectsWindowsFormat()
        {
            var input = "01-15-24  10:30AM       <DIR>          documents\n" +
                        "12-20-23  02:15PM              123456 readme.txt";
            var result = FileListParser.Parse(input);

            Assert.Equal(2, result.Count);
        }

        [Fact]
        public void Parse_DetectsUnixFormat_WithTotalLine()
        {
            var input = "total 8192\ndrwxr-xr-x   2 user group     4096 Jan 15 10:30 docs";
            var result = FileListParser.Parse(input);

            Assert.Single(result);
            Assert.Equal("docs", result[0].Name);
        }

        #endregion
    }
}
