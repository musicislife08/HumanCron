using Hangfire;
using HumanCron.Hangfire;
using HumanCron.Models;
using NodaTime;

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
    public void Create_ChangesOnlyTheZoneOfTheCopy()
    {
        var options = new RecurringJobOptions { MisfireHandling = MisfireHandlingMode.Strict };

        var copy = Create(options, DateTimeZoneProviders.Tzdb["America/New_York"]);

        Assert.That(copy.TimeZone.Id, Is.EqualTo("America/New_York"));
        Assert.That(copy.MisfireHandling, Is.EqualTo(MisfireHandlingMode.Strict));
        Assert.That(options.TimeZone, Is.EqualTo(TimeZoneInfo.Utc));
    }

    private static RecurringJobOptions Create(RecurringJobOptions? options, DateTimeZone? zone)
    {
        var result = HangfireJobOptions.Create(options, zone);

        Assert.That(result, Is.TypeOf<ParseResult<RecurringJobOptions>.Success>(), $"{result}");
        return ((ParseResult<RecurringJobOptions>.Success)result).Value;
    }
}
