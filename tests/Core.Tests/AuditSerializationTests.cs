using FaxTracker.Core.Data;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class AuditSerializationTests
    {
        [Fact]
        public void SerializeDetails_Null_ReturnsNull()
        {
            Assert.Null(AuditRepository.SerializeDetails(null));
        }

        [Fact]
        public void SerializeDetails_PreservesArabicTextAndOldNewKeys()
        {
            var payload = new
            {
                subject = new { old = "موضوع قديم", @new = "موضوع جديد" },
                count = 3
            };

            var json = AuditRepository.SerializeDetails(payload);

            Assert.NotNull(json);
            Assert.Contains("موضوع قديم", json);
            Assert.Contains("موضوع جديد", json);
            Assert.Contains("\"old\"", json);
            Assert.Contains("\"new\"", json);
        }

        [Theory]
        [InlineData("100%", "100!%")]
        [InlineData("a_b", "a!_b")]
        [InlineData("a!b", "a!!b")]
        [InlineData("2026-12-24-1", "2026-12-24-1")]
        public void EscapeLikePattern_EscapesWildcardsAndEscapeChar(string input, string expected)
        {
            Assert.Equal(expected, AuditRepository.EscapeLikePattern(input));
        }
    }
}
