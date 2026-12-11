using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimpleDatabaseReplicator.UI;

namespace SimpleDatabaseReplicator.Tests;

[TestClass]
public class WindowOperationTests
{
    [TestMethod]
    public async Task CloseCancelsAndSuppressesLateCallbacks()
    {
        using var operation = new WindowOperation();
        var response = new TaskCompletionSource<int>();
        CancellationToken token = default;
        var callbacks = 0;
        var run = operation.RunAsync(t =>
        {
            token = t;
            return response.Task;
        }, _ => callbacks++, _ => callbacks++, () => callbacks++);

        Assert.IsTrue(operation.IsCurrent(token));
        operation.Dispose();
        Assert.IsTrue(token.IsCancellationRequested);
        response.SetResult(42);
        await run;

        Assert.AreEqual(0, callbacks);
        Assert.IsFalse(operation.IsRunning);
    }

    [TestMethod]
    public async Task CancellationSuppressesProviderErrorsAndAllowsRetry()
    {
        using var operation = new WindowOperation();
        var response = new TaskCompletionSource<int>();
        var events = new List<string>();
        Task Run(Task<int> work) => operation.RunAsync(_ => work,
            n => events.Add(n.ToString()), _ => events.Add("error"), () => events.Add("done"));

        var run = Run(response.Task);
        await Run(Task.FromResult(1));
        operation.Cancel();
        response.SetException(new InvalidOperationException());
        await run;
        await Run(Task.FromResult(2));

        CollectionAssert.AreEqual(new[] { "done", "2", "done" }, events);
    }
}
