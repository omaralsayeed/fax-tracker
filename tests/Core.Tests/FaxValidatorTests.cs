using System;
using FaxTracker.Core.Models;
using FaxTracker.Core.Services;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class FaxValidatorTests
    {
        [Fact]
        public void Validate_ValidInput_ReturnsNoErrors()
        {
            var input = new FaxInput(
                "موضوع فاكس تجريبي",
                1,
                "تأشيرة رئيس الشعبة",
                "تأشيرة نائب رئيس الشعبة",
                new[] { new RecipientInput(1, null, null) },
                new Presentation("العقيد فلان", DateTime.Now.AddHours(2), "ملاحظة", null));

            var errors = FaxValidator.Validate(input);
            Assert.Empty(errors);
        }

        [Fact]
        public void Validate_NoBranches_ReturnsError()
        {
            var input = new FaxInput(
                "موضوع",
                1,
                null,
                null,
                Array.Empty<RecipientInput>(),
                null);

            var errors = FaxValidator.Validate(input);
            Assert.Contains(errors, e => e.Contains("فرع"));
        }

        [Fact]
        public void Validate_PresentationWithoutTime_ReturnsError()
        {
            var input = new FaxInput(
                "موضوع",
                1,
                null,
                null,
                new[] { new RecipientInput(1, null, null) },
                new Presentation("القائم بالعرض", default, null, null));

            var errors = FaxValidator.Validate(input);
            Assert.Contains(errors, e => e.Contains("العرض"));
        }

        [Fact]
        public void Validate_MissingSubjectOrSource_ReturnsErrors()
        {
            var input = new FaxInput(
                "   ",
                0,
                null,
                null,
                new[] { new RecipientInput(1, null, null) },
                null);

            var errors = FaxValidator.Validate(input);
            Assert.Equal(2, errors.Count);
        }

        [Fact]
        public void Validate_DuplicateBranches_ReturnsError()
        {
            var input = new FaxInput(
                "موضوع",
                1,
                null,
                null,
                new[] { new RecipientInput(2, null, null), new RecipientInput(2, null, null) },
                null);

            var errors = FaxValidator.Validate(input);
            Assert.Contains(errors, e => e.Contains("تكرار"));
        }
    }
}
