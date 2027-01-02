using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Reads one field of cron text that consists of numbers and names: "*/15", "9-17/2", "MON,WED"
/// </summary>
/// <param name="dialect">The scheduler the text is for</param>
/// <param name="syntax">What that scheduler accepts</param>
internal sealed class CronFieldReader(CronDialect dialect, CronSyntax syntax)
{
    private static readonly CronFieldValues Everything = new(new AnyValue(), IsOpen: true);

    public ParseResult<CronFieldValues> Read(string text, CronFieldRange range)
    {
        if (text == "?")
        {
            return syntax.HasQuestionMarkEverywhere ? Accept(Everything) : Misplaced(text, range);
        }

        var items = text.Split(',');
        if (items.Length == 1)
        {
            return ReadItem(text, range);
        }

        List<int> values = [];
        var isOpen = false;
        ParseResult<CronFieldValues>? surprise = null;
        foreach (var item in items)
        {
            if (item.StartsWith('?') || (item.StartsWith('*') && !syntax.HasStarInLists))
            {
                return Misplaced(item, range);
            }

            var result = ReadItem(item, range);
            if (result is not ParseResult<CronFieldValues>.Success(var read))
            {
                if (result is ParseResult<CronFieldValues>.Error { Reason: ParseErrorReason.NotUnderstood })
                {
                    return result;
                }

                surprise ??= result; // another value can still be invalid
                continue;
            }

            values.AddRange(InWrittenOrder(read.Values, range));
            isOpen |= read.IsOpen;
        }

        return surprise ?? Accept(isOpen ? Everything : new CronFieldValues(new ValueList(values), IsOpen: false));
    }

    private static IReadOnlyList<int> InWrittenOrder(CronField field, CronFieldRange range) =>
        field is ValueList list ? list.Listed : field.Values(range.Min, range.Max);

    /// <summary>
    /// "5", "*/15", "9-17/2"
    /// </summary>
    private ParseResult<CronFieldValues> ReadItem(string item, CronFieldRange range)
    {
        if (item == "")
        {
            return Invalid($"{range.Name} has an empty value");
        }

        var parts = item.Split('/');
        if (parts.Length > 2)
        {
            return Invalid($"{range.Name} has more than one step, got: {MessageText.Shorten(item)}");
        }

        int? step = null;
        if (parts.Length == 2)
        {
            if (!TryReadNumber(parts[1], out var number))
            {
                return Invalid($"{range.Name} needs a whole number after the \"/\", got: {MessageText.Shorten(item)}");
            }

            if (FindProblem(item, number, range) is { } problem)
            {
                return problem;
            }

            step = number;
        }

        if (parts[0] is "*" || (parts[0] is "?" && syntax.HasQuestionMarkEverywhere))
        {
            return Accept(step is null ? Everything
                : step == 1 ? Everything with { IsOpen = false }
                : new CronFieldValues(new Step(range.Min, null, step.Value), IsOpen: false));
        }

        var ends = parts[0].Split('-');
        var start = ReadValue(ends[0], range);
        var end = ReadValue(ends[^1], range);
        return ends.Length > 2 || start is null || end is null || (syntax.RefusesMixedRanges && char.IsAsciiDigit(ends[0][0]) != char.IsAsciiDigit(ends[^1][0]))
            ? Invalid($"{range.Name} must be {range.Min}-{range.Max}, got: {MessageText.Shorten(item)}")
            : CheckVersions(
                item, step, range, ends.Length == 1 ? ReadSingle(item, start.Value, step, range) : ReadRange(item, start.Value, end.Value, step ?? 1, range));
    }

    /// <summary>
    /// Refuses a step behind a name where versions of the scheduler run it at different times, and says how to write the days or months without it
    /// </summary>
    private ParseResult<CronFieldValues> CheckVersions(string item, int? step, CronFieldRange range, ParseResult<CronFieldValues> result)
    {
        // Ignoring the step of "MON-FRI/1" changes nothing
        if (!syntax.DiffersBetweenVersions || step is null || (step == 1 && item.Contains('-')) || !char.IsAsciiLetter(item[0]) || result is not ParseResult<CronFieldValues>.Success(var read))
        {
            return result;
        }

        var names = InWrittenOrder(read.Values, range).Select(value => range.Names[value - range.Min][..3].ToUpperInvariant()).ToList();
        var instead = names.Count == 1 ? $"Write \"{names[0]}\" instead."
            : step == 1 ? $"Write \"{names[0]}-{names[^1]}\" instead."
            : $"To run on every {PhraseText.Ordinal(step.Value)} of them, write \"{string.Join(',', names)}\" instead.";
        return Surprising(
            $"Versions of {dialect.Name} run \"{MessageText.Shorten(item)}\" differently, because some ignore or refuse a step behind a name. {instead}");
    }

