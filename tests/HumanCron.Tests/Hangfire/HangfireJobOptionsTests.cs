using Hangfire;
using HumanCron.Hangfire;
using HumanCron.Models;
using NodaTime;
using NodaTime.TimeZones;

namespace HumanCron.Tests.Hangfire;

[TestFixture]
public class HangfireJobOptionsTests
{
    /// <summary>
    /// For each property, a value that is not the default. An update of Hangfire that adds a property fails here
    /// until it has a value, and then until the copy includes it.
    /// </summary>
    private static readonly Dictionary<string, object> Values = new()
    {
        ["TimeZone"] = TimeZoneInfo.FindSystemTimeZoneById("America/Denver"),
        ["QueueName"] = "critical",
        ["MisfireHandling"] = MisfireHandlingMode.Strict,
    };

    [Test]
    public void Create_CopiesEveryProperty()
    {
        var properties = typeof(RecurringJobOptions).GetProperties();
        Assert.That(properties.Select(property => property.Name), Is.EquivalentTo(Values.Keys), "a property without a test value");

        var options = new RecurringJobOptions();
        foreach (var property in properties)
        {
            Assert.That(property.GetValue(options), Is.Not.EqualTo(Values[property.Name]), $"{property.Name} must not be the default");
            property.SetValue(options, Values[property.Name]);
        }

        var copy = Create(options, null);

        Assert.That(copy, Is.Not.SameAs(options));
        foreach (var property in properties)
        {
            Assert.That(property.GetValue(copy), Is.EqualTo(Values[property.Name]), $"{property.Name} was not copied");
        }
    }

    [Test]
    public void Create_DoesNotChangeTheCallersOptions()
    {
        var options = InDenver();

        Create(options, DateTimeZoneProviders.Tzdb["America/New_York"]);

        Assert.That(options.TimeZone.Id, Is.EqualTo("America/Denver"));
    }

    [Test]
    public void UsersZone_WinsOverTheZoneInTheOptions() =>
        Assert.That(Create(InDenver(), DateTimeZoneProviders.Tzdb["America/New_York"]).TimeZone.Id, Is.EqualTo("America/New_York"));

    [Test]
    public void WithoutAUsersZone_TheZoneInTheOptionsIsUsed() => Assert.That(Create(InDenver(), null).TimeZone.Id, Is.EqualTo("America/Denver"));

    [Test]
    public void WithoutAnyZone_ItIsUtc() => Assert.That(Create(null, null).TimeZone, Is.EqualTo(TimeZoneInfo.Utc));

    private static IEnumerable<TestCaseData> UnknownZones()
    {
        yield return new TestCaseData(DateTimeZone.ForOffset(Offset.FromHours(-7))).SetArgDisplayNames("fixed offset");
        yield return new TestCaseData(BclDateTimeZone.FromTimeZoneInfo(
            TimeZoneInfo.CreateCustomTimeZone("Nowhere/Here", TimeSpan.FromHours(3), "Here", "Here"))).SetArgDisplayNames("custom");
    }

    [TestCaseSource(nameof(UnknownZones))]
    public void ZoneTheComputerDoesNotKnow_IsAnError(DateTimeZone zone)
    {
        var result = HangfireJobOptions.Create(null, zone);

        Assert.That(result, Is.TypeOf<ParseResult<RecurringJobOptions>.Error>(), $"{result}");
        Assert.That(
            ((ParseResult<RecurringJobOptions>.Error)result).Message,
            Is.EqualTo($"This computer does not know the time zone \"{zone.Id}\", and Hangfire needs it to run the job. Use a zone such as \"America/New_York\"."));
    }

    private static RecurringJobOptions InDenver() => new() { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Denver") };

    private static RecurringJobOptions Create(RecurringJobOptions? options, DateTimeZone? zone)
    {
        var result = HangfireJobOptions.Create(options, zone);

        Assert.That(result, Is.TypeOf<ParseResult<RecurringJobOptions>.Success>(), $"{result}");
        return ((ParseResult<RecurringJobOptions>.Success)result).Value;
    }
}
