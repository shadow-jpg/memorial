using System.Globalization;
using System.Text;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Publishing.Application;

public static class SlugGenerator
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return $"work-{Guid.NewGuid():N}"[..13];
        }

        var output = new StringBuilder(value.Length * 2);
        foreach (var character in value.Trim().ToLowerInvariant())
        {
            var transliterated = character switch
            {
                'а' => "a",
                'б' => "b",
                'в' => "v",
                'г' => "g",
                'д' => "d",
                'е' or 'ё' => "e",
                'ж' => "zh",
                'з' => "z",
                'и' => "i",
                'й' => "y",
                'к' => "k",
                'л' => "l",
                'м' => "m",
                'н' => "n",
                'о' => "o",
                'п' => "p",
                'р' => "r",
                'с' => "s",
                'т' => "t",
                'у' => "u",
                'ф' => "f",
                'х' => "kh",
                'ц' => "ts",
                'ч' => "ch",
                'ш' => "sh",
                'щ' => "sch",
                'ъ' or 'ь' => "",
                'ы' => "y",
                'э' => "e",
                'ю' => "yu",
                'я' => "ya",
                >= 'a' and <= 'z' => character.ToString(),
                >= '0' and <= '9' => character.ToString(),
                '-' or ' ' or '_' or '.' or '/' or '\\' => "-",
                _ when char.IsLetterOrDigit(character) => character.ToString().Normalize(NormalizationForm.FormD)
                    .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    .Aggregate("", (current, c) => c is >= 'a' and <= 'z' or >= '0' and <= '9' ? current + c : current),
                _ => "-"
            };
            output.Append(transliterated);
        }

        var slug = string.Join('-', output.ToString()
            .Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (slug.Length > 220)
        {
            slug = slug[..220].TrimEnd('-');
        }

        return string.IsNullOrWhiteSpace(slug) ? $"work-{Guid.NewGuid():N}"[..13] : slug;
    }

    public static async Task<string> UniqueWorkSlugAsync(
        MemorialDbContext db,
        string title,
        Guid? excludedWorkId,
        CancellationToken cancellationToken)
    {
        var baseSlug = Normalize(title);
        for (var suffix = 1; ; suffix++)
        {
            var candidate = suffix == 1 ? baseSlug : $"{baseSlug}-{suffix}";
            if (!await WorkSlugExistsAsync(db, candidate, excludedWorkId, cancellationToken))
            {
                return candidate;
            }
        }
    }

    public static async Task<bool> WorkSlugExistsAsync(
        MemorialDbContext db,
        string slug,
        Guid? excludedWorkId,
        CancellationToken cancellationToken)
    {
        return await db.Set<Work>().AnyAsync(
                   work => work.Slug == slug && work.Id != excludedWorkId,
                   cancellationToken) ||
               await db.Set<WorkSlugHistory>().AnyAsync(
                   history => history.OldSlug == slug,
                   cancellationToken) ||
               await db.Set<RemovedContentTombstone>().AnyAsync(
                   tombstone => tombstone.OriginalSlug == slug,
                   cancellationToken);
    }

    public static async Task<string> UniquePartSlugAsync(
        MemorialDbContext db,
        Guid workId,
        string title,
        Guid? excludedPartId,
        CancellationToken cancellationToken)
    {
        var baseSlug = Normalize(title);
        for (var suffix = 1; ; suffix++)
        {
            var candidate = suffix == 1 ? baseSlug : $"{baseSlug}-{suffix}";
            var exists = await db.Set<WorkPart>().AnyAsync(
                part => part.WorkId == workId && part.Slug == candidate && part.Id != excludedPartId,
                cancellationToken);
            if (!exists)
            {
                return candidate;
            }
        }
    }
}