    private ParseResult<CronFieldValues> ReadSingle(string item, int value, int? step, CronFieldRange range) =>
        step is null ? Choose(new ValueList([value]))
        : syntax.HasOpenSteps ? Choose(Simplify(new Step(value, null, step.Value), range))
        : Invalid($"{dialect.Name} can only count through a range or \"*\", got: {MessageText.Shorten(item)}. Write \"{value}-{range.Max}/{step}\"");

    private ParseResult<CronFieldValues> ReadRange(string item, int start, int end, int step, CronFieldRange range)
    {
        if (start <= end)
        {
            return Choose(Simplify(new Step(start, end, step), range));
        }

        if (syntax.HasWrappedRanges)
        {
            // From 7 for Sunday, Hangfire runs steps on other days than it says
            return step > 1 && start >= range.Min + range.Count
                ? Surprising($"{dialect.Name} leaves out Sunday in \"{MessageText.Shorten(item)}\". Write 0 for Sunday instead of 7.")
                : Choose(new ValueList(Wrap(start, end, step, range)));
        }

        var everyNth = step == 1 ? "" : $"/{step}";
        var alternative = $"Write \"{start}-{range.Max}{everyNth},{range.Min}-{end}{everyNth}\" instead.";
        return dialect == CronDialect.NCrontab
            ? Surprising($"{dialect.Name} reads \"{MessageText.Shorten(item)}\" as \"{end}-{start}{everyNth}\" and runs at other times than it says. {alternative}")
            : Invalid($"{dialect.Name} ranges cannot continue past the end of a field, got: {MessageText.Shorten(item)}. {alternative}");
    }

    /// <summary>
    /// The values in the order they come, which shows that they are one range: 22, 23, 0, 1
    /// </summary>
    private static List<int> Wrap(int start, int end, int step, CronFieldRange range)
    {
        List<int> values = [];
        for (var value = start; value <= end + range.Count; value += step)
        {
            values.Add((value - range.Min) % range.Count + range.Min);
        }

        return values;
    }

    /// <summary>
    /// "5-5" and "50/20" are a single value
    /// </summary>
    private static CronField Simplify(Step step, CronFieldRange range) =>
        step.Values(range.Min, range.Max) is [var single] ? new ValueList([single]) : step;

    /// <summary>
    /// Why a step is refused, or null when it is fine
    /// </summary>
    private ParseResult<CronFieldValues>? FindProblem(string item, int step, CronFieldRange range)
    {
        if (syntax.RefusesLongSteps || (step == 0 && dialect != CronDialect.NCrontab))
        {
            return step >= 1 && step <= range.Max ? null : Invalid($"{range.Name} step must be 1-{range.Max}, got: {MessageText.Shorten(item)}");
        }

        var quote = MessageText.Shorten(item);
        return step == 0 ? Surprising($"{range.Name} has a step of 0 in \"{quote}\". {dialect.Name} accepts that, but it runs as if the step were 1.")
            : step > range.Count
                ? Surprising($"{range.Name} has a step in \"{quote}\" that is longer than the field. {dialect.Name} then only uses the first value, so it does not run every {step}.")
            : null;
    }

    private int? ReadValue(string text, CronFieldRange range)
    {
        if (TryReadNumber(text, out var number))
        {
            return number >= range.Min && number <= range.Max ? number : null;
        }

        if (text == "" || !text.All(char.IsAsciiLetter) || (!syntax.HasShortenedNames && text.Length != 3))
        {
            return null;
        }

        var index = range.Names.ToList().FindIndex(name => name.StartsWith(text, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? null : range.Min + index;
    }

    public bool TryReadNumber(string text, out int number)
    {
        number = 0;
        return text.Length <= syntax.MostDigits && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    private ParseResult<CronFieldValues> Misplaced(string item, CronFieldRange range) =>
        Invalid($"{range.Name} cannot use \"{MessageText.Shorten(item)}\" in {dialect.Name}{(item == "?" ? "" : " together with other values")}");

    private static ParseResult<CronFieldValues> Choose(CronField values) => Accept(new CronFieldValues(values, IsOpen: false));

    private static ParseResult<CronFieldValues> Accept(CronFieldValues values) => new ParseResult<CronFieldValues>.Success(values);

    private static ParseResult<CronFieldValues> Invalid(string message) => new ParseResult<CronFieldValues>.Error(message, ParseErrorReason.NotUnderstood);

    /// <summary>
    /// For text that the scheduler accepts, but runs in a way that nobody who reads it expects
    /// </summary>
    private static ParseResult<CronFieldValues> Surprising(string message) =>
        new ParseResult<CronFieldValues>.Error(message, ParseErrorReason.NotSupportedByTarget);
}
