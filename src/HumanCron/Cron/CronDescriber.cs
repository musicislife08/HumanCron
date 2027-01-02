using HumanCron.Cron.Days;
using HumanCron.Cron.Relaxed;
using HumanCron.Formatting;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using NodaTime;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Says when a schedule runs, as a phrase that means exactly the same. When there is none, the error says it in plain words.
/// </summary>
internal static class CronDescriber
{
    /// <summary>Only the result counts here, so messages need no suggestions</summary>
    private static readonly SuggestionTarget WithoutSuggestions = new(null, _ => false);

    private static readonly ScheduleParserOptions Options = new() { TimeZone = DateTimeZone.Utc };

    public static ParseResult<string> Describe(CronSchedule schedule, CronDialect dialect)
    {
        if (!schedule.SampleDates().Any())
        {
            return Refuse("This never runs, because none of its days occurs in its months.");
        }

        return PhraseCandidates.Of(schedule).Select(candidate => Check(candidate, schedule, dialect)).FirstOrDefault(phrase => phrase is not null)
               ?? Refuse($"No HumanCron phrase says exactly this schedule. It runs {Explain(schedule)}.");
    }

    /// <summary>
    /// When it runs in plain words: "on the 1st and 3rd Monday of every month at 9am"
    /// </summary>
    public static string Explain(CronSchedule schedule) => ScheduleDescription.Describe(InWeeks(schedule), namesMidnight: true);

    /// <summary>
    /// The phrase when it reads back as the same schedule, otherwise null
    /// </summary>
    private static ParseResult<string>? Check(ScheduleSpec candidate, CronSchedule schedule, CronDialect dialect)
    {
        var phrase = NaturalLanguageFormatter.Format(candidate);
        return Compile(phrase)?.RunBy(dialect) is { } compiled && compiled.HasSameFireTimes(schedule)
            ? new ParseResult<string>.Success(phrase)
            {
                // The warning is about the days that the phrase names
                Warnings = FindSkippedDates(compiled, dialect) is { } skipped ? [skipped] : []
            }
            : null;
    }

    /// <summary>
    /// A range of dates simply ends with the month. But one that starts on February 29 has no run at all in most years.
    /// </summary>
    private static ParseWarning? FindSkippedDates(CronSchedule schedule, CronDialect dialect) =>
        SkippedDateDetector.Detect(schedule, dialect) ??
        (schedule.Day is DaysOfMonth range && DayRelaxer.MissesAYear(schedule)
            ? SkippedDateDetector.Detect(schedule with { Day = new DaysOfMonth(new ValueList([range.Days.Values(1, 31)[0]])) }, dialect)
            : null);

    private static CronSchedule? Compile(string phrase)
    {
        if (Read(phrase) is not { } read)
        {
            return null;
        }

        var spec = IntervalUnits.Simplify(read);
        return CompileRules.FindProblem(spec, WithoutSuggestions) is null ? CronScheduleBuilder.Build(spec) : null;
    }

    /// <summary>
    /// The phrase as the strict parser reads it, or null when it refuses it
    /// </summary>
    public static ScheduleSpec? Read(string phrase) =>
        new NaturalLanguageParser().Parse(phrase, Options, WithoutSuggestions) is ParseResult<ScheduleSpec>.Success(var spec) ? spec : null;

    /// <summary>
    /// Mondays on days 1 to 7 and 15 to 21 are the 1st and 3rd Monday
    /// </summary>
    private static CronSchedule InWeeks(CronSchedule schedule)
    {
        if (schedule.Day is not WeekdaysOnDates on)
        {
            return schedule;
        }

        var weeks = new WeekdaysInWeeks(on.Dates.Days.Values(1, 31).Select(day => (day + 6) / 7).Distinct().ToList(), on.Weekdays);
        return weeks.Weeks.Max() < 5 && weeks.DaysOfMonth.SequenceEqual(on.Dates.Days.Values(1, 31)) ? schedule with { Day = weeks } : schedule;
    }

    private static ParseResult<string> Refuse(string message) => new ParseResult<string>.Error(message, ParseErrorReason.NotSupportedByTarget);
}
