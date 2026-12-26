using System;
using FaxTracker.Core.Data;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class AccountValidationTests
    {
        [Theory]
        [InlineData("branch_1")]
        [InlineData("ops")]
        [InlineData("sec_0123456789abcdef0123456789ab")]
        public void ValidateUsername_AcceptsValidNames(string username)
        {
            AccountRepository.ValidateUsername(username);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("ab")]
        [InlineData("a12345678901234567890123456789012")]
        [InlineData("Branch1")]
        [InlineData("branch-1")]
        [InlineData("branch 1")]
        [InlineData("a'; DROP")]
        [InlineData("user@host")]
        [InlineData("فرع")]
        public void ValidateUsername_RejectsInvalidNames(string username)
        {
            Assert.Throws<ArgumentException>(() => AccountRepository.ValidateUsername(username));
        }

        [Theory]
        [InlineData("admin")]
        [InlineData("root")]
        [InlineData("mysql")]
        [InlineData("mariadb")]
        [InlineData("system")]
        [InlineData("public")]
        [InlineData("fax_branch")]
        public void ValidateUsername_RejectsReservedNames(string username)
        {
            Assert.Throws<ArgumentException>(() => AccountRepository.ValidateUsername(username));
        }

        [Fact]
        public void ValidatePassword_RejectsEmpty()
        {
            Assert.Throws<ArgumentException>(() => AccountRepository.ValidatePassword(""));
            Assert.Throws<ArgumentException>(() => AccountRepository.ValidatePassword(null!));
        }
    }
}
