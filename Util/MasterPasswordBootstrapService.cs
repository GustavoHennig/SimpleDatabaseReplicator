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
    /// master password typed on every startup, or a random auto-unlock secret stored
    /// inside the OS secure area (DPAPI, current user).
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
                var autoUnlockSecret = Guid.NewGuid().ToString("N");
                settings.Crypto.ProtectionMode = SettingsProtectionMode.SavedAutoUnlock;
                settings.Crypto.ProtectedAutoUnlockSecret = SecretsCrypto.ProtectWithOsKey(autoUnlockSecret);
                keyMaterial = autoUnlockSecret;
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

                if (!string.Equals(crypto.ProtectionMode, SettingsProtectionMode.UserPassword, StringComparison.Ordinal))
                {
                    error = "Current mode uses the saved auto-unlock key.";
                    return false;
                }

                Unlock(masterPassword, crypto, viaOsKey: false);
                return true;
            }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException || ex is InvalidOperationException)
            {
                SecretsCrypto.ClearSessionKey();
                error = ex.Message;
                return false;
            }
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
