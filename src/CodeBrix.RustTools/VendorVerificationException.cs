using System;
using CodeBrix.RustTools.Vendoring;

namespace CodeBrix.RustTools;

/// <summary>
/// Thrown by <see cref="VendorVerificationReport.ThrowIfFailed"/> when a vendor folder does not
/// match its lock file or its own recorded checksums.
/// </summary>
public class VendorVerificationException : RustToolsException
{
    /// <summary>
    /// Creates an exception whose <see cref="Summary"/> is the supplied message.
    /// </summary>
    /// <param name="message">A description of the failure; also used as the summary.</param>
    public VendorVerificationException(string message)
        : base(message)
    {
        Summary = message;
    }

    /// <summary>
    /// Creates an exception that wraps the lower-level exception which caused it.
    /// </summary>
    /// <param name="message">A description of the failure; also used as the summary.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public VendorVerificationException(string message, Exception innerException)
        : base(message, innerException)
    {
        Summary = message;
    }

    /// <summary>
    /// Creates an exception that carries the failed report; <see cref="Summary"/> is the
    /// report's <see cref="VendorVerificationReport.ToSummaryText"/>.
    /// </summary>
    /// <param name="message">A one-line description of the failure.</param>
    /// <param name="report">The verification report that failed.</param>
    public VendorVerificationException(string message, VendorVerificationReport report)
        : base(message)
    {
        Report = report;
        Summary = report?.ToSummaryText() ?? message;
    }

    /// <summary>
    /// A human-readable, multi-line summary of the issues; never null.
    /// </summary>
    public string Summary { get; }

    /// <summary>
    /// The verification report that failed, or <c>null</c> when the exception was not created
    /// from one.
    /// </summary>
    public VendorVerificationReport Report { get; }
}
