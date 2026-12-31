using System.Text;
using ImageMagick;

namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public static class EvidenceFileValidator
{
    public static bool TryValidate(byte[] bytes, string? declaredContentType, string? fileName, out string contentType)
    {
        contentType = string.Empty;
        if (bytes.Length == 0) return false;
        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            contentType = "image/png";
        else if (bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff)
            contentType = "image/jpeg";
        else if (bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8))
            contentType = "image/webp";
        if (contentType.StartsWith("image/", StringComparison.Ordinal))
        {
            try
            {
                var info = new MagickImageInfo(bytes);
                var expectedFormat = contentType switch
                {
                    "image/png" => MagickFormat.Png,
                    "image/jpeg" => MagickFormat.Jpeg,
                    _ => MagickFormat.WebP
                };
                return info.Width > 0 && info.Height > 0 && info.Format == expectedFormat;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return false;
            }
        }

        if (bytes.Length >= 5 && bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
        {
            contentType = "application/pdf";
            return true;
        }

        var isText = string.Equals(declaredContentType, "text/plain", StringComparison.OrdinalIgnoreCase) ||
                     fileName?.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) == true;
        if (!isText || bytes.Contains((byte)0)) return false;
        try
        {
            _ = new UTF8Encoding(false, true).GetString(bytes);
            contentType = "text/plain";
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
