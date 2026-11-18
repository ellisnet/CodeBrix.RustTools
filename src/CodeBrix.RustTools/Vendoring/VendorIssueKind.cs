namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// What <see cref="VendorVerifier"/> found wrong with a vendor folder.
/// </summary>
public enum VendorIssueKind
{
    /// <summary>A registry or git package of Cargo.lock has no crate folder in the vendor
    /// folder.</summary>
    MissingCrate,

    /// <summary>A crate folder in the vendor folder is not in Cargo.lock (a left-over from an
    /// earlier lock file).</summary>
    UnexpectedCrate,

    /// <summary>The archive checksum recorded in the crate's <c>.cargo-checksum.json</c> differs
    /// from the checksum in Cargo.lock: the folder holds a different release of the crate.</summary>
    PackageChecksumMismatch,

    /// <summary>The crate folder has no readable <c>.cargo-checksum.json</c>, or its Cargo.toml
    /// could not be read.</summary>
    UnreadableCrate,

    /// <summary>A file's content differs from the checksum recorded for it: the file was edited
    /// after vendoring.</summary>
    ModifiedFile,

    /// <summary>A file recorded in <c>.cargo-checksum.json</c> is not in the crate folder.</summary>
    MissingFile,

    /// <summary>A file in the crate folder is not recorded in <c>.cargo-checksum.json</c>: it
    /// was added after vendoring.</summary>
    ExtraFile,
}
