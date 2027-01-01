using HumanCron.Abstractions;
using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using NodaTime;
using System;

namespace HumanCron.Hangfire;

/// <summary>
/// Converts natural language to a cron expression for Hangfire
/// </summary>
public sealed class HangfireCronConverter : IHangfireCronConverter
{
    private readonly CronTranslator _translator;

    internal HangfireCronConverter(IScheduleParser parser)
    {
        ArgumentNullException.ThrowIfNull(parser);
        _translator = new CronTranslator(parser, SystemClock.Instance, serverTimeZone: null, CronDialect.Hangfire);
    }

    /// <summary>
    /// Create a new Hangfire converter
    /// </summary>
    public static HangfireCronConverter Create() => new(new NaturalLanguageParser());

    /// <inheritdoc/>
    public ParseResult<string> ToHangfireCron(string naturalLanguage) =>
        ToHangfireCron(naturalLanguage, new ScheduleParserOptions());

    /// <inheritdoc/>
    public ParseResult<string> ToHangfireCron(string naturalLanguage, ScheduleParserOptions options) =>
        _translator.Translate(naturalLanguage, options);

    /// <summary>
    /// For schedules of the fluent builder
    /// </summary>
    internal ParseResult<string> ToHangfireCron(ScheduleSpec spec) => _translator.Translate(spec);
}
