using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Formatting;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Utilities;
using NodaTime;
using Quartz;
using System;
using System.Collections.Generic;
using System.Linq;
using Duration = NodaTime.Duration;
using CronModelBuilder = HumanCron.Cron.CronScheduleBuilder;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;
using QuartzIntervalUnit = Quartz.IntervalUnit;

namespace HumanCron.Quartz;

/// <summary>
/// Says when a Quartz trigger runs. What a phrase cannot say about a trigger is a warning or an error, never left out silently.
/// </summary>
/// <param name="clock">Decides which runs are still to come, and which time difference between the zones applies</param>
internal sealed class QuartzExplainer(IClock clock)
{
    /// <summary>
    /// How many runs are compared with those of the real trigger. Every difference in how weeks, months and leap years are counted
    /// shows much earlier.
    /// </summary>
    private const int ComparedRuns = 500;

    /// <summary>Quartz stops planning at about 100 years</summary>
    private const int ComparedYears = 60;

    /// <summary>From December 31, 2037 on, .NET moves the clocks of some zones that have summer time by mistake, and Quartz with them</summary>
    private const int LastYearOfRightClocks = 2036;

    /// <summary>Clocks change on other dates each year, and the calendar repeats after 28 years</summary>
    private const int YearsOfClockChanges = 28;

    /// <summary>Time zones have no reliable rules before this year</summary>
    private const int FirstYear = 1900;

    private int LastPlannedYear => clock.GetCurrentInstant().InUtc().Year + FittingTimes.YearsAhead;

    private readonly CronExplainer _cron = new(CronDialect.Quartz, clock);

    /// <param name="trigger">The trigger</param>
    /// <param name="reader">The zone of whoever reads the phrase, or null for that of the trigger</param>
    public ParseResult<string> Explain(ITrigger trigger, DateTimeZone? reader)
    {
        var result = ExplainSchedule(trigger, reader, hasStart: true);

        // Nothing is planned that far ahead, so an end there is none
        var hasEnd = trigger.EndTimeUtc?.Year <= LastPlannedYear;
        string?[] limits =
        [
            hasEnd && trigger.EndTimeUtc is { } end ? $"ends on {MomentText.Write(Instant.FromDateTimeOffset(end), reader ?? ZoneOf(trigger) ?? DateTimeZone.Utc)}" : null,
            trigger.CalendarName is { } calendar ? $"leaves out the times in the calendar \"{calendar}\"" : null
        ];

        return limits.All(limit => limit is null)
            ? result
            : Refuse(
                $"This trigger {string.Join(" and ", limits.OfType<string>())}, and no HumanCron phrase says that. " + result switch
                {
                    ParseResult<string>.Success success => string.Join(
                        ' ', success.Warnings.Select(warning => warning.Message).Prepend($"Apart from that, it runs {PhraseText.Capitalize(success.Value)}.")),
                    var error => ((ParseResult<string>.Error)error).Message
                });
    }

    /// <summary>
    /// The same for a schedule without a trigger, so that it is not known when it starts
    /// </summary>
    public ParseResult<string> Explain(IScheduleBuilder schedule) => ExplainSchedule(
        TriggerBuilder.Create().WithSchedule(schedule).StartAt(clock.GetCurrentInstant().ToDateTimeOffset()).Build(), reader: null, hasStart: false);

    private ParseResult<string> ExplainSchedule(ITrigger trigger, DateTimeZone? reader, bool hasStart)
    {
        if (ZoneOf(trigger) is not { } zone)
        {
            return Refuse(
                $"HumanCron can only describe cron triggers, recurrence rules and calendar intervals, and this is another kind of trigger: {trigger.GetType().Name}.");
        }

        if (trigger is not ICronTrigger && (trigger.StartTimeUtc.Year < FirstYear || trigger.StartTimeUtc.Year > LastPlannedYear))
        {
            return Refuse(
                $"This trigger starts on {MomentText.Write(Instant.FromDateTimeOffset(trigger.StartTimeUtc), reader ?? zone)}. HumanCron only describes counts that start " +
                $"between {FirstYear} and {LastPlannedYear}.");
        }

        return trigger switch
        {
            ICronTrigger { CronExpressionString: { } text } => CronReader.Read(text, CronDialect.Quartz) switch
            {
                ParseResult<CronSchedule>.Success(var schedule) => ExplainCron(schedule, trigger, zone, reader, hasStart),
                var result => PassOn(result)
            },
            IRecurrenceTrigger { RecurrenceRule: { } rule } => ExplainRule(rule, trigger, zone, reader, hasStart),
            ICalendarIntervalTrigger interval => ExplainInterval(interval, zone, reader, hasStart),
            _ => new ParseResult<string>.Error("The trigger has no schedule.", ParseErrorReason.NotUnderstood)
        };
    }

