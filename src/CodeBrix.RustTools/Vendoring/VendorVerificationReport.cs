using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// The result of checking a vendor folder against a Cargo.lock and its own recorded checksums.
/// </summary>
public sealed class VendorVerificationReport
{
    /// <summary>The vendor folder that was checked.</summary>
    public string VendorDirectory { get; init; } = string.Empty;

    /// <summary>The Cargo.lock the folder was checked against, or <c>null</c>.</summary>
    public string LockFilePath { get; init; }

    /// <summary>The problems found, sorted by crate name, version, kind and path.</summary>
    public IReadOnlyList<VendorIssue> Issues { get; init; } = Array.Empty<VendorIssue>();

    /// <summary>The number of crate folders that were checked.</summary>
    public int CratesChecked { get; init; }

    /// <summary>The number of files whose content was hashed.</summary>
    public int FilesChecked { get; init; }

    /// <summary>True when there are no issues: the folder holds exactly the crates of the lock
    /// file, unchanged since they were vendored.</summary>
    public bool Passed => Issues.Count == 0;

    /// <summary>
    /// Returns the issues of one kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    public IReadOnlyList<VendorIssue> OfKind(VendorIssueKind kind) => Issues.Where(i => i.Kind == kind).ToList();

    /// <summary>
    /// Builds a multi-line, human-readable summary: the verdict and counts, then one line per
    /// issue.
    /// </summary>
    public string ToSummaryText()
    {
        var builder = new StringBuilder();
        builder.Append("Vendor verification ").Append(Passed ? "PASSED" : "FAILED").Append(": ")
            .Append(CratesChecked).Append(" crates, ").Append(FilesChecked).Append(" files checked, ")
            .Append(Issues.Count).Append(" issue(s).");
        foreach (var issue in Issues)
        {
            builder.Append('\n').Append("  ").Append(issue.Kind).Append(": ").Append(issue.Message);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Throws when the verification failed.
    /// </summary>
    /// <exception cref="VendorVerificationException"><see cref="Passed"/> is false; the
    /// exception carries this report and its summary.</exception>
    public void ThrowIfFailed()
    {
        if (!Passed)
        {
            throw new VendorVerificationException($"The vendor folder '{VendorDirectory}' failed verification: {Issues.Count} issue(s).", this);
        }
    }

    /// <inheritdoc />
    public override string ToString() => ToSummaryText();
}
