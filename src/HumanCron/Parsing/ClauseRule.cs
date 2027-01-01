using HumanCron.Models;
using HumanCron.Models.Internal;
using System;
using System.Text.RegularExpressions;

namespace HumanCron.Parsing;

/// <summary>
/// How one kind of clause is recognized and read
/// </summary>
/// <param name="Kind">What the clause says</param>
/// <param name="Parts">The parts of the schedule it fills in</param>
/// <param name="Pattern">Matches the whole clause at the current position, in lowercase text</param>
/// <param name="Read">Adds the values of the clause to the schedule, or refuses them</param>
internal sealed record ClauseRule(
    ClauseKind Kind,
    ScheduleParts Parts,
    Regex Pattern,
    Func<Match, ScheduleSpec, ParseResult<ScheduleSpec>> Read);
