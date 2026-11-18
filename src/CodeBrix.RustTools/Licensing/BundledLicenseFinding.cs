using System;
using System.Collections.Generic;
using System.Linq;

namespace CodeBrix.RustTools.Licensing;

/// <summary>
/// One license file found inside a crate's folder during a license audit, judged against the
/// crate's declared license expression and the audit's policy.
/// </summary>
public sealed class BundledLicenseFinding
{
    /// <summary>The file and the licenses recognised in it.</summary>
    public BundledLicenseFile File { get; init; }

    /// <summary>The recognised licenses that the crate's license expression does not name
    /// (compared by license family, so <c>GPL-2.0-only</c> text is covered by a declared
    /// <c>GPL-2.0-or-later</c>).</summary>
    public IReadOnlyList<OpenSourceLicense> UndeclaredLicenses { get; init; } = Array.Empty<OpenSourceLicense>();

    /// <summary>The <see cref="UndeclaredLicenses"/> that the policy does not allow.</summary>
    public IReadOnlyList<OpenSourceLicense> DisallowedLicenses { get; init; } = Array.Empty<OpenSourceLicense>();

    /// <summary>True when the file carries an undeclared license the policy does not allow.</summary>
    public bool IsDisallowed => DisallowedLicenses.Count > 0;

    /// <inheritdoc />
    public override string ToString()
        => IsDisallowed
            ? $"{File?.RelativePath}: undeclared and not allowed: {string.Join(", ", DisallowedLicenses.Select(OpenSourceLicenseInfo.ToSpdxId))}"
            : File?.ToString() ?? string.Empty;
}
