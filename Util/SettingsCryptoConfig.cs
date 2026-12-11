namespace SimpleDatabaseReplicator.Util
{
    public static class SettingsProtectionMode
    {
        /// <summary>Master password is requested every time the application starts.</summary>
        public const string UserPassword = "UserPassword";

        /// <summary>
        /// A random auto-unlock secret derives the encryption key; the secret itself is
        /// protected by the OS secure area (DPAPI, current user), so the app unlocks itself.
        /// When a master password was defined, the OS-protected material is the password
        /// itself, so typing it on any device still recovers the secrets.
        /// </summary>
        public const string SavedAutoUnlock = "SavedAutoUnlock";
    }

    public class SettingsCryptoConfig
    {
        public int Version { get; set; } = 1;
        public string ProtectionMode { get; set; } = SettingsProtectionMode.UserPassword;
        // Authenticates the password even when no connection strings have been saved yet.
        public string KeyCheck { get; set; }
        public string KdfSaltBase64 { get; set; } = "";
        public int KdfIterations { get; set; } = SecretsCrypto.DefaultKdfIterations;

        /// <summary>
        /// Only used with SavedAutoUnlock mode: an OS-protected (DPAPI) copy of the
        /// auto-unlock secret, or of the master password when one was defined.
        /// </summary>
        public string ProtectedAutoUnlockSecret { get; set; }
    }
}
