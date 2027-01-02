namespace HumanCron.Parsing;

/// <summary>
/// A clause found in a phrase
/// </summary>
/// <param name="Kind">What the clause says</param>
/// <param name="Parts">The parts of the schedule it fills in</param>
/// <param name="Text">The clause as the user wrote it, for messages</param>
internal sealed record Clause(ClauseKind Kind, ScheduleParts Parts, string Text);
