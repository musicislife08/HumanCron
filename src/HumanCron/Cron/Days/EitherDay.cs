using System;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Cron.Days;

/// <summary>
/// The days of any of several rules, such as every Friday and also the 13th. Only read from cron text. No phrase has words for it.
/// </summary>
/// <param name="Rules">At least two rules. One of weekdays comes first.</param>
internal sealed record EitherDay(IReadOnlyList<DayRule> Rules) : DayRule
{
    public override IReadOnlyList<int> DaysIn(int year, int month) => Rules.SelectMany(rule => rule.DaysIn(year, month)).Distinct().Order().ToList();

    // Records compare lists by reference, so the rules are compared here.
    public bool Equals(EitherDay? other) => other is not null && Rules.SequenceEqual(other.Rules);

    public override int GetHashCode() => Rules.Aggregate(0, HashCode.Combine);
}
