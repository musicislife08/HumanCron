using HumanCron.Cron;
using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using NodaTime;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Duration = NodaTime.Duration;
using IntervalUnit = HumanCron.Models.Internal.IntervalUnit;

namespace HumanCron.Quartz;

/// <summary>
/// Reads a recurrence rule (RFC 5545), which <see cref="QuartzRecurrenceBuilder"/> writes. Quartz ignores parts that it does not use, so
/// every part must be known and have a meaning here. Otherwise the rule is refused.
/// </summary>
/// <param name="parts">The parts by name, in uppercase</param>
/// <param name="start">When the trigger starts, in its own zone. Null when that is not known.</param>
/// <param name="zone">The zone of the trigger</param>
internal sealed class RecurrenceRuleReader(IReadOnlyDictionary<string, string> parts, LocalDateTime? start, DateTimeZone zone)
{
    private const string Prefix = "RRULE:";

    private static readonly string[] KnownParts =
        ["FREQ", "INTERVAL", "WKST", "UNTIL", "COUNT", "BYMONTH", "BYMONTHDAY", "BYDAY", "BYHOUR", "BYMINUTE", "BYSECOND", "BYSETPOS"];

    private static readonly ValueList Midnight = new([0]);

    private static readonly DayOfWeek[] MondayToFriday = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private static readonly IReadOnlyDictionary<string, DayOfWeek> Weekdays =
        Enum.GetValues<DayOfWeek>().ToDictionary(day => day.ToString()[..2].ToUpperInvariant());

    /// <summary>Whether the rule says anything besides the interval. Then parts that it leaves out come from the start of the trigger.</summary>
    private readonly bool _namesStart = parts.Keys.Any(name => name is not ("FREQ" or "INTERVAL" or "WKST"));

    public static ParseResult<QuartzRecurrence> Read(string rule, LocalDateTime? start, DateTimeZone zone)
    {
        var text = rule.Trim().ToUpperInvariant();
        text = text.StartsWith(Prefix, StringComparison.Ordinal) ? text[Prefix.Length..] : text;
        Dictionary<string, string> parts = [];
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            if (separator < 1 || !KnownParts.Contains(part[..separator]) || !parts.TryAdd(part[..separator], part[(separator + 1)..]))
            {
                return Refuse($"it does not know \"{MessageText.Shorten(part)}\"");
            }
        }

