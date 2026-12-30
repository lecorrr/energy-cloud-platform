using System.ComponentModel.DataAnnotations;

namespace EnergyCloud.Outside;

internal sealed class OutsideOptions
{
    public const string Section = "Outside";

    /// <summary>Where the platform is reached from the internet.</summary>
    [Required, Url]
    public string Platform { get; init; } = "";

    [Required]
    public string TokenIssuer { get; init; } = "";

    [Required]
    public string TokenAudience { get; init; } = "";

    /// <summary>The key that customers' tokens are signed with, as PEM.</summary>
    [Required]
    public string TokenKey { get; init; } = "";

    [Required]
    public string OperatorSecret { get; init; } = "";

    /// <summary>How long after a push the average person opens the app.</summary>
    [Range(0, 600)]
    public double SecondsUntilOpened { get; init; } = 8;
}
