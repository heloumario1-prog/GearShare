using Xunit;
namespace GearShare.Contracts.Tests;
public sealed class OutboxRetryPolicyTests
{
    [Theory]
    [InlineData(1,5)]
    [InlineData(2,10)]
    [InlineData(3,20)]
    [InlineData(6,160)]
    [InlineData(7,300)]
    [InlineData(100,300)]
    public void Retry_is_exponential_and_capped(int attempt,int expected)
        => Assert.Equal(expected, GearShare.Contracts.OutboxRetryPolicy.DelaySeconds(attempt));
    [Fact]
    public void Invalid_attempt_is_rejected()
        => Assert.Throws<ArgumentOutOfRangeException>(() => GearShare.Contracts.OutboxRetryPolicy.DelaySeconds(0));
}
