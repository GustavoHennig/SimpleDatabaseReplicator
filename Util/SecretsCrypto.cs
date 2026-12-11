using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SimpleDatabaseReplicator.Util
{
    /// <summary>
    /// AES-GCM encryption for individual secret values (connection strings, passwords).
    /// Encrypted values carry the "enc:v1:" prefix, so plaintext and encrypted content can
    /// coexist in the settings file (legacy values are migrated on the next save).
    /// The session key is derived from the master password, or from the auto-unlock secret
    /// protected by the operating system secure area (DPAPI, current user scope).
    /// </summary>
    public static class SecretsCrypto
    {
        public const string EncryptedPrefix = "enc:v1:";
        public const int DefaultKdfIterations = 600000;

        private const int NonceSize = 12;
        private const int TagSize = 16;
        private const int KeySize = 32;
        private const int OsSecretNonceSize = 12;
        private const int OsSecretTagSize = 16;

        // Application-specific entropy combined with the DPAPI master key.
        private static readonly byte[] OsSecretEntropy = SHA256.HashData(
            Encoding.UTF8.GetBytes("SimpleDatabaseReplicator.AutoUnlockSecret.v1"));

        private static byte[] sessionEncryptionKey;

        public static bool IsUnlocked => sessionEncryptionKey is not null;

        public static byte[] GenerateSalt()
        {
            return RandomNumberGenerator.GetBytes(32);
        }

        public static byte[] DeriveEncryptionKey(string keyMaterial, byte[] salt, int iterations)
        {
            var key = new byte[KeySize];
            Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(keyMaterial),
                salt,
                key,
                iterations,
                HashAlgorithmName.SHA512);
            return key;
        }

        public static void SetSessionKey(byte[] key)
        {
            ClearSessionKey();
            sessionEncryptionKey = key;
        }

        public static void ClearSessionKey()
        {
            if (sessionEncryptionKey is not null)
                CryptographicOperations.ZeroMemory(sessionEncryptionKey);
            sessionEncryptionKey = null;
        }

        internal static bool MatchesSessionKey(byte[] key)
        {
            return sessionEncryptionKey is not null &&
                CryptographicOperations.FixedTimeEquals(key, sessionEncryptionKey);
        }

        public static string EncryptSecret(string plaintext, string aadContext, byte[] encryptionKey = null)
        {
            if (string.IsNullOrEmpty(plaintext))
                return plaintext;
            if (encryptionKey is null && plaintext.StartsWith(EncryptedPrefix, StringComparison.Ordinal))
                return plaintext;

            var key = encryptionKey ?? RequireSessionKey();
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var plainBytes = Encoding.UTF8.GetBytes(plaintext);
            var ciphertext = new byte[plainBytes.Length];
            var tag = new byte[TagSize];
            var aad = Encoding.UTF8.GetBytes(aadContext);

            using (var aes = new AesGcm(key, TagSize))
                aes.Encrypt(nonce, plainBytes, ciphertext, tag, aad);

            var payload = new byte[nonce.Length + tag.Length + ciphertext.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
            Buffer.BlockCopy(ciphertext, 0, payload, nonce.Length + tag.Length, ciphertext.Length);

            return EncryptedPrefix + Convert.ToBase64String(payload);
        }

        public static string DecryptSecret(string storedValue, string aadContext)
        {
            if (string.IsNullOrEmpty(storedValue))
                return storedValue;
            if (!storedValue.StartsWith(EncryptedPrefix, StringComparison.Ordinal))
                return storedValue;

            var key = RequireSessionKey();
            var raw = Convert.FromBase64String(storedValue.Substring(EncryptedPrefix.Length));
            if (raw.Length < NonceSize + TagSize)
                throw new CryptographicException("Invalid encrypted content.");

            var nonce = new byte[NonceSize];
            var tag = new byte[TagSize];
            var ciphertext = new byte[raw.Length - NonceSize - TagSize];

            Buffer.BlockCopy(raw, 0, nonce, 0, NonceSize);
            Buffer.BlockCopy(raw, NonceSize, tag, 0, TagSize);
            Buffer.BlockCopy(raw, NonceSize + TagSize, ciphertext, 0, ciphertext.Length);

            var plainBytes = new byte[ciphertext.Length];
            var aad = Encoding.UTF8.GetBytes(aadContext);

            using (var aes = new AesGcm(key, TagSize))
                aes.Decrypt(nonce, ciphertext, tag, plainBytes, aad);

            return Encoding.UTF8.GetString(plainBytes);
        }

        /// <summary>
        /// Protects a small secret using the OS secure area (DPAPI, current user).
        /// The blob can only be recovered on the same machine and user account.
        /// </summary>
        public static string ProtectWithOsKey(string secret)
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Automatic unlock is available only on Windows.");

            var nonce = RandomNumberGenerator.GetBytes(OsSecretNonceSize);
            var plainBytes = Encoding.UTF8.GetBytes(secret);
            var cipher = new byte[plainBytes.Length];
            var tag = new byte[OsSecretTagSize];
            var aad = OsSecretEntropy;

            using (var aes = new AesGcm(AppOsSecretKey, OsSecretTagSize))
                aes.Encrypt(nonce, plainBytes, cipher, tag, aad);

            var protectedByOs = ProtectedData.Protect(
                Concat(nonce, tag, cipher),
                OsSecretEntropy,
                DataProtectionScope.CurrentUser);

            return Convert.ToBase64String(protectedByOs);
        }

        /// <summary>
        /// Recovers a secret protected by <see cref="ProtectWithOsKey"/>. Throws when the
        /// current OS user/machine cannot decrypt the blob.
        /// </summary>
        public static string UnprotectWithOsKey(string protectedSecret)
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Automatic unlock is available only on Windows.");

            var raw = ProtectedData.Unprotect(
                Convert.FromBase64String(protectedSecret),
                OsSecretEntropy,
                DataProtectionScope.CurrentUser);

            if (raw.Length < OsSecretNonceSize + OsSecretTagSize)
                throw new CryptographicException("Invalid OS-protected secret.");

            var nonce = new byte[OsSecretNonceSize];
            var tag = new byte[OsSecretTagSize];
            var cipher = new byte[raw.Length - OsSecretNonceSize - OsSecretTagSize];

            Buffer.BlockCopy(raw, 0, nonce, 0, OsSecretNonceSize);
            Buffer.BlockCopy(raw, OsSecretNonceSize, tag, 0, OsSecretTagSize);
            Buffer.BlockCopy(raw, OsSecretNonceSize + OsSecretTagSize, cipher, 0, cipher.Length);

            var plain = new byte[cipher.Length];
            var aad = OsSecretEntropy;

            using (var aes = new AesGcm(AppOsSecretKey, OsSecretTagSize))
                aes.Decrypt(nonce, cipher, tag, plain, aad);

            return Encoding.UTF8.GetString(plain);
        }

        // Symmetric key for the AES layer that wraps the DPAPI payload (defense in depth
        // against blob substitution; DPAPI already binds the data to the OS user).
        private static readonly byte[] AppOsSecretKey = SHA256.HashData(
            Encoding.UTF8.GetBytes("SimpleDatabaseReplicator.OsSecretKey.v1"));

        private static byte[] Concat(params byte[][] parts)
        {
            var total = new byte[parts.Sum(p => p.Length)];
            int offset = 0;
            foreach (var part in parts)
            {
                Buffer.BlockCopy(part, 0, total, offset, part.Length);
                offset += part.Length;
            }
            return total;
        }

        private static byte[] RequireSessionKey()
        {
            return sessionEncryptionKey ?? throw new InvalidOperationException(
                "The encryption session key was not initialized. The master password must be unlocked before handling secrets.");
        }
    }
}
