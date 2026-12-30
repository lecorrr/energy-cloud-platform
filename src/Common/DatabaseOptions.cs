using System.ComponentModel.DataAnnotations;
using Npgsql;

namespace EnergyCloud.Common;

public sealed class DatabaseOptions
{
    public const string Section = "Database";

    [Required]
    public string Host { get; init; } = "";

    [Range(1, 65535)]
    public int Port { get; init; } = 5432;

    [Required]
    public string Name { get; init; } = "";

    [Required]
    public string User { get; init; } = "";

    [Required]
    public string Password { get; init; } = "";

    /// <summary>The certificate that the server's must be signed with. Only tests go without it.</summary>
    public string? RootCertificate { get; init; }

    [Range(1, 100)]
    public int MaxConnections { get; init; } = 10;

    [Range(1, 60)]
    public int TimeoutSeconds { get; init; } = 5;

    public NpgsqlConnectionStringBuilder Connection(string application) => new()
    {
        Host = Host,
        Port = Port,
        Database = Name,
        Username = User,
        Password = Password,
        SslMode = RootCertificate is null ? SslMode.Prefer : SslMode.VerifyFull,
        RootCertificate = RootCertificate,
        // Without this Npgsql looks for a Kerberos library first, which the images rightly do not have.
        GssEncryptionMode = GssEncryptionMode.Disable,
        ApplicationName = application,
        MaxPoolSize = MaxConnections,
        Timeout = 3,
        CommandTimeout = TimeoutSeconds,
        // After a timeout the connection is given up at once. An answer that still arrives could be a commit that has
        // stopped waiting for its second copy, and PostgreSQL reports that one as a success with a warning.
        CancellationTimeout = -1,
        KeepAlive = 10,
    };
}
