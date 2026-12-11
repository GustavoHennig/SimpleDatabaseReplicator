using System;
using Aprillz.MewUI;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Entry points of the main window that data compare windows need to reach each other
    /// and the rest of the application. Set once by the main window.
    /// </summary>
    internal static class DataCompareHost
    {
        /// <summary>Opens a saved definition in a new window.</summary>
        public static Action<SavedDataCompare> OpenSaved;

        /// <summary>Opens the editor for a job created from a comparison.</summary>
        public static Func<ReplicationTaskInfo, Window, ReplicationTaskEdit> CreateJob;

        public static Func<string, bool> IsEditingJob;

        // Accessed only on the UI dispatcher, including when an owned preview is closing.
        internal static int ActiveWrites { get; set; }

        /// <summary>A connection pair was saved from a compare window.</summary>
        public static Action ConnectionPairsChanged;
    }
}
