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

    /// <summary>The alternative relied on when the file offers a choice between its licenses
    /// and the policy allows one of them (see <see cref="BundledLicenseFile.ElectChoice"/>);
    /// <c>null</c> otherwise. The alternatives that were not elected are not relied on and are
    /// not in <see cref="DisallowedLicenses"/>.</summary>
    public SpdxLicenseExpression ElectedExpression { get; init; }

    /// <summary>The <see cref="UndeclaredLicenses"/> that the policy does not allow. Empty
    /// when the file offers a choice and the policy allows one of the alternatives.</summary>
    public IReadOnlyList<OpenSourceLicense> DisallowedLicenses { get; init; } = Array.Empty<OpenSourceLicense>();

    /// <summary>True when the file carries an undeclared license the policy does not allow.</summary>
    public bool IsDisallowed => DisallowedLicenses.Count > 0;

    /// <inheritdoc />
    public override string ToString()
        => IsDisallowed
            ? $"{File?.RelativePath}: undeclared and not allowed: {string.Join(", ", DisallowedLicenses.Select(OpenSourceLicenseInfo.ToSpdxId))}"
            : ElectedExpression != null
            ? $"{File?.RelativePath}: a choice ({File?.ChoiceExpression}); used under {ElectedExpression}"
            : File?.ToString() ?? string.Empty;
}
