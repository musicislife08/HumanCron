using System;
using System.Collections.Generic;

namespace HumanCron.Cron;

/// <summary>
/// What one scheduler accepts when it reads cron text. Measured with Hangfire.Core 1.8.25, NCrontab 3.4.0 and Quartz 4.11.0. Unix follows
/// the crontab(5) manual. <see cref="CronDialect"/> has what the text means and how HumanCron writes it.
/// </summary>
internal sealed record CronSyntax
{
    private static readonly IReadOnlyDictionary<string, string> CommonNicknames = new Dictionary<string, string>
    {
        ["@yearly"] = "0 0 1 1 *",
        ["@annually"] = "0 0 1 1 *",
        ["@monthly"] = "0 0 1 * *",
        ["@weekly"] = "0 0 * * 0",
        ["@daily"] = "0 0 * * *",
        ["@midnight"] = "0 0 * * *",
        ["@hourly"] = "0 * * * *"
    };

    private static readonly CronSyntax Unix = new()
    {
        Fields = "must have 5 parts", Format = "minute hour day month dayOfWeek", FewestFields = 5, MostFields = 5, Separators = [' ', '\t'],
        Weekdays = CronFieldRange.Weekday(0, 7), Nicknames = CommonNicknames
    };

    private static readonly CronSyntax NCrontab = new()
    {
        Fields = "must have 6 fields, or 5 without seconds", Format = "second minute hour day month dayOfWeek", FewestFields = 5, MostFields = 6,
        Separators = [' '], Weekdays = CronFieldRange.Weekday(0, 6), HasOpenSteps = true, HasStarInLists = true, HasShortenedNames = true
    };

    private static readonly CronSyntax Hangfire = new()
    {
        Fields = "must have 5 fields, or 6 with seconds first", Format = "[second] minute hour day month dayOfWeek", FewestFields = 5, MostFields = 6,
        Separators = [' ', '\t'], Weekdays = CronFieldRange.Weekday(0, 7), MostDigits = 2, HasOpenSteps = true, HasWrappedRanges = true, RefusesLongSteps = true,
        HasQuestionMarkEverywhere = true, IgnoresNicknameCase = true,
        Nicknames = new Dictionary<string, string>(CommonNicknames) { ["@every_minute"] = "* * * * *", ["@every_second"] = "* * * * * *" }
    };

    private static readonly CronSyntax Quartz = new()
    {
        Fields = "must have 6 or 7 parts", Format = "second minute hour day month dayOfWeek [year]", FewestFields = 6, MostFields = 7, Separators = [' ', '\t'],
        Weekdays = CronFieldRange.Weekday(1, 7), HasOpenSteps = true, HasWrappedRanges = true, RefusesLongSteps = true, HasStarInLists = true,
        HasSpecialDaysInLists = true, RefusesMixedRanges = true, DiffersBetweenVersions = true, IgnoresNicknameCase = true, Nicknames = CommonNicknames
    };

    /// <summary>How many fields there must be, for messages</summary>
    public required string Fields { get; init; }

    /// <summary>The names of the fields, for messages</summary>
    public required string Format { get; init; }

    public required int FewestFields { get; init; }

    public required int MostFields { get; init; }

    /// <summary>What can stand between two fields</summary>
    public required char[] Separators { get; init; }

    public required CronFieldRange Weekdays { get; init; }

    /// <summary>Words such as "@daily" with the 5 or 6 fields they stand for</summary>
    public IReadOnlyDictionary<string, string> Nicknames { get; init; } = new Dictionary<string, string>();

    public bool IgnoresNicknameCase { get; init; }

    /// <summary>Longer numbers are refused, such as "005"</summary>
    public int MostDigits { get; init; } = int.MaxValue;

    /// <summary>Whether "5/15" counts from 5 to the end of the field</summary>
    public bool HasOpenSteps { get; init; }

    /// <summary>Whether "FRI-MON" continues past the end of the field</summary>
    public bool HasWrappedRanges { get; init; }

    /// <summary>
    /// Whether versions of the scheduler disagree about a step behind a name ("MON-FRI/2") and about every day together with L or W ("*,L"). Measured for
    /// Quartz 4.0.0 against 4.10.1 and 4.11.0. Such text has no answer that is right for all of them.
    /// </summary>
    public bool DiffersBetweenVersions { get; init; }

    /// <summary>Whether a range needs two names or two numbers: "MON-5"</summary>
    public bool RefusesMixedRanges { get; init; }

    /// <summary>Whether a step that is as long as the field or longer is an error for the scheduler itself: "*/90"</summary>
    public bool RefusesLongSteps { get; init; }

    /// <summary>Whether "*" can be one value of a list: "5,*/10"</summary>
    public bool HasStarInLists { get; init; }

    /// <summary>Whether L and W can be values of a list: "15,L"</summary>
    public bool HasSpecialDaysInLists { get; init; }

    /// <summary>Whether a name can be written in full or shortened to any length. Otherwise it must have 3 letters.</summary>
    public bool HasShortenedNames { get; init; }

    /// <summary>Whether "?" means the same as "*" in every field, and not only for the two kinds of days</summary>
    public bool HasQuestionMarkEverywhere { get; init; }

    public static CronSyntax Of(CronDialect dialect) => dialect switch
    {
        _ when dialect == CronDialect.Unix => Unix,
        _ when dialect == CronDialect.NCrontab => NCrontab,
        _ when dialect == CronDialect.Hangfire => Hangfire,
        _ when dialect == CronDialect.Quartz => Quartz,
        _ => throw new ArgumentException($"Cron text is not read for {dialect.Name}.", nameof(dialect))
    };
}
