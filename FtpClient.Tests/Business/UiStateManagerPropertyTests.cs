// Feature: protocol-and-ux-enhancements
using System.Text.Json;
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Business;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// UiStateManager 属性测试
    /// 验证 UI 状态管理器的正确性属性
    /// </summary>
    public class UiStateManagerPropertyTests : IDisposable
    {
        private readonly string _stateDirectory;
        private readonly string _stateFilePath;
        private readonly UiStateManager _manager;

        public UiStateManagerPropertyTests()
        {
            // Use the real AppData path that UiStateManager uses
            _stateDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "FtpClient");
            _stateFilePath = Path.Combine(_stateDirectory, "ui_state.json");

            // Backup existing file if present
            if (File.Exists(_stateFilePath))
            {
                File.Copy(_stateFilePath, _stateFilePath + ".test_backup", overwrite: true);
            }

            _manager = new UiStateManager();
        }

        public void Dispose()
        {
            // Restore backed-up file
            var backupPath = _stateFilePath + ".test_backup";
            if (File.Exists(backupPath))
            {
                File.Copy(backupPath, _stateFilePath, overwrite: true);
                File.Delete(backupPath);
            }
            else if (File.Exists(_stateFilePath))
            {
                File.Delete(_stateFilePath);
            }
        }

        #region Property 14: Resilient UI state parsing

        /// <summary>
        /// Property 14a: Load returns default UiState for any arbitrary string content in the state file.
        /// For any arbitrary string (including invalid JSON, partial JSON, random bytes),
        /// Load() SHALL return a valid UiState with default values without throwing.
        /// **Validates: Requirements 7.9**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Load_ReturnsDefaultForArbitraryFileContent(NonNull<string> content)
        {
            return Prop.ForAll(Arb.From<bool>(), _ =>
            {
                // Write arbitrary content to the state file
                EnsureDirectory();
                File.WriteAllText(_stateFilePath, content.Get);

                // Load should not throw and should return valid defaults
                var state = _manager.Load();

                return (state != null).Label("Load() returned null")
                    .And(IsValidState(state).Label("Returned state has invalid values"));
            });
        }

        /// <summary>
        /// Property 14b: Load returns default UiState when the state file contains empty string.
        /// **Validates: Requirements 7.9**
        /// </summary>
        [Fact]
        public void Load_ReturnsDefaultForEmptyFile()
        {
            EnsureDirectory();
            File.WriteAllText(_stateFilePath, "");

            var state = _manager.Load();

            Assert.NotNull(state);
            AssertDefaultState(state);
        }

        /// <summary>
        /// Property 14c: Load returns default UiState when the state file does not exist.
        /// **Validates: Requirements 7.9**
        /// </summary>
        [Fact]
        public void Load_ReturnsDefaultWhenFileDoesNotExist()
        {
            if (File.Exists(_stateFilePath))
                File.Delete(_stateFilePath);

            var state = _manager.Load();

            Assert.NotNull(state);
            AssertDefaultState(state);
        }

        /// <summary>
        /// Property 14d: Load returns default UiState for arbitrary string inputs including
        /// partial JSON, invalid JSON, and random content. Uses FsCheck arbitrary string generator.
        /// For any arbitrary string input, the UiState parser SHALL return default values without throwing.
        /// **Validates: Requirements 7.9**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property Load_NeverThrowsForAnyContent()
        {
            var arbitraryStrings = Arb.From(Gen.OneOf(
                Gen.Constant(""),                           // empty string
                Gen.Constant("null"),                       // literal null
                Gen.Constant("{"),                          // partial JSON
                Gen.Constant("{\"WindowWidth\":"),          // partial JSON with field
                Gen.Constant("}{"),                         // invalid JSON
                Gen.Constant("[1,2,3]"),                    // valid JSON but wrong type
                Gen.Constant("{\"Unknown\":999}"),          // valid JSON with unknown fields
                Gen.Constant("not json at all!!!"),         // random text
                Arb.Generate<string>()                      // FsCheck arbitrary strings
            ));

            return Prop.ForAll(arbitraryStrings, content =>
            {
                EnsureDirectory();

                // Handle null from FsCheck generator - write empty or the content
                if (content == null)
                {
                    File.WriteAllText(_stateFilePath, "");
                }
                else
                {
                    File.WriteAllText(_stateFilePath, content);
                }

                UiState? state = null;
                Exception? caught = null;
                try
                {
                    state = _manager.Load();
                }
                catch (Exception ex)
                {
                    caught = ex;
                }

                return (caught == null).Label($"Load() threw {caught?.GetType().Name}: {caught?.Message}")
                    .And((state != null).Label("Load() returned null"));
            });
        }

        #endregion

        #region Property 15: Splitter ratio clamping

        /// <summary>
        /// Property 15a: ClampRatio returns value in [0.1, 0.9] for any double input.
        /// *For any* double value, ClampRatio SHALL return a value in [0.1, 0.9].
        /// **Validates: Requirements 7.10**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ClampRatio_ResultAlwaysInValidRange(double ratio)
        {
            var result = UiStateManager.ClampRatio(ratio);

            return (result >= 0.1 && result <= 0.9)
                .Label($"ClampRatio({ratio}) = {result}, expected in [0.1, 0.9]");
        }

        /// <summary>
        /// Property 15b: ClampRatio maps values below 0.1 to exactly 0.1.
        /// **Validates: Requirements 7.10**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ClampRatio_BelowMinMapsToMin()
        {
            var belowMin = Arb.From(Gen.Choose(-10000, 999)
                .Select(i => i / 10000.0)
                .Where(d => d < 0.1));

            return Prop.ForAll(belowMin, ratio =>
            {
                var result = UiStateManager.ClampRatio(ratio);
                return (result == 0.1)
                    .Label($"ClampRatio({ratio}) = {result}, expected 0.1");
            });
        }

        /// <summary>
        /// Property 15c: ClampRatio maps values above 0.9 to exactly 0.9.
        /// **Validates: Requirements 7.10**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ClampRatio_AboveMaxMapsToMax()
        {
            var aboveMax = Arb.From(Gen.Choose(9001, 100000)
                .Select(i => i / 10000.0)
                .Where(d => d > 0.9));

            return Prop.ForAll(aboveMax, ratio =>
            {
                var result = UiStateManager.ClampRatio(ratio);
                return (result == 0.9)
                    .Label($"ClampRatio({ratio}) = {result}, expected 0.9");
            });
        }

        /// <summary>
        /// Property 15d: ClampRatio returns the input unchanged when within [0.1, 0.9].
        /// **Validates: Requirements 7.10**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ClampRatio_WithinRangeReturnsUnchanged()
        {
            var inRange = Arb.From(Gen.Choose(1000, 9000)
                .Select(i => i / 10000.0));

            return Prop.ForAll(inRange, ratio =>
            {
                var result = UiStateManager.ClampRatio(ratio);
                return (result == ratio)
                    .Label($"ClampRatio({ratio}) = {result}, expected {ratio} unchanged");
            });
        }

        #endregion

        #region Helper Methods

        private void EnsureDirectory()
        {
            if (!Directory.Exists(_stateDirectory))
                Directory.CreateDirectory(_stateDirectory);
        }

        private static bool IsValidState(UiState state)
        {
            if (state == null) return false;
            // Default values check - splitter ratios must be in valid range
            if (state.MainSplitterRatio < 0.1 || state.MainSplitterRatio > 0.9) return false;
            if (state.FileSplitterRatio < 0.1 || state.FileSplitterRatio > 0.9) return false;
            if (state.BottomSplitterRatio < 0.1 || state.BottomSplitterRatio > 0.9) return false;
            // Window dimensions must be positive
            if (state.WindowWidth <= 0) return false;
            if (state.WindowHeight <= 0) return false;
            return true;
        }

        private static void AssertDefaultState(UiState state)
        {
            Assert.Equal(1200, state.WindowWidth);
            Assert.Equal(800, state.WindowHeight);
            Assert.Equal(0.5, state.MainSplitterRatio);
            Assert.Equal(0.5, state.FileSplitterRatio);
            Assert.Equal(0.5, state.BottomSplitterRatio);
            Assert.Equal("", state.LastLocalDirectory);
            Assert.Equal("/", state.LastRemoteDirectory);
        }

        #endregion
    }
}
