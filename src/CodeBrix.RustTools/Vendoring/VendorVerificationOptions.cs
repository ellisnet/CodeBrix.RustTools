namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// Options for <see cref="VendorVerifier"/>.
/// </summary>
public sealed class VendorVerificationOptions
{
    /// <summary>Hash every vendored file and compare it with its recorded checksum (finds
    /// <see cref="VendorIssueKind.ModifiedFile"/> and <see cref="VendorIssueKind.MissingFile"/>).
    /// Default true; false checks only that the right crates are present.</summary>
    public bool VerifyFileContents { get; set; } = true;

    /// <summary>Report files that are in a crate folder but not in its
    /// <c>.cargo-checksum.json</c> (<see cref="VendorIssueKind.ExtraFile"/>). Default true.</summary>
    public bool ReportExtraFiles { get; set; } = true;

    /// <summary>Report crate folders that Cargo.lock does not name
    /// (<see cref="VendorIssueKind.UnexpectedCrate"/>). Default true; set false for a vendor
    /// folder shared by several projects (<c>cargo vendor --sync</c>) when verifying against
    /// one project's lock file.</summary>
    public bool ReportUnexpectedCrates { get; set; } = true;
}