    /// <summary>
    /// The zone in which a trigger counts, or null for other kinds of triggers
    /// </summary>
    private static TimeZoneInfo? ClockOf(ITrigger trigger) => trigger switch
    {
        ICronTrigger cron => cron.TimeZone,
        IRecurrenceTrigger recurrence => recurrence.TimeZone,
        ICalendarIntervalTrigger interval => interval.TimeZone,
        _ => null
    };

    /// <summary>
    /// The same zone in NodaTime, which the zone of the reader comes from too. .NET has other rules for some zones after 2037, which would
    /// look like a clock change.
    /// </summary>
    private static DateTimeZone? ZoneOf(ITrigger trigger) => ClockOf(trigger) is { } clock
        ? DateTimeZoneProviders.Tzdb.GetZoneOrNull(clock.Id) ?? TimeZoneConverter.ToDateTimeZone(clock)
        : null;

    /// <summary>
    /// A schedule that does not count from its start. The phrase is complete unless the trigger starts later.
    /// </summary>
    private ParseResult<string> ExplainCron(CronSchedule schedule, ITrigger trigger, DateTimeZone zone, DateTimeZone? reader, bool hasStart)
    {
        var result = _cron.Explain(schedule, RunZone.Of(zone), reader ?? zone);
        var now = clock.GetCurrentInstant();
        var start = StartOf(trigger);
        if (!hasStart || start <= now || result is not ParseResult<string>.Success success ||
            FittingTimes.FindNext(schedule, now.InZone(zone)) is not { } next || next.InZoneLeniently(zone).ToInstant() >= start)
        {
            return result;
        }

        return Warn(success, $"This trigger starts on {MomentText.Write(start, reader ?? zone)} and does not run before that. The text does not say so.");
    }

    private ParseResult<string> ExplainRule(string rule, ITrigger trigger, DateTimeZone zone, DateTimeZone? reader, bool hasStart)
    {
        var start = StartOf(trigger).InZone(zone).LocalDateTime;
        var result = RecurrenceRuleReader.Read(rule, hasStart ? start : null, zone);
        if (result is not ParseResult<QuartzRecurrence>.Success(var recurrence))
        {
            return PassOn(result);
        }

        // A rule can only end with a year. Its start has to keep it out of the years before.
        var startsTooEarly = !hasStart && recurrence.Fitting.Year is { } year && year != start.Year;
        if (startsTooEarly)
        {
            trigger = trigger.GetTriggerBuilder().StartAt(zone.AtStartOfDay(new LocalDate(recurrence.Fitting.Year!.Value, 1, 1)).ToDateTimeOffset()).Build();
        }

        var explained = recurrence is { Interval: 1, NamesStart: true } && (recurrence.NamesDay || recurrence.Unit == IntervalUnit.Days)
            ? RunsLike(trigger, recurrence.Fitting) ? ExplainCron(recurrence.Fitting, trigger, zone, reader, hasStart) : RefuseCount(trigger, zone, recurrence)
            : ExplainCount(recurrence, trigger, zone, reader, hasStart);

        return startsTooEarly && explained is ParseResult<string>.Success success
            ? Warn(success, $"The schedule itself only ends with the year {recurrence.Fitting.Year}. Its trigger has to start in that year, otherwise it also runs before.")
            : explained;
    }

