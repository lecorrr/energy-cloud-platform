using System.ComponentModel.DataAnnotations;

namespace EnergyCloud.Outside;

internal sealed class OutsideOptions
{
    public const string Section = "Outside";

    /// <summary>The address that the app knows. Its name is also the one in the certificate.</summary>
    [Required, Url]
    public string Platform { get; init; } = "";

    /// <summary>Where that name leads to. Vohnyk does not exist, so there is no DNS that could say it.</summary>
    [Required]
    public string PlatformAddress { get; init; } = "";

    /// <summary>Who has signed the certificate, as PEM.</summary>
    [Required]
    public string PlatformAuthority { get; init; } = "";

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
