namespace CodeBrix.RustTools.Licensing;

/// <summary>
/// What a license audit does about license texts that are shipped inside a crate's folder but
/// that the crate's license expression does not declare (for example a <c>-sys</c> crate that
/// declares <c>MIT OR Apache-2.0</c> for its Rust wrapper and bundles a C library under another
/// license).
/// </summary>
public enum BundledLicenseHandling
{
    /// <summary>Crate folders are not scanned (the default); only the declared license
    /// expression decides.</summary>
    Ignore,

    /// <summary>Crate folders are scanned and the license files found are recorded on each
    /// finding; an undeclared license the policy does not allow is listed in
    /// <see cref="LicenseAuditReport.Warnings"/> but does not fail the audit.</summary>
    Report,

    /// <summary>Crate folders are scanned and a crate that ships an undeclared license the
    /// policy does not allow is rejected, unless the crate is listed in
    /// <see cref="LicensePolicy.BundledLicenseOverrides"/>.</summary>
    Enforce,
}
