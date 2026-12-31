namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public static class BusinessCalendar
{
    public static DateTimeOffset AddBusinessDays(DateTimeOffset startUtc, int businessDays)
    {
        if (businessDays < 0) throw new ArgumentOutOfRangeException(nameof(businessDays));
        var result = startUtc.ToUniversalTime();
        var counted = 0;
        while (counted < businessDays)
        {
            result = result.AddDays(1);
            if (result.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday) counted++;
        }

        return result;
    }
}
