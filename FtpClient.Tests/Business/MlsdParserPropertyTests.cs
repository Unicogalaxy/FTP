// Feature: protocol-and-ux-enhancements
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Business;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// MlsdParser 属性测试
    /// 验证 MLSD 解析器的正确性属性
    /// </summary>
    public class MlsdParserPropertyTests
    {
        #region Generators

        /// <summary>
        /// 生成合法的 MLSD 文件名（不含换行、不为 "." 或 ".."、不为空、不含分号）
        /// </summary>
        private static Gen<string> ValidFileNameGen()
        {
            return Gen.Elements(
                "readme.txt", "report.pdf", "data.csv", "image.png",
                "文件.doc", "テスト.zip", "my file.txt", "archive (1).tar.gz",
                "hello world", "notes", "folder name", "日志.log",
                ".hidden", "file.name.ext", "123", "a", "test file"
            ).Where(n => n != "." && n != "..");
        }

        /// <summary>
        /// 生成单行 MLSD 条目（facts + 空格 + 文件名）
        /// </summary>
        private static Gen<string> MlsdLineGen(string fileName)
        {
            var typeGen = Gen.Elements("file", "dir");
            var sizeGen = Gen.Choose(0, 999999);

            return from type in typeGen
                   from size in sizeGen
                   select $"type={type};size={size}; {fileName}";
        }

        /// <summary>
        /// 生成 dot 条目行（"." 或 ".."）
        /// </summary>
        private static Gen<string> DotEntryLineGen()
        {
            return Gen.Elements(
                "type=cdir;modify=20240101120000; .",
                "type=pdir;modify=20240101120000; ..",
                "type=dir; .",
                "type=dir; .."
            );
        }

        /// <summary>
        /// 生成随机 MLSD fact 对数组（Property 3 用）
        /// 始终包含 type fact，可选 size/modify/perm
        /// </summary>
        private static Gen<(string key, string value)[]> GenerateFactPairsForProperty3()
        {
            var typeGen = Gen.Elements("file", "dir");
            var sizeGen = Gen.Choose(0, 999999999).Select(s => s.ToString());
            var permGen = Gen.Elements("r", "rw", "rwce", "adfrlw", "cmps");
            var modifyGen = from year in Gen.Choose(2000, 2030)
                            from month in Gen.Choose(1, 12)
                            from day in Gen.Choose(1, 28)
                            from hour in Gen.Choose(0, 23)
                            from minute in Gen.Choose(0, 59)
                            from second in Gen.Choose(0, 59)
                            select $"{year:D4}{month:D2}{day:D2}{hour:D2}{minute:D2}{second:D2}";

            return from type in typeGen
                   from includeSize in Arb.Default.Bool().Generator
                   from size in sizeGen
                   from includeModify in Arb.Default.Bool().Generator
                   from modify in modifyGen
                   from includePerm in Arb.Default.Bool().Generator
                   from perm in permGen
                   let facts = BuildFactArrayHelper(
                       new List<(string, string)> { ("type", type) },
                       includeSize, ("size", size),
                       includeModify, ("modify", modify),
                       includePerm, ("perm", perm))
                   select facts;
        }

        /// <summary>
        /// 从 fact 对数组和文件名构建 MLSD 行
        /// 格式: "key1=value1;key2=value2; filename"
        /// </summary>
        private static string BuildMlsdLineFromFacts((string key, string value)[] facts, string name)
        {
            var factsPart = string.Join(";", facts.Select(f => $"{f.key}={f.value}"));
            return $"{factsPart}; {name}";
        }

        /// <summary>
        /// 根据条件构建 fact 数组
        /// </summary>
        private static (string key, string value)[] BuildFactArrayHelper(
            List<(string, string)> baseFacts,
            bool includeSize, (string, string) sizeFact,
            bool includeModify, (string, string) modifyFact,
            bool includePerm, (string, string) permFact)
        {
            if (includeSize) baseFacts.Add(sizeFact);
            if (includeModify) baseFacts.Add(modifyFact);
            if (includePerm) baseFacts.Add(permFact);
            return baseFacts.ToArray();
        }

        /// <summary>
        /// 根据可选参数构建 fact 列表
        /// </summary>
        private static (string key, string value)[] BuildFactListHelper(
            string type, string? size, string? modify, string? perm)
        {
            var facts = new List<(string, string)> { ("type", type) };
            if (size != null) facts.Add(("size", size));
            if (modify != null) facts.Add(("modify", modify));
            if (perm != null) facts.Add(("perm", perm));
            return facts.ToArray();
        }

        #endregion

        #region Property 3: MLSD line parsing preserves facts and entry name

        /// <summary>
        /// Property 3a: ParseLine extracts the exact entry name from a valid MLSD line.
        /// For any valid MLSD line with random facts and a filename, the parsed result
        /// SHALL have the exact same filename.
        /// **Validates: Requirements 3.2, 3.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property ParseLine_PreservesEntryName()
        {
            var gen = from facts in GenerateFactPairsForProperty3()
                      from name in ValidFileNameGen()
                      let line = BuildMlsdLineFromFacts(facts, name)
                      select (line, name);

            return Prop.ForAll(Arb.From(gen), tuple =>
            {
                var result = MlsdParser.ParseLine(tuple.line);
                return (result != null && result.Name == tuple.name).Label(
                    $"Line: \"{tuple.line}\" => Expected name: \"{tuple.name}\", Got: \"{result?.Name}\"");
            });
        }

        /// <summary>
        /// Property 3b: ParseLine extracts the correct size fact value.
        /// For any valid MLSD line containing a size fact, the parsed FtpFileInfo.Size
        /// SHALL equal the generated size value. When size fact is absent, Size SHALL be 0.
        /// **Validates: Requirements 3.2, 3.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property ParseLine_PreservesSizeFact()
        {
            var gen = from size in Gen.Choose(0, 999999999)
                      from includeSize in Arb.Default.Bool().Generator
                      from name in ValidFileNameGen()
                      let facts = includeSize
                          ? new[] { ("type", "file"), ("size", size.ToString()) }
                          : new[] { ("type", "file") }
                      let line = BuildMlsdLineFromFacts(facts, name)
                      let expectedSize = includeSize ? (long)size : 0L
                      select (line, expectedSize);

            return Prop.ForAll(Arb.From(gen), tuple =>
            {
                var result = MlsdParser.ParseLine(tuple.line);
                return (result != null && result.Size == tuple.expectedSize).Label(
                    $"Line: \"{tuple.line}\" => Expected size: {tuple.expectedSize}, Got: {result?.Size}");
            });
        }

        /// <summary>
        /// Property 3c: ParseLine extracts the correct perm fact value.
        /// For any valid MLSD line containing a perm fact, the parsed FtpFileInfo.Permissions
        /// SHALL equal the generated perm value. When perm fact is absent, Permissions SHALL be "".
        /// **Validates: Requirements 3.2, 3.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property ParseLine_PreservesPermFact()
        {
            var permChars = "adfrlwcemps";
            var permGen = Gen.Choose(1, permChars.Length)
                .SelectMany(len => Gen.ArrayOf(len, Gen.Elements(permChars.ToCharArray())))
                .Select(chars => new string(chars));

            var gen = from perm in permGen
                      from includePerm in Arb.Default.Bool().Generator
                      from name in ValidFileNameGen()
                      let facts = includePerm
                          ? new[] { ("type", "file"), ("perm", perm) }
                          : new[] { ("type", "file") }
                      let line = BuildMlsdLineFromFacts(facts, name)
                      let expectedPerm = includePerm ? perm : ""
                      select (line, expectedPerm);

            return Prop.ForAll(Arb.From(gen), tuple =>
            {
                var result = MlsdParser.ParseLine(tuple.line);
                return (result != null && result.Permissions == tuple.expectedPerm).Label(
                    $"Line: \"{tuple.line}\" => Expected perm: \"{tuple.expectedPerm}\", Got: \"{result?.Permissions}\"");
            });
        }

        /// <summary>
        /// Property 3d: ParseLine extracts the correct modify timestamp.
        /// For any valid MLSD line containing a modify fact with a valid timestamp,
        /// the parsed FtpFileInfo.LastModified SHALL equal the generated DateTime.
        /// When modify fact is absent, LastModified SHALL be DateTime.MinValue.
        /// **Validates: Requirements 3.2, 3.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property ParseLine_PreservesModifyFact()
        {
            var dateGen = from year in Gen.Choose(1000, 9999)
                          from month in Gen.Choose(1, 12)
                          from day in Gen.Choose(1, 28) // Avoid invalid day/month combos
                          from hour in Gen.Choose(0, 23)
                          from minute in Gen.Choose(0, 59)
                          from second in Gen.Choose(0, 59)
                          select new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc);

            var gen = from dt in dateGen
                      from includeModify in Arb.Default.Bool().Generator
                      from name in ValidFileNameGen()
                      let timestamp = dt.ToString("yyyyMMddHHmmss")
                      let facts = includeModify
                          ? new[] { ("type", "file"), ("modify", timestamp) }
                          : new[] { ("type", "file") }
                      let line = BuildMlsdLineFromFacts(facts, name)
                      let expectedDt = includeModify ? dt : DateTime.MinValue
                      select (line, expectedDt);

            return Prop.ForAll(Arb.From(gen), tuple =>
            {
                var result = MlsdParser.ParseLine(tuple.line);
                return (result != null && result.LastModified == tuple.expectedDt).Label(
                    $"Line: \"{tuple.line}\" => Expected modify: {tuple.expectedDt}, Got: {result?.LastModified}");
            });
        }

        /// <summary>
        /// Property 3e: ParseLine preserves ALL facts simultaneously.
        /// For any valid MLSD line with a random combination of type, size, modify, and perm facts,
        /// parsing SHALL extract all present facts with correct values and use defaults for absent facts.
        /// **Validates: Requirements 3.2, 3.3**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property ParseLine_PreservesAllFactsSimultaneously()
        {
            var gen = from size in Gen.Choose(0, 999999999)
                      from includeSize in Arb.Default.Bool().Generator
                      from perm in Gen.Elements("r", "rw", "rwce", "adfrlw", "cmps")
                      from includePerm in Arb.Default.Bool().Generator
                      from year in Gen.Choose(2000, 2030)
                      from month in Gen.Choose(1, 12)
                      from day in Gen.Choose(1, 28)
                      from hour in Gen.Choose(0, 23)
                      from minute in Gen.Choose(0, 59)
                      from second in Gen.Choose(0, 59)
                      from includeModify in Arb.Default.Bool().Generator
                      from name in ValidFileNameGen()
                      let dt = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc)
                      let timestamp = dt.ToString("yyyyMMddHHmmss")
                      let factList = BuildFactListHelper("file", includeSize ? size.ToString() : null, includeModify ? timestamp : null, includePerm ? perm : null)
                      let line = BuildMlsdLineFromFacts(factList, name)
                      select (line, name, expectedSize: includeSize ? (long)size : 0L,
                              expectedDt: includeModify ? dt : DateTime.MinValue,
                              expectedPerm: includePerm ? perm : "");

            return Prop.ForAll(Arb.From(gen), tuple =>
            {
                var result = MlsdParser.ParseLine(tuple.line);
                if (result == null)
                    return false.Label($"ParseLine returned null for: \"{tuple.line}\"");

                var nameOk = result.Name == tuple.name;
                var sizeOk = result.Size == tuple.expectedSize;
                var modifyOk = result.LastModified == tuple.expectedDt;
                var permOk = result.Permissions == tuple.expectedPerm;

                return (nameOk && sizeOk && modifyOk && permOk).Label(
                    $"Line: \"{tuple.line}\" => " +
                    $"Name: {(nameOk ? "OK" : $"expected \"{tuple.name}\" got \"{result.Name}\"")}, " +
                    $"Size: {(sizeOk ? "OK" : $"expected {tuple.expectedSize} got {result.Size}")}, " +
                    $"Modify: {(modifyOk ? "OK" : $"expected {tuple.expectedDt} got {result.LastModified}")}, " +
                    $"Perm: {(permOk ? "OK" : $"expected \"{tuple.expectedPerm}\" got \"{result.Permissions}\"")}");
            });
        }

        #endregion

        #region Property 4: MLSD type classification

        /// <summary>
        /// Property 4a: type=dir/cdir/pdir → IsDirectory=true
        /// 对于任意文件名，当 type fact 为 dir、cdir 或 pdir 时，解析结果的 IsDirectory 应为 true
        /// **Validates: Requirements 3.4, 3.5**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property TypeDir_Cdir_Pdir_ShouldBeDirectory()
        {
            var directoryTypes = new[] { "dir", "cdir", "pdir" };
            var typeGen = Gen.Elements(directoryTypes);
            var nameGen = ValidFileNameGen();

            return Prop.ForAll(Arb.From(typeGen), Arb.From(nameGen), (type, name) =>
            {
                var line = $"type={type}; {name}";
                var result = MlsdParser.ParseLine(line);

                return (result != null && result.IsDirectory).Label(
                    $"type={type} with name=\"{name}\" should produce IsDirectory=true, got: {(result == null ? "null" : result.IsDirectory.ToString())}");
            });
        }

        /// <summary>
        /// Property 4b: type=file → IsDirectory=false
        /// 对于任意文件名，当 type fact 为 file 时，解析结果的 IsDirectory 应为 false
        /// **Validates: Requirements 3.4, 3.5**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property TypeFile_ShouldNotBeDirectory()
        {
            var nameGen = ValidFileNameGen();

            return Prop.ForAll(Arb.From(nameGen), name =>
            {
                var line = $"type=file; {name}";
                var result = MlsdParser.ParseLine(line);

                return (result != null && !result.IsDirectory).Label(
                    $"type=file with name=\"{name}\" should produce IsDirectory=false, got: {(result == null ? "null" : result.IsDirectory.ToString())}");
            });
        }

        /// <summary>
        /// Property 4c: type classification is case-insensitive
        /// 对于 dir/cdir/pdir/file 的任意大小写变体，类型分类结果应保持一致
        /// **Validates: Requirements 3.4, 3.5**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property TypeClassification_IsCaseInsensitive()
        {
            var dirTypes = new[] { "dir", "Dir", "DIR", "cdir", "CDIR", "Cdir", "pdir", "PDIR", "Pdir" };
            var fileTypes = new[] { "file", "File", "FILE" };

            var dirTypeGen = Gen.Elements(dirTypes);
            var fileTypeGen = Gen.Elements(fileTypes);
            var testCaseGen = Gen.OneOf(
                dirTypeGen.Select(t => (type: t, expectedIsDir: true)),
                fileTypeGen.Select(t => (type: t, expectedIsDir: false)));

            return Prop.ForAll(Arb.From(testCaseGen), item =>
            {
                var line = $"type={item.type}; testfile.txt";
                var result = MlsdParser.ParseLine(line);

                return (result != null && result.IsDirectory == item.expectedIsDir).Label(
                    $"type={item.type} should produce IsDirectory={item.expectedIsDir}, got: {(result == null ? "null" : result.IsDirectory.ToString())}");
            });
        }

        #endregion

        #region Property 5: MLSD filters dot entries

        /// <summary>
        /// Property 5a: MLSD 响应中的 "." 和 ".." 条目不出现在解析结果中
        /// 对于任意包含 dot 条目的 MLSD 响应，解析结果中不应包含名为 "." 或 ".." 的条目
        /// **Validates: Requirements 3.7**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Parse_NeverContainsDotOrDotDotEntries()
        {
            // 生成一组正常文件名
            var normalNamesGen = Gen.ListOf(Gen.Choose(1, 5).SelectMany(n =>
                Gen.ListOf(n, ValidFileNameGen()))).Select(l => l.SelectMany(x => x).ToList());

            var testGen = from normalNames in Gen.ListOf(Gen.Choose(1, 4).SelectMany(n =>
                              Gen.ListOf(n, ValidFileNameGen()))).Select(l => l.SelectMany(x => x).Distinct().ToList())
                          from dotCount in Gen.Choose(1, 3)
                          from dotLines in Gen.ListOf(dotCount, DotEntryLineGen())
                          select (normalNames, dotLines);

            return Prop.ForAll(Arb.From(testGen), tuple =>
            {
                var (normalNames, dotLines) = tuple;

                // 为正常文件名生成 MLSD 行
                var normalLines = normalNames.Select(name => $"type=file;size=100; {name}").ToList();

                // 混合正常行和 dot 行
                var allLines = new List<string>();
                allLines.AddRange(dotLines);
                allLines.AddRange(normalLines);

                var mlsdData = string.Join("\r\n", allLines);
                var result = MlsdParser.Parse(mlsdData);

                // 验证结果中不包含 "." 或 ".."
                var hasDot = result.Any(f => f.Name == "." || f.Name == "..");
                return (!hasDot).Label(
                    $"Result should not contain '.' or '..' entries, but found: [{string.Join(", ", result.Where(f => f.Name == "." || f.Name == "..").Select(f => f.Name))}]");
            });
        }

        /// <summary>
        /// Property 5b: MLSD 响应中非 dot 条目在过滤后完整保留
        /// 对于任意 MLSD 响应，所有非 "." 非 ".." 的有效条目都应出现在解析结果中
        /// **Validates: Requirements 3.7**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Parse_PreservesAllNonDotEntries()
        {
            var testGen = from nameCount in Gen.Choose(1, 5)
                          from names in Gen.ListOf(nameCount, ValidFileNameGen())
                              .Select(l => l.Distinct().ToList())
                          from includeDot in Arb.Default.Bool().Generator
                          from includeDotDot in Arb.Default.Bool().Generator
                          select (names, includeDot, includeDotDot);

            return Prop.ForAll(Arb.From(testGen), tuple =>
            {
                var (names, includeDot, includeDotDot) = tuple;

                var lines = new List<string>();

                // 添加正常条目
                foreach (var name in names)
                {
                    lines.Add($"type=file;size=200; {name}");
                }

                // 可选添加 dot 条目
                if (includeDot)
                    lines.Add("type=cdir;modify=20240101120000; .");
                if (includeDotDot)
                    lines.Add("type=pdir;modify=20240101120000; ..");

                var mlsdData = string.Join("\r\n", lines);
                var result = MlsdParser.Parse(mlsdData);

                // 所有正常文件名都应在结果中
                var resultNames = result.Select(f => f.Name).ToHashSet();
                var allPreserved = names.All(n => resultNames.Contains(n));

                return allPreserved.Label(
                    $"Expected all non-dot names preserved. Missing: [{string.Join(", ", names.Where(n => !resultNames.Contains(n)))}]");
            });
        }

        /// <summary>
        /// Property 5c: 解析结果数量等于非 dot 条目数
        /// 对于任意 MLSD 响应，解析结果数量应恰好等于非 "." 非 ".." 的有效行数
        /// **Validates: Requirements 3.7**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Parse_ResultCount_EqualsNonDotEntryCount()
        {
            var testGen = from nameCount in Gen.Choose(0, 6)
                          from names in Gen.ListOf(nameCount, ValidFileNameGen())
                              .Select(l => l.Distinct().ToList())
                          from dotEntryCount in Gen.Choose(0, 3)
                          from dotLines in Gen.ListOf(dotEntryCount, DotEntryLineGen())
                          select (names, dotLines);

            return Prop.ForAll(Arb.From(testGen), tuple =>
            {
                var (names, dotLines) = tuple;

                var lines = new List<string>();

                foreach (var name in names)
                {
                    lines.Add($"type=file;size=50; {name}");
                }
                lines.AddRange(dotLines);

                var mlsdData = string.Join("\r\n", lines);
                var result = MlsdParser.Parse(mlsdData);

                // 结果数量应等于非 dot 文件名数
                var expectedCount = names.Count;
                return (result.Count == expectedCount).Label(
                    $"Expected {expectedCount} entries but got {result.Count}. Names: [{string.Join(", ", names)}], Result: [{string.Join(", ", result.Select(r => r.Name))}]");
            });
        }

        #endregion
    }
}