    /// <summary>
    /// A schedule that runs only in every second week or every fifth month, counted from its start
    /// </summary>
    private ParseResult<string> ExplainCount(QuartzRecurrence recurrence, ITrigger trigger, DateTimeZone zone, DateTimeZone? reader, bool hasStart)
    {
        var runs = RunsOf(trigger).Take(ComparedRuns).ToList();
        if (runs.Count == 0)
        {
            return Refuse(recurrence.Fitting.Year is null
                ? "This never runs, because the days it chooses are never in the time it counts."
                : "This never runs, because no day fits before it ends.");
        }

        if (!HasRuns(recurrence, runs, ClockOf(trigger)!) || !CountsLikeInUtc(recurrence, trigger, zone))
        {
            return RefuseCount(trigger, zone, recurrence);
        }

        // From here on with the week start of phrases, which makes no difference unless the rule splits a weekend or other days that belong to one week
        var written = recurrence;
        recurrence = recurrence.WithWeeksOfPhrases();
        var hasOtherWeeks = !HasRuns(recurrence, runs, ClockOf(trigger)!);

        // The times of a rule that names none are those of its start
        var timed = recurrence.NamesStart ? recurrence.Fitting : WithTimeOf(runs[0], recurrence.Fitting);
        var (forReader, first) = (recurrence, runs[0]);
        var now = clock.GetCurrentInstant();
        var nextRun = hasStart ? $" {DescribeNextRun(trigger, reader ?? zone)}" : "";
        var readsElsewhere = reader is not null && reader.Id != zone.Id;

        // A sentence is in the time of the trigger. A reader somewhere else has to be told that.
        ParseResult<string> RefuseWith(string sentence) => Refuse(
            (readsElsewhere
                ? $"No HumanCron phrase says exactly when this runs in the time of {reader!.Id}. In the time of {zone.Id}, it runs "
                : "No HumanCron phrase says exactly this schedule. It runs ") + $"{sentence}.{nextRun}");

        if (!hasOtherWeeks && reader is not null && reader.Id != zone.Id)
        {
            var difference = Duration.FromSeconds(ZoneDifference.InSeconds(zone, reader, now));
            var movedRuns = runs.Select(run => (run.InUtc().ToInstant() + difference).InUtc().LocalDateTime).ToList();
            if (CronZoneShifter.Shift(timed, zone, RunZone.Of(reader), now, CronDialect.Phrase) is not ParseResult<CronSchedule>.Success(var moved) ||
                !((recurrence with { Fitting = recurrence.NamesStart ? moved : recurrence.Fitting }).WithWeeksOfPhrases() is var counted && HasRuns(counted, movedRuns, ClockOf(trigger)!)) ||
                RecurrencePhrases.Find(counted) is null)
            {
                return RefuseWith(RecurrencePhrases.Explain(recurrence, hasStart ? runs[0] : null));
            }

            (forReader, timed, first) = (counted, moved, movedRuns[0]);
        }

        if (hasOtherWeeks)
        {
            return RefuseWith($"{RecurrencePhrases.Explain(written, hasStart ? runs[0] : null)}, and its weeks start on {written.WeekStart}");
        }

        if (recurrence.RunsOnce(runs[0].Date) || RecurrencePhrases.Find(forReader) is not { } phrase)
        {
            return RefuseWith(RecurrencePhrases.Explain(recurrence, hasStart ? runs[0] : null));
        }

        var textZone = reader ?? zone;
        var today = now.InZone(textZone).Date;
        var skipped = SkippedDateDetector.Detect(forReader.Fitting, CronDialect.Quartz, forReader.ReachedMonths(first.Date, today));
        var clockChange = reader is null ? null : ClockChangeDetector.Detect(timed, reader, RunZone.Of(zone), now);
        var explained = new ParseResult<string>.Success(phrase) { Warnings = [.. new[] { skipped, clockChange }.OfType<ParseWarning>()] };

        return hasStart ? WarnAboutCount(explained, trigger, textZone) : explained;
    }

