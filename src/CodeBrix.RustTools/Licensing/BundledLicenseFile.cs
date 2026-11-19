using System;
using System.Collections.Generic;
using System.Linq;

namespace CodeBrix.RustTools.Licensing;

/// <summary>
/// A license, copying or notice file found inside a crate's folder by
/// <see cref="BundledLicenseScanner"/>, with the licenses its text was recognised as.
/// </summary>
public sealed class BundledLicenseFile
{
    /// <summary>The file's path relative to the scanned folder, with forward slashes.</summary>
    public string RelativePath { get; init; } = string.Empty;

    /// <summary>The file's full path.</summary>
    public string FullPath { get; init; } = string.Empty;

    /// <summary>The file's size in bytes.</summary>
    public long Length { get; init; }

    /// <summary>The licenses whose text was recognised in the file (a file can hold several);
    /// empty when the text was not recognised, or the file was too large to read.</summary>
    public IReadOnlyList<OpenSourceLicense> Licenses { get; init; } = Array.Empty<OpenSourceLicense>();

    /// <summary>The choice the file's own text offers between its licenses (see
    /// <see cref="BundledLicenseScanner.IdentifyChoice"/>), or <c>null</c> when the text states
    /// none. Without it, every license in <see cref="Licenses"/> applies.</summary>
    public SpdxLicenseExpression ChoiceExpression { get; init; }

    /// <summary>True when at least one license was recognised in the file.</summary>
    public bool IsIdentified => Licenses.Count > 0;

    /// <summary>True when the file was larger than
    /// <see cref="BundledLicenseScanOptions.MaxFileBytes"/> and so was not read.</summary>
    public bool WasTooLarge { get; init; }

    /// <summary>
    /// Returns the part of <see cref="ChoiceExpression"/> that is relied on under a policy.
    /// The choice only counts when it accounts for every license recognised in the file; a
    /// file that also carries a license outside the choice is judged license by license.
    /// </summary>
    /// <param name="policy">The policy.</param>
    /// <returns>The elected expression; <c>null</c> when the file states no choice, carries a
    /// license outside it, or the policy allows none of the alternatives.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="policy"/> is null.</exception>
    public SpdxLicenseExpression ElectChoice(LicensePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (ChoiceExpression == null)
        {
            return null;
        }

        var families = new HashSet<string>(ChoiceExpression.Licenses.Select(BundledLicenseScanner.GetFamily), StringComparer.Ordinal);
        return Licenses.All(l => families.Contains(BundledLicenseScanner.GetFamily(l))) ? ChoiceExpression.Elect(policy) : null;
    }

    /// <inheritdoc />
    public override string ToString()
        => ChoiceExpression != null
            ? $"{RelativePath} (a choice: {ChoiceExpression})"
            : IsIdentified
            ? $"{RelativePath} ({string.Join(", ", Licenses.Select(OpenSourceLicenseInfo.ToSpdxId))})"
            : $"{RelativePath} (not recognised)";
}
