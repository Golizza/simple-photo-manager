using Xunit;

namespace SimplePhotoManager.Tests.TestSupport;

/// <summary>
/// Waits in tests for work that the code under test finishes on other threads.
/// </summary>
internal static class TestWait
{
    /// <summary>
    /// Waits until <paramref name="condition"/> holds, checking it every 10 ms under <see cref="TreeDispatcher.Gate"/>
    /// so it never reads view model state while a posted action changes it; fails the test after the timeout.
    /// </summary>
    /// <param name="condition">The state to wait for.</param>
    /// <param name="what">What is waited for, shown when the wait times out.</param>
    /// <param name="timeout">How long to wait; 10 seconds when <see langword="null"/>.</param>
    /// <returns>A task that completes once the condition holds.</returns>
    public static async Task WaitUntilAsync(Func<bool> condition, string what, TimeSpan? timeout = null)
    {
        var until = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (!TreeDispatcher.Read(condition))
        {
            Assert.True(DateTime.UtcNow < until, "Timed out waiting for: " + what);
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}
