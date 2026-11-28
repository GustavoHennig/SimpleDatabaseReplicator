using System;

namespace SimpleDatabaseReplicator
{
    public class MessageHandler
    {
        public delegate void TaskProgress(double value, double max);
        public delegate void TaskEvent(string message);

        private readonly TaskEvent OnStatusUI;
        private readonly TaskEvent OnErrorUI;

        /// <summary>
        /// Marshals a callback onto the UI thread (MewUI dispatcher when running with a UI,
        /// direct invocation in command line mode).
        /// </summary>
        private readonly Action<Action> marshal;

        public MessageHandler(Action<Action> marshal, TaskEvent onStatusUI, TaskEvent onErrorUI)
        {
            this.marshal = marshal;
            this.OnStatusUI = onStatusUI;
            this.OnErrorUI = onErrorUI;
        }

        public void SendError(string msg, ReplicationTaskInfo source)
        {
            source?.Errors.Add(msg);
            marshal(() => OnErrorUI(msg));
        }

        public void SendStatus(string msg, ReplicationTaskInfo source, bool newLine = false)
        {
            if (source != null)
            {
                source.Status = msg;
                source.StatusLog.Add(msg);
            }
            marshal(() => OnStatusUI(msg + (newLine ? "\n" : "")));
        }
    }
}
