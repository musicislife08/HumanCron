using HumanCron.Cron;
using HumanCron.Models;
using HumanCron.Tests.Cron;

namespace HumanCron.Tests.Matrix;

/// <summary>
/// Cron text and the phrase it must become. Every phrase states exactly when the cron runs.
/// </summary>
[TestFixture]
public class CronToTextMatrixTests
{
    // Minutes and hours
    [TestCase("* * * * *", "every minute")]
    [TestCase("*/15 * * * *", "every 15 minutes")]
    [TestCase("*/30 * * * *", "every 30 minutes")]
    [TestCase("*/45 * * * *", "every hour at minutes 0,45")]
    [TestCase("*/7 * * * *", "every 7 minutes between 0 and 59 of each hour")]
    [TestCase("0 * * * *", "every hour")]
    [TestCase("30 * * * *", "every hour at minutes 30")]
    [TestCase("0,15,30,45 * * * *", "every hour at minutes 0,15,30,45")]
    [TestCase("0-4,8-12,20 * * * *", "every hour at minutes 0-4,8-12,20")]
    [TestCase("0-30 * * * *", "every hour between minutes 0 and 30")]
    [TestCase("0-59 * * * *", "every minute")]
    [TestCase("0-30/5 * * * *", "every 5 minutes between 0 and 30 of each hour")]
    [TestCase("0-30/5 9-17 * * *", "every 5 minutes between 0 and 30 of each hour between hours 9 and 17")]
    [TestCase("*/15 9-17 * * *", "every 15 minutes between hours 9 and 17")]
    [TestCase("*/15 9 * * *", "every 15 minutes at hours 9")]
    [TestCase("0,30 9 * * *", "every day at hours 9 at minutes 0,30")]
    [TestCase("0,30 9-17 * * 1-5", "every weekday between hours 9 and 17 at minutes 0,30")]
    [TestCase("0 9-17 * * 1-5", "every weekday between hours 9am and 5pm")]
    [TestCase("0 */6 * * *", "every 6 hours")]
    [TestCase("30 */6 * * *", "every 6 hours at minutes 30")]
    [TestCase("0 */5 * * *", "every day at hours 0,5,10,15,20")]
    [TestCase("0 9-17 * * *", "every day between hours 9am and 5pm")]
    [TestCase("0 0-23 * * *", "every day between hours 12am and 11pm")]
    [TestCase("0 9,12,15,18 * * *", "every day at hours 9,12,15,18")]
    [TestCase("0 9-17/2 * * *", "every 2 hours between 9am and 5pm of each day")]
    [TestCase("30 9-17/2 * * 1", "every 2 hours between hours 9 and 17 at minutes 30 on monday")]
    [TestCase("0 14 * * *", "every day at 2pm")]
    [TestCase("0 0 * * *", "every day at 12am")]
    [TestCase("30 14 * * *", "every day at 14:30")]
    [TestCase("5 0 * * *", "every day at 00:05")]
    // Weekdays
    [TestCase("0 9 * * mon-fri", "every weekday at 9am")]
    [TestCase("0 9 * * 1-5", "every weekday at 9am")]
    [TestCase("0 9 * * 0", "every sunday at 9am")]
    [TestCase("0 9 * * 7", "every sunday at 9am")]
    [TestCase("0 9 * * 0,6", "every weekend at 9am")]
    [TestCase("0 9 * * 1,2,3,4,5", "every weekday at 9am")]
    [TestCase("0 9 * * 6,0", "every weekend at 9am")]
    [TestCase("0 9 * * 5,6", "every friday,saturday at 9am")]
    [TestCase("0 9 * * 0,1,5,6", "every friday-monday at 9am")]
    [TestCase("0 9 * * 1,2,3,5", "every monday,tuesday,wednesday,friday at 9am")]
    [TestCase("0 9 * * 2-4", "every tuesday-thursday at 9am")]
    [TestCase("0 9 * * 1,3,5", "every monday,wednesday,friday at 9am")]
    [TestCase("0 9 * * 5-7", "every friday-sunday at 9am")]
    [TestCase("0 9 * * */2", "every sunday,tuesday,thursday,saturday at 9am")]
    [TestCase("0 * * * 1", "every hour on monday")]
    [TestCase("*/5 * * * 1", "every 5 minutes on monday")]
    [TestCase("0 9-17/2 * * 1", "every 2 hours between 9am and 5pm of each day on monday")]
    // Days of the month
    [TestCase("0 9 1,15 * *", "every month on the 1st and 15th at 9am")]
    [TestCase("0 0 1,2,3,4,8,9,10 * *", "every month on the 1-4,8-10 at 12am")]
    [TestCase("0 0 1-15 * *", "every day between the 1st and 15th at 12am")]
    [TestCase("0 9 1-15 */3 *", "every day between the 1st and 15th at 9am in january,april,july,october")]
    [TestCase("0 9 1-15 1 *", "every day between the 1st and 15th at 9am in january")]
    [TestCase("*/15 0-23 1-31 * 0-6", "every 15 minutes")]
    [TestCase("0 9 15-15 * *", "every month on the 15th at 9am")]
    [TestCase("0 0 */10 * *", "every month on the 1st, 11th, 21st, 31st at 12am")]
    [TestCase("0 0 */2 * *", "every 2 days between the 1st and 31st of each month")]
    [TestCase("0 9 */2 * *", "every 2 days between the 1st and 31st of each month at 9am")]
    [TestCase("0 0 1-15/3 * *", "every 3 days between the 1st and 15th of each month")]
    [TestCase("0 * 1-15 * *", "every hour between the 1st and 15th")]
    [TestCase("0 * 1 * *", "every month on the 1st at hours 0-23")]
    [TestCase("0 * 1 1 *", "every hour on january 1st")]
    // Months
    [TestCase("0 0 1 */3 *", "every 3 months on the 1st at 12am")]
    [TestCase("0 9 1,15 */6 *", "every 6 months on the 1st and 15th at 9am")]
    [TestCase("0 9 1 */5 *", "every month on the 1st at 9am in january,june,november")]
    [TestCase("0 9 * */3 *", "every day at 9am in january,april,july,october")]
    [TestCase("0 9 * 1 *", "every day at 9am in january")]
    [TestCase("0 9 * JAN,apr MON", "every monday at 9am in january,april")]
    [TestCase("0 0 * 1-3 *", "every day at 12am between january and march")]
    [TestCase("0 1 1 1 *", "every year on january 1st at 1am")]
    [TestCase("0 9 1,15 1 *", "on the 1st and 15th at 9am in january")]
    [TestCase("0 9 15 1,4,7,10 *", "every month on the 15th at 9am in january,april,july,october")]
    [TestCase("0 9 */2 */3 *", "every 2 days between the 1st and 31st of each month at 9am in january,april,july,october")]
    [TestCase("0 9 30,15 2 *", "every year on february 15th at 9am")]
    public void Unix(string cron, string text) => Assert.That(Describing.Accept(cron, CronDialect.Unix).Value, Is.EqualTo(text));

