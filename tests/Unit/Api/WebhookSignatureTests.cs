using System.Text;
using EnergyCloud.Api.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Time.Testing;

namespace EnergyCloud.Unit.Api;

public sealed class WebhookSignatureTests
{
    // The example of the specification: https://github.com/standard-webhooks/standard-webhooks/blob/main/spec/standard-webhooks.md
    private const string Secret = "whsec_MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw"; // gitleaks:allow
    private const string Id = "msg_p5jXN8AQM9LWM0D4loKWxJek";
    private const long SentAt = 1614265330;
    private const string Body = """{"test": 2432232314}""";
    private const string Signature = "v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=";

    private static readonly DateTimeOffset _sentAt = DateTimeOffset.FromUnixTimeSeconds(SentAt);

    [Fact]
    public void The_example_of_the_specification_is_valid() => Assert.True(Check());

    [Fact]
    public void One_valid_signature_among_several_is_enough() =>
        Assert.True(Check(signature: $"v1,{Convert.ToBase64String(new byte[32])} {Signature}"));

    [Theory]
    [InlineData("another_id", null, null, null)]
    [InlineData("", null, null, null)]
    [InlineData(null, "1614265331", null, null)]
    [InlineData(null, "yesterday", null, null)]
    [InlineData(null, null, "", null)]
    [InlineData(null, null, "v1,", null)]
    [InlineData(null, null, "v1a,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=", null)]
    [InlineData(null, null, null, """{"test": 2432232315}""")]
    public void A_message_that_was_changed_is_not_valid(string? id, string? sentAt, string? signature, string? body) =>
        Assert.False(Check(id ?? Id, sentAt ?? $"{SentAt}", signature ?? Signature, body ?? Body));

    [Theory]
    [InlineData(-301, false)]
    [InlineData(-300, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void A_message_is_valid_for_five_minutes(int secondsLater, bool valid) =>
        Assert.Equal(valid, Check(now: _sentAt.AddSeconds(secondsLater)));

    [Fact]
    public void A_message_without_the_headers_is_not_valid() =>
        Assert.False(Checker(_sentAt).IsValid(new HeaderDictionary(), Encoding.UTF8.GetBytes(Body)));

    [Fact]
    public void A_secret_without_its_prefix_is_refused() =>
        Assert.Throws<FormatException>(() => WebhookSignature.ReadSecret("MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw"));

    private static bool Check(
        string id = Id, string? sentAt = null, string signature = Signature, string body = Body, DateTimeOffset? now = null)
    {
        var headers = new HeaderDictionary
        {
            ["webhook-id"] = id,
            ["webhook-timestamp"] = sentAt ?? $"{SentAt}",
            ["webhook-signature"] = signature,
        };
        return Checker(now ?? _sentAt).IsValid(headers, Encoding.UTF8.GetBytes(body));
    }

    private static WebhookSignature Checker(DateTimeOffset now) =>
        new(WebhookSignature.ReadSecret(Secret), new FakeTimeProvider(now));
}
