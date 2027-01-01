using System.Text.RegularExpressions;
using HumanCron.Models;
using HumanCron.Models.Internal;
using HumanCron.Parsing;
using HumanCron.Tests.Cron;

namespace HumanCron.Tests.Parsing;

/// <summary>
/// Phrases whose words are all known but that do not describe one schedule
/// </summary>
[TestFixture]
public partial class RefusedPhraseTests
{
    /// <summary>
    /// The suggestions keep the rest of the phrase
    /// </summary>
    [TestCase("every month on monday", "every month on 1st monday", "every month on last monday")]
    [TestCase("every month on mon", "every month on 1st monday", "every month on last monday")]
    [TestCase("every month on monday in january", "every month on 1st monday in january", "every month on last monday in january")]
    [TestCase("every month on monday at 9am", "every month on 1st monday at 9am", "every month on last monday at 9am")]
    [TestCase("every month on monday between 9am and 5pm", "every month on 1st monday between hours 9 and 17", "every month on last monday between hours 9 and 17")]
    public void MonthlyOnAWeekday_AsksWhichOne(string phrase, string first, string last)
    {
        var message = Compiling.Refuse(phrase);

        Assert.That(message, Is.EqualTo($"Which Monday of the month? Try \"{first}\" or \"{last}\"."));
        Assert.That(PhraseParsing.Accept(phrase, TranslationMode.Relaxed).DayOfWeek, Is.EqualTo(DayOfWeek.Monday));
    }

    [TestCase("every year on monday", "every year on 1st monday in january", "every year on last monday in december")]
    [TestCase("every year on mondays at 9am", "every year on 1st monday in january at 9am", "every year on last monday in december at 9am")]
    [TestCase("every year on monday in june at 9am", "every year on 1st monday in june at 9am", "every year on last monday in june at 9am")]
    public void YearlyOnAWeekday_IsRefusedOnlyInStrict(string phrase, string first, string last)
    {
        Assert.That(Compiling.Refuse(phrase), Is.EqualTo($"\"on monday\" does not say which day of the year. Try \"{first}\" or \"{last}\"."));
        Assert.That(PhraseParsing.Accept(phrase, TranslationMode.Relaxed).DayOfWeek, Is.EqualTo(DayOfWeek.Monday));
    }

    [TestCase("every month on weekdays at 9am", "Which weekday of the month? Try \"every month on last weekday at 9am\" or \"every month on weekday nearest the 1st at 9am\".")]
    [TestCase("every month on weekends at 9am", "Which weekend day of the month? Try \"every month on 1st saturday at 9am\" or \"every month on last sunday at 9am\".")]
    // One run a month cannot have both days, and the message says that
    [TestCase("every month on monday,friday at 9am",
        "\"on monday,friday\" does not say which day of the month. For a single one, use for example \"every month on 1st monday at 9am\" or \"every month on last friday at 9am\".")]
    [TestCase("every month on monday,friday,monday",
        "\"on monday,friday,monday\" does not say which day of the month. For a single one, use for example \"every month on 1st monday\" or \"every month on last monday\".")]
    [TestCase("every year on tuesday-thursday",
        "\"on tuesday-thursday\" does not say which day of the year. For a single one, use for example \"every year on 1st tuesday in january\" or " +
        "\"every year on last thursday in december\".")]
    public void MonthlyOnSeveralDays_SuggestsOneDay(string phrase, string message)
    {
        Assert.That(Compiling.Refuse(phrase), Is.EqualTo(message));
        PhraseParsing.Accept(phrase, TranslationMode.Relaxed);
    }

    [TestCase("every month in january", "every month on the 1st in january", "every day in january")]
    [TestCase("every month in january at 9am", "every month on the 1st in january at 9am", "every day in january at 9am")]
    [TestCase("every month at 9am between june and august", "every month on the 1st between june and august at 9am", "every day between june and august at 9am")]
    public void MonthIntervalWithNamedMonth(string phrase, string first, string second)
    {
        Assert.That(Compiling.Refuse(phrase), Does.EndWith($"Use for example \"{first}\" or \"{second}\"."));
        PhraseParsing.Accept(phrase, TranslationMode.Relaxed);
    }

    /// <summary>
    /// The parser offers another interval for these, and keeps the other words
    /// </summary>
    [TestCase("every day on the 15th at 9am", "every month on the 15th at 9am")]
    [TestCase("at 9am every day on the 15th in january", null)]
    [TestCase("every day at 9am on the 15th in january", "every month at 9am on the 15th in january")]
    [TestCase("on 15 every day at 9am", "every month on 15 at 9am")]
    [TestCase("every 2 weeks on last friday at 9am in year 2027", "every month on last friday at 9am in year 2027")]
    [TestCase("every hour between 0 and 30 of each hour on monday", "every 5 minutes between 0 and 30 of each hour on monday")]
    // Only one of the two days can stay
    [TestCase("every monday on the 15th", null)]
    public void OtherInterval_KeepsTheOtherWords(string phrase, string? suggestion) => Assert.That(
        PhraseParsing.Refuse(phrase), suggestion is null ? Does.Not.Contain(" for example \"") : Does.EndWith($", for example \"{suggestion}\"."));

