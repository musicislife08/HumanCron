using System;
using System.Collections.Generic;

namespace HumanCron.Models;

/// <summary>
/// Result of parsing natural language text
/// Uses discriminated union pattern for type-safe error handling
/// </summary>
public abstract record ParseResult<T>
{
    /// <summary>
    /// Successful parse result containing the parsed value
    /// </summary>
    public sealed record Success(T Value) : ParseResult<T>
    {
        /// <summary>
        /// Things the caller should know about this result. Empty when there is nothing to report.
        /// </summary>
        public IReadOnlyList<ParseWarning> Warnings { get; init; } = [];
    }

    /// <summary>
    /// Failed parse result containing an error message, the reason and, optionally, the
    /// original exception that caused the failure (for logging/tracing —
    /// the Message itself is always a clean, stable string safe to show
    /// directly to a user).
    /// </summary>
    public sealed record Error(string Message, ParseErrorReason Reason, Exception? Exception = null) : ParseResult<T>;

    // Prevent external inheritance - only Success and Error are valid
    private ParseResult() { }
}
