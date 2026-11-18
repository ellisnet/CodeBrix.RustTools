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

    /// <summary>True when at least one license was recognised in the file.</summary>
    public bool IsIdentified => Licenses.Count > 0;

    /// <summary>True when the file was larger than
    /// <see cref="BundledLicenseScanOptions.MaxFileBytes"/> and so was not read.</summary>
    public bool WasTooLarge { get; init; }

    /// <inheritdoc />
    public override string ToString()
        => IsIdentified
            ? $"{RelativePath} ({string.Join(", ", Licenses.Select(OpenSourceLicenseInfo.ToSpdxId))})"
            : $"{RelativePath} (not recognised)";
}
