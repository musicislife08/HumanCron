using HumanCron.Abstractions;
using HumanCron.Converters.Unix;
using HumanCron.Cron;
using HumanCron.Formatting;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using NodaTime;

namespace HumanCron.Tests.Converters;

/// <summary>
/// Runs a <see cref="ScheduleSpec"/> through the Unix converter, for tests that do not start with a phrase
/// </summary>
internal sealed class SpecTranslator(IClock clock, DateTimeZone server)
{
    public ParseResult<string> Build(ScheduleSpec spec) =>
        new UnixCronConverter(new FixedParser(spec), new NaturalLanguageFormatter(), clock, server)
            .ToCron("spec", new ScheduleParserOptions { TimeZone = spec.TimeZone });

    private sealed class FixedParser(ScheduleSpec spec) : IScheduleParser
    {
        public ParseResult<ScheduleSpec> Parse(string naturalLanguage, ScheduleParserOptions options, SuggestionTarget? target = null) =>
            new ParseResult<ScheduleSpec>.Success(spec);
    }
}
