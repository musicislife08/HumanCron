using HumanCron.Builders;
using HumanCron.Converters.Duration;
using HumanCron.Hangfire.Extensions;
using HumanCron.Models;
using HumanCron.Parsing;
using NodaTime;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Documentation;

/// <summary>
/// Runs the conversions of a C# sample and compares them with its comments. Every comment must be read by a check, or be one of <see cref="FreeComments"/>.
/// </summary>
internal sealed partial class DocumentedSample
{
    /// <summary>Comments that explain something. They are NOT checked.</summary>
    private static readonly string[] FreeComments =
    [
        "on a server in UTC",
        "Returns null when there is no trigger with this key yet",
        "For every 2 weeks, a StartTimeRequired warning has the next run"
    ];

    /// <summary>What may follow a result that is checked: "0 14 * * *" in winter. These words are NOT checked.</summary>
    private static readonly string[] FreeNotes = ["", " in winter", ", which is Tuesday on the server", ", 2 hours from now"];

    private readonly string _code;
    private readonly IReadOnlyDictionary<string, DateTimeZone> _zones;
    private readonly List<Comment> _unread;
    private readonly List<string> _faults = [];
    private readonly List<string> _messages = [];

    public DocumentedSample(MarkdownCodeBlock block)
    {
        _code = block.Text;
        _zones = ZoneVariable().Matches(_code).ToDictionary(match => match.Groups["name"].Value, match => DateTimeZoneProviders.Tzdb[match.Groups["id"].Value]);
        _unread = Comments().Matches(_code).Select(match => new Comment(match.Groups["text"].Index, match.Groups["text"].Value.Trim())).ToList();

        CheckPhrases();
        CheckCron();
        CheckFluentSchedules();
        CheckDurations();
        _faults.AddRange(_unread.Where(comment => !FreeComments.Contains(comment.Text)).Select(comment => $"no check reads the comment \"{comment.Text}\""));
    }

    /// <summary>What is not true, or is in no form that is checked</summary>
    public IReadOnlyList<string> Faults => _faults;

    /// <summary>Warnings, as "Kind: message", and errors of the conversions</summary>
    public IReadOnlyList<string> Messages => _messages;

    private sealed record Comment(int Index, string Text);

    private void CheckPhrases()
    {
        foreach (Match literal in PhraseLiteral().Matches(_code))
        {
            var start = Math.Max(_code.LastIndexOf(';', literal.Index), _code.LastIndexOf("\n\n", literal.Index, StringComparison.Ordinal));
            var end = _code.IndexOf(';', literal.Index);
            var statement = _code[(start + 1)..(end < 0 ? _code.Length : end)];
            var scheduler = Scheduler(statement);
            var phrase = literal.Groups["phrase"].Value;
            var results = (scheduler is null ? DocumentedScheduler.All : [scheduler]).Select(target => target.ToSchedule(phrase, Options(statement))).ToList();
            _messages.AddRange(results.SelectMany(result => result.Warnings.Select(warning => $"{warning.Kind}: {warning.Message}")));
            _messages.AddRange(results.Select(result => result.Error).OfType<string>());

            var comment = ReadAfter(end);
            if (comment is not null && ErrorComment().Match(comment) is { Success: true } error)
            {
                Expect(phrase, error.Groups["reason"].Value, results.All(result => result.Reason?.ToString() == error.Groups["reason"].Value), $"{results[0]}");
            }
            else if (comment is not null)
            {
                Compare(phrase, comment, results[0].Text, $"{results[0]}");
            }
            else if (results.All(result => result.Text is null))
            {
                _faults.Add($"{phrase}: {results[0]}");
            }

            // "SkipsDates: There is no 31st in February", anywhere in the sample
            foreach (var warning in _unread.Where(unread => WarningComment().IsMatch(unread.Text) && _messages.Contains(unread.Text)).ToList())
            {
                _unread.Remove(warning);
            }
        }
    }

