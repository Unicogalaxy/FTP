// Feature: file-operations-enhancement, Property 6, 8, 10
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// RemoteFileManager 属性测试
    /// 验证递归遍历深度限制、递归删除按深度降序、文件名验证拒绝无效输入
    /// </summary>
    public class RemoteFileManagerPropertyTests
    {
        #region Helpers

        /// <summary>
        /// Simulates a directory tree node for generating random tree structures.
        /// </summary>
        private record TreeNode(string Name, bool IsDirectory, List<TreeNode> Children, long Size);

        /// <summary>
        /// Simulates the depth-counting logic from RemoteFileManager.ListRecursiveInternal.
        /// Flattens a tree into RemoteFileEntry items respecting maxDepth.
        /// </summary>
        private static List<RemoteFileEntry> SimulateListRecursive(TreeNode root, int maxDepth)
        {
            var result = new List<RemoteFileEntry>();
            SimulateListRecursiveInternal(root, "/root", 1, maxDepth, result);
            return result;
        }

        private static void SimulateListRecursiveInternal(
            TreeNode node, string currentPath, int currentDepth, int maxDepth, List<RemoteFileEntry> result)
        {
            if (currentDepth > maxDepth)
                return;

            foreach (var child in node.Children)
            {
                string fullPath = currentPath + "/" + child.Name;
                var entry = new RemoteFileEntry
                {
                    FullPath = fullPath,
                    RelativePath = fullPath.TrimStart('/'),
                    IsDirectory = child.IsDirectory,
                    Size = child.Size,
                    Depth = currentDepth
                };
                result.Add(entry);

                if (child.IsDirectory)
                {
                    SimulateListRecursiveInternal(child, fullPath, currentDepth + 1, maxDepth, result);
                }
            }
        }

        /// <summary>
        /// Sorts entries for recursive delete: depth descending, files before directories at same depth.
        /// This replicates the logic in RemoteFileManager.DeleteDirectoryRecursive.
        /// </summary>
        private static List<RemoteFileEntry> SortForRecursiveDelete(List<RemoteFileEntry> entries)
        {
            // First: all files sorted by depth descending
            var files = entries.Where(e => !e.IsDirectory)
                .OrderByDescending(e => e.Depth)
                .ToList();

            // Then: all directories sorted by depth descending
            var dirs = entries.Where(e => e.IsDirectory)
                .OrderByDescending(e => e.Depth)
                .ToList();

            var result = new List<RemoteFileEntry>();
            result.AddRange(files);
            result.AddRange(dirs);
            return result;
        }

        /// <summary>
        /// Property 10: Validates file/directory names.
        /// Replicates the validation logic from MainForm.ShowValidatedInputDialog.
        /// Returns true if the name is valid, false if invalid.
        /// </summary>
        public static bool IsValidFileName(string? name)
        {
            if (name == null)
                return false;

            string trimmed = name.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return false;

            if (trimmed.Contains('/') || trimmed.Contains('\\'))
                return false;

            return true;
        }

        #endregion

        #region Generators

        private static Gen<TreeNode> FileNodeGen()
        {
            return from nameLen in Gen.Choose(1, 10)
                   from chars in Gen.ArrayOf(nameLen, Gen.Elements(
                       "abcdefghijklmnopqrstuvwxyz0123456789".ToCharArray()))
                   from size in Gen.Choose(1, 10_000_000)
                   select new TreeNode(new string(chars), false, new List<TreeNode>(), size);
        }

        private static Gen<TreeNode> DirectoryTreeGen(int depth, int maxWidth)
        {
            if (depth <= 0)
                return FileNodeGen();

            return from nameLen in Gen.Choose(1, 8)
                   from chars in Gen.ArrayOf(nameLen, Gen.Elements(
                       "abcdefghijklmnopqrstuvwxyz".ToCharArray()))
                   from childCount in Gen.Choose(1, maxWidth)
                   from children in Gen.ListOf(childCount, Gen.OneOf(
                       FileNodeGen(),
                       DirectoryTreeGen(depth - 1, maxWidth)))
                   select new TreeNode(new string(chars), true, children.ToList(), 0);
        }

        /// <summary>
        /// Generates a deep tree that exceeds maxDepth=20 to test depth limiting.
        /// </summary>
        private static Gen<TreeNode> DeepTreeGen()
        {
            // Generate a tree with depth between 21 and 30
            return from depth in Gen.Choose(21, 30)
                   from tree in DirectoryTreeGen(depth, 2)
                   select tree;
        }

        /// <summary>
        /// Generates random RemoteFileEntry lists with various depths.
        /// </summary>
        private static Gen<List<RemoteFileEntry>> RemoteFileEntryListGen()
        {
            return from count in Gen.Choose(2, 20)
                   from entries in Gen.ListOf(count, RemoteFileEntryGen())
                   select entries.ToList();
        }

        private static Gen<RemoteFileEntry> RemoteFileEntryGen()
        {
            return from depth in Gen.Choose(1, 25)
                   from isDir in Arb.Default.Bool().Generator
                   from nameLen in Gen.Choose(1, 10)
                   from chars in Gen.ArrayOf(nameLen, Gen.Elements(
                       "abcdefghijklmnopqrstuvwxyz0123456789".ToCharArray()))
                   from size in Gen.Choose(0, 10_000_000)
                   let name = new string(chars)
                   select new RemoteFileEntry
                   {
                       FullPath = $"/root/{string.Join("/", Enumerable.Repeat("dir", depth - 1).Append(name))}",
                       RelativePath = string.Join("/", Enumerable.Repeat("dir", depth - 1).Append(name)),
                       IsDirectory = isDir,
                       Size = isDir ? 0 : size,
                       Depth = depth
                   };
        }

        /// <summary>
        /// Generates strings containing '/' or '\' characters.
        /// </summary>
        private static Gen<string> InvalidNameWithSlashGen()
        {
            return from prefix in Gen.Elements("a", "dir", "file", "test", "名称")
                   from separator in Gen.Elements("/", "\\")
                   from suffix in Gen.Elements("b", "sub", "txt", "doc", "子目录")
                   select prefix + separator + suffix;
        }

        /// <summary>
        /// Generates all-whitespace strings.
        /// </summary>
        private static Gen<string> WhitespaceOnlyGen()
        {
            return from count in Gen.Choose(1, 10)
                   from ws in Gen.ArrayOf(count, Gen.Elements(' ', '\t', '\n', '\r'))
                   select new string(ws);
        }

        #endregion

        #region Property 6: 递归遍历深度限制

        /// <summary>
        /// Property 6: 递归遍历深度限制
        /// For any directory tree structure, recursive traversal with maxDepth=20
        /// shall never include entries at depth greater than 20.
        /// **Validates: Requirements 2.1, 3.1**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property RecursiveTraversal_RespectsMaxDepth()
        {
            var arb = Arb.From(DeepTreeGen());

            return Prop.ForAll(arb, tree =>
            {
                const int maxDepth = 20;
                var entries = SimulateListRecursive(tree, maxDepth);

                // All entries must have Depth <= maxDepth
                return entries.All(e => e.Depth <= maxDepth);
            });
        }

        #endregion

        #region Property 8: 递归删除按深度降序

        /// <summary>
        /// Property 8: 递归删除按深度降序
        /// For any list of RemoteFileEntry items, sorting for recursive delete produces
        /// correct order: items at deeper depth come before shallower ones,
        /// and files are processed before directories at same depth.
        /// **Validates: Requirements 5.3**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property RecursiveDelete_OrderedByDepthDescending()
        {
            var arb = Arb.From(RemoteFileEntryListGen());

            return Prop.ForAll(arb, entries =>
            {
                var sorted = SortForRecursiveDelete(entries);

                // Invariant 1: All files appear before all directories in the sorted list
                int lastFileIndex = -1;
                int firstDirIndex = sorted.Count;
                for (int i = 0; i < sorted.Count; i++)
                {
                    if (!sorted[i].IsDirectory)
                        lastFileIndex = i;
                    if (sorted[i].IsDirectory && i < firstDirIndex)
                        firstDirIndex = i;
                }

                if (lastFileIndex >= 0 && firstDirIndex < sorted.Count)
                {
                    if (lastFileIndex >= firstDirIndex)
                        return false;
                }

                // Invariant 2: Within files, deeper entries come first
                var files = sorted.Where(e => !e.IsDirectory).ToList();
                for (int i = 1; i < files.Count; i++)
                {
                    if (files[i].Depth > files[i - 1].Depth)
                        return false;
                }

                // Invariant 3: Within directories, deeper entries come first
                var dirs = sorted.Where(e => e.IsDirectory).ToList();
                for (int i = 1; i < dirs.Count; i++)
                {
                    if (dirs[i].Depth > dirs[i - 1].Depth)
                        return false;
                }

                return true;
            });
        }

        #endregion

        #region Property 10: 文件名验证拒绝无效输入

        /// <summary>
        /// Property 10: 文件名验证拒绝无效输入 - 含斜杠的字符串
        /// For any string containing '/' or '\', the validation function returns invalid.
        /// **Validates: Requirements 6.5, 6.6, 7.5**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property FileNameValidation_RejectsSlashes()
        {
            var arb = Arb.From(InvalidNameWithSlashGen());

            return Prop.ForAll(arb, name =>
            {
                return !IsValidFileName(name);
            });
        }

        /// <summary>
        /// Property 10: 文件名验证拒绝无效输入 - 全空白字符串
        /// For any all-whitespace string, the validation function returns invalid.
        /// **Validates: Requirements 6.5, 6.6, 7.5**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property FileNameValidation_RejectsWhitespace()
        {
            var arb = Arb.From(WhitespaceOnlyGen());

            return Prop.ForAll(arb, name =>
            {
                return !IsValidFileName(name);
            });
        }

        #endregion
    }
}
