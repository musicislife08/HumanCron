using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using NodaTime;
using System;

namespace HumanCron.Hangfire;

/// <summary>
/// Converts between natural language and cron expressions for Hangfire
/// </summary>
public sealed class HangfireCronConverter : IHangfireCronConverter
{
    private readonly CronTranslator _translator;
    private readonly CronExplainer _explainer;

    internal HangfireCronConverter(IScheduleParser parser, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(clock);
        _translator = new CronTranslator(parser, clock, serverTimeZone: null, CronDialect.Hangfire);
        _explainer = new CronExplainer(CronDialect.Hangfire, clock);
    }

    /// <summary>
    /// Create a new Hangfire converter
    /// </summary>
    public static HangfireCronConverter Create() => new(new NaturalLanguageParser(), SystemClock.Instance);

    /// <inheritdoc/>
    public ParseResult<string> ToHangfireCron(string naturalLanguage) =>
        ToHangfireCron(naturalLanguage, new ScheduleParserOptions());

    /// <inheritdoc/>
    public ParseResult<string> ToHangfireCron(string naturalLanguage, ScheduleParserOptions options) =>
        _translator.Translate(naturalLanguage, options);

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalLanguage(string cronExpression) => _explainer.Explain(cronExpression);

    /// <inheritdoc/>
    public ParseResult<string> ToNaturalLanguage(string cronExpression, DateTimeZone jobTimeZone, DateTimeZone readerTimeZone)
    {
        ArgumentNullException.ThrowIfNull(jobTimeZone);
        ArgumentNullException.ThrowIfNull(readerTimeZone);

        return _explainer.Explain(cronExpression, RunZone.Of(jobTimeZone), readerTimeZone);
    }

    /// <summary>
    /// For schedules of the fluent builder
    /// </summary>
    internal ParseResult<string> ToHangfireCron(ScheduleSpec spec) => _translator.Translate(spec);
}