    [TestCase("*/30 * * * * *", "every 30 seconds")]
    [TestCase("* * * * * *", "every second")]
    [TestCase("*/10 0-30 9-17 * * 1-5", "every 10 seconds between minutes 0 and 30 between hours 9 and 17 on weekdays")]
    [TestCase("*/10 5 * 1-5 * *", "every 10 seconds at minutes 5 between the 1st and 5th")]
    [TestCase("0 0 0 1 */2 *", "every 2 months on the 1st at 12am")]
    [TestCase("0 0 9 * * 1,2,3,4,5", "every weekday at 9am")]
    [TestCase("0 0 9 1-7 * 1", "every month on the 1st monday at 9am")]
    [TestCase("0 0 9 29-31 * 5", "every month on the 5th friday at 9am")]
    [TestCase("0 0 9 25-31 1 1", "on the last monday at 9am in january")]
    [TestCase("0 0 9 1-31 * 1", "every monday at 9am")]
    [TestCase("0 9 * * *", "every day at 9am")]
    public void NCrontab(string cron, string text) => Assert.That(Describing.Accept(cron, CronDialect.NCrontab).Value, Is.EqualTo(text));

    [TestCase("0 9 1-7 * 1", "every month on the 1st monday at 9am")]
    [TestCase("0 9 L * *", "every month on the last day at 9am")]
    [TestCase("0 9 * * 5#3", "every month on the 3rd friday at 9am")]
    [TestCase("0 22-6 * * *", "every day between hours 10pm and 6am")]
    [TestCase("0 9 25-5 * *", "every day between the 25th and 5th at 9am")]
    [TestCase("*/30 * * * * *", "every 30 seconds")]
    [TestCase("@daily", "every day at 12am")]
    [TestCase("@weekly", "every sunday at 12am")]
    public void Hangfire(string cron, string text) => Assert.That(Describing.Accept(cron, CronDialect.Hangfire).Value, Is.EqualTo(text));

