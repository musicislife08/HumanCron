# Architecture

How HumanCron works inside, for people who change it. The [README](README.md) and the [DSL specification](DSL-SPECIFICATION.md) describe what it does.

## Principles

- **Exact or an error.** A conversion never drops or changes a part of its input silently. Strict mode returns an error, and relaxed mode returns a warning for every change.
- **The scheduler decides.** What a phrase leaves open follows cron. HumanCron adds no rules of its own, except moving times for schedulers that store no time zone.
- **Measured, not assumed.** Tests run the output through the real engines of Hangfire, NCrontab and Quartz and compare the run times.
- **Messages are for users.** An error or a warning makes sense to someone who does not know cron, and suggests only phrases that work on that scheduler.

## Packages

| Package | Contains | Depends on |
| --- | --- | --- |
| HumanCron | The phrase parser, the schedule model, Unix cron, durations | NodaTime |
| HumanCron.NCrontab | The NCrontab converter | HumanCron |
| HumanCron.Hangfire | The Hangfire converter and the methods that add jobs | HumanCron, Hangfire.Core |
| HumanCron.Quartz | The Quartz converter, its triggers, and text from triggers | HumanCron, Quartz |

The three extensions use internal types of the core package, so all packages are released together and require exactly the same version of it. Package versions are in `Directory.Packages.props`, and the version of the product is in `Directory.Build.props`.

`AddHumanCron` loads the `HumanCron.*.dll` files next to the app and calls the internal `AddServices` method of each. An extension needs no call of its own.

## From phrase to schedule

```
phrase
  NaturalLanguageParser    every word belongs to a clause, or it is an error     ScheduleSpec
  CronScheduleCompiler     when exactly it runs, or why cron cannot say that      CronSchedule
  CronZoneShifter          from the user's zone to the server's                   CronSchedule
  MinIntervalFloor         the smallest gap between two runs
  CronRenderer             the plainest text for one scheduler                    cron text
```

- `PhraseReader` reads clauses from left to right with the patterns in `ClausePatterns`. `PhraseRules` decides what they mean together and refuses contradictions. Phrases that are understood but leave something open, such as `every month on monday`, are refused by `CompileRules`, which knows the scheduler and keeps the whole phrase in its suggestion.
- `CronSchedule` is independent of any scheduler: times, months, a year, and a day rule from `Cron/Days`. `HasSameFireTimes` compares two schedules by when they run, not by how they are written.
- `CronDialect` describes one scheduler as data: its fields, its names, and which days it knows. A new part of the language must be handled by the renderer for every dialect, or a test fails.
- `CronTranslator` runs these steps for Unix, NCrontab and Hangfire. Hangfire stores the zone with the job, so nothing is moved.
- `SkippedDateDetector` and `ClockChangeDetector` write the warnings.
- `SuggestionTarget` converts every suggestion before a message shows it. What does not work there is left out.

In relaxed mode, `ScheduleRelaxer` takes the place of the compiler. It finds the closest schedule in the order of how often, day, time. Each change has a reason in `Adjustment`, which writes the warnings when it is known what runs in the end.

## Quartz

`QuartzScheduleBuilder` uses the first form that is exact:

1. A cron trigger, from the same compiler and renderer.
2. A recurrence rule, from `QuartzRecurrenceBuilder`, for uneven days, weeks, months and years.
3. A calendar interval, from `QuartzCalendarIntervalBuilder`, for uneven seconds, minutes and hours.

`QuartzRecurrence` is the model of a counted schedule: a `CronSchedule` of every time that fits, and a filter for the periods that count. The start time, the gap and the skipped dates all come from it. `QuartzRelaxer` handles relaxed mode.

## From schedule to text

```
cron text
  CronReader               the meaning this scheduler gives the text, or an error    CronSchedule
  CronZoneShifter          to the reader's zone, when there is one                   CronSchedule
  PhraseCandidates         phrases that could say it, the best wording first
  CronDescriber            the first one that runs at the same times, or a sentence  phrase
```

`CronSyntax` has what each scheduler accepts. `CronDescriber` sends every candidate through the parser and the compiler and compares the run times, so a wrong text cannot be returned. When no phrase fits, `ScheduleDescription` says in words when the cron runs, and that is the error message.

For triggers, `QuartzExplainer` does the same. `RecurrenceRuleReader` reads the rule, and `RecurrencePhrases` has the candidates.

## Results

`ParseResult<T>` is a closed record with the cases `Success` and `Error`. Errors have a `ParseErrorReason`, and successes a list of `ParseWarning`. Bad input is never an exception. The fluent builder and the Hangfire methods have no result to return, so they are strict and throw.

## Tests

| Folder | Checks |
| --- | --- |
| `Parsing` | Which phrases are read, and how |
| `Matrix` | Phrases and their exact output for each scheduler, and cron with its text |
| `Engines` | Wrappers for the real schedulers, used by most other tests |
| `Cron`, `Quartz` | The model and the Quartz triggers |
| `Documentation` | The phrases, tables and samples in the README, the DSL specification and the integration guide. Statements in normal text, columns that explain, and the release notes are not checked |

Each test states its phrase and its answer in code. Add a case for a class of phrase, not for every combination.

Tests marked `[ByHand]` go through every combination or calculate their answers. They take minutes and run only when asked for:
`dotnet test --filter TestCategory=ByHand`. Use them after a large change, and write what they find down as a normal case.

CI runs the tests on three sets of packages: the lowest versions that we require, the installed ones, and the latest of each major. Locally, use
`dotnet test -p:TestVersions=Lowest` or `Latest`. `Directory.Packages.props` explains each limit.

No Unix cron runs on .NET, so Unix text runs through Hangfire's parser, which reads this syntax the same way. The rules for Unix come from the crontab(5) manual.