    /// <summary>
    /// Calendar intervals. Those of seconds, minutes and hours count real time, like the ones HumanCron creates. Longer ones are like a
    /// recurrence rule without a day or time, if they keep their hour when the clocks change.
    /// </summary>
    private ParseResult<string> ExplainInterval(ICalendarIntervalTrigger trigger, DateTimeZone zone, DateTimeZone? reader, bool hasStart)
    {
        var written = new ScheduleSpec
        {
            Interval = trigger.RepeatInterval,
            Unit = trigger.RepeatIntervalUnit switch
            {
                QuartzIntervalUnit.Second => IntervalUnit.Seconds,
                QuartzIntervalUnit.Minute => IntervalUnit.Minutes,
                QuartzIntervalUnit.Hour => IntervalUnit.Hours,
                QuartzIntervalUnit.Day => IntervalUnit.Days,
                QuartzIntervalUnit.Week => IntervalUnit.Weeks,
                QuartzIntervalUnit.Month => IntervalUnit.Months,
                QuartzIntervalUnit.Year => IntervalUnit.Years,
                var unit => throw new InvalidOperationException($"Quartz does not build calendar intervals of {unit}.")
            },
            TimeZone = zone
        };
        var spec = IntervalUnits.InLargestUnit(written);
        var every = PhraseWriter.Interval(written);
        if (!CompileRules.IsEven(spec))
        {
            return spec.Unit < IntervalUnit.Days
                ? ExplainShortInterval(spec, trigger, zone, reader, hasStart)
                : ExplainCount(
                    new QuartzRecurrence(spec.Interval, spec.Unit, CronModel(spec with { Interval = 1 }) with { Day = new EveryDay(), Months = new AnyValue() }, false, false),
                    trigger, zone, reader, hasStart);
        }

        if (!hasStart)
        {
            return Refuse($"This runs {every}, counted from the start of its trigger. No HumanCron phrase says that without knowing the start.");
        }

        // An even interval from a start always has the same times or days: every 6 hours from 2pm is 2am, 8am, 2pm and 8pm
        var start = StartOf(trigger).InZone(zone);
        var schedule = Repeat(spec, start.LocalDateTime);
        var runsAlike = spec.Unit < IntervalUnit.Days ? KeepsTimes(spec, start) : RunsLike(trigger, schedule);
        return runsAlike
            ? ExplainCron(schedule, trigger, zone, reader, hasStart)
            : Refuse(
                $"This runs {every}, counted from {MomentText.Write(start.ToInstant(), reader ?? zone)}. No HumanCron phrase says that, because its times or days " +
                "move when the clocks change or when a month is too short.");
    }

    private ParseResult<string> ExplainShortInterval(ScheduleSpec spec, ITrigger trigger, DateTimeZone zone, DateTimeZone? reader, bool hasStart)
    {
        var textZone = reader ?? zone;
        var phrase = PhraseWriter.Interval(spec);
        if (CronDescriber.Read(phrase) is null)
        {
            return Refuse($"This runs {phrase}, and HumanCron does not know intervals that long.");
        }

        if (!hasStart)
        {
            return new ParseResult<string>.Success(phrase);
        }

        // A start that is still to come can be said, if the phrase leads to the same one
        var start = StartOf(trigger);
        var now = clock.GetCurrentInstant().InZone(textZone);
        var timed = spec with { TimeZone = textZone, TimeOfDay = start.InZone(textZone).TimeOfDay.ToTimeOnly() };
        var saysStart = timed.TimeOfDay is { Second: 0 } && start > now.ToInstant() &&
                        QuartzPlanner.PlanInterval(timed, now, DateTimeZone.Utc).Value.StartAt == start.ToDateTimeOffset();

        return WarnAboutCount(new ParseResult<string>.Success(saysStart ? NaturalLanguageFormatter.Format(timed) : phrase), trigger, textZone);
    }

    private static CronSchedule CronModel(ScheduleSpec spec) => CronModelBuilder.Build(spec);

    private static CronSchedule WithTimeOf(LocalDateTime time, CronSchedule schedule) => schedule with
    {
        Hours = new ValueList([time.Hour]), Minutes = new ValueList([time.Minute]), Seconds = new ValueList([time.Second])
    };