    [TestCase("every year on february 30", "february 30")]
    [TestCase("every month on february 30", "february 30")]
    [TestCase("on february 31", "february 31")]
    [TestCase("every year on april 31", "april 31")]
    [TestCase("every month on the 31st in april,june", "april 31")]
    [TestCase("every month on the 30th and 31st in february", "february 30")]
    [TestCase("every month between the 30th and 31st in february", "february 30")]
    [TestCase("every month on weekday nearest the 30th in february", "february 30")]
    [TestCase("every month on 31st to last day in april", "31")]
    [TestCase("every month on the 15th and 30th in february", "february 30")]
    [TestCase("every month on the 28-31 in february", "february 30")]
    [TestCase("every month on the 1st, 31st in april,june", "april 31")]
    public void DateThatNeverOccurs(string phrase, string quoted)
    {
        Assert.That(PhraseParsing.Refuse(phrase), Does.Contain(quoted));
        PhraseParsing.Accept(phrase, TranslationMode.Relaxed);
    }

    [TestCase("every year on february 29")]
    [TestCase("every month on 31")]
    [TestCase("every month on the 30th in january,february")]
    [TestCase("on 31 in february, march")]
    [TestCase("every month on the 15th and 31st in february,march")]
    [TestCase("every 2 days between the 1st and 31st in february")]
    [TestCase("every month on 29th to last day in february")]
    public void DateThatSometimesOccurs_IsAccepted(string phrase) => PhraseParsing.Accept(phrase);

    [TestCase("every month on 32", "32")]
    [TestCase("every month on 0", "0")]
    [TestCase("every month on the 1st, 32nd", "32")]
    [TestCase("every month on the 30-32", "30-32")]
    [TestCase("on january 32", "32")]
    [TestCase("every month between the 1st and 32nd", "32")]
    [TestCase("every month on weekday nearest 32", "32")]
    [TestCase("every month on 6th friday", "6")]
    [TestCase("every month on 0th to last day", "0")]
    [TestCase("every month on 32nd to last day", "32")]
    [TestCase("every month on the 10-5", "10-5")]
    [TestCase("every 0 minutes", "0")]
    [TestCase("every 0 minutes between 0 and 30 of each hour", "0")]
    [TestCase("every 1001 minutes", "1001")]
    [TestCase("every 5 minutes between 0 and 99 of each hour", "99")]
    [TestCase("every hour between minutes 0 and 60", "60")]
    [TestCase("every hour at minutes 60", "60")]
    [TestCase("every day at hours 17-9", "17-9")]
    [TestCase("every day between hours 9 and 24", "24")]
    [TestCase("every hour between 9am and 13pm", "13")]
    [TestCase("every 2 hours between 9 and 24 of each day", "24")]
    [TestCase("every day at 25:00", "25")]
    [TestCase("every day in march-january", "march-january")]
    [TestCase("every day between march and january", "march")]
    [TestCase("every day at hours 9,99999999999999", "99999999999999")]
    public void ValueOutOfRange(string phrase, string quoted)
    {
        Assert.That(PhraseParsing.Refuse(phrase), Does.Contain(quoted));
        Assert.That(PhraseParsing.Refuse(phrase, TranslationMode.Relaxed), Does.Contain(quoted));
    }

    // Each of these would silently lose one of its parts.
    [TestCase("every day at 9am at hours 12,15")]
    [TestCase("every 2 hours at 9am between 10am and 5pm")]
    [TestCase("every day at 9:15am at minutes 0,30")]
    [TestCase("every 5 minutes at minutes 0,30")]
    [TestCase("every 2 hours at hours 9,17")]
    [TestCase("every 90 minutes between 0 and 30 of each hour")]
    [TestCase("every 2 hours between 0 and 30 of each hour")]
    [TestCase("every day on last day")]
    [TestCase("every 2 weeks on last friday")]
    [TestCase("every week on january 1st")]
    [TestCase("every 2 days on january 1st")]
    [TestCase("on 15 every day")]
    [TestCase("every 3 months on the 15th of every month")]
    [TestCase("every 3 months on the 15th of every months")]
    public void PartsThatContradictEachOther(string phrase)
    {
        PhraseParsing.Refuse(phrase);
        PhraseParsing.Refuse(phrase, TranslationMode.Relaxed);
    }

    [TestCase("every month on the 15th on monday")]
    [TestCase("every month on last day on monday")]
    public void DayOfMonthWithWeekday(string phrase)
    {
        Assert.That(Compiling.Refuse(phrase), Does.Contain("monday"));
        Assert.That(PhraseParsing.Accept(phrase, TranslationMode.Relaxed).DayOfWeek, Is.EqualTo(DayOfWeek.Monday));
    }

