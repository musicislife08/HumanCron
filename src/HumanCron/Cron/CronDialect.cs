namespace HumanCron.Cron;

/// <summary>
/// What one scheduler's cron text can say, and how it says it
/// </summary>
/// <param name="Name">The name for messages</param>
/// <param name="HasSeconds">Whether the text starts with a field for seconds</param>
/// <param name="HasYear">Whether the text can end with a year</param>
/// <param name="HasSpecialDays">Whether it knows L, W and #</param>
/// <param name="BothDayFieldsMatch">
/// Whether a day of the month together with a weekday means both. Otherwise either one is enough.
/// </param>
/// <param name="Weekdays">How it writes weekdays</param>
/// <param name="UsesQuestionMark">Whether the day field that is not used must be "?"</param>
internal sealed record CronDialect(
    string Name,
    bool HasSeconds,
    bool HasYear,
    bool HasSpecialDays,
    bool BothDayFieldsMatch,
    WeekdayStyle Weekdays,
    bool UsesQuestionMark)
{
    /// <summary>
    /// The 2nd Monday is "1#2", or the Monday between the 8th and the 14th where both day fields must match
    /// </summary>
    public bool HasNthWeekday => HasSpecialDays || BothDayFieldsMatch;

    public static readonly CronDialect Unix = new(
        "Unix cron", HasSeconds: false, HasYear: false, HasSpecialDays: false, BothDayFieldsMatch: false,
        WeekdayStyle.SundayIsZero, UsesQuestionMark: false);

    public static readonly CronDialect NCrontab = new(
        "NCrontab", HasSeconds: true, HasYear: false, HasSpecialDays: false, BothDayFieldsMatch: true,
        WeekdayStyle.SundayIsZero, UsesQuestionMark: false);

    public static readonly CronDialect Hangfire = new(
        "Hangfire", HasSeconds: true, HasYear: false, HasSpecialDays: true, BothDayFieldsMatch: true,
        WeekdayStyle.SundayIsZero, UsesQuestionMark: false);

    public static readonly CronDialect Quartz = new(
        "Quartz cron", HasSeconds: true, HasYear: true, HasSpecialDays: true, BothDayFieldsMatch: false,
        WeekdayStyle.QuartzNames, UsesQuestionMark: true);
}
