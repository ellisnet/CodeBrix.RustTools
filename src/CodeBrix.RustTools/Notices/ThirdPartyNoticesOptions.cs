namespace CodeBrix.RustTools.Notices;

/// <summary>
/// Options for <see cref="ThirdPartyNoticesGenerator"/>.
/// </summary>
public sealed class ThirdPartyNoticesOptions
{
    /// <summary>Text printed at the very top, before the first section; may be <c>null</c>.</summary>
    public string Header { get; set; }

    /// <summary>Reproduce the text of each crate's license files in a final "License texts"
    /// part, each distinct text once. Default true. The files are read from each finding's
    /// crate folder, so the crates must be on this machine (a vendor folder or cargo's cache).</summary>
    public bool IncludeLicenseTexts { get; set; } = true;

    /// <summary>License files larger than this are named but their text is not reproduced.
    /// Default 256 KiB.</summary>
    public long MaxLicenseTextBytes { get; set; } = 256 * 1024;

    /// <summary>Print each crate's Cargo.lock checksum when the section has a lock file.
    /// Default true.</summary>
    public bool IncludeChecksums { get; set; } = true;

    /// <summary>Also list the audited workspace's own members. Default false.</summary>
    public bool IncludeWorkspaceMembers { get; set; }

    /// <summary>The width of the rule lines. Default 80.</summary>
    public int RuleWidth { get; set; } = 80;
}