    [Test]
    public void DayRange_SuggestsCompactNotation() =>
        Assert.That(PhraseParsing.Refuse("every day between tuesday and thursday"), Does.Contain("'every tuesday-thursday'"));

    [TestCase("every day at 9am and 5pm", "every day at hours 9,17")]
    [TestCase("every day at 9am, 12pm and 5pm in january", "every day at hours 9,12,17 in january")]
    [TestCase("every day at 9am at 5pm", "every day at hours 9,17")]
    [TestCase("every day at 9:30am and 5:30pm", "every day at hours 9,17 at minutes 30")]
    [TestCase("every monday and thursday at 9am", "every monday,thursday at 9am")]
    [TestCase("every monday, wednesday and friday", "every monday,wednesday,friday")]
    [TestCase("every monday and thursday at 9am and 5pm", "every monday,thursday at hours 9,17")]
    [TestCase("every hour on monday and friday", "every hour on monday,friday")]
    [TestCase("on monday and friday at 9am", "every monday,friday at 9am")]
    [TestCase("every day in january and april", "every day in january,april")]
    [TestCase("every day in sept at 9am", "every day in september at 9am")]
    [TestCase("every hour at minutes 0 and 30", "every hour at minutes 0,30")]
    [TestCase("every hour at minute 30", "every hour at minutes 30")]
    [TestCase("every month on 1,15 at 9am", "every month on the 1,15 at 9am")]
    [TestCase("every month on 1st and 15th", "every month on the 1st and 15th")]
    [TestCase("on monday", "every monday")]
    [TestCase("on weekdays at 9am", "every weekday at 9am")]
    [TestCase("every other day at 9am", "every 2 days at 9am")]
    [TestCase("every other week on friday", "every 2 weeks on friday")]
    [TestCase("every other friday at 9am", "every 2 weeks on friday at 9am")]
    [TestCase("first monday", "every month on 1st monday")]
    [TestCase("first monday of the month at 9am", "every month on 1st monday of the month at 9am")]
    [TestCase("every first monday at 9am", "every month on 1st monday at 9am")]
    [TestCase("every month on the third friday", "every month on the 3rd friday")]
    [TestCase("last friday at 9am", "every month on last friday at 9am")]
    [TestCase("every tuesday to thursday", "every tuesday-thursday")]
    [TestCase("every hour on tuesday through thursday", "every hour on tuesday-thursday")]
    [TestCase("every day between 9 and 17", "every day between hours 9 and 17")]
    [TestCase("every 2 hours between 9 and 17 on monday", "every 2 hours between hours 9 and 17 on monday")]
    public void NearMiss_SaysWhatToWrite(string phrase, string suggestion) =>
        Assert.That(PhraseParsing.Refuse(phrase), Does.Contain($"\"{suggestion}\""));

    [TestCase("every day at 9:15am and 5pm")]
    [TestCase("every 30 minutes at 9am and 5pm")]
    [TestCase("every day at hours 9 and 25")]
    // Every other Monday, or the second of the month?
    [TestCase("every second monday")]
    // Minutes or hours?
    [TestCase("every 5 minutes between 9 and 17")]
    public void NearMissWithoutAnEqualPhrase_SuggestsNothing(string phrase) =>
        Assert.That(PhraseParsing.Refuse(phrase), Does.Not.Contain("Try "));

    /// <summary>
    /// Advice that does not work is worse than none, so everything a message tells people to write must parse
    /// </summary>
    [TestCase("every month on monday")]
    [TestCase("every 3 months on friday")]
    [TestCase("every month every monday,friday")]
    [TestCase("every month every tuesday-thursday")]
    [TestCase("every month on weekdays")]
    [TestCase("every month on weekends")]
    [TestCase("every year on monday")]
    [TestCase("every year on weekdays")]
    [TestCase("every month in january")]
    [TestCase("every month between june and august")]
    [TestCase("on 15 every day")]
    [TestCase("every day on last friday of the month")]
    [TestCase("every week on january 1st")]
    [TestCase("every month on the 15th on monday")]
    [TestCase("every 3 months on monday on the 15th of each month")]
    [TestCase("on monday")]
    [TestCase("banana")]
    [TestCase("every banana")]
    [TestCase("every day at 9am and 5pm")]
    [TestCase("every monday and thursday")]
    public void EveryQuotedExample_Parses(string phrase)
    {
        var message = new NaturalLanguageParser().Parse(phrase, new ScheduleParserOptions()) is ParseResult<ScheduleSpec>.Success
            ? Compiling.Refuse(phrase)
            : PhraseParsing.Refuse(phrase);
        var examples = QuotedExamples().Matches(message).Select(match => match.Groups[1].Value)
            .Where(example => example != phrase && example.Contains(' ')).ToList();

        Assert.That(examples, Is.Not.Empty, message);
        foreach (var example in examples)
        {
            PhraseParsing.Accept(example);
        }
    }

    [GeneratedRegex("""["'](every [^"']*)["']""")]
    private static partial Regex QuotedExamples();
}
