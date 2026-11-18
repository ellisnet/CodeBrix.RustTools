using CodeBrix.RustTools.Licensing;
using CodeBrix.RustTools.Projects;

namespace CodeBrix.RustTools.Notices;

/// <summary>
/// One group of crates in a third-party notices text: the crates of one license audit, under a
/// heading (for example "Compiled into the application" and "Build tools").
/// </summary>
public sealed class ThirdPartyNoticesSection
{
    /// <summary>The section heading.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Text printed under the heading, before the crates; may be <c>null</c>.</summary>
    public string Introduction { get; set; }

    /// <summary>The license audit whose findings are listed. Workspace members are left out
    /// unless <see cref="ThirdPartyNoticesOptions.IncludeWorkspaceMembers"/> is set.</summary>
    public LicenseAuditReport Report { get; set; }

    /// <summary>The project's Cargo.lock, used to print each crate's checksum; may be
    /// <c>null</c>.</summary>
    public CargoLockFile LockFile { get; set; }
}
