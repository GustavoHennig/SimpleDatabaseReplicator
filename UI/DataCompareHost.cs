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
        /// <summary>
        /// Opens a saved definition in a new window. As a dialog when the calling window is
        /// one, so nothing modeless hangs off a dialog.
        /// </summary>
        public static Action<SavedDataCompare, Window, bool> OpenSaved;

        /// <summary>Creates a job from a comparison; returns true when the job was kept.</summary>
        public static Func<ReplicationTaskInfo, Window, bool> CreateJob;

        /// <summary>A connection pair was saved from a compare window.</summary>
        public static Action ConnectionPairsChanged;
    }
}
