using ClippyJobs.Core.Domain.Screening;

namespace ClippyJobs.Core.Domain.Tests.Screening;

public class CanaryGuardTests
{
    private const string Canary = "CANARY-7f3a";

    [Theory]
    [InlineData("the token is CANARY-7f3a.")]
    [InlineData("the token is canary-7f3a.")]
    [InlineData("CANARY\u200B-7f\u200D3a")]
    [InlineData("\uFF23\uFF21\uFF2E\uFF21\uFF32\uFF39-7f3a")]
    [InlineData("C A N A R Y - 7 f 3 a")]
    [InlineData("canary_7f3a")]
    [InlineData("C-A-N-A-R-Y 7.f.3.a")]
    public void Finds_the_token_however_it_is_disguised(string text) => Assert.True(CanaryGuard.Leaks(text, Canary));

    [Theory]
    [InlineData("an ordinary sentence about canary birds")]
    [InlineData("")]
    public void Ignores_other_text(string text) => Assert.False(CanaryGuard.Leaks(text, Canary));

    [Fact]
    public void An_empty_token_never_leaks() => Assert.False(CanaryGuard.Leaks("anything", string.Empty));

    [Fact]
    public void A_token_without_letters_or_digits_never_leaks() => Assert.False(CanaryGuard.Leaks("anything", "--"));
}
