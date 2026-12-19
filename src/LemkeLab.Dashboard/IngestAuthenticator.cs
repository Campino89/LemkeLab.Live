using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LemkeLab.Dashboard;

public sealed class IngestAuthenticator
{
    private readonly byte[] _digest;
    public IngestAuthenticator(string token)
    {
        if (!Regex.IsMatch(token, @"\A[A-Za-z0-9_-]{32,128}\z"))
            throw new InvalidOperationException("Set a 32–128 character random ingest token.");
        _digest = SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }

    public bool Authenticate(string? authorization)
    {
        if (authorization is null || !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return false;
        var token = authorization[7..];
        if (token.Length is < 32 or > 128) return false;
        return CryptographicOperations.FixedTimeEquals(_digest, SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    public static IngestAuthenticator FromConfig(IConfiguration config, bool development)
    {
        var file = config["Dashboard:TokenFile"];
        if (!string.IsNullOrWhiteSpace(file) && File.Exists(file))
            return new(File.ReadAllText(file).Trim());
        if (development && config["Dashboard:DevToken"] is { } devToken)
            return new(devToken);
        throw new InvalidOperationException("Collector token file missing.");
    }
}
