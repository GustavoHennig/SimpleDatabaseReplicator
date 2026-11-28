namespace SimpleDatabaseReplicator.Util
{
    public static class SettingsProtectionMode
    {
        /// <summary>Master password is requested every time the application starts.</summary>
        public const string UserPassword = "UserPassword";

        /// <summary>
        /// A random auto-unlock secret derives the encryption key; the secret itself is
        /// protected by the OS secure area (DPAPI, current user), so the app unlocks itself.
        /// </summary>
        public const string SavedAutoUnlock = "SavedAutoUnlock";
    }

    public class SettingsCryptoConfig
    {
        public int Version { get; set; } = 1;
        public string ProtectionMode { get; set; } = SettingsProtectionMode.UserPassword;
        public string KdfSaltBase64 { get; set; } = "";
        public int KdfIterations { get; set; } = SecretsCrypto.DefaultKdfIterations;

        /// <summary>Only used with SavedAutoUnlock mode (OS-protected auto-unlock secret).</summary>
        public string ProtectedAutoUnlockSecret { get; set; }
    }
}
