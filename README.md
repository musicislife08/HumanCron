# HumanCron

[![Build Status](https://github.com/musicislife08/HumanCron/workflows/Build%20and%20Test/badge.svg)](https://github.com/musicislife08/HumanCron/actions)
[![NuGet](https://img.shields.io/nuget/v/HumanCron.svg)](https://www.nuget.org/packages/HumanCron)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

HumanCron turns plain language into schedules for Unix cron, NCrontab, Hangfire and Quartz.NET, and turns those schedules back into plain language. Use it to let people write `every weekday at 9am` in your app instead of cron, or to explain a cron expression to someone who does not read cron.

A conversion gives exactly the schedule that the phrase describes, or an error that says what is wrong and, where possible, what to write instead. Nothing is dropped or changed without telling you.

## Installation

All packages target .NET 10 and .NET 11, and must have the same version.

```bash
dotnet add package HumanCron            # Unix cron and durations
dotnet add package HumanCron.NCrontab   # NCrontab, for example for Azure Functions
dotnet add package HumanCron.Hangfire   # Hangfire recurring jobs
dotnet add package HumanCron.Quartz     # Quartz.NET 4.0 or later
```

Quartz.NET 3 needs HumanCron 0.8.0.

## Quick start

```csharp
using HumanCron.Converters.Unix;
using HumanCron.Models;

var converter = UnixCronConverter.Create();

switch (converter.ToCron("every month on the 31st at 9am"))
{
    case ParseResult<string>.Success success:
        Console.WriteLine(success.Value); // "0 9 31 * *"

        foreach (var warning in success.Warnings)
        {
            // SkipsDates: There is no 31st in February, April, June, September and November. Those runs are skipped.
            Console.WriteLine($"{warning.Kind}: {warning.Message}");
        }

        break;

    case ParseResult<string>.Error error:
        Console.WriteLine($"{error.Reason}: {error.Message}");
        break;
}
```

Messages are written for the person who typed the phrase, so you can show them as they are. Use `Kind` and `Reason` in code.

| Warning | What it says |
| --- | --- |
| `Adjusted` | Relaxed mode changed the schedule |
| `SkipsDates` | Some months or years do not have the date |
| `ClockChange` | The run time will move when clocks change |
| `StartTimeRequired` | A Quartz schedule needs a start time, or a trigger has one that the text does not say |

| Error reason | What it says |
| --- | --- |
| `NotUnderstood` | The text is not a valid phrase, or not valid cron |
| `NotSupportedByTarget` | The text is valid, but this scheduler cannot run it, it leaves something open, such as which Monday of the month, or no phrase describes this cron |
| `BelowMinInterval` | The schedule runs more often than you allow |

With dependency injection, call `services.AddHumanCron()` once. It registers the converters of every HumanCron package that is installed. See the [integration guide](INTEGRATION.md).

## Strict and relaxed

Some phrases have no exact equivalent in a scheduler. In strict mode, the default, they are errors. In relaxed mode you get the closest schedule and an `Adjusted` warning.

```csharp
using HumanCron.Converters.Unix;
using HumanCron.Parsing;

var converter = UnixCronConverter.Create();
var options = new ScheduleParserOptions { Mode = TranslationMode.Relaxed };

var result = converter.ToCron("every 90 minutes", options); // "0 */2 * * *"
```

| Phrase | Unix | Unix relaxed | Warning |
| --- | --- | --- | --- |
| `every 90 minutes` | refused | `0 */2 * * *` | Unix cron cannot run every 90 minutes, because it starts counting again each hour. This runs every 2 hours. |
| `every 2 days` | refused | `0 0 */2 * *` | Unix cron cannot run every 2 days, because it starts counting again each month. This runs every 2 days, starting again on the 1st of each month. |
| `every month on last day at 9am` | refused | `0 9 28 * *` | Unix cron cannot run on the last day of the month. This runs on the 28th of every month at 9am. |
| `every month on the 31st at 9am` | `0 9 31 * *` | `0 9 28 * *` | Unix cron would skip the months without a 31st. This runs on the 28th of every month at 9am. |
| `every weekday at 9am` | `0 9 * * 1-5` | `0 9 * * 1-5` | none |

If you use relaxed mode, show the `Adjusted` warning to the user before you save the schedule. It is the only place that says the schedule is not quite what they asked for.

Relaxed mode still refuses text it does not understand and schedules that run too often. The fluent builder and the Hangfire `AddOrUpdate` methods are always strict, because they cannot return a warning.

## Minimum interval

`MinInterval` refuses schedules that run more often than you allow. It is checked against the schedule that will really run, in both modes, and not against the wording.

```csharp
using HumanCron.Converters.Unix;
using HumanCron.Parsing;

var converter = UnixCronConverter.Create();
var options = new ScheduleParserOptions { MinInterval = TimeSpan.FromMinutes(15) };

var allowed = converter.ToCron("every 15 minutes", options); // "*/15 * * * *"
var tooOften = converter.ToCron("every 5 minutes", options); // Error, BelowMinInterval
var alsoTooOften = converter.ToCron("every hour at minutes 0,10", options); // Error, BelowMinInterval
```

## Schedulers

| Part | Phrase | Unix | NCrontab | Hangfire | Quartz |
| --- | --- | --- | --- | --- | --- |
| Common schedules | `every weekday at 9am` | `0 9 * * 1-5` | `0 0 9 * * 1-5` | `0 9 * * 1-5` | `0 0 9 ? * MON-FRI` |
| Seconds | `every 30 seconds` | refused | `*/30 * * * * *` | `*/30 * * * * *` | `*/30 * * * * ?` |
| Nth weekday | `every month on 3rd friday at 9am` | refused | `0 0 9 15-21 * 5` | `0 9 * * 5#3` | `0 0 9 ? * FRI#3` |
| Last day | `every month on last day at 9am` | refused | refused | `0 9 L * *` | `0 0 9 L * ?` |
| Last weekday | `every month on last friday at 9am` | refused | refused | `0 9 * * 5L` | `0 0 9 ? * FRIL` |
| Nearest weekday | `every month on weekday nearest the 15th at 9am` | refused | refused | `0 9 15W * *` | `0 0 9 15W * ?` |
| Uneven minutes | `every 45 minutes` | refused | refused | refused | calendar interval |
| Several weeks | `every 2 weeks on friday at 5pm` | refused | refused | refused | recurrence rule |
| Years | `every day at 9am in year 2027` | refused | refused | refused | `0 0 9 * * ? 2027` |

Unix means the common crontab of Linux and macOS, with 5 fields. NCrontab text always has 6 fields, with the seconds first. Hangfire text has 6 fields only when the schedule uses seconds.

### NCrontab

```csharp
using HumanCron.NCrontab.Converters;

var converter = NCrontabConverter.Create();

var result = converter.ToNCrontab("every 30 seconds"); // "*/30 * * * * *"
```

### Hangfire

Hangfire's own `RecurringJob.AddOrUpdate` takes only cron. Use `RecurringJobExtensions.AddOrUpdate` for phrases, or the fluent builder:

```csharp
using HumanCron.Builders;
using HumanCron.Hangfire.Extensions;
using NodaTime;

var newYork = DateTimeZoneProviders.Tzdb["America/New_York"];

RecurringJobExtensions.AddOrUpdate("report", "every weekday at 9am", () => SendReport(), newYork);

Schedule.Every(1).Day().OnWeekdays().AtHour(9)
    .InTimeZone(newYork)
    .AddOrUpdateHangfireJob("report", () => SendReport());
```

Hangfire saves the time zone with the job. Without one, the job runs in UTC, not in the time of the server. Both methods throw when Hangfire cannot run the schedule.

### Quartz.NET

```csharp
using HumanCron.Models;
using HumanCron.Quartz;
using Quartz;

var converter = QuartzScheduleConverterFactory.Create();

if (converter.CreateTriggerBuilder("every 2 weeks on friday at 5pm") is ParseResult<TriggerBuilder<IJob>>.Success success)
{
    var trigger = success.Value.WithIdentity("report").ForJob("report").Build();
    await scheduler.ScheduleJob(trigger);
}
```

Prefer `CreateTriggerBuilder` to `ToQuartzSchedule`. Schedules such as every 2 weeks count from the start of the trigger, and only `CreateTriggerBuilder` can set it. Creating the trigger again starts the count again.

## Time zones and clock changes

Pass the user's time zone as a NodaTime zone. Without one, times are in the zone of the computer, except for Hangfire, which uses UTC.

| Scheduler | What happens to the time zone | When clocks change |
| --- | --- | --- |
| Unix, NCrontab | Cron text has no zone, so the schedule is moved to the time of the server | The run time moves by the difference, and a `ClockChange` warning says when |
| Hangfire | Saved with the job | The job keeps its local time |
| Quartz | Saved with the trigger | The trigger keeps its local time. Uneven minutes and hours count real time. |

```csharp
using HumanCron.Converters.Unix;
using NodaTime;

var converter = UnixCronConverter.Create(); // on a server in UTC
var newYork = DateTimeZoneProviders.Tzdb["America/New_York"];
var phoenix = DateTimeZoneProviders.Tzdb["America/Phoenix"];

var morning = converter.ToCron("every day at 9am", newYork); // "0 14 * * *" in winter
var evening = converter.ToCron("every monday at 11pm", phoenix); // "0 6 * * 2", which is Tuesday on the server
```

The first result has this warning: "The time difference between America/New_York and the server (UTC) changes. From March 14, 2027 to November 7, 2027 this will run at 10am instead of 9am." Convert the phrase again after the change to get the right time for the next period. Phoenix never changes its clocks, so the second has no warning.

## Cron to text

`ToNaturalLanguage` says when a cron expression runs. The text runs at exactly the same times.

| Unix cron | Text |
| --- | --- |
| `*/30 * * * *` | `every 30 minutes` |
| `*/45 * * * *` | `every hour at minutes 0,45` |
| `0 9 * * 1-5` | `every weekday at 9am` |
| `0 9 * JAN,APR MON` | `every monday at 9am in january,april` |
| `0 0 1 */3 *` | `every 3 months on the 1st at 12am` |
| `0 9 13 * 5` | error: No HumanCron phrase says exactly this schedule. It runs at 9am, every Friday and also on the 13th of every month. |

When no phrase fits, the error message explains the cron in words, so you can show it to the reader too.

Give the reader's time zone, and both the hour and the day move:

```csharp
using HumanCron.Converters.Unix;
using NodaTime;

var converter = UnixCronConverter.Create(); // on a server in UTC
var phoenix = DateTimeZoneProviders.Tzdb["America/Phoenix"];

var serverTime = converter.ToNaturalLanguage("0 6 * * 2"); // "every tuesday at 6am"
var readerTime = converter.ToNaturalLanguage("0 6 * * 2", phoenix); // "every monday at 11pm"
```

The Hangfire converter also takes the zone that is saved with the job. The Quartz converter takes a trigger or a schedule:

```csharp
using HumanCron.Models;
using HumanCron.Quartz;
using NodaTime;
using Quartz;

var converter = QuartzScheduleConverterFactory.Create();
var phoenix = DateTimeZoneProviders.Tzdb["America/Phoenix"];

var trigger = await scheduler.GetTrigger(new TriggerKey("report"));
if (trigger is not null && converter.ToNaturalLanguage(trigger, phoenix) is ParseResult<string>.Success success)
{
    Console.WriteLine(success.Value);

    foreach (var warning in success.Warnings)
    {
        // For every 2 weeks, a StartTimeRequired warning has the next run
        Console.WriteLine(warning.Message);
    }
}
```

## What you can write

A phrase starts with `every`, or with `on` and a day of the month. The other parts can follow in any order.

| Phrase | Unix | Quartz |
| --- | --- | --- |
| `every 15 minutes` | `*/15 * * * *` | `0 */15 * * * ?` |
| `every 6 hours` | `0 */6 * * *` | `0 0 */6 * * ?` |
| `every day at 2pm`, `every day at 14:00` | `0 14 * * *` | `0 0 14 * * ?` |
| `every day at noon` | `0 12 * * *` | `0 0 12 * * ?` |
| `every day at hours 9,12,15` | `0 9,12,15 * * *` | `0 0 9,12,15 * * ?` |
| `every hour at minutes 0,20` | `0,20 * * * *` | `0 0,20 * * * ?` |
| `every hour between 9am and 5pm` | `0 9-17 * * *` | `0 0 9-17 * * ?` |
| `every monday at 9am` | `0 9 * * 1` | `0 0 9 ? * MON` |
| `every monday,wednesday,friday` | `0 0 * * 1,3,5` | `0 0 0 ? * MON,WED,FRI` |
| `every tuesday-thursday at 9am` | `0 9 * * 2-4` | `0 0 9 ? * TUE-THU` |
| `every month on the 1st and 15th` | `0 0 1,15 * *` | `0 0 0 1,15 * ?` |
| `every 3 months on the 15th at 9am` | `0 9 15 */3 *` | `0 0 9 15 */3 ?` |
| `on january 15th`, `every year on january 15th` | `0 0 15 1 *` | `0 0 0 15 1 ?` |
| `every day in january,april at 9am` | `0 9 * 1,4 *` | `0 0 9 * 1,4 ?` |
| `every weekday between june and august at 9am` | `0 9 * 6-8 1-5` | `0 0 9 ? 6-8 MON-FRI` |

What a phrase leaves open follows cron:

| Phrase | Unix | Meaning |
| --- | --- | --- |
| `every day` | `0 0 * * *` | At midnight |
| `every week` | `0 0 * * 0` | Sunday at midnight |
| `every month` | `0 0 1 * *` | The 1st at midnight |
| `every 3 months` | `0 0 1 */3 *` | The 1st of January, April, July and October |
| `every year` | `0 0 1 1 *` | January 1 at midnight |

Cron starts counting again in every hour, day, month and year. So it can run every 15 minutes, but not every 45 minutes, and it cannot run every 2 days or every 2 weeks. Quartz can run all of these.

The [DSL specification](DSL-SPECIFICATION.md) has the complete language.

## Durations

```csharp
using HumanCron.Converters.Duration;

var converter = HumanDurationConverter.Create();

var parsed = converter.ParseDuration("1 day 2 hours 30 minutes"); // a TimeSpan
var text = converter.FormatDuration(TimeSpan.FromMinutes(150)); // "2 hours 30 minutes"
var later = converter.ToFutureTime("2 hours"); // a DateTimeOffset, 2 hours from now
```

See the [integration guide](INTEGRATION.md#durations) for months, years and one-time Quartz triggers.

## Documentation

- [DSL specification](DSL-SPECIFICATION.md): everything you can write, and what is refused
- [Integration guide](INTEGRATION.md): using HumanCron with dependency injection, Hangfire and Quartz
- [Architecture](ARCHITECTURE.md): how the library works inside
- [Release notes for 0.11.0](docs/releases/0.11.0.md): what to check when you upgrade

## Contributing

Contributions are welcome. Please open a pull request.

## License

MIT. See [LICENSE](LICENSE).
