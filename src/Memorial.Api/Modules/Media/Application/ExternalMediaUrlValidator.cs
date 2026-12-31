using System.Net;

namespace Memorial.Api.Modules.Media.Application;

public static class ExternalMediaUrlValidator
{
    public static bool TryValidate(string? url, out string? error)
    {
        error = null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            error = "Разрешены только абсолютные HTTPS URL.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "Учётные данные в URL запрещены.";
            return false;
        }

        var host = uri.Host.TrimEnd('.');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
        {
            error = "Локальные имена хостов запрещены.";
            return false;
        }

        if (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IsForbiddenAddress(address))
        {
            error = "Приватные и служебные IP-адреса запрещены.";
            return false;
        }

        return true;
    }

    private static bool IsForbiddenAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
            return true;
        var bytes = address.GetAddressBytes();
        if (bytes.Length == 4)
        {
            return bytes[0] is 0 or 10 or 127 || bytes[0] >= 224 ||
                   (bytes[0] == 100 && bytes[1] is >= 64 and <= 127) ||
                   (bytes[0] == 169 && bytes[1] == 254) ||
                   (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
                   (bytes[0] == 192 && bytes[1] == 168) ||
                   (bytes[0] == 192 && bytes[1] == 0 && bytes[2] is 0 or 2) ||
                   (bytes[0] == 198 && (bytes[1] == 18 || bytes[1] == 19 || (bytes[1] == 51 && bytes[2] == 100))) ||
                   (bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113);
        }

        return (bytes[0] & 0xfe) == 0xfc || (bytes[0] & 0xc0) == 0xc0 ||
               (bytes[0] == 0xfe && (bytes[1] & 0xc0) == 0x80) || bytes[0] == 0xff ||
               (bytes.Take(12).All(value => value == 0) && IsForbiddenAddress(new IPAddress(bytes[12..])));
    }
}
