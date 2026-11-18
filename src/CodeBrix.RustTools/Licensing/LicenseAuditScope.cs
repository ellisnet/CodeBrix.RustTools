namespace CodeBrix.RustTools.Licensing;

/// <summary>
/// Which packages of the <c>cargo metadata</c> graph a license audit checks.
/// </summary>
public enum LicenseAuditScope
{
    /// <summary>Every package in the metadata (the default): whatever <c>cargo metadata</c>
    /// listed, for every platform unless the run was filtered to one.</summary>
    AllPackages,

    /// <summary>Only the packages a build compiles
    /// (<see cref="Projects.CargoMetadata.GetBuildClosure"/>): normal and build dependencies,
    /// procedural macros included.</summary>
    BuildClosure,

    /// <summary>Only the packages whose code is linked into what the build produces
    /// (<see cref="Projects.CargoMetadata.GetLinkedClosure"/>): normal dependencies, without
    /// build-script-only crates and procedural macros.</summary>
    LinkedClosure,
}
