using System.Diagnostics;
using System.Linq;
using NUnit.Framework;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationTextProcessingTests {
        [Test] public void ArabicUsesContextualPresentationFormsAndKeepsMixedRuns() {
            var value = TextProcessing.Present("السَّلَامُ (123) Shop $4.99", "ar", out var rtl, out _);
            Assert.That(rtl, Is.True);
            Assert.That(value.Any(character => character >= '\uFE70' && character <= '\uFEFF'), Is.True);
            Assert.That(value.Any(char.IsSurrogate), Is.False, "Shaping must not emit unmatched UTF-16 units.");
        }
        [Test] public void ThaiAddsBreakOpportunitiesWithoutChangingLetters() {
            const string source = "สวัสดีผู้เล่นเก้าอี้น้ำชา 22 Shop";
            var value = TextProcessing.Present(source, "th", out var rtl, out _);
            Assert.That(rtl, Is.False);
            Assert.That(value, Does.Contain("\u200B"));
            Assert.That(value.Replace("\u200B", ""), Is.EqualTo(source));
        }
        [TestCase("ي", '\uFEF1')][TestCase("بي", '\uFEF2')][TestCase("يب", '\uFEF3')][TestCase("بييب", '\uFEF4')]
        public void ArabicYehRetainsItsContextualArabicForm(string source, char expected) {
            var result = TextProcessing.Present(source, "ar", out _, out _);
            Assert.That(result, Does.Contain(expected.ToString()));
            Assert.That(result.Any(character => character >= '\uFBFC' && character <= '\uFBFF'), Is.False);
        }
        [TestCase("\U0001F600")][TestCase("\U0001F469\u200D\U0001F4BB")][TestCase("e\u0301")]
        public void ThaiDoesNotSplitSupplementaryOrNonThaiGraphemes(string cluster) {
            var value = TextProcessing.Present("สวัสดี " + cluster + " Shop", "th", out _, out _);
            Assert.That(value, Does.Contain(cluster));
            for (var index = 0; index < value.Length; index++) {
                if (char.IsHighSurrogate(value[index])) { Assert.That(index + 1, Is.LessThan(value.Length)); Assert.That(char.IsLowSurrogate(value[++index]), Is.True); }
                else Assert.That(char.IsLowSurrogate(value[index]), Is.False);
            }
        }
        [Test] public void TurkishUsesDeclaredCultureRule() {
            Assert.That(CldrProvider.Category("tr", 1), Is.EqualTo("one"));
            Assert.That(CldrProvider.Category("tr", 2), Is.EqualTo("other"));
        }
        [Test] public void TextProcessingStaysBoundedForRepeatedShortUpdates() {
            var timer = Stopwatch.StartNew();
            for (var index = 0; index < 100; index++) TextProcessing.Present("السَّلَامُ على اللاعبين في المستوى 123", "ar", out _, out _);
            timer.Stop();
            Assert.That(timer.ElapsedMilliseconds, Is.LessThan(1000), "Arabic shaping of 100 short UI updates exceeded the one-second editor budget.");
        }
    }
}