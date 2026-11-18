using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.RustTools.Internal;
using CodeBrix.RustTools.Projects;
using CodeBrix.RustTools.Toolchain;

namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// Runs <c>cargo vendor</c>: copies the source of every crate in a project's Cargo.lock into a
/// folder, so that the project can be built from that folder alone.
/// </summary>
public static class CargoVendor
{
    /// <summary>The default time limit of a <c>cargo vendor</c> run.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Runs <c>cargo vendor</c> for the project. cargo downloads the crates the local cache
    /// does not hold (unless <see cref="CargoVendorOptions.Offline"/> or
    /// <see cref="CargoVendorOptions.Frozen"/> is set), writes one folder per crate with a
    /// <c>.cargo-checksum.json</c>, and prints the configuration that points a build at the
    /// folder; cargo does not write that configuration itself. A failed run is a result with
    /// <see cref="CargoVendorResult.Success"/> false, not an exception.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="options">The options; <c>null</c> uses the defaults.</param>
    /// <param name="cancellationToken">Kills the cargo process tree when cancelled.</param>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> is null.</exception>
    /// <exception cref="ToolchainNotFoundException">cargo is not installed.</exception>
    public static async Task<CargoVendorResult> RunAsync(CargoProject project, CargoVendorOptions options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        options ??= new CargoVendorOptions();
        var locator = new ExecutableLocator(project.Options);
        var cargo = locator.Locate(RustTool.Cargo);
        if (cargo == null)
        {
            var guidance = new[] { InstallGuidanceProvider.GetGuidance(InstallGuidanceTopic.InstallRust, HostOperatingSystem.Detect()) };
            throw new ToolchainNotFoundException(
                $"cargo was not found (searched {locator.DescribeSearch()}). Install Rust to vendor the project's dependencies.",
                null,
                guidance);
        }

        var vendorDirectory = ResolvePath(project.Directory, string.IsNullOrWhiteSpace(options.VendorDirectory) ? "vendor" : options.VendorDirectory);
        var request = new ProcessRunRequest(cargo)
        {
            WorkingDirectory = project.Directory,
            Timeout = options.Timeout ?? DefaultTimeout,
        };
        foreach (var argument in BuildArguments(project.ManifestPath, project.Directory, vendorDirectory, options))
        {
            request.Arguments.Add(argument);
        }

        foreach (var pair in RustToolchainDetector.BuildProbeEnvironment(project.Options))
        {
            request.Environment[pair.Key] = pair.Value;
        }

        if (!request.Environment.ContainsKey("CARGO_TERM_COLOR"))
        {
            request.Environment["CARGO_TERM_COLOR"] = "never";
        }

        var result = await ProcessRunner.RunAsync(request, cancellationToken).ConfigureAwait(false);
        var success = result.Succeeded;
        return new CargoVendorResult
        {
            Success = success,
            ExitCode = result.ExitCode,
            VendorDirectory = vendorDirectory,
            SourceConfig = success ? result.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal).Trim() : string.Empty,
            StandardError = result.StandardError,
            ErrorMessage = success
                ? null
                : result.TimedOut
                    ? $"timed out after {request.Timeout}"
                    : result.StandardError.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("error", StringComparison.Ordinal)) ?? result.StandardError.Trim(),
            CommandLine = result.CommandLine,
            Duration = result.Duration,
            TimedOut = result.TimedOut,
        };
    }

    /// <summary>
    /// Builds the text for <c>.cargo/config.toml</c> that makes cargo take every crates.io crate
    /// from a vendor folder instead of the registry (the same replacement <c>cargo vendor</c>
    /// prints for a project whose crates all come from crates.io).
    /// </summary>
    /// <param name="vendorDirectory">The vendor folder as cargo should read it: relative to the
    /// folder that holds <c>.cargo</c>, or a full path. Backslashes are written as forward
    /// slashes.</param>
    /// <exception cref="ArgumentException"><paramref name="vendorDirectory"/> is blank.</exception>
    public static string BuildSourceConfig(string vendorDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vendorDirectory);
        var directory = vendorDirectory.Trim().Replace('\\', '/').Replace("\"", "\\\"", StringComparison.Ordinal);
        var builder = new StringBuilder();
        builder.Append("[source.crates-io]\n");
        builder.Append("replace-with = \"vendored-sources\"\n");
        builder.Append('\n');
        builder.Append("[source.vendored-sources]\n");
        builder.Append("directory = \"").Append(directory).Append("\"\n");
        return builder.ToString();
    }

    /// <summary>
    /// Builds the <c>cargo vendor</c> argument list (without the executable).
    /// </summary>
    internal static IReadOnlyList<string> BuildArguments(string manifestPath, string projectDirectory, string vendorDirectory, CargoVendorOptions options)
    {
        var arguments = new List<string> { "vendor", "--manifest-path", manifestPath };
        if (options.Locked)
        {
            arguments.Add("--locked");
        }

        if (options.Offline)
        {
            arguments.Add("--offline");
        }

        if (options.Frozen)
        {
            arguments.Add("--frozen");
        }

        if (options.VersionedDirectories)
        {
            arguments.Add("--versioned-dirs");
        }

        if (options.NoDelete)
        {
            arguments.Add("--no-delete");
        }

        if (options.RespectSourceConfig)
        {
            arguments.Add("--respect-source-config");
        }

        foreach (var manifest in options.AdditionalManifests.Where(m => !string.IsNullOrWhiteSpace(m)))
        {
            arguments.Add("--sync");
            arguments.Add(ResolvePath(projectDirectory, manifest));
        }

        arguments.AddRange(options.ExtraArguments);
        arguments.Add(vendorDirectory);
        return arguments;
    }

    private static string ResolvePath(string baseDirectory, string path)
        => Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(baseDirectory, path));
}