    /// <summary>
    /// The times and days of an interval that fits evenly into the next larger unit
    /// </summary>
    private static CronSchedule Repeat(ScheduleSpec spec, LocalDateTime start)
    {
        var schedule = WithTimeOf(start, CronModel(spec with { Interval = 1, Unit = IntervalUnit.Days }));
        return spec.Unit switch
        {
            IntervalUnit.Seconds => schedule with { Seconds = From(start.Second, 0, 60), Minutes = new AnyValue(), Hours = new AnyValue() },
            IntervalUnit.Minutes => schedule with { Minutes = From(start.Minute, 0, 60), Hours = new AnyValue() },
            IntervalUnit.Hours => schedule with { Hours = From(start.Hour, 0, 24) },
            IntervalUnit.Days => schedule,
            IntervalUnit.Weeks => schedule with { Day = new DaysOfWeek([(DayOfWeek)((int)start.DayOfWeek % 7)]) },
            IntervalUnit.Months => schedule with { Day = new DaysOfMonth(new ValueList([start.Day])), Months = From(start.Month, 1, 12) },
            _ => schedule with { Day = new DaysOfMonth(new ValueList([start.Day])), Months = new ValueList([start.Month]) }
        };

        // Written like cron does, so that the text is the same: "*/15"
        CronField From(int value, int first, int count) => (value - first) % spec.Interval == 0
            ? new Step(first, null, spec.Interval)
            : new ValueList(Enumerable.Range(0, count / spec.Interval).Select(index => (value - first) % spec.Interval + first + index * spec.Interval).ToList());
    }

    /// <summary>
    /// Whether an interval of real time stays at the same times on the clock when the clocks change
    /// </summary>
    private static bool KeepsTimes(ScheduleSpec spec, ZonedDateTime start)
    {
        var length = (long)QuartzCalendarIntervalBuilder.Gap(spec).TotalSeconds;
        var offsets = start.Zone.GetZoneIntervals(start.ToInstant(), start.ToInstant() + Duration.FromDays(366 * YearsOfClockChanges))
            .Select(interval => interval.WallOffset.Seconds).Distinct().ToList();
        return offsets.TrueForAll(offset => (offset - offsets[0]) % length == 0);
    }

    /// <summary>
    /// The start in whole seconds. A trigger that starts "now" also has a part of a second, and some of its runs have it too.
    /// </summary>
    private static Instant StartOf(ITrigger trigger) => Instant.FromUnixTimeSeconds(trigger.StartTimeUtc.ToUnixTimeSeconds());

    /// <summary>
    /// Runs are only compared until <see cref="LastYearOfRightClocks"/> in zones with summer time, which can be a single one of every 10 years. The
    /// same count in UTC shows the dates after that. A limit to one year needs no such look ahead.
    /// </summary>
    private static bool CountsLikeInUtc(QuartzRecurrence recurrence, ITrigger trigger, DateTimeZone zone)
    {
        if (recurrence.Fitting.Year is not null || !ClockOf(trigger)!.SupportsDaylightSavingTime)
        {
            return true;
        }

        var builder = trigger.GetTriggerBuilder().EndAt(null).StartAt(StartOf(trigger).InZone(zone).LocalDateTime.InUtc().ToDateTimeOffset());
        builder = trigger switch
        {
            IRecurrenceTrigger { RecurrenceRule: { } rule } => builder.WithSchedule(RecurrenceScheduleBuilder.Create(rule).InTimeZone(TimeZoneInfo.Utc)),
            ICalendarIntervalTrigger interval => builder.WithSchedule(
                CalendarIntervalScheduleBuilder.Create().WithInterval(interval.RepeatInterval, interval.RepeatIntervalUnit).InTimeZone(TimeZoneInfo.Utc)),
            _ => throw new InvalidOperationException($"{trigger.GetType().Name} does not count.")
        };
        var runs = RunsOf(builder.Build()).Take(ComparedRuns).ToList();
        return runs.Count > 0 && HasRuns(recurrence, runs, TimeZoneInfo.Utc);
    }

    private static bool RunsLike(ITrigger trigger, CronSchedule schedule)
    {
        var runs = RunsOf(trigger).Take(ComparedRuns).ToList();
        return runs.Count == 0
            ? !schedule.SampleDates().Any()
            : HasRuns(new QuartzRecurrence(1, IntervalUnit.Days, schedule, NamesDay: true, NamesStart: true), runs, ClockOf(trigger)!);
    }

