// Feature: connection-resilience
using System.Net.Sockets;
using FsCheck;
using FsCheck.Xunit;
using FtpClient.Business;
using FtpClient.Models;

namespace FtpClient.Tests.Business
{
    /// <summary>
    /// ConnectionResilienceManager 属性测试
    /// 验证错误分类与重连触发逻辑
    /// </summary>
    public class ConnectionResilienceManagerPropertyTests
    {
        #region Property 1: 错误分类触发重连

        /// <summary>
        /// Property 1a: IOException 和 SocketException 应触发重连
        /// 对于任意 IOException 或 SocketException，ShouldReconnect 应返回 true
        /// **Validates: Requirements 1.1**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ShouldReconnect_IOException_ReturnsTrue()
        {
            var ioExceptionGen = from msg in Arb.Default.NonEmptyString().Generator
                                 select (Exception)new IOException(msg.Get);

            var arb = Arb.From(ioExceptionGen);

            return Prop.ForAll(arb, ex =>
            {
                bool result = ConnectionResilienceManager.ShouldReconnect(ex);
                return result.Label($"IOException should trigger reconnect: {ex.Message}");
            });
        }

        /// <summary>
        /// Property 1b: SocketException 应触发重连
        /// **Validates: Requirements 1.1**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ShouldReconnect_SocketException_ReturnsTrue()
        {
            var socketExceptionGen = from errorCode in Gen.Choose(0, 100)
                                     select (Exception)new SocketException(errorCode);

            var arb = Arb.From(socketExceptionGen);

            return Prop.ForAll(arb, ex =>
            {
                bool result = ConnectionResilienceManager.ShouldReconnect(ex);
                return result.Label($"SocketException should trigger reconnect: {ex.Message}");
            });
        }

        /// <summary>
        /// Property 1c: 非 IOException/SocketException 的异常不应触发重连
        /// 使用 FsCheck 生成各种其他异常类型（ArgumentException, InvalidOperationException, etc.）
        /// **Validates: Requirements 1.1**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property ShouldReconnect_OtherExceptions_ReturnsFalse()
        {
            var otherExceptionGen = Gen.OneOf(
                from msg in Arb.Default.NonEmptyString().Generator
                select (Exception)new ArgumentException(msg.Get),
                from msg in Arb.Default.NonEmptyString().Generator
                select (Exception)new InvalidOperationException(msg.Get),
                from msg in Arb.Default.NonEmptyString().Generator
                select (Exception)new NullReferenceException(msg.Get),
                from msg in Arb.Default.NonEmptyString().Generator
                select (Exception)new NotSupportedException(msg.Get),
                from msg in Arb.Default.NonEmptyString().Generator
                select (Exception)new TimeoutException(msg.Get),
                from msg in Arb.Default.NonEmptyString().Generator
                select (Exception)new UnauthorizedAccessException(msg.Get),
                from msg in Arb.Default.NonEmptyString().Generator
                select (Exception)new FormatException(msg.Get),
                from msg in Arb.Default.NonEmptyString().Generator
                select (Exception)new OverflowException(msg.Get)
            );

            var arb = Arb.From(otherExceptionGen);

            return Prop.ForAll(arb, ex =>
            {
                bool result = ConnectionResilienceManager.ShouldReconnect(ex);
                return (!result).Label($"Non-IO/Socket exception should NOT trigger reconnect: {ex.GetType().Name}");
            });
        }

        /// <summary>
        /// Property 1d: 仅 FTP 响应码 421 应触发重连
        /// 对于任意 FTP 响应码（100-599），仅 421 返回 true
        /// **Validates: Requirements 1.1**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property ShouldReconnect_ResponseCode_Only421ReturnsTrue()
        {
            var responseCodeGen = Gen.Choose(100, 599);
            var arb = Arb.From(responseCodeGen);

            return Prop.ForAll(arb, code =>
            {
                bool result = ConnectionResilienceManager.ShouldReconnect(code);
                bool expected = code == 421;
                return (result == expected).Label(
                    $"Response code {code}: expected={expected}, actual={result}");
            });
        }

        #endregion

        #region Property 2: 指数退避延迟计算

        /// <summary>
        /// Property 2: 指数退避延迟计算
        /// 对于任意 baseDelaySeconds（1-60）和 attemptNumber（1-10），
        /// CalculateDelay 返回 baseDelaySeconds × 2^(attemptNumber-1) × 1000 毫秒
        /// **Validates: Requirements 1.2**
        /// </summary>
        [Property(MaxTest = 200)]
        public Property CalculateDelay_ExponentialBackoff()
        {
            var baseDelayGen = Gen.Choose(1, 60);
            var attemptGen = Gen.Choose(1, 10);

            return Prop.ForAll(
                Arb.From(baseDelayGen),
                Arb.From(attemptGen),
                (baseDelay, attempt) =>
                {
                    int result = ConnectionResilienceManager.CalculateDelay(baseDelay, attempt);
                    int expected = baseDelay * (1 << (attempt - 1)) * 1000;
                    return (result == expected).Label(
                        $"base={baseDelay}, attempt={attempt}: expected={expected}, actual={result}");
                });
        }

        #endregion

        #region Property 4: Keep-Alive 状态守卫

        /// <summary>
        /// Property 4: Keep-Alive 状态守卫
        /// 对于任意 FtpConnectionState 值，IsKeepAliveAllowed 返回 true
        /// 当且仅当 state == Authenticated
        /// **Validates: Requirements 2.3**
        /// </summary>
        [Property(MaxTest = 100)]
        public Property KeepAlive_OnlyAllowed_InAuthenticatedState()
        {
            var stateGen = Gen.Elements(
                FtpConnectionState.Disconnected,
                FtpConnectionState.Connecting,
                FtpConnectionState.Connected,
                FtpConnectionState.Authenticating,
                FtpConnectionState.Authenticated,
                FtpConnectionState.Transferring);

            var arb = Arb.From(stateGen);

            return Prop.ForAll(arb, state =>
            {
                bool result = ConnectionResilienceManager.IsKeepAliveAllowed(state);
                bool expected = state == FtpConnectionState.Authenticated;
                return (result == expected).Label(
                    $"State={state}: expected IsKeepAliveAllowed={expected}, got={result}");
            });
        }

        /// <summary>
        /// Property 4 补充: Authenticated 状态必须返回 true
        /// **Validates: Requirements 2.3**
        /// </summary>
        [Fact]
        public void KeepAlive_Authenticated_ReturnsTrue()
        {
            bool result = ConnectionResilienceManager.IsKeepAliveAllowed(FtpConnectionState.Authenticated);
            Assert.True(result);
        }

        /// <summary>
        /// Property 4 补充: 所有非 Authenticated 状态必须返回 false
        /// **Validates: Requirements 2.3**
        /// </summary>
        [Theory]
        [InlineData(FtpConnectionState.Disconnected)]
        [InlineData(FtpConnectionState.Connecting)]
        [InlineData(FtpConnectionState.Connected)]
        [InlineData(FtpConnectionState.Authenticating)]
        [InlineData(FtpConnectionState.Transferring)]
        public void KeepAlive_NonAuthenticatedStates_ReturnFalse(FtpConnectionState state)
        {
            bool result = ConnectionResilienceManager.IsKeepAliveAllowed(state);
            Assert.False(result, $"Expected false for state {state}");
        }

        #endregion
    }
}
