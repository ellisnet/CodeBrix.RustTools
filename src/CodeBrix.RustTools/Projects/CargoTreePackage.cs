namespace CodeBrix.RustTools.Projects;

/// <summary>
/// One package named by <c>cargo tree</c> (<see cref="CargoProject.GetTreePackagesAsync"/>).
/// </summary>
public sealed class CargoTreePackage
{
    /// <summary>The package name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The package version.</summary>
    public string Version { get; init; } = string.Empty;

    /// <inheritdoc />
    public override string ToString() => $"{Name} v{Version}";
}
