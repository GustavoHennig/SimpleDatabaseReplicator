using System;
using System.Security.Cryptography;

namespace SimpleDatabaseReplicator.Util
{
    public sealed class MasterPasswordBootstrapState
    {
        public bool IsConfigured { get; init; }
        public bool RequiresPasswordOnStartup { get; init; }
        public string Error { get; init; }
    }

    /// <summary>
    /// Configures and unlocks the master password protection for the settings secrets,
    /// mirroring the ImapSync master password concept: the key material is either the
    /// master password typed on every startup, or the material stored inside the OS
    /// secure area (DPAPI, current user) for auto-unlock. The auto-unlock material is
    /// the master password itself when one was defined (so the same password can still
    /// unlock the secrets on another device), or a random device-bound secret when no
    /// password was chosen.
    /// </summary>
    public static class MasterPasswordBootstrapService
    {
        public static MasterPasswordBootstrapState GetState()
        {
            try
            {
                var configured = Settings.Default.IsCryptoConfigured();
                if (!configured)
                {
                    return new MasterPasswordBootstrapState
                    {
                        IsConfigured = false,
                        RequiresPasswordOnStartup = false
                    };
                }

                var requiresPassword = string.Equals(
                    Settings.Default.Crypto!.ProtectionMode,
                    SettingsProtectionMode.UserPassword,
                    StringComparison.Ordinal);

                return new MasterPasswordBootstrapState
                {
                    IsConfigured = true,
                    RequiresPasswordOnStartup = requiresPassword
                };
            }
            catch (Exception ex)
            {
                return new MasterPasswordBootstrapState
                {
                    IsConfigured = false,
                    RequiresPasswordOnStartup = false,
                    Error = ex.Message
                };
            }
        }

        public static void ConfigureFirstUse(string masterPassword, bool rememberPassword)
        {
            var settings = Settings.Default;
            settings.Crypto ??= new SettingsCryptoConfig();
            if (string.IsNullOrWhiteSpace(settings.Crypto.KdfSaltBase64))
                settings.Crypto.KdfSaltBase64 = Convert.ToBase64String(SecretsCrypto.GenerateSalt());

            settings.Crypto.KdfIterations = Math.Max(settings.Crypto.KdfIterations, SecretsCrypto.DefaultKdfIterations);
            var salt = Convert.FromBase64String(settings.Crypto.KdfSaltBase64);

            string keyMaterial;
            if (rememberPassword)
            {
                settings.Crypto.ProtectionMode = SettingsProtectionMode.SavedAutoUnlock;
                if (string.IsNullOrWhiteSpace(masterPassword))
                {
                    // Convenience option without a password: a random secret derives the
                    // key and is OS-protected, so the application unlocks itself. The
                    // secret only opens on the device that created it.
                    var autoUnlockSecret = Guid.NewGuid().ToString("N");
                    settings.Crypto.ProtectedAutoUnlockSecret = SecretsCrypto.ProtectWithOsKey(autoUnlockSecret);
                    keyMaterial = autoUnlockSecret;
                }
                else
                {
                    // The master password itself is stored OS-protected: the device still
                    // unlocks automatically, and typing the same password recovers the
                    // secrets when the OS key cannot be opened (another device or user).
                    settings.Crypto.ProtectedAutoUnlockSecret = SecretsCrypto.ProtectWithOsKey(masterPassword);
                    keyMaterial = masterPassword;
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(masterPassword))
                    throw new InvalidOperationException("Enter a master password or enable the option to remember it on this device.");

                settings.Crypto.ProtectionMode = SettingsProtectionMode.UserPassword;
                settings.Crypto.ProtectedAutoUnlockSecret = null;
                keyMaterial = masterPassword;
            }

            var key = SecretsCrypto.DeriveEncryptionKey(keyMaterial, salt, settings.Crypto.KdfIterations);
            SecretsCrypto.SetSessionKey(key);
            Settings.Save();
        }

        public static void ChangeStartupProtection(string masterPassword, bool rememberPassword)
        {
            var state = GetState();
            if (!state.IsConfigured || !SecretsCrypto.IsUnlocked)
                throw new InvalidOperationException("Unlock the saved credentials before changing startup protection.");

            if (string.IsNullOrWhiteSpace(masterPassword))
                throw new InvalidOperationException("Enter a master password.");

            var current = Settings.Default.Crypto;
            var salt = rememberPassword
                ? Convert.FromBase64String(current.KdfSaltBase64)
                : SecretsCrypto.GenerateSalt();
            var iterations = rememberPassword ? current.KdfIterations : SecretsCrypto.DefaultKdfIterations;
            var key = SecretsCrypto.DeriveEncryptionKey(masterPassword, salt, iterations);

            try
            {
                if (rememberPassword && !SecretsCrypto.MatchesSessionKey(key))
                    throw new InvalidOperationException("The master password does not match the saved credentials.");

                var crypto = new SettingsCryptoConfig
                {
                    Version = current.Version,
                    KdfSaltBase64 = Convert.ToBase64String(salt),
                    KdfIterations = iterations,
                    ProtectionMode = rememberPassword ? SettingsProtectionMode.SavedAutoUnlock : SettingsProtectionMode.UserPassword,
                    ProtectedAutoUnlockSecret = rememberPassword ? SecretsCrypto.ProtectWithOsKey(masterPassword) : null
                };

                Settings.SaveProtection(crypto, key);
            }
            catch
            {
                CryptographicOperations.ZeroMemory(key);
                throw;
            }
        }

