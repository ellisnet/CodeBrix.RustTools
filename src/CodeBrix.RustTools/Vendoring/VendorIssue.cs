namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// One problem found by <see cref="VendorVerifier"/>.
/// </summary>
public sealed class VendorIssue
{
    /// <summary>What is wrong.</summary>
    public VendorIssueKind Kind { get; init; }

    /// <summary>The crate name.</summary>
    public string CrateName { get; init; } = string.Empty;

    /// <summary>The crate version; empty when it is not known.</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>The file inside the crate folder (relative, forward slashes) for file issues;
    /// <c>null</c> for crate-level issues.</summary>
    public string RelativePath { get; init; }

    /// <summary>A one-line description.</summary>
    public string Message { get; init; } = string.Empty;

    /// <inheritdoc />
    public override string ToString() => Message;
}
