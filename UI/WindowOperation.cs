using System;
using System.Threading;
using System.Threading.Tasks;
using Aprillz.MewUI;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>Owns one operation on the window's dispatcher.</summary>
    internal sealed class WindowOperation : IDisposable
    {
        private CancellationTokenSource active;
        private bool closed;

        internal WindowOperation() { }

        public WindowOperation(Window window) => window.Closed += Dispose;

        public void Dispose()
        {
            closed = true;
            Cancel();
        }

        public bool IsRunning => active != null;

        public bool IsCurrent(CancellationToken token) =>
            !closed && !token.IsCancellationRequested && active?.Token == token;

        public void Cancel() => active?.Cancel();

        public async Task RunAsync<T>(Func<CancellationToken, Task<T>> work, Action<T> publish,
            Action<Exception> fail, Action finish)
        {
            if (closed || IsRunning)
                return;

            using var operation = new CancellationTokenSource();
            active = operation;
            try
            {
                var result = await work(operation.Token);
                if (!closed && !operation.IsCancellationRequested)
                    publish(result);
            }
            catch (Exception) when (operation.IsCancellationRequested)
            {
                // A provider can surface command cancellation as a database exception.
            }
            catch (Exception error)
            {
                if (!closed)
                    fail(error);
            }
            finally
            {
                active = null;
                if (!closed)
                    finish();
            }
        }
    }
}
