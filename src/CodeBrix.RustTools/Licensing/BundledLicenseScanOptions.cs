namespace CodeBrix.RustTools.Licensing;

/// <summary>
/// Limits for <see cref="BundledLicenseScanner"/>.
/// </summary>
public sealed class BundledLicenseScanOptions
{
    /// <summary>How many folder levels below the scanned folder are searched; 0 searches the
    /// folder itself only. Default 12.</summary>
    public int MaxDepth { get; set; } = 12;

    /// <summary>Files larger than this are listed but not read (their licenses stay
    /// unrecognised). Default 2 MiB.</summary>
    public long MaxFileBytes { get; set; } = 2 * 1024 * 1024;
}