        return new RecurrenceRuleReader(parts, start, zone).Read();
    }

    private ParseResult<QuartzRecurrence> Read()
    {
        IntervalUnit? freq = parts.GetValueOrDefault("FREQ") switch
        {
            "DAILY" => IntervalUnit.Days,
            "WEEKLY" => IntervalUnit.Weeks,
            "MONTHLY" => IntervalUnit.Months,
            "YEARLY" => IntervalUnit.Years,
            _ => null
        };
        if (freq is null)
        {
            return Refuse("it only knows rules that count days, weeks, months or years");
        }

        if (parts.ContainsKey("COUNT"))
        {
            return Refuse("it ends after a number of runs, which no phrase can say");
        }

        if (Numbers("INTERVAL", 1, int.MaxValue, 1) is not [var written] || (parts.TryGetValue("WKST", out var firstDay) && !Weekdays.ContainsKey(firstDay)))
        {
            return Refuse("its interval is not valid");
        }

        var count = InLargestUnit(new ScheduleSpec { Interval = written, Unit = freq.Value });
        var unit = count.Unit;

        // Every 3 months from a start are always the same months, so the date of the start can be named. Weeks cannot: "every 7 days" has no day.
        var isEven = start is not null && unit switch
        {
            IntervalUnit.Days or IntervalUnit.Years => count.Interval == 1,
            IntervalUnit.Months => 12 % count.Interval == 0,
            _ => false
        };
        if (!_namesStart && !isEven)
        {
            return Accept(count, new CronSchedule(Midnight, Midnight, Midnight, new AnyValue(), new EveryDay(), null), namesDay: false, namesStart: false);
        }

        if (start is null && (!parts.ContainsKey("BYHOUR") || !parts.ContainsKey("BYMINUTE") || !parts.ContainsKey("BYSECOND")))
        {
            return Refuse("it takes its time from the start of a trigger, and a schedule alone has none");
        }

        var hours = Numbers("BYHOUR", 0, 23, start?.Hour);
        var minutes = Numbers("BYMINUTE", 0, 59, start?.Minute);
        var seconds = Numbers("BYSECOND", 0, 59, start?.Second);
        var months = Numbers("BYMONTH", 1, 12, unit == IntervalUnit.Years ? start?.Month : 0);
        if (hours is null || minutes is null || seconds is null || months is null)
        {
            return Refuse("one of its numbers is not valid, or the start of a trigger has to say which month it means");
        }

        int? year = null;
        if (parts.TryGetValue("UNTIL", out var until))
        {
            year = FindYearThatEnds(until);
            if (year is null)
            {
                return Refuse($"it ends at {until}, and a phrase can only name a whole year");
            }
        }

        var choosesDay = parts.ContainsKey("BYMONTHDAY") || parts.ContainsKey("BYDAY") || parts.ContainsKey("BYSETPOS");
        var takesDay = unit == IntervalUnit.Years || (unit == IntervalUnit.Months && isEven);
        var day = choosesDay ? ReadDay(unit, hours.Count * minutes.Count * seconds.Count)
            : !takesDay ? new EveryDay()
            : start is { } date ? new DaysOfMonth(new ValueList([date.Day])) : null;
        return day is null
            ? Refuse("it has no words for the days that it chooses")
            : Accept(
                count,
                new CronSchedule(new ValueList(seconds), new ValueList(minutes), new ValueList(hours), months is [0] ? new AnyValue() : new ValueList(months), day, year)
                    .RunBy(CronDialect.Quartz),
                choosesDay || takesDay, namesStart: true);
    }

    /// <summary>
    /// 14 days are 2 weeks and 24 months are 2 years, as long as the rule names no days
    /// </summary>
    private ScheduleSpec InLargestUnit(ScheduleSpec count) =>
        parts.ContainsKey("BYDAY") || parts.ContainsKey("BYMONTHDAY") || (count.Unit == IntervalUnit.Months && _namesStart) ? count : IntervalUnits.InLargestUnit(count);

    private ParseResult<QuartzRecurrence> Accept(ScheduleSpec count, CronSchedule fitting, bool namesDay, bool namesStart) =>
        new ParseResult<QuartzRecurrence>.Success(new QuartzRecurrence(count.Interval, count.Unit, fitting, namesDay, namesStart)
        {
            WeekStart = Weekdays[parts.GetValueOrDefault("WKST", "MO")] // as the standard says
        });

    /// <summary>
    /// The days the rule names, or null when there are no words for them or the unit gives them another meaning
    /// </summary>
    private DayRule? ReadDay(IntervalUnit unit, int runsPerDay)
    {
        var dates = parts.ContainsKey("BYMONTHDAY") ? Numbers("BYMONTHDAY", -31, 31, null) : [];
        var names = parts.TryGetValue("BYDAY", out var list) ? list.Split(',') : [];
        if (dates is null || dates.Contains(0) || (dates.Count > 0 && unit == IntervalUnit.Weeks))
        {
            return null;
        }

        if (parts.ContainsKey("BYSETPOS"))
        {
            return dates.Count == 0 && unit >= IntervalUnit.Months ? ReadPosition(names, runsPerDay) : null;
        }

        DayRule? onDates = dates switch
        {
            [] => new EveryDay(),
            [< 0 and var fromEnd] => new LastDay(-fromEnd - 1),
            _ when dates.All(date => date > 0) => new DaysOfMonth(new ValueList(dates)),
            _ when dates.Where(date => date < 0).SequenceEqual([-1]) => new DaysAndLastDay(dates.Where(date => date > 0).Order().ToList()),
            _ => null
        };
        if (names is [] || onDates is null)
        {
            return onDates;
        }

        if (names is [{ Length: > 2 } numbered])
        {
            return onDates is EveryDay && unit >= IntervalUnit.Months && Weekdays.TryGetValue(numbered[^2..], out var weekday)
                ? numbered[..^2].TrimStart('+') switch
                {
                    "-1" => new LastDayOfWeek(weekday),
                    "1" or "2" or "3" or "4" or "5" => new NthWeekday(weekday, numbered.TrimStart('+')[0] - '0'),
                    _ => null
                }
                : null;
        }

        if (!names.All(Weekdays.ContainsKey))
        {
            return null;
        }

        var weekdays = names.Select(name => Weekdays[name]).Distinct().Order().ToList();
        return onDates switch
        {
            EveryDay => new DaysOfWeek(weekdays),
            DaysOfMonth on => new WeekdaysOnDates(on, weekdays),
            _ => null
        };
    }

    /// <summary>
    /// The first or last weekday of the month. A position counts runs, so there must be one for each run of that day.
    /// </summary>
    private DayRule? ReadPosition(string[] names, int runsPerDay)
    {
        if (!names.All(Weekdays.ContainsKey) || !names.Select(name => Weekdays[name]).Order().SequenceEqual(MondayToFriday))
        {
            return null;
        }

        var positions = Numbers("BYSETPOS", -366, 366, null) ?? [];
        return positions.SequenceEqual(Enumerable.Range(1, runsPerDay)) ? new NearestWeekday(1)
            : positions.SequenceEqual(Enumerable.Range(-runsPerDay, runsPerDay)) ? new LastWeekday()
            : null;
    }

    /// <summary>
    /// The year of which this is the very end, or null. A trigger that starts earlier also runs in other years, which its runs show.
    /// </summary>
    private int? FindYearThatEnds(string until)
    {
        if (!DateTime.TryParseExact(
                until, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var end))
        {
            return null;
        }

        var next = (Instant.FromDateTimeUtc(end) + Duration.FromSeconds(1)).InZone(zone);
        return next.ToInstant() == zone.AtStartOfDay(new LocalDate(next.Year, 1, 1)).ToInstant() ? next.Year - 1 : null;
    }

    /// <summary>
    /// The numbers of a part, sorted, or those of the start when the rule leaves it out. Null when they are not valid.
    /// </summary>
    private List<int>? Numbers(string part, int min, int max, int? otherwise)
    {
        if (!parts.TryGetValue(part, out var list))
        {
            return otherwise is { } number ? [number] : null;
        }

        SortedSet<int> numbers = [];
        foreach (var text in list.Split(','))
        {
            if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) || number < min || number > max)
            {
                return null;
            }

            numbers.Add(number);
        }

        return numbers.ToList();
    }

    private static ParseResult<QuartzRecurrence> Refuse(string reason) => new ParseResult<QuartzRecurrence>.Error(
        $"HumanCron cannot say when this recurrence rule runs, because {reason}.", ParseErrorReason.NotSupportedByTarget);
}
