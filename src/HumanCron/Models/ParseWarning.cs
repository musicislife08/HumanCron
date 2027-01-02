namespace HumanCron.Models;

/// <summary>
/// Something the caller should know about a result that is still usable
/// </summary>
/// <param name="Kind">What the warning is about</param>
/// <param name="Message">A message that can be shown to a user</param>
public sealed record ParseWarning(ParseWarningKind Kind, string Message);
