using HumanCron.Models;
using NodaTime;
using System;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Turns cron text into a phrase, in the time in which the scheduler reads the text or in that of whoever reads the phrase
/// </summary>
/// <param name="dialect">The scheduler the text is for</param>
/// <param name="clock">Decides which time difference between the zones applies</param>
internal sealed class CronExplainer(CronDialect dialect, IClock clock)
{
    /// <summary>
    /// The times as they are written
    /// </summary>
    public ParseResult<string> Explain(string expression) => CronReader.Read(expression, dialect) switch
    {
        ParseResult<CronSchedule>.Success(var schedule) => CronDescriber.Describe(schedule, dialect),
        var result => PassOn(result)
    };

    /// <summary>
    /// The times as the reader sees them
    /// </summary>
    /// <param name="expression">The cron text</param>
    /// <param name="runsIn">The zone in which the scheduler reads it</param>
    /// <param name="reader">The zone of the reader</param>
    public ParseResult<string> Explain(string expression, RunZone runsIn, DateTimeZone reader) => CronReader.Read(expression, dialect) switch
    {
        ParseResult<CronSchedule>.Success(var schedule) => Explain(schedule, runsIn, reader),
        var result => PassOn(result)
    };

    /// <param name="schedule">The schedule in the zone it runs in</param>
    /// <param name="runsIn">That zone</param>
    /// <param name="reader">The zone of the reader</param>
    public ParseResult<string> Explain(CronSchedule schedule, RunZone runsIn, DateTimeZone reader)
    {
        var inOwnZone = CronDescriber.Describe(schedule, dialect);
        if (reader.Id == runsIn.Zone.Id || !schedule.SampleDates().Any())
        {
            return inOwnZone;
        }

        // The phrase is read by a person, so it does not matter what the scheduler could write
        var now = clock.GetCurrentInstant();
        if (CronZoneShifter.Shift(schedule, runsIn.Zone, RunZone.Of(reader), now, CronDialect.Phrase) is not ParseResult<CronSchedule>.Success(var moved) ||
            CronDescriber.Describe(moved, dialect) is not ParseResult<string>.Success described)
        {
            return new ParseResult<string>.Error(
                $"No HumanCron phrase says exactly when this runs in the time of {reader.Id}. In the time of {runsIn.Name}, it runs {CronDescriber.Explain(schedule)}.",
                ParseErrorReason.NotSupportedByTarget);
        }

        return ClockChangeDetector.Detect(moved, reader, runsIn, now) is { } clockChange
            ? described with { Warnings = [.. described.Warnings, clockChange] }
            : described;
    }

    private static ParseResult<string> PassOn(ParseResult<CronSchedule> result) => result is ParseResult<CronSchedule>.Error error
        ? new ParseResult<string>.Error(error.Message, error.Reason)
        : throw new InvalidOperationException("Only an error can be passed on.");
}
