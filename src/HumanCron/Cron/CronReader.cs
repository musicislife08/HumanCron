using HumanCron.Cron.Days;
using HumanCron.Models;
using HumanCron.Parsing;
using System;
using System.Linq;

namespace HumanCron.Cron;

/// <summary>
/// Reads the cron text of one scheduler with the meaning that this scheduler gives it. Anything it does not fully understand is an
/// error, never a guess.
/// </summary>
internal static class CronReader
{
    private const string Reboot = "@reboot";

    public static ParseResult<CronSchedule> Read(string expression, CronDialect dialect)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return Invalid("Cron expression cannot be empty");
        }

        if (expression.Length > CronTranslator.MaxInputLength)
        {
            return Invalid($"Cron expression exceeds maximum length of {CronTranslator.MaxInputLength} characters");
        }

        var syntax = CronSyntax.Of(dialect);
        if (expression.TrimStart(syntax.Separators).StartsWith('@'))
        {
            return ReadNickname(expression, dialect, syntax);
        }

        var fields = expression.Split(syntax.Separators, StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < syntax.FewestFields || fields.Length > syntax.MostFields)
        {
            return Invalid($"{dialect.Name} expressions {syntax.Fields} (got {fields.Length}). Format: {syntax.Format}");
        }

        return ReadFields(dialect.Seconds == SecondsField.None || fields.Length == 5 ? ["0", .. fields] : fields, dialect, syntax);
    }

    /// <param name="fields">6 fields with the seconds first, or 7 with a year</param>
    /// <param name="dialect">The scheduler</param>
    /// <param name="syntax">What it accepts</param>
    private static ParseResult<CronSchedule> ReadFields(string[] fields, CronDialect dialect, CronSyntax syntax)
    {
        var reader = new CronFieldReader(dialect, syntax);
        ParseResult<CronFieldValues>[] results =
        [
            reader.Read(fields[0], CronFieldRange.Second),
            reader.Read(fields[1], CronFieldRange.Minute),
            reader.Read(fields[2], CronFieldRange.Hour),
            reader.Read(fields[4], CronFieldRange.Month),
            reader.Read(fields.Length == 7 ? fields[6] : "*", CronFieldRange.Year)
        ];
        var day = new CronDayReader(dialect, syntax, reader).Read(fields[3], fields[5]);

        // Text that is not valid comes before text that only has no words
        var problems = results.OfType<ParseResult<CronFieldValues>.Error>().Select(error => new ParseResult<CronSchedule>.Error(error.Message, error.Reason))
            .Concat(day is ParseResult<DayRule>.Error wrongDay ? [new ParseResult<CronSchedule>.Error(wrongDay.Message, wrongDay.Reason)] : [])
            .OrderBy(error => error.Reason).ToList();
        if (problems.Count > 0)
        {
            return problems[0];
        }

        var values = results.Select(result => ((ParseResult<CronFieldValues>.Success)result).Value.Values).ToList();
        var years = values[4];
        if (years is not (AnyValue or ValueList { Listed: [_] }))
        {
            return new ParseResult<CronSchedule>.Error(
                $"HumanCron can only name one year, and this runs in the years \"{MessageText.Shorten(fields[6])}\".", ParseErrorReason.NotSupportedByTarget);
        }

        return new ParseResult<CronSchedule>.Success(new CronSchedule(
            values[0], values[1], values[2], values[3], ((ParseResult<DayRule>.Success)day).Value, (years as ValueList)?.Listed[0]));
    }

    private static ParseResult<CronSchedule> ReadNickname(string expression, CronDialect dialect, CronSyntax syntax)
    {
        // Hangfire does not accept spaces around it
        var written = dialect == CronDialect.Hangfire ? expression : expression.Trim(syntax.Separators);
        var nickname = syntax.IgnoresNicknameCase ? written.ToLowerInvariant() : written;
        if (syntax.Nicknames.TryGetValue(nickname, out var meaning))
        {
            // They mean the same everywhere, and Hangfire reads both 5 and 6 fields
            return Read(meaning, CronDialect.Hangfire);
        }

        return nickname == Reboot && dialect == CronDialect.Unix
            ? new ParseResult<CronSchedule>.Error($"{Reboot} runs once when the computer starts, so it is not a schedule.", ParseErrorReason.NotSupportedByTarget)
            : Invalid($"{dialect.Name} does not know \"{MessageText.Shorten(written)}\"");
    }

    private static ParseResult<CronSchedule>.Error Invalid(string message) => new(message, ParseErrorReason.NotUnderstood);
}
