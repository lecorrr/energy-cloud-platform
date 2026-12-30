using EnergyCloud.Notifier.Pacing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EnergyCloud.Unit.Notifier;

public sealed class PaceTests
{
    // One instance answers 400 requests a second, a campaign may use half of them, and a phone asks twice: 100 phones.
    private static Pace Pace(string pods = "localhost") => new(
        Options.Create(new PaceOptions
        {
            ApiPods = pods,
            RequestsPerSecondPerPod = 400,
            Share = 0.5,
            RequestsPerPhone = 2,
            Deadline = TimeSpan.FromMinutes(1),
        }),
        NullLogger<Pace>.Instance);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(6_000, 1)]
    [InlineData(6_001, 2)]
    [InlineData(60_000, 10)]
    public void There_are_enough_instances_to_tell_everybody_in_time(int phones, int pods) =>
        Assert.Equal(pods, Pace().PodsFor(phones));

    [Fact]
    public async Task The_phones_are_told_as_fast_as_the_instances_that_are_ready_can_answer() =>
        Assert.Equal(100, await Pace().PhonesPerSecond(TestContext.Current.CancellationToken));

    [Fact]
    public async Task Nobody_is_told_while_no_instance_is_ready() =>
        Assert.Equal(0, await Pace("nobody.invalid").PhonesPerSecond(TestContext.Current.CancellationToken));
}
