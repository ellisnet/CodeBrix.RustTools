using System;
using System.Collections.Generic;

namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// One crate folder inside a vendor folder, with what its <c>.cargo-checksum.json</c> records.
/// </summary>
public sealed class VendoredCrate
{
    /// <summary>The crate name from the folder's Cargo.toml; empty when it could not be read.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The crate version from the folder's Cargo.toml; empty when it could not be read.</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>The crate folder's full path.</summary>
    public string Directory { get; init; } = string.Empty;

    /// <summary>The crate folder's name (<c>name</c> or <c>name-version</c>).</summary>
    public string DirectoryName { get; init; } = string.Empty;

    /// <summary>True when the folder has a readable <c>.cargo-checksum.json</c>.</summary>
    public bool HasChecksumFile { get; init; }

    /// <summary>The SHA-256 of the crate's registry archive as recorded in
    /// <c>.cargo-checksum.json</c> (lower-case hex); it equals the crate's checksum in
    /// Cargo.lock. <c>null</c> for crates that did not come from a registry.</summary>
    public string PackageChecksum { get; init; }

    /// <summary>The SHA-256 (lower-case hex) of every file cargo copied, keyed by the file's
    /// path relative to the crate folder with forward slashes.</summary>
    public IReadOnlyDictionary<string, string> FileChecksums { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Why the folder's Cargo.toml or <c>.cargo-checksum.json</c> could not be read,
    /// or <c>null</c>.</summary>
    public string ReadError { get; init; }

    /// <inheritdoc />
    public override string ToString() => Name.Length == 0 ? DirectoryName : $"{Name} v{Version}";
}