    private void CheckCron()
    {
        foreach (Match call in CronCall().Matches(_code))
        {
            var cron = call.Groups["cron"].Value;
            var zones = call.Groups["zones"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(name => _zones[name]).ToList();
            DocumentedScheduler? scheduler = _code switch
            {
                _ when _code.Contains("UnixCronConverter.Create()") => DocumentedScheduler.Unix,
                _ when _code.Contains("NCrontabConverter.Create()") => DocumentedScheduler.NCrontab,
                _ when _code.Contains("HangfireCronConverter.Create()") => DocumentedScheduler.Hangfire,
                _ when _code.Contains("QuartzScheduleConverterFactory.Create()") => DocumentedScheduler.Quartz,
                _ => null
            };
            if (scheduler is null)
            {
                _faults.Add($"{cron}: the sample does not create a converter");
                continue;
            }

            // Hangfire takes the zone of the job before the zone of the reader
            var server = zones.Count > 1 ? zones[0] : DateTimeZone.Utc;
            var result = scheduler.ToText(cron, server, zones.LastOrDefault(server));
            Compare(cron, ReadAfter(_code.IndexOf(';', call.Index)), result.Text, $"{result}");
        }
    }

    /// <summary>
    /// Calls the methods of Schedule.Every(1).Day().AtHour(9).Build() by their names
    /// </summary>
    private void CheckFluentSchedules()
    {
        foreach (Match chain in FluentChain().Matches(_code))
        {
            if (ReadAfter(chain.Index + chain.Length - 1) is not { } comment)
            {
                continue;
            }

            var builder = Schedule.Every(int.Parse(chain.Groups["interval"].Value));
            var calls = FluentCall().Matches(chain.Groups["calls"].Value).ToList();
            foreach (var call in calls.SkipLast(1))
            {
                var method = typeof(ScheduleBuilder).GetMethods().Single(candidate => candidate.Name == call.Groups["name"].Value);
                var given = call.Groups["arguments"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var arguments = method.GetParameters().Select((parameter, index) =>
                    index >= given.Length ? parameter.DefaultValue : parameter.ParameterType == typeof(int) ? int.Parse(given[index]) : _zones[given[index]]).ToArray();
                builder = (ScheduleBuilder)method.Invoke(builder, arguments)!;
            }

            Compare(chain.Value, comment, calls[^1].Groups["name"].Value switch
            {
                "Build" => builder.Build(),
                "ToHangfireCronExpression" => builder.ToHangfireCronExpression(),
                _ => null
            }, "the test does not know the last method, or it has another result");
        }
    }

    private void CheckDurations()
    {
        var converter = HumanDurationConverter.Create();
        var start = new DateTimeOffset(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);
        foreach (Match call in DurationCall().Matches(_code))
        {
            var length = TimeSpan.Zero;
            if (call.Groups["unit"].Success)
            {
                var number = int.Parse(call.Groups["number"].Value);
                length = call.Groups["unit"].Value switch { "Minutes" => TimeSpan.FromMinutes(number), "Hours" => TimeSpan.FromHours(number), _ => TimeSpan.FromDays(number) };
            }

            var text = call.Groups["text"].Value;
            var result = call.Groups["method"].Value switch
            {
                "FormatDuration" => $"\"{converter.FormatDuration(length)}\"",
                "ToNaturalDuration" => converter.ToNaturalDuration(start + length, start) is ParseResult<string>.Success(var words) ? $"\"{words}\"" : null,
                "ParseDuration" => converter.ParseDuration(text) is ParseResult<TimeSpan>.Success ? "a TimeSpan" : null,
                _ => converter.ToFutureTime(text, start) is ParseResult<DateTimeOffset>.Success ? "a DateTimeOffset" : null
            };
            var comment = ReadAfter(_code.IndexOf(';', call.Index));
            if (result is null || (comment is not null && !FreeNotes.Any(note => comment == result + note)))
            {
                _faults.Add($"{call.Value}: {result ?? "refused"} instead of {comment}");
            }
        }
    }

    /// <summary>
    /// The comment after the end of a statement, on the same line. It counts as read.
    /// </summary>
    private string? ReadAfter(int end)
    {
        var line = end < 0 ? -1 : _code.IndexOf('\n', end);
        var comment = end < 0 ? null : _unread.FirstOrDefault(unread => unread.Index > end && (line < 0 || unread.Index < line));
        if (comment is not null)
        {
            _unread.Remove(comment);
        }

        return comment?.Text;
    }

    /// <param name="input">What was converted</param>
    /// <param name="comment">The result in quotes, or null when the sample does not say it</param>
    /// <param name="result">The real one, or null when it was refused</param>
    /// <param name="details">What to show when they differ</param>
    private void Compare(string input, string? comment, string? result, string details) =>
        Expect(input, comment ?? "a result", comment is null ? result is not null : FreeNotes.Any(note => comment == $"\"{result}\"{note}"), details);

    private void Expect(string input, string expected, bool isTrue, string details)
    {
        if (!isTrue)
        {
            _faults.Add($"{input}: {expected} is not true: {details}");
        }
    }

    private ScheduleParserOptions Options(string statement)
    {
        var settings = statement.Contains("options") ? _code : statement;
        var floor = MinInterval().Match(settings);
        return new ScheduleParserOptions
        {
            TimeZone = _zones.Where(zone => settings.Contains($"TimeZone = {zone.Key}") || statement.Contains($", {zone.Key}")).Select(zone => zone.Value)
                .FirstOrDefault(DateTimeZone.Utc),
            Mode = settings.Contains("TranslationMode.Relaxed") ? TranslationMode.Relaxed : TranslationMode.Strict,
            MinInterval = floor.Success ? TimeSpan.FromMinutes(int.Parse(floor.Groups["minutes"].Value)) : null
        };
    }

    private static DocumentedScheduler? Scheduler(string statement) => statement switch
    {
        _ when statement.Contains("ToCron(") => DocumentedScheduler.Unix,
        _ when statement.Contains("ToNCrontab(") => DocumentedScheduler.NCrontab,
        _ when statement.Contains("ToHangfireCron(") || statement.Contains("RecurringJobExtensions.") => DocumentedScheduler.Hangfire,
        _ when statement.Contains("ToQuartzSchedule(") || statement.Contains("CreateTriggerBuilder(") => DocumentedScheduler.Quartz,
        _ => null
    };

    /// <summary>Everything after "//", unless that is inside of quotes</summary>
    [GeneratedRegex("^(?:[^\"\\n/]|\"[^\"\\n]*\"|/(?!/))*//(?<text>[^\\n]*)", RegexOptions.Multiline)]
    private static partial Regex Comments();

    [GeneratedRegex("(?<!//.*)\"(?<phrase>(?:every|on) [^\"]+)\"")]
    private static partial Regex PhraseLiteral();

    [GeneratedRegex("^Error, (?<reason>[A-Za-z]+)$")]
    private static partial Regex ErrorComment();

    [GeneratedRegex("^(?:Adjusted|SkipsDates|ClockChange|StartTimeRequired): ")]
    private static partial Regex WarningComment();

    [GeneratedRegex("ToNaturalLanguage\\(\"(?<cron>[^\"]+)\"(?<zones>[^)]*)\\)")]
    private static partial Regex CronCall();

    [GeneratedRegex("Schedule\\.Every\\((?<interval>\\d+)\\)(?<calls>(?:\\s*\\.\\w+\\([^()]*\\))+);")]
    private static partial Regex FluentChain();

    [GeneratedRegex("\\.(?<name>\\w+)\\((?<arguments>[^()]*)\\)")]
    private static partial Regex FluentCall();

    [GeneratedRegex("(?<method>FormatDuration|ToNaturalDuration|ParseDuration|ToFutureTime)\\((?:\"(?<text>[^\"]+)\"|(?:TimeSpan\\.From|start\\.Add)(?<unit>Minutes|Hours|Days)\\((?<number>\\d+)\\))")]
    private static partial Regex DurationCall();

    [GeneratedRegex("var (?<name>\\w+) = DateTimeZoneProviders\\.Tzdb\\[\"(?<id>[^\"]+)\"\\]")]
    private static partial Regex ZoneVariable();

    [GeneratedRegex("MinInterval = TimeSpan\\.FromMinutes\\((?<minutes>\\d+)\\)")]
    private static partial Regex MinInterval();
}
