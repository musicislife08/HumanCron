using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Parsing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Reads the two fields for days, which together are one <see cref="DayRule"/>
/// </summary>
/// <param name="dialect">The scheduler the text is for</param>
/// <param name="syntax">What that scheduler accepts</param>
/// <param name="numbers">Reads the numbers and names in them</param>
internal sealed class CronDayReader(CronDialect dialect, CronSyntax syntax, CronFieldReader numbers)
{
    private const int MostDaysBeforeLast = 30;

    public ParseResult<DayRule> Read(string dayOfMonth, string dayOfWeek)
    {
        var dateResult = ReadDates(dayOfMonth);
        var weekdayResult = ReadWeekdays(dayOfWeek);
        if (dateResult is not ParseResult<CronDayChoice>.Success(var dates) || weekdayResult is not ParseResult<CronDayChoice>.Success(var weekdays))
        {
            // Text that is not valid comes before text that only has no words
            return PassOn(new[] { dateResult, weekdayResult }.OfType<ParseResult<CronDayChoice>.Error>().MinBy(error => error.Reason)!);
        }

        if (dates.IsOpen || weekdays.IsOpen)
        {
            return Accept(dates.IsOpen ? weekdays.Rule : dates.Rule);
        }

        // The manual says that either one is enough unless a field is "*". The programs look only at the first character.
        if (dialect == CronDialect.Unix && (dayOfMonth.StartsWith('*') || dayOfWeek.StartsWith('*')))
        {
            return new ParseResult<DayRule>.Error(
                $"Both \"{MessageText.Shorten(dayOfMonth)}\" and \"{MessageText.Shorten(dayOfWeek)}\" choose days. The crontab manual says that this runs when either one " +
                "matches, but most versions of cron run it only when both do, so HumanCron cannot say what it does.",
                ParseErrorReason.NotSupportedByTarget);
        }

        return Accept(dialect.BothDayFieldsMatch ? Both(dates.Rule, weekdays.Rule) : Either(dates.Rule, weekdays.Rule));
    }

    private static DayRule Either(DayRule dates, DayRule weekdays) =>
        IsEveryDay(dates) || IsEveryDay(weekdays) ? new EveryDay()
        : new EitherDay([weekdays, .. dates is EitherDay several ? several.Rules : [dates]]);

    private static DayRule Both(DayRule dates, DayRule weekdays) => (dates, weekdays) switch
    {
        _ when IsEveryDay(dates) => weekdays,
        _ when IsEveryDay(weekdays) => dates,
        (DaysOfMonth on, DaysOfWeek each) => new WeekdaysOnDates(on, each.Days.Order().ToList()),
        (DaysOfMonth, _) => new BothDays(weekdays, dates),
        _ => new BothDays(dates, weekdays)
    };

    private static bool IsEveryDay(DayRule rule) => rule switch
    {
        EveryDay => true,
        DaysOfWeek weekdays => weekdays.Days.Count == 7,
        DaysOfMonth dates => dates.Days.Values(1, 31).Count == 31,
        _ => false
    };

    private ParseResult<CronDayChoice> ReadDates(string text)
    {
        if (!dialect.HasSpecialDays)
        {
            return ReadNumberedDates(text);
        }

        if (text == "?")
        {
            return Accept(new CronDayChoice(new EveryDay(), IsOpen: true));
        }

        var items = text.Split(',');
        var special = items.Where(IsSpecialDate).ToList();
        if (special.Count == 0)
        {
            return ReadNumberedDates(text);
        }

        if (items.Length > 1 && !syntax.HasSpecialDaysInLists)
        {
            return Invalid($"Day of month cannot combine \"{MessageText.Shorten(special[0])}\" with other days in {dialect.Name}");
        }

        List<DayRule> rules = [];
        foreach (var item in special.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var result = ReadSpecialDate(item);
            if (result is not ParseResult<CronDayChoice>.Success(var choice))
            {
                return result;
            }

            rules.Add(choice.Rule);
        }

        if (items.Length == special.Count)
        {
            return Choose(rules is [var only] ? only : new EitherDay(rules));
        }

        var numberedResult = ReadNumberedDates(string.Join(',', items.Where(item => !IsSpecialDate(item))));
        return numberedResult switch
        {
            ParseResult<CronDayChoice>.Success({ IsOpen: false, Rule: DaysOfMonth numbered }) =>
                Choose(rules is [LastDay { DaysBefore: 0 }] ? new DaysAndLastDay(numbered.Days.Values(1, 31)) : new EitherDay([numbered, .. rules])),
            ParseResult<CronDayChoice>.Success({ IsOpen: true }) when syntax.DiffersBetweenVersions => new ParseResult<CronDayChoice>.Error(
                $"Versions of {dialect.Name} run \"{MessageText.Shorten(text)}\" differently. Some run every day, and others leave out the \"*\". Write \"*\" for every day, " +
                $"or \"{MessageText.Shorten(string.Join(',', items.Where(item => item != "*")))}\" for only those days.",
                ParseErrorReason.NotSupportedByTarget),
            _ => numberedResult // a list with "*/1" is every day, whatever else is in it
        };
    }

    private static bool IsSpecialDate(string item) => item.Contains('L', StringComparison.OrdinalIgnoreCase) || item.Contains('W', StringComparison.OrdinalIgnoreCase);

