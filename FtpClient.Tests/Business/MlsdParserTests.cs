using FtpClient.Business;
using FtpClient.Models;
using Xunit;

namespace FtpClient.Tests.Business
{
    public class MlsdParserTests
    {
        [Fact]
        public void Parse_EmptyInput_ReturnsEmptyList()
        {
            var result = MlsdParser.Parse("");
            Assert.Empty(result);
        }

        [Fact]
        public void Parse_NullInput_ReturnsEmptyList()
        {
            var result = MlsdParser.Parse(null!);
            Assert.Empty(result);
        }

        [Fact]
        public void Parse_WhitespaceInput_ReturnsEmptyList()
        {
            var result = MlsdParser.Parse("   \r\n  ");
            Assert.Empty(result);
        }

        [Fact]
        public void Parse_SingleFileLine_ReturnsOneFileEntry()
        {
            var mlsd = "type=file;size=1024;modify=20240115103000;perm=r; readme.txt";
            var result = MlsdParser.Parse(mlsd);

            Assert.Single(result);
            var file = result[0];
            Assert.Equal("readme.txt", file.Name);
            Assert.Equal(1024, file.Size);
            Assert.False(file.IsDirectory);
            Assert.Equal("r", file.Permissions);
            Assert.Equal(new DateTime(2024, 1, 15, 10, 30, 0, DateTimeKind.Utc), file.LastModified);
        }

        [Fact]
        public void Parse_DirectoryLine_ReturnsDirectoryEntry()
        {
            var mlsd = "type=dir;modify=20240101120000; documents";
            var result = MlsdParser.Parse(mlsd);

            Assert.Single(result);
            var dir = result[0];
            Assert.Equal("documents", dir.Name);
            Assert.True(dir.IsDirectory);
            Assert.Equal(0, dir.Size);
        }

        [Fact]
        public void Parse_CdirAndPdir_MarkedAsDirectory()
        {
            var mlsd = "type=cdir;modify=20240101120000; .\r\ntype=pdir;modify=20240101120000; ..";
            var result = MlsdParser.Parse(mlsd);

            // "." and ".." should be filtered out
            Assert.Empty(result);
        }

        [Fact]
        public void Parse_FiltersDotEntries()
        {
            var mlsd = "type=cdir;modify=20240101120000; .\r\n" +
                       "type=pdir;modify=20240101120000; ..\r\n" +
                       "type=file;size=500; test.txt";
            var result = MlsdParser.Parse(mlsd);

            Assert.Single(result);
            Assert.Equal("test.txt", result[0].Name);
        }

        [Fact]
        public void Parse_MissingFacts_UsesDefaults()
        {
            // Only type fact present, no size/modify/perm
            var mlsd = "type=file; myfile.dat";
            var result = MlsdParser.Parse(mlsd);

            Assert.Single(result);
            var file = result[0];
            Assert.Equal("myfile.dat", file.Name);
            Assert.Equal(0, file.Size);
            Assert.Equal(DateTime.MinValue, file.LastModified);
            Assert.Equal("", file.Permissions);
            Assert.False(file.IsDirectory);
        }

        [Fact]
        public void Parse_LineWithoutSpace_SkipsLine()
        {
            var mlsd = "type=file;size=100;noseparator\r\ntype=file;size=200; valid.txt";
            var result = MlsdParser.Parse(mlsd);

            // First line has no space separating facts from name -> parsed as "file;size=100;noseparator" is factsPart with no space
            // Actually "type=file;size=100;noseparator" has no space, so it should be skipped
            // Wait - let me reconsider. The line "type=file;size=100;noseparator" has no space at all, so IndexOf(' ') returns -1 -> skipped
            // The second line "type=file;size=200; valid.txt" is valid
            Assert.Single(result);
            Assert.Equal("valid.txt", result[0].Name);
        }

        [Fact]
        public void Parse_MultipleLines_ParsesAll()
        {
            var mlsd = "type=dir;modify=20240115103000; docs\r\n" +
                       "type=file;size=2048;modify=20231220140000;perm=rw; report.pdf\r\n" +
                       "type=file;size=512; notes.txt";
            var result = MlsdParser.Parse(mlsd);

            Assert.Equal(3, result.Count);
            Assert.Equal("docs", result[0].Name);
            Assert.True(result[0].IsDirectory);
            Assert.Equal("report.pdf", result[1].Name);
            Assert.Equal(2048, result[1].Size);
            Assert.Equal("rw", result[1].Permissions);
            Assert.Equal("notes.txt", result[2].Name);
        }

        [Fact]
        public void Parse_FilenameWithSpaces_PreservesFullName()
        {
            // The filename is everything after the first space following facts
            var mlsd = "type=file;size=100; my file name.txt";
            var result = MlsdParser.Parse(mlsd);

            Assert.Single(result);
            Assert.Equal("my file name.txt", result[0].Name);
        }

        [Fact]
        public void ParseModifyTimestamp_ValidTimestamp_ReturnsUtcDateTime()
        {
            var dt = MlsdParser.ParseModifyTimestamp("20240115103045");
            Assert.Equal(new DateTime(2024, 1, 15, 10, 30, 45, DateTimeKind.Utc), dt);
            Assert.Equal(DateTimeKind.Utc, dt.Kind);
        }

        [Fact]
        public void ParseModifyTimestamp_ShortTimestamp_ReturnsMinValue()
        {
            var dt = MlsdParser.ParseModifyTimestamp("20240115");
            Assert.Equal(DateTime.MinValue, dt);
        }

        [Fact]
        public void ParseModifyTimestamp_EmptyString_ReturnsMinValue()
        {
            var dt = MlsdParser.ParseModifyTimestamp("");
            Assert.Equal(DateTime.MinValue, dt);
        }

        [Fact]
        public void ParseModifyTimestamp_InvalidChars_ReturnsMinValue()
        {
            var dt = MlsdParser.ParseModifyTimestamp("2024ABCD103045");
            Assert.Equal(DateTime.MinValue, dt);
        }

        [Fact]
        public void ParseLine_TypeCaseInsensitive()
        {
            // type=DIR should still be recognized as directory
            var result = MlsdParser.ParseLine("type=DIR;size=0; folder");
            Assert.NotNull(result);
            Assert.True(result!.IsDirectory);
        }

        [Fact]
        public void ParseLine_FactKeyCaseInsensitive()
        {
            // SIZE and MODIFY should be recognized
            var result = MlsdParser.ParseLine("type=file;SIZE=999;MODIFY=20240101000000; test.bin");
            Assert.NotNull(result);
            Assert.Equal(999, result!.Size);
            Assert.Equal(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), result.LastModified);
        }
    }
}