        /// <summary>
        /// Re-encrypts the saved credentials with a new master password, keeping the
        /// current startup protection mode. In SavedAutoUnlock mode the OS-protected
        /// auto-unlock key is replaced with a copy of the new password, so this device
        /// keeps unlocking automatically and the same password recovers the settings on
        /// other devices (this also upgrades a device-bound random auto-unlock secret to
        /// the portable password-based scheme).
        /// </summary>
        public static void ChangeMasterPassword(string newPassword)
        {
            var state = GetState();
            if (!state.IsConfigured || !SecretsCrypto.IsUnlocked)
                throw new InvalidOperationException("Unlock the saved credentials before changing the master password.");

            if (string.IsNullOrWhiteSpace(newPassword))
                throw new InvalidOperationException("Enter a new master password.");

            var current = Settings.Default.Crypto;
            var salt = SecretsCrypto.GenerateSalt();
            var iterations = Math.Max(current.KdfIterations, SecretsCrypto.DefaultKdfIterations);
            var key = SecretsCrypto.DeriveEncryptionKey(newPassword, salt, iterations);

            try
            {
                var crypto = new SettingsCryptoConfig
                {
                    Version = current.Version,
                    KdfSaltBase64 = Convert.ToBase64String(salt),
                    KdfIterations = iterations,
                    ProtectionMode = current.ProtectionMode,
                    ProtectedAutoUnlockSecret = string.Equals(
                        current.ProtectionMode,
                        SettingsProtectionMode.SavedAutoUnlock,
                        StringComparison.Ordinal)
                        ? SecretsCrypto.ProtectWithOsKey(newPassword)
                        : null
                };

                Settings.SaveProtection(crypto, key);
            }
            catch
            {
                CryptographicOperations.ZeroMemory(key);
                throw;
            }
        }

        public static bool TryAutoUnlock(out string error)
        {
            error = null;
            try
            {
                var crypto = Settings.Default.Crypto ?? throw new InvalidOperationException("Crypto configuration is missing.");
                if (!Settings.Default.IsCryptoConfigured())
                {
                    error = "Crypto configuration not found.";
                    return false;
                }

                if (!string.Equals(crypto.ProtectionMode, SettingsProtectionMode.SavedAutoUnlock, StringComparison.Ordinal))
                {
                    error = "Current mode requires the master password.";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(crypto.ProtectedAutoUnlockSecret))
                {
                    error = "Auto-unlock secret is missing.";
                    return false;
                }

                Unlock(crypto.ProtectedAutoUnlockSecret, crypto, viaOsKey: true);
                return true;
            }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException || ex is InvalidOperationException)
            {
                SecretsCrypto.ClearSessionKey();
                error = ex.Message;
                return false;
            }
        }

        public static bool TryUnlockWithPassword(string masterPassword, out string error)
        {
            error = null;
            try
            {
                var crypto = Settings.Default.Crypto ?? throw new InvalidOperationException("Crypto configuration is missing.");
                if (!Settings.Default.IsCryptoConfigured())
                {
                    error = "Crypto configuration not found.";
                    return false;
                }

                // Accepted in both protection modes: with UserPassword it is the normal
                // unlock, and with SavedAutoUnlock it recovers the secrets when the
                // OS-protected key cannot be opened (for example, the settings moved to
                // another device or Windows user).
                Unlock(masterPassword, crypto, viaOsKey: false);
                return true;
            }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException || ex is InvalidOperationException)
            {
                SecretsCrypto.ClearSessionKey();
                error = ex is CryptographicException
                    ? "The master password does not match the saved credentials."
                    : ex.Message;
                return false;
            }
        }

        /// <summary>
        /// After a successful password unlock in SavedAutoUnlock mode, stores a new
        /// OS-protected copy of the master password so this device unlocks automatically
        /// again (the previous auto-unlock key belonged to another device or user).
        /// No-op in other modes or when the password never unlocked the secrets.
        /// </summary>
        public static void RebindAutoUnlockToThisDevice(string masterPassword)
        {
            var crypto = Settings.Default.Crypto;
            if (crypto is null ||
                !string.Equals(crypto.ProtectionMode, SettingsProtectionMode.SavedAutoUnlock, StringComparison.Ordinal))
                return;

            crypto.ProtectedAutoUnlockSecret = SecretsCrypto.ProtectWithOsKey(masterPassword);
            Settings.Save();
        }

        /// <summary>
        /// Discards an unrecoverable protection configuration. The stored secret fields
        /// are erased because their key material is gone (the OS-protected auto-unlock
        /// key can no longer be opened and no password derives their key); protection is
        /// disabled until the next first-use configuration.
        /// </summary>
        public static void ResetProtection()
        {
            SecretsCrypto.ClearSessionKey();

            var settings = Settings.Default;
            foreach (var connection in settings.Connections)
                connection.ConnectionString = "";
            foreach (var task in settings.ReplicationTasks)
            {
                task.ConnectionStringSource = "";
                task.ConnectionStringDestination = "";
            }

            settings.Crypto = null;
            Settings.Save();
        }

        private static void Unlock(string keyMaterial, SettingsCryptoConfig crypto, bool viaOsKey)
        {
            var salt = Convert.FromBase64String(crypto.KdfSaltBase64);
            var effectiveMaterial = viaOsKey
                ? SecretsCrypto.UnprotectWithOsKey(keyMaterial)
                : keyMaterial;

            var key = SecretsCrypto.DeriveEncryptionKey(effectiveMaterial, salt, crypto.KdfIterations);
            SecretsCrypto.SetSessionKey(key);

            // Settings were loaded before unlocking; secret fields are decrypted now.
            Settings.Default.DecryptSecrets();
        }
    }
}
