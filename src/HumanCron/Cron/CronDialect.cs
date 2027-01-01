namespace HumanCron.Cron;

/// <summary>
/// What one scheduler's cron text can say, and how it says it
/// </summary>
/// <param name="Name">The name for messages</param>
/// <param name="Seconds">Whether the text starts with a field for seconds</param>
/// <param name="HasYear">Whether the text can end with a year</param>
/// <param name="HasSpecialDays">Whether it knows L, W and #</param>
/// <param name="BothDayFieldsMatch">
/// Whether a day of the month together with a weekday means both. Otherwise either one is enough.
/// </param>
/// <param name="Weekdays">How it writes weekdays</param>
/// <param name="UsesQuestionMark">Whether the day field that is not used must be "?"</param>
/// <param name="MovesMissingDayToLastWeekday">
/// Whether the weekday nearest the 31st is the last weekday of a month without a 31st. Otherwise that month is skipped.
/// </param>
/// <param name="LastDayInList">Whether the last day of the month can be listed with other days: "15,L"</param>
/// <param name="RunsUnevenIntervals">
/// Whether the scheduler also runs intervals that do not fit cron, such as every 2 weeks, without cron text
/// </param>
internal sealed record CronDialect(
    string Name,
    SecondsField Seconds,
    bool HasYear,
    bool HasSpecialDays,
    bool BothDayFieldsMatch,
    WeekdayStyle Weekdays,
    bool UsesQuestionMark,
    bool MovesMissingDayToLastWeekday,
    bool LastDayInList = false,
    bool RunsUnevenIntervals = false)
{
    /// <summary>
    /// The 2nd Monday is "1#2", or the Monday between the 8th and the 14th where both day fields must match
    /// </summary>
    public bool HasNthWeekday => HasSpecialDays || BothDayFieldsMatch;

    public static readonly CronDialect Unix = new(
        "Unix cron", SecondsField.None, HasYear: false, HasSpecialDays: false, BothDayFieldsMatch: false,
        WeekdayStyle.SundayIsZero, UsesQuestionMark: false, MovesMissingDayToLastWeekday: false);

    public static readonly CronDialect NCrontab = new(
        "NCrontab", SecondsField.Required, HasYear: false, HasSpecialDays: false, BothDayFieldsMatch: true,
        WeekdayStyle.SundayIsZero, UsesQuestionMark: false, MovesMissingDayToLastWeekday: false);

    public static readonly CronDialect Hangfire = new(
        "Hangfire", SecondsField.Optional, HasYear: false, HasSpecialDays: true, BothDayFieldsMatch: true,
        WeekdayStyle.SundayIsZero, UsesQuestionMark: false, MovesMissingDayToLastWeekday: false);

    public static readonly CronDialect Quartz = new(
        "Quartz", SecondsField.Required, HasYear: true, HasSpecialDays: true, BothDayFieldsMatch: false,
        WeekdayStyle.QuartzNames, UsesQuestionMark: true, MovesMissingDayToLastWeekday: true, LastDayInList: true,
        RunsUnevenIntervals: true);

    /// <summary>
    /// Everything that any scheduler can say, for schedules that only a person reads
    /// </summary>
    public static readonly CronDialect Phrase = Quartz with { Name = "HumanCron", BothDayFieldsMatch = true, RunsUnevenIntervals = false };

    /// <summary>
    /// What Quartz can run with either cron text or a recurrence rule. A rule can combine dates with weekdays.
    /// </summary>
    public static readonly CronDialect QuartzWithRules = Quartz with { BothDayFieldsMatch = true };

    /// <summary>
    /// Quartz when only its cron text can be used
    /// </summary>
    public static readonly CronDialect QuartzCronOnly = Quartz with { Name = "Quartz cron", RunsUnevenIntervals = false };
}
