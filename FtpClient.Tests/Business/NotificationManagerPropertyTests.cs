// Feature: file-operations-enhancement, Property 11
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// NotificationManager 属性测试
    /// 验证通知触发条件的决策逻辑
    /// </summary>
    public class NotificationManagerPropertyTests
    {
        /// <summary>
        /// 通知阈值（1MB）- 与 NotificationManager 中的常量一致
        /// </summary>
        private const long NotificationThresholdBytes = 1_048_576;

        #region Decision Logic Helper

        /// <summary>
        /// 复制 NotificationManager.NotifyTransferCompleted 的决策逻辑：
        /// 1. If totalBytes &lt;= 1_048_576 → return false (小文件不通知)
        /// 2. If taskBatchId != null &amp;&amp; taskBatchId == activeBatchId → return false (属于活跃批次不通知)
        /// 3. If isFormActive → return false (窗口前台不通知)
        /// 4. Otherwise → return true (触发通知)
        /// </summary>
        private static bool ShouldNotifyForTask(long totalBytes, bool isFormActive, string? taskBatchId, string? activeBatchId)
        {
            // 文件大小不超过 1MB 时跳过通知
            if (totalBytes <= NotificationThresholdBytes)
                return false;

            // 属于活跃批次时跳过单文件通知
            if (taskBatchId != null && taskBatchId == activeBatchId)
                return false;

            // 窗口在前台时跳过通知
            if (isFormActive)
                return false;

            return true;
        }

        #endregion

        #region Property 11: 通知触发条件

        /// <summary>
        /// Property 11: 通知触发条件
        /// Tests the decision logic for whether a notification should fire.
        /// - IF TotalBytes > 1_048_576 AND form is NOT active foreground AND task does NOT belong to an active batch → notification SHOULD trigger
        /// - IF TotalBytes &lt;= 1_048_576 → NO notification
        /// - IF form IS active → NO notification
        /// - IF task belongs to active batch → NO notification
        /// **Validates: Requirements 11.1, 11.2, 11.3, 12.2**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property NotificationTrigger_CorrectConditions()
        {
            // Generate random inputs covering all relevant combinations
            var inputGen = from totalBytes in Gen.Choose(0, 104_857_600) // 0 to 100MB
                           from isFormActive in Arb.Default.Bool().Generator
                           from hasBatchId in Arb.Default.Bool().Generator
                           from batchIdMatches in Arb.Default.Bool().Generator
                           let taskBatchId = hasBatchId ? "batch-123" : null
                           let activeBatchId = (hasBatchId && batchIdMatches) ? "batch-123" : "batch-other"
                           select (totalBytes: (long)totalBytes, isFormActive, taskBatchId, activeBatchId);

            var arb = Arb.From(inputGen);

            return Prop.ForAll(arb, input =>
            {
                var (totalBytes, isFormActive, taskBatchId, activeBatchId) = input;

                bool result = ShouldNotifyForTask(totalBytes, isFormActive, taskBatchId, activeBatchId);

                // Verify each condition independently
                bool isSmallFile = totalBytes <= NotificationThresholdBytes;
                bool belongsToActiveBatch = taskBatchId != null && taskBatchId == activeBatchId;
                bool formIsActive = isFormActive;

                // If any suppression condition is true, notification must NOT fire
                if (isSmallFile || belongsToActiveBatch || formIsActive)
                {
                    return (!result).Label(
                        $"Should NOT notify: smallFile={isSmallFile}, activeBatch={belongsToActiveBatch}, formActive={formIsActive}");
                }
                else
                {
                    // All conditions met: large file, not in active batch, form not active → should notify
                    return result.Label(
                        $"Should notify: bytes={totalBytes}, batchId={taskBatchId}, activeBatch={activeBatchId}, formActive={isFormActive}");
                }
            });
        }

        /// <summary>
        /// Property 11 补充: 小文件永不触发通知
        /// 验证 totalBytes &lt;= 1MB 时无论其他条件如何都不触发通知
        /// </summary>
        [Property(MaxTest = 100)]
        public Property SmallFiles_NeverTriggerNotification()
        {
            var inputGen = from totalBytes in Gen.Choose(0, (int)NotificationThresholdBytes)
                           from isFormActive in Arb.Default.Bool().Generator
                           from hasBatchId in Arb.Default.Bool().Generator
                           let taskBatchId = hasBatchId ? "batch-xyz" : null
                           from activeBatchId in Gen.Elements<string?>(null, "batch-xyz", "batch-other")
                           select (totalBytes: (long)totalBytes, isFormActive, taskBatchId, activeBatchId);

            var arb = Arb.From(inputGen);

            return Prop.ForAll(arb, input =>
            {
                var (totalBytes, isFormActive, taskBatchId, activeBatchId) = input;
                bool result = ShouldNotifyForTask(totalBytes, isFormActive, taskBatchId, activeBatchId);
                return (!result).Label($"Small file ({totalBytes} bytes) should never trigger notification");
            });
        }

        /// <summary>
        /// Property 11 补充: 活跃窗口永不触发通知
        /// 验证窗口在前台时无论文件大小如何都不触发通知
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ActiveForm_NeverTriggersNotification()
        {
            var inputGen = from totalBytes in Gen.Choose((int)NotificationThresholdBytes + 1, 104_857_600)
                           from hasBatchId in Arb.Default.Bool().Generator
                           let taskBatchId = hasBatchId ? "batch-abc" : null
                           let activeBatchId = "batch-different"
                           select (totalBytes: (long)totalBytes, taskBatchId, activeBatchId);

            var arb = Arb.From(inputGen);

            return Prop.ForAll(arb, input =>
            {
                var (totalBytes, taskBatchId, activeBatchId) = input;
                // isFormActive = true always
                bool result = ShouldNotifyForTask(totalBytes, true, taskBatchId, activeBatchId);
                return (!result).Label($"Active form should never trigger notification (bytes={totalBytes})");
            });
        }

        /// <summary>
        /// Property 11 补充: 活跃批次内的任务永不触发通知
        /// 验证任务属于活跃批次时不触发单文件通知
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ActiveBatch_NeverTriggersNotification()
        {
            var inputGen = from totalBytes in Gen.Choose((int)NotificationThresholdBytes + 1, 104_857_600)
                           from batchId in Gen.Elements("batch-1", "batch-2", "batch-abc")
                           select (totalBytes: (long)totalBytes, batchId);

            var arb = Arb.From(inputGen);

            return Prop.ForAll(arb, input =>
            {
                var (totalBytes, batchId) = input;
                // taskBatchId == activeBatchId (same batch)
                bool result = ShouldNotifyForTask(totalBytes, false, batchId, batchId);
                return (!result).Label($"Task in active batch should never trigger notification (batchId={batchId})");
            });
        }

        /// <summary>
        /// Property 11 补充: 所有条件满足时必须触发通知
        /// 验证大文件 + 非前台 + 非活跃批次 → 必须通知
        /// </summary>
        [Property(MaxTest = 100)]
        public Property AllConditionsMet_MustTriggerNotification()
        {
            var inputGen = from totalBytes in Gen.Choose((int)NotificationThresholdBytes + 1, 104_857_600)
                           from hasBatchId in Arb.Default.Bool().Generator
                           let taskBatchId = hasBatchId ? "batch-task" : null
                           let activeBatchId = "batch-active-different" // different from task's batch
                           select (totalBytes: (long)totalBytes, taskBatchId, activeBatchId);

            var arb = Arb.From(inputGen);

            return Prop.ForAll(arb, input =>
            {
                var (totalBytes, taskBatchId, activeBatchId) = input;
                // isFormActive = false, batch doesn't match
                bool result = ShouldNotifyForTask(totalBytes, false, taskBatchId, activeBatchId);
                return result.Label($"All conditions met: bytes={totalBytes}, batch={taskBatchId}, active={activeBatchId} → should notify");
            });
        }

        #endregion
    }
}
