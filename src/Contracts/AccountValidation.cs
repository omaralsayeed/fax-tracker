using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace FaxTracker.Contracts
{
    public static class AccountValidation
    {
        public const string BranchRoleName = "fax_branch";

        private static readonly Regex UsernamePattern = new Regex("^[a-z0-9_]{3,32}$", RegexOptions.Compiled);

        private static readonly HashSet<string> ReservedUsernames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "admin",
            "root",
            "mysql",
            "mariadb",
            "system",
            "public",
            BranchRoleName
        };

        public static void ValidateUsername(string username)
        {
            if (string.IsNullOrWhiteSpace(username))
                throw new ArgumentException("اسم المستخدم مطلوب.", nameof(username));

            if (!UsernamePattern.IsMatch(username))
                throw new ArgumentException(
                    "اسم المستخدم يجب أن يتكون من 3 إلى 32 حرفاً إنجليزياً صغيراً أو أرقاماً أو (_) فقط.",
                    nameof(username));

            if (ReservedUsernames.Contains(username))
                throw new ArgumentException($"اسم المستخدم '{username}' محجوز ولا يمكن استخدامه لفرع.", nameof(username));
        }

        public static void ValidatePassword(string password)
        {
            if (string.IsNullOrEmpty(password))
                throw new ArgumentException("كلمة المرور مطلوبة.", nameof(password));
        }
    }
}