    private ParseResult<CronDayChoice> ReadNumberedDates(string text) => numbers.Read(text, CronFieldRange.DayOfMonth) switch
    {
        ParseResult<CronFieldValues>.Success({ Values: AnyValue } read) => Accept(new CronDayChoice(new EveryDay(), read.IsOpen)),
        ParseResult<CronFieldValues>.Success(var read) => Choose(new DaysOfMonth(read.Values, IsWrappedRange: !text.Contains(',') && IsWrapped(read.Values))),
        var result => PassOnChoice(result)
    };

    private static bool IsWrapped(CronField field) => field is ValueList list && list.Listed[0] > list.Listed[^1];

    /// <summary>
    /// "L", "L-2", "LW" and "15W"
    /// </summary>
    private ParseResult<CronDayChoice> ReadSpecialDate(string item)
    {
        var text = item.ToUpperInvariant();
        if (text is "L" or "LW")
        {
            return Choose(text == "L" ? new LastDay(0) : new LastWeekday());
        }

        var nearest = text.EndsWith('W');
        var day = nearest ? text[..^1] : text;
        if (day.StartsWith("L-", StringComparison.Ordinal) && numbers.TryReadNumber(day[2..], out var before) && before <= MostDaysBeforeLast)
        {
            return nearest
                ? new ParseResult<CronDayChoice>.Error(
                    $"HumanCron has no words for \"{item}\", the weekday nearest a day that is counted from the end of the month.", ParseErrorReason.NotSupportedByTarget)
                : Choose(new LastDay(before));
        }

        return nearest && numbers.TryReadNumber(day, out var date) && date is >= 1 and <= 31
            ? Choose(new NearestWeekday(date, dialect.MovesMissingDayToLastWeekday))
            : Invalid($"Day of month must be 1-31, L, L-0 to L-{MostDaysBeforeLast}, LW or 1W-31W, got: {MessageText.Shorten(item)}");
    }

    private ParseResult<CronDayChoice> ReadWeekdays(string text)
    {
        if (text == "?" && dialect.HasSpecialDays)
        {
            return Accept(new CronDayChoice(new EveryDay(), IsOpen: true));
        }

        if (dialect.HasSpecialDays && (text.Contains('#') || text.EndsWith('L') || text.EndsWith('l')))
        {
            return ReadSpecialWeekday(text);
        }

        return numbers.Read(text, syntax.Weekdays) switch
        {
            ParseResult<CronFieldValues>.Success({ Values: AnyValue } read) => Accept(new CronDayChoice(new EveryDay(), read.IsOpen)),
            ParseResult<CronFieldValues>.Success(var read) => Choose(new DaysOfWeek(ToWeekdays(read.Values))),
            var result => PassOnChoice(result)
        };
    }

    /// <summary>
    /// "FRI#3", "FRIL", and "L", which is Saturday and not the last day
    /// </summary>
    private ParseResult<CronDayChoice> ReadSpecialWeekday(string text)
    {
        if (text is "L" or "l" && syntax.Weekdays.Min == 1)
        {
            return Choose(new DaysOfWeek([DayOfWeek.Saturday]));
        }

        var parts = text.Split('#');
        var name = parts.Length == 2 ? parts[0] : text[..^1];
        if (numbers.Read(name, syntax.Weekdays) is ParseResult<CronFieldValues>.Success({ Values: ValueList { Listed: [_] } single }) && !name.Contains('-'))
        {
            var day = ToWeekdays(single)[0];
            if (parts.Length == 1)
            {
                return Choose(new LastDayOfWeek(day));
            }

            if (numbers.TryReadNumber(parts[1], out var nth) && nth is >= 1 and <= 5)
            {
                return Choose(new NthWeekday(day, nth));
            }
        }

        return Invalid($"Day-of-week needs one day before \"L\", or one day and 1-5 around \"#\", got: {MessageText.Shorten(text)}");
    }

    private IReadOnlyList<DayOfWeek> ToWeekdays(CronField field) =>
        field.Values(syntax.Weekdays.Min, syntax.Weekdays.Max).Select(number => (DayOfWeek)((number - syntax.Weekdays.Min) % 7)).Distinct().Order().ToList();

    private static ParseResult<CronDayChoice> Choose(DayRule rule) => Accept(new CronDayChoice(rule, IsOpen: false));

    private static ParseResult<CronDayChoice> Accept(CronDayChoice choice) => new ParseResult<CronDayChoice>.Success(choice);

    private static ParseResult<DayRule> Accept(DayRule rule) => new ParseResult<DayRule>.Success(rule);

    private static ParseResult<CronDayChoice> Invalid(string message) => new ParseResult<CronDayChoice>.Error(message, ParseErrorReason.NotUnderstood);

    private static ParseResult<CronDayChoice> PassOnChoice(ParseResult<CronFieldValues> result)
    {
        var error = (ParseResult<CronFieldValues>.Error)result;
        return new ParseResult<CronDayChoice>.Error(error.Message, error.Reason);
    }

    private static ParseResult<DayRule> PassOn(ParseResult<CronDayChoice> result)
    {
        var error = (ParseResult<CronDayChoice>.Error)result;
        return new ParseResult<DayRule>.Error(error.Message, error.Reason);
    }
}
