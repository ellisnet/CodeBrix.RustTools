using System;
using System.Collections.Generic;

namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// Options for <see cref="CargoVendor.RunAsync"/> (<c>cargo vendor</c>).
/// </summary>
public sealed class CargoVendorOptions
{
    /// <summary>Where the crates are copied to: a full path, or a path relative to the
    /// project's folder. Default <c>vendor</c>.</summary>
    public string VendorDirectory { get; set; } = "vendor";

    /// <summary>Pass <c>--locked</c>: fail instead of changing Cargo.lock.</summary>
    public bool Locked { get; set; }

    /// <summary>Pass <c>--offline</c>: use only what the local cache already holds.</summary>
    public bool Offline { get; set; }

    /// <summary>Pass <c>--frozen</c>: both <c>--locked</c> and <c>--offline</c>.</summary>
    public bool Frozen { get; set; }

    /// <summary>Pass <c>--versioned-dirs</c>: name every crate folder <c>name-version</c>
    /// (by default only crates present in several versions get the version suffix).</summary>
    public bool VersionedDirectories { get; set; }

    /// <summary>Pass <c>--no-delete</c>: keep what is already in the vendor folder (by default
    /// cargo removes crates that are no longer needed).</summary>
    public bool NoDelete { get; set; }

    /// <summary>Pass <c>--respect-source-config</c>: honour an existing source replacement in
    /// cargo's configuration instead of going back to the original registry.</summary>
    public bool RespectSourceConfig { get; set; }

    /// <summary>Further Cargo.toml files whose dependencies are vendored into the same folder
    /// (<c>--sync</c>), as full paths or paths relative to the project's folder.</summary>
    public IList<string> AdditionalManifests { get; } = new List<string>();

    /// <summary>How long cargo may run; <c>null</c> uses 30 minutes.</summary>
    public TimeSpan? Timeout { get; set; }

    /// <summary>Extra arguments appended to the cargo command line.</summary>
    public IList<string> ExtraArguments { get; } = new List<string>();
}
