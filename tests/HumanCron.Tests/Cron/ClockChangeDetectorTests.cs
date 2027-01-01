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

    [TestCase("every day at 9am", NewYork, "UTC",
        "From March 14, 2027 to November 7, 2027 this will run at 10am instead of 9am.")]
    // The clocks change after midnight, so that day still runs on time
    [TestCase("every monday at midnight", Chicago, Phoenix,
        "From March 15, 2027 to November 8, 2027 this will run at 1am instead of 12am.")]
    [TestCase("every monday at midnight", Phoenix, Chicago,
        "From March 15, 2027 to November 7, 2027 this will run at 11pm the day before instead of 12am.")]
    [TestCase("every day at 11:30pm", NewYork, "UTC",
        "From March 14, 2027 to November 7, 2027 this will run at 12:30am the next day instead of 11:30pm.")]
    [TestCase("every day at hours 9,12", NewYork, "UTC",
        "From March 14, 2027 to November 7, 2027 this will run 1 hour later, for example at 10am instead of 9am.")]
    [TestCase("every hour on monday", "Europe/London", "UTC",
        "From March 28, 2027 to October 31, 2027 this will run 1 hour later, for example at 1am instead of 12am.")]
    // Lord Howe Island moves its clocks by half an hour
    [TestCase("every hour", "Australia/Lord_Howe", "UTC",
        "From April 4, 2027 to October 3, 2027 this will run 30 minutes earlier, for example at 11:30pm the day before instead of 12am.")]
    // The clocks change on different dates, twice a year
    [TestCase("every day at 9am", NewYork, "Europe/London",
        "From March 14, 2027 to March 28, 2027 this will run at 10am instead of 9am. " +
        "From October 31, 2027 to November 7, 2027 this will run at 10am instead of 9am.")]
    // Both change in opposite directions, so the difference changes in steps
    [TestCase("every day at 9am", "Europe/London", "Australia/Sydney",
        "From March 28, 2027 to April 4, 2027 this will run at 10am instead of 9am. " +
        "From April 4, 2027 to October 3, 2027 this will run at 11am instead of 9am. " +
        "From October 3, 2027 to October 31, 2027 this will run at 10am instead of 9am.")]
    // Only the periods in which it runs
    [TestCase("every day in october at 9am", NewYork, "Europe/London",
        "From October 31, 2027 to November 7, 2027 this will run at 10am instead of 9am.")]
    // The clocks change between November 1 and 7, and from March 8 to 14, so these move only in some years
    [TestCase("every year on november 3 at 9am", NewYork, "UTC",
        "From March 14, 2027 to November 7, 2027 this will run at 10am instead of 9am.")]
    [TestCase("every year on march 10 at 9am", NewYork, "UTC",
        "From March 10, 2030 to November 3, 2030 this will run at 10am instead of 9am.")]
    public void Warns(string phrase, string user, string server, string change)
    {
        var warnings = UnixConverting.Accept(phrase, user, server).Warnings;

        Assert.That(warnings, Is.EqualTo(new[]
        {
            new ParseWarning(ParseWarningKind.ClockChange,
                $"The time difference between {user} and the server ({server}) changes. {change}")
        }));
    }

    [Test]
    public void DifferenceThatStaysDifferent_HasNoEnd() =>
        // Turkey kept its summer time from 2016 on.
        Assert.That(
            UnixConverting.Accept("every day at 9am", "Europe/Istanbul", now: Instant.FromUtc(2016, 1, 5, 12, 0)).Warnings.Single().Message,
            Does.EndWith("changes. From March 27, 2016 this will run at 10am instead of 9am."));

    /// <summary>
    /// A yearly date has a warning exactly when one of its runs moves, in any of the next 28 years
    /// </summary>
    [Test]
    public void EveryDateOfTheYear_WarnsOnlyWhenARunMoves()
    {
        var zone = DateTimeZoneProviders.Tzdb[NewYork];
        for (var date = new LocalDate(2027, 1, 1); date.Year == 2027; date = date.PlusDays(1))
        {
            var moves = Enumerable.Range(0, 28).Select(date.PlusYears)
                .Any(run => (run + new LocalTime(9, 0)).InZoneStrictly(zone).WithZone(DateTimeZone.Utc).Hour != 14);
            var warnings = UnixConverting.Accept($"every year on {date:MMMM d} at 9am", NewYork).Warnings;

            Assert.That(warnings.Any(warning => warning.Kind == ParseWarningKind.ClockChange), Is.EqualTo(moves), $"{date}");
        }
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
    [TestCase("every year on november 10 at 9am", NewYork, "UTC")]
    [TestCase("every year on march 7 at 9am", NewYork, "UTC")]
    public void DoesNotWarn(string phrase, string user, string server) =>
        Assert.That(UnixConverting.Accept(phrase, user, server).Warnings, Is.Empty);

    [Test]
    public void ConvertedInSummer_WarnsAboutTheAutumnChange()
    {
        var now = Instant.FromUtc(2027, 7, 1, 12, 0);

        Assert.That(
            UnixConverting.Accept("every day at 9am", NewYork, now: now).Warnings.Single().Message,
            Does.EndWith("From November 7, 2027 to March 12, 2028 this will run at 8am instead of 9am."));
        Assert.That(
            UnixConverting.Accept("every year on february 29 at 9am", NewYork, now: now).Warnings.Select(warning => warning.Kind),
            Is.EqualTo(new[] { ParseWarningKind.SkipsDates, ParseWarningKind.ClockChange }));
    }
}
