using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace FaxTracker.ClientApp
{
    internal static class CredentialStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("FaxTracker.ClientApp.Credentials.v1");

        public static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FaxTracker",
            "client-credentials.dat");

        public static void Save(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username))
                throw new ArgumentException("اسم المستخدم مطلوب.", nameof(username));

            var payload = Encoding.UTF8.GetBytes(username.Trim() + "\n" + (password ?? string.Empty));
            var protectedBytes = ProtectedData.Protect(payload, Entropy, DataProtectionScope.CurrentUser);

            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllBytes(FilePath, protectedBytes);
        }

        public static (string Username, string Password)? Load()
        {
            try
            {
                if (!File.Exists(FilePath))
                    return null;

                var protectedBytes = File.ReadAllBytes(FilePath);
                var raw = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
                var text = Encoding.UTF8.GetString(raw);
                var idx = text.IndexOf('\n');
                if (idx <= 0)
                    return null;
                return (text.Substring(0, idx), text.Substring(idx + 1));
            }
            catch
            {
                Clear();
                return null;
            }
        }

        public static void Clear()
        {
            try
            {
                if (File.Exists(FilePath))
                    File.Delete(FilePath);
            }
            catch
            {
                // Best effort.
            }
        }
    }
}
