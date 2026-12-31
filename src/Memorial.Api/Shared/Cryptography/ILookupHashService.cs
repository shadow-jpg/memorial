using System.Security.Cryptography;
using System.Text;

namespace Memorial.Api.Shared.Cryptography;

public interface ILookupHashService
{
    string ComputeEmailHash(string email);
}

public sealed class HmacLookupHashService : ILookupHashService
{
    private readonly byte[] _key;

    public HmacLookupHashService(IConfiguration configuration, ILogger<HmacLookupHashService> logger)
    {
        var configured = configuration["Crypto:LocalKekBase64"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            try
            {
                _key = Convert.FromBase64String(configured);
            }
            catch (FormatException exception)
            {
                throw new InvalidOperationException("Crypto:LocalKekBase64 must be valid Base64.", exception);
            }

            if (_key.Length != 32)
                throw new InvalidOperationException("Crypto:LocalKekBase64 must decode to exactly 32 bytes.");
        }
        else
        {
            _key = RandomNumberGenerator.GetBytes(32);
            logger.LogInformation("Using a process-local HMAC key for private email lookup indexes.");
        }
    }

    public string ComputeEmailHash(string email)
    {
        using var hmac = new HMACSHA256(_key);
        return Convert.ToHexString(hmac.ComputeHash(
            Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant()))).ToLowerInvariant();
    }
}
