using System;
using NodaTime;

namespace HumanCron.Parsing;

/// <summary>
/// Options for parsing natural language schedules
/// </summary>
public sealed record ScheduleParserOptions
{
    /// <summary>
    /// The timezone for interpreting times in the schedule
    /// Default: Local system timezone (via DateTimeZoneProviders.Tzdb.GetSystemDefault())
    /// Note: Default is evaluated at instance creation time
    ///
    /// For Unix cron and NCrontab: Times are converted from this timezone to the one of the server
    /// For Quartz: The schedule is stored with this timezone and keeps its local time when clocks change
    /// For Hangfire: Not used. Hangfire keeps the timezone with the job, so set RecurringJobOptions.TimeZone instead
    ///
    /// Examples:
    /// - Local (default): "every day at 2pm" runs at 2pm in the timezone of this computer
    /// - User timezone: "every day at 2pm" runs at 2pm in user's timezone (converted to server time for Unix cron)
    /// - UTC: "every day at 2pm" runs at 2pm UTC
    ///
    /// Use IANA timezone IDs (e.g., "America/New_York", "Europe/London")
    /// Get timezone: DateTimeZoneProviders.Tzdb["America/New_York"]
    /// </summary>
    public DateTimeZone TimeZone { get; init; } = DateTimeZoneProviders.Tzdb.GetSystemDefault();

    /// <summary>
    /// Optional floor on the tightest allowed gap between consecutive firings.
    /// Null (default) = no floor.
    ///
    /// The converters apply it to the schedule that will really run, not to the wording, in both modes. "every monday" passes
    /// a floor of 7 days. The smallest gap counts, measured on the clock: "every day at hours 0,23" runs an hour apart.
    ///
    /// Inclusive boundary: a schedule is valid when its tightest gap is greater than or
    /// equal to MinInterval. Only schedules that fire strictly more often than this are
    /// rejected. For example, with MinInterval = 15 minutes, "every 15 minutes" is allowed
    /// and "every 5 minutes" is rejected.
    ///
    /// Reuse a shared instance across calls (like System.Text.Json's JsonSerializerOptions)
    /// rather than looking for a global/DI-configured default - there isn't one:
    /// <code>
    /// private static readonly ScheduleParserOptions Defaults = new() { MinInterval = TimeSpan.FromMinutes(15) };
    /// converter.ToCron(text, Defaults);
    /// converter.ToCron(text, Defaults with { MinInterval = TimeSpan.FromMinutes(5) }); // per-call override
    /// </code>
    /// </summary>
    public TimeSpan? MinInterval { get; init; }

    /// <summary>
    /// What to do when the target cannot run exactly what the phrase says.
    /// Default: <see cref="TranslationMode.Strict"/>.
    ///
    /// The fluent builder and the Hangfire AddOrUpdate text methods are always strict, because they
    /// have no way to return a warning. Convert the phrase first to use relaxed mode there.
    /// </summary>
    public TranslationMode Mode { get; init; } = TranslationMode.Strict;
}
