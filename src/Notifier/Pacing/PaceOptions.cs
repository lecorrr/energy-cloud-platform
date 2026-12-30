using System.ComponentModel.DataAnnotations;

namespace EnergyCloud.Notifier.Pacing;

internal sealed class PaceOptions
{
    public const string Section = "Pace";

    /// <summary>The API inside the cluster. The name in it resolves to the address of every single instance.</summary>
    [Required, Url]
    public string Api { get; init; } = "";

    /// <summary>What one instance of the API answers in a second within its limits. Measured, not guessed.</summary>
    [Range(1, 1_000_000)]
    public int RequestsPerSecondPerPod { get; init; }

    /// <summary>How much of that a campaign may use. The rest is for everybody who opens the app without a push.</summary>
    [Range(0.05, 1)]
    public double Share { get; init; } = 0.6;

    /// <summary>What the app asks when somebody opens it: the outages and the account.</summary>
    [Range(1, 100)]
    public int RequestsPerPhone { get; init; } = 2;

    /// <summary>How soon everybody should know.</summary>
    [Range(typeof(TimeSpan), "00:00:10", "02:00:00")]
    public TimeSpan Deadline { get; init; }
}