    [TestCase("0 0 9 L-2 * ?", "every month on the 3rd to last day at 9am")]
    [TestCase("0 0 9 L-1 * ?", "every month on the day before last at 9am")]
    [TestCase("0 0 9 L * ?", "every month on the last day at 9am")]
    [TestCase("0 0 9 L 1 ?", "on the last day at 9am in january")]
    [TestCase("0 0 9 L */3 ?", "every 3 months on the last day at 9am")]
    [TestCase("0 0 9 LW * ?", "every month on the last weekday at 9am")]
    [TestCase("0 0 9 15W * ?", "every month on the weekday nearest the 15th at 9am")]
    [TestCase("0 0 9 31W * ?", "every month on the weekday nearest the 31st at 9am")]
    [TestCase("0 0 9 ? * 6#3", "every month on the 3rd friday at 9am")]
    [TestCase("0 0 9 ? * 6L", "every month on the last friday at 9am")]
    [TestCase("0 */15 9 L * ?", "every month on the last day at hours 9 at minutes 0,15,30,45")]
    [TestCase("0 0 0 ? * 1", "every sunday at 12am")]
    [TestCase("0 0 9 ? * L", "every saturday at 9am")]
    [TestCase("0 0 9 ? * 3-5", "every tuesday-thursday at 9am")]
    [TestCase("0 0 9 ? * fri-mon", "every friday-monday at 9am")]
    [TestCase("0 0 9 13 * 1-7", "every day at 9am")]
    [TestCase("0 0 12 * * ? 2025", "every day at 12pm in year 2025")]
    [TestCase("0 0 9 1 1 ? 2027", "every year on january 1st at 9am in year 2027")]
    public void Quartz(string cron, string text) => Assert.That(Describing.Accept(cron, CronDialect.Quartz).Value, Is.EqualTo(text));

    /// <summary>
    /// No phrase says these, so the message says in plain words when they run
    /// </summary>
    [TestCase("Unix cron", "0 9 13 * 5", "It runs at 9am, every Friday and also on the 13th of every month.")]
    [TestCase("Unix cron", "0 0 31 1 1,5", "It runs at 12am, every Monday and Friday in January and also every year on January 31.")]
    [TestCase("Quartz", "0 0 9 13 * FRI", "It runs at 9am, every Friday and also on the 13th of every month.")]
    [TestCase("Quartz", "0 0 9 L * FRI#3", "It runs at 9am, on the 3rd Friday of every month and also on the last day of every month.")]
    [TestCase("Quartz", "0 0 9 15,L * ?", "It runs on the 15th and the last day of every month at 9am.")]
    [TestCase("Quartz", "0 0 9 1W,20 * ?", "It runs at 9am, on the 20th of every month and also on the first day from Monday to Friday of every month.")]
    [TestCase("Hangfire", "0 9 1-7,15-21 * 1", "It runs on the 1st and 3rd Monday of every month at 9am.")]
    [TestCase("Hangfire", "0 9 13 * 5", "It runs every Friday that falls on the 13th of every month at 9am.")]
    [TestCase("Hangfire", "0 9 L * 1", "It runs on the last day of every month at 9am, but only when that is a Monday.")]
    [TestCase("Hangfire", "0 9 1-10 * 5#2", "It runs on the 2nd Friday of every month at 9am, but only when that is the 1st to 10th.")]
    [TestCase("Hangfire", "30 0 9 * * *", "It runs every day at 9:00:30am.")]
    [TestCase("NCrontab", "*/45 * * * * *", "It runs at seconds 0 and 45 of every minute.")]
    [TestCase("NCrontab", "*/30 * * 15 * *", "It runs every 30 seconds, on the 15th of every month.")]
    [TestCase("NCrontab", "30 * * * * *", "It runs at second 30 of every minute.")]
    [TestCase("NCrontab", "30 */15 * * * *", "It runs at second 30 of minutes 0, 15, 30 and 45 of every hour.")]
    [TestCase("NCrontab", "15 5 * * * *", "It runs at minute 5 and second 15 of every hour.")]
    public void WithoutAPhrase_TheErrorSaysWhenItRuns(string scheduler, string cron, string sentence) => Assert.That(
        Describing.Refuse(cron, new[] { CronDialect.Unix, CronDialect.NCrontab, CronDialect.Hangfire, CronDialect.Quartz }.Single(dialect => dialect.Name == scheduler)),
        Is.EqualTo($"No HumanCron phrase says exactly this schedule. {sentence}"));

    [TestCase("0 0 30 2 *")]
    [TestCase("0 0 31 4,6,9,11 *")]
    public void DateThatNeverOccurs_SaysThatItNeverRuns(string cron) =>
        Assert.That(Describing.Refuse(cron, CronDialect.Unix), Is.EqualTo("This never runs, because none of its days occurs in its months."));

    [TestCase("0 9 31 * *", "There is no 31st in February, April, June, September and November. Those runs are skipped.")]
    [TestCase("0 0 */10 * *", "There is no 31st in February, April, June, September and November. Those runs are skipped.")]
    [TestCase("0 0 29-31 2 *", "There is no 29th in February, except in leap years. Those runs are skipped.")]
    [TestCase("0 9 29 2 *", "There is no 29th in February, except in leap years. Those runs are skipped.")]
    public void SkippedDates_AreAWarning(string cron, string message) => Assert.That(
        Describing.Accept(cron, CronDialect.Unix).Warnings, Is.EqualTo(new[] { new ParseWarning(ParseWarningKind.SkipsDates, message) }));

    [TestCase("0 9 * * *")]
    [TestCase("0 9 1-31 * *")]
    [TestCase("0 0 */2 * *")]
    public void WithoutSkippedDates_NoWarning(string cron) => Assert.That(Describing.Accept(cron, CronDialect.Unix).Warnings, Is.Empty);
}
