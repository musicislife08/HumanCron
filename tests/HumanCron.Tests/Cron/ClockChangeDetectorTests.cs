using HumanCron.Models;
using HumanCron.Tests.Converters;
using NodaTime;

namespace HumanCron.Tests.Cron;

/// <summary>
/// The warning that a converted time will be wrong after a clock change
/// </summary>
[TestFixture]
public class ClockChangeDetectorTests
{
    private const string Phoenix = "America/Phoenix";
    private const string Chicago = "America/Chicago";
    private const string NewYork = "America/New_York";

    [TestCase("every day at 9am", NewYork, "UTC", "March 14, 2027", "at 10am instead of 9am")]
    [TestCase("every monday at midnight", Chicago, Phoenix, "March 14, 2027", "at 1am instead of 12am")]
    [TestCase("every monday at midnight", Phoenix, Chicago, "March 14, 2027", "at 11pm the day before instead of 12am")]
    [TestCase("every day at 11:30pm", NewYork, "UTC", "March 14, 2027", "at 12:30am the next day instead of 11:30pm")]
    [TestCase("every day at hours 9,12", NewYork, "UTC", "March 14, 2027", "1 hour later, for example at 10am instead of 9am")]
    [TestCase("every hour on monday", "Europe/London", "UTC", "March 28, 2027", "1 hour later, for example at 1am instead of 12am")]
    // The clocks change two weeks apart, and are 4 hours apart until London follows
    [TestCase("every day at 9am", NewYork, "Europe/London", "March 14, 2027", "at 10am instead of 9am")]
    // Lord Howe Island moves its clocks by half an hour
    [TestCase("every hour", "Australia/Lord_Howe", "UTC", "April 4, 2027", "30 minutes earlier, for example at 11:30pm the day before instead of 12am")]
    public void Warns(string phrase, string user, string server, string date, string change)
    {
        var warnings = UnixConverting.Accept(phrase, user, server).Warnings;

        Assert.That(warnings, Is.EqualTo(new[]
        {
            new ParseWarning(ParseWarningKind.ClockChange,
                $"On {date}, the time difference between {user} and the server ({server}) changes. " +
                $"From then on, this will run {change}. Convert the phrase again after that date to correct it.")
        }));
    }

    [TestCase("every day at 9am", NewYork, Chicago)]
    [TestCase("every day at 9am", NewYork, NewYork)]
    [TestCase("every day at 9am", Phoenix, "UTC")]
    [TestCase("every day at 9am", "Asia/Kolkata", "UTC")]
    [TestCase("every 15 minutes", NewYork, "UTC")]
    [TestCase("every hour", NewYork, "UTC")]
    [TestCase("every hour at minutes 0,30", "Australia/Lord_Howe", "UTC")]
    // Never runs while the difference is another one
    [TestCase("every day in january at 9am", NewYork, "UTC")]
    public void DoesNotWarn(string phrase, string user, string server) =>
        Assert.That(UnixConverting.Accept(phrase, user, server).Warnings, Is.Empty);

    [Test]
    public void ConvertedInSummer_WarnsAboutTheAutumnChange()
    {
        var now = Instant.FromUtc(2027, 7, 1, 12, 0);

        Assert.That(
            UnixConverting.Accept("every day at 9am", NewYork, now: now).Warnings.Single().Message,
            Does.Contain("November 7, 2027").And.Contain("at 8am instead of 9am"));
        Assert.That(
            UnixConverting.Accept("every year on february 29 at 9am", NewYork, now: now).Warnings.Select(warning => warning.Kind),
            Is.EqualTo(new[] { ParseWarningKind.SkipsDates, ParseWarningKind.ClockChange }));
    }
}
