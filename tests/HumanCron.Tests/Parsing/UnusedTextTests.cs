using HumanCron.Parsing;

namespace HumanCron.Tests.Parsing;

/// <summary>
/// The parser must use every word. Text it cannot use is an error that quotes the text.
/// </summary>
[TestFixture]
public class UnusedTextTests
{
    [TestCase("every day at 9am banana", "banana")]
    [TestCase("every day at 9am and 5pm", "and 5pm")]
    [TestCase("every monday and thursday at 9am", "and thursday")]
    [TestCase("every day in january and april", "and april")]
    [TestCase("every day in sept", "in sept")]
    [TestCase("every day at hours 9,25", "25")]
    [TestCase("on monday", "every")]
    [TestCase("on 15 every day", "15")]
    [TestCase("every year on february 30", "february 30")]
    [TestCase("every day at 9am at 5pm", "at 5pm")]
    [TestCase("every second monday", "monday")]
    [TestCase("every day on monday,wednesday-friday", "on monday,wednesday-friday")]
    [TestCase("every monday,wednesday-friday", "every monday,wednesday-friday")]
    [TestCase("every day at 9.30am", "at 9.30am")]
    [TestCase("every day at 9:5", "at 9:5")]
    [TestCase("every day at 9am. banana", "banana")]
    [TestCase("every day at hours 9am,5pm", "at hours 9am,5pm")]
    [TestCase("every day at hours 0-12/2", "at hours 0-12/2")]
    [TestCase("every hour at minutes", "at minutes")]
    [TestCase("every day in year 20255", "in year 20255")]
    [TestCase("every month on the 15th of january", "of january")]
    [TestCase("every month on 1st monday and friday", "and friday")]
    [TestCase("every monday every friday", "every friday")]
    [TestCase("every day every 2 hours", "every 2 hours")]
    [TestCase("every month on last day on the 15th", "on the 15th")]
    [TestCase("every month on january 1st in april", "in april")]
    [TestCase("every day at hours 9,12 between hours 14 and 16", "between hours 14 and 16")]
    public void RefusesAndQuotesTheText(string phrase, string quoted) =>
        Assert.That(PhraseParsing.Refuse(phrase), Does.Contain(quoted));

    [TestCase("every day at 9am banana", "banana")]
    [TestCase("every day at 9am and 5pm", "and 5pm")]
    [TestCase("every day at hours 9,25", "25")]
    [TestCase("on monday", "every")]
    [TestCase("on 15 every day", "15")]
    [TestCase("every day at 9am at 5pm", "at 5pm")]
    public void Relaxed_RefusesAndQuotesTheText(string phrase, string quoted) =>
        Assert.That(PhraseParsing.Refuse(phrase, TranslationMode.Relaxed), Does.Contain(quoted));

    // Documented or tried before, but never worked. They must not run as something else.
    [TestCase("between monday and friday")]
    [TestCase("between monday and friday in summer at 9am")]
    [TestCase("every day in summer")]
    [TestCase("at 9am every weekday")]
    [TestCase("in jan,apr,jul,oct every day")]
    [TestCase("at 2pm")]
    [TestCase("everyday at 2pm")]
    [TestCase("every")]
    [TestCase("every 30")]
    [TestCase("every other day")]
    [TestCase("every day..")]
    [TestCase("every funday")]
    [TestCase("every 1 hour 30 minutes")]
    [TestCase("every month on 1,15 at 9am")]
    [TestCase("every day at 9am except sunday")]
    public void Refuses(string phrase)
    {
        PhraseParsing.Refuse(phrase);
        PhraseParsing.Refuse(phrase, TranslationMode.Relaxed);
    }

    [TestCase("  Every  Day AT 2PM ", 14, 0)]
    [TestCase("every\tday\u00a0at\r\n2pm", 14, 0)]
    [TestCase("every day at noon", 12, 0)]
    [TestCase("every day at midnight", 0, 0)]
    [TestCase("every day at 12am", 0, 0)]
    [TestCase("every day at 12pm", 12, 0)]
    [TestCase("every day at 9:30 pm", 21, 30)]
    [TestCase("every day at 14", 14, 0)]
    [TestCase("Every day at 2pm.", 14, 0)]
    public void ReadsTime(string phrase, int hour, int minute) =>
        Assert.That(PhraseParsing.Accept(phrase).TimeOfDay, Is.EqualTo(new TimeOnly(hour, minute)));

    [TestCase("every month on the 1st and 15th", new[] { 1, 15 })]
    [TestCase("every month on the 1st, 15th, and 30th", new[] { 1, 15, 30 })]
    [TestCase("every month on the 1st-4th,8th-10th", new[] { 1, 2, 3, 4, 8, 9, 10 })]
    [TestCase("every month on the 1-4,8-10", new[] { 1, 2, 3, 4, 8, 9, 10 })]
    [TestCase("every month on the 1, 15", new[] { 1, 15 })]
    [TestCase("every month on the 1st , 15th", new[] { 1, 15 })]
    [TestCase("every month on the 1 , 15", new[] { 1, 15 })]
    [TestCase("every month on the 1st , 15th , 30th at 9am", new[] { 1, 15, 30 })]
    [TestCase("every month on the 15th , 1st", new[] { 1, 15 })]
    [TestCase("every month on the 1st,,15th", new[] { 1, 15 })]
    public void ReadsDayList(string phrase, int[] days) =>
        Assert.That(PhraseParsing.Accept(phrase).DayList, Is.EqualTo(days));

    [Test]
    public void QuotesTheTextAsWritten() =>
        Assert.That(PhraseParsing.Refuse("every day at 9am BaNaNa"), Does.Contain("BaNaNa"));

    [Test]
    public void LongUnusedText_IsShortenedInTheMessage() =>
        Assert.That(PhraseParsing.Refuse("every day " + new string('x', 5000)), Has.Length.LessThan(300));
}