    /// <summary>
    /// Whether these are the runs of the schedule when it counts from the first one
    /// </summary>
    private static bool HasRuns(QuartzRecurrence recurrence, IReadOnlyList<LocalDateTime> runs, TimeZoneInfo clock)
    {
        // The first run can be one that the clocks have moved, so the schedule has it a little earlier on that day
        var expected = recurrence.NamesStart
            ? recurrence.Runs(runs[0].Date.AtMidnight()).SkipWhile(run => !IsSameRun(run, runs[0], clock))
            : recurrence.Runs(runs[0]);
        var count = 0;
        foreach (var run in expected.TakeWhile(run => run.Year <= LastComparedYear(runs[0], clock)).Take(ComparedRuns))
        {
            if (count == runs.Count || !IsSameRun(run, runs[count], clock))
            {
                return false;
            }

            count++;
        }

        return count == runs.Count;
    }

    /// <summary>
    /// A time that the clocks skip runs after the change. They never skip more than two hours.
    /// </summary>
    private static bool IsSameRun(LocalDateTime expected, LocalDateTime actual, TimeZoneInfo clock) =>
        expected == actual || (actual > expected && actual <= expected.PlusHours(2) && clock.IsInvalidTime(expected.ToDateTimeUnspecified()));

    /// <summary>
    /// The runs of the trigger on the clock of its zone, as if it had no end time
    /// </summary>
    private static IEnumerable<LocalDateTime> RunsOf(ITrigger trigger)
    {
        trigger = trigger.EndTimeUtc is null ? trigger : trigger.GetTriggerBuilder().EndAt(null).Build();
        var clock = ClockOf(trigger)!;
        int? lastYear = null;
        for (var next = NextRun(trigger, trigger.StartTimeUtc.AddSeconds(-1)); next is { } run; next = NextRun(trigger, run))
        {
            var local = LocalDateTime.FromDateTime(TimeZoneInfo.ConvertTime(run, clock).DateTime).With(TimeAdjusters.TruncateToSecond);
            lastYear ??= LastComparedYear(local, clock);
            if (local.Year > lastYear)
            {
                yield break;
            }

            yield return local;
        }
    }

    private static int LastComparedYear(LocalDateTime firstRun, TimeZoneInfo clock) =>
        clock.SupportsDaylightSavingTime && firstRun.Year < LastYearOfRightClocks ? LastYearOfRightClocks : firstRun.Year + ComparedYears;

    private static DateTimeOffset? NextRun(ITrigger trigger, DateTimeOffset after)
    {
        try
        {
            return trigger.GetFireTimeAfter(after);
        }
        catch (ArgumentOutOfRangeException)
        {
            // When a rule never fits again, Quartz searches until the last date that .NET knows and fails there
            return null;
        }
    }

    private ParseResult<string>.Success WarnAboutCount(ParseResult<string>.Success success, ITrigger trigger, DateTimeZone zone) =>
        Warn(success, $"This counts from the start of its trigger, which the text does not say. {DescribeNextRun(trigger, zone)}");

    private string DescribeNextRun(ITrigger trigger, DateTimeZone zone) =>
        NextRun(trigger, clock.GetCurrentInstant().ToDateTimeOffset()) is { } run
            ? $"The next run is on {MomentText.Write(Instant.FromDateTimeOffset(run), zone)}{(trigger.CalendarName is null ? "" : ", unless the calendar leaves it out")}."
            : "No run is left.";

    private static ParseResult<string>.Success Warn(ParseResult<string>.Success success, string message) =>
        success with { Warnings = [.. success.Warnings, new ParseWarning(ParseWarningKind.StartTimeRequired, message)] };

    private static ParseResult<string> RefuseCount(ITrigger trigger, DateTimeZone zone, QuartzRecurrence recurrence) => Refuse(
        $"This trigger counts {recurrence.Unit.ToString().ToLowerInvariant()} in a way that no HumanCron phrase says. It starts on " +
        $"{MomentText.Write(Instant.FromDateTimeOffset(trigger.StartTimeUtc), zone)}.");

    private static ParseResult<string> Refuse(string message) => new ParseResult<string>.Error(message, ParseErrorReason.NotSupportedByTarget);

    private static ParseResult<string> PassOn<T>(ParseResult<T> result) => result is ParseResult<T>.Error error
        ? new ParseResult<string>.Error(error.Message, error.Reason)
        : throw new InvalidOperationException("Only an error can be passed on.");
}
