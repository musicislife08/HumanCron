using HumanCron.Models.Internal;
using System.Collections.Generic;
using System.Linq;

namespace HumanCron.Parsing;

/// <summary>
/// A phrase whose text was used completely, before the clauses are checked against each other
/// </summary>
/// <param name="Spec">The values of all clauses. Without an interval clause, Interval and Unit are not decided yet.</param>
/// <param name="Clauses">The clauses in the order they were written</param>
internal sealed record ClausePhrase(ScheduleSpec Spec, IReadOnlyList<Clause> Clauses)
{
    public bool Has(ClauseKind kind) => Clauses.Any(clause => clause.Kind == kind);

    public Clause? Find(ClauseKind kind) => Clauses.FirstOrDefault(clause => clause.Kind == kind);

    public Clause? Find(ScheduleParts part) => Clauses.FirstOrDefault(clause => clause.Parts.HasFlag(part));
}
