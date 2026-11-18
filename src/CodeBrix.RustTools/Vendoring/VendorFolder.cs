using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CodeBrix.RustTools.Internal;

namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// A folder written by <c>cargo vendor</c>: one sub-folder per crate, each with a Cargo.toml and
/// a <c>.cargo-checksum.json</c>.
/// </summary>
public sealed class VendorFolder
{
    /// <summary>The name of the checksum file cargo writes into every vendored crate folder.</summary>
    public const string ChecksumFileName = ".cargo-checksum.json";

    private VendorFolder(string directory, IReadOnlyList<VendoredCrate> crates)
    {
        Directory = directory;
        Crates = crates;
    }

    /// <summary>The vendor folder's full path.</summary>
    public string Directory { get; }

    /// <summary>The crates in the folder, sorted by name then version (ordinal). Sub-folders
    /// without a Cargo.toml are not crates and are not listed.</summary>
    public IReadOnlyList<VendoredCrate> Crates { get; }

    /// <summary>
    /// Reads a vendor folder: every sub-folder that holds a Cargo.toml, with its name, version
    /// and recorded checksums. File contents are not hashed here (see
    /// <see cref="VendorVerifier"/>).
    /// </summary>
    /// <param name="directory">The vendor folder.</param>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is blank.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static VendorFolder Load(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var root = Path.GetFullPath(directory);
        if (!System.IO.Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"The vendor folder '{root}' does not exist.");
        }

        var crates = new List<VendoredCrate>();
        foreach (var crateDirectory in System.IO.Directory.EnumerateDirectories(root))
        {
            var manifestPath = Path.Combine(crateDirectory, "Cargo.toml");
            if (File.Exists(manifestPath))
            {
                crates.Add(ReadCrate(crateDirectory, manifestPath));
            }
        }

        crates.Sort((a, b) =>
        {
            var byName = string.CompareOrdinal(a.Name, b.Name);
            return byName != 0 ? byName : string.CompareOrdinal(a.Version, b.Version);
        });
        return new VendorFolder(root, crates);
    }

    /// <summary>
    /// Returns the vendored crates with the given name (one per version), or an empty list.
    /// </summary>
    /// <param name="name">The crate name.</param>
    public IReadOnlyList<VendoredCrate> Find(string name)
        => Crates.Where(c => string.Equals(c.Name, name, StringComparison.Ordinal)).ToList();

    /// <summary>
    /// Returns the vendored crate with the given name and version, or <c>null</c>.
    /// </summary>
    /// <param name="name">The crate name.</param>
    /// <param name="version">The crate version.</param>
    public VendoredCrate Find(string name, string version)
        => Crates.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal) && string.Equals(c.Version, version, StringComparison.Ordinal));

    /// <inheritdoc />
    public override string ToString() => $"{Directory} ({Crates.Count} crates)";

    private static VendoredCrate ReadCrate(string crateDirectory, string manifestPath)
    {
        string name = string.Empty;
        string version = string.Empty;
        string error = null;
        try
        {
            var table = TomlHelpers.Parse(File.ReadAllText(manifestPath), manifestPath);
            name = TomlHelpers.GetString(table, "package", "name") ?? string.Empty;
            version = TomlHelpers.GetString(table, "package", "version") ?? string.Empty;
            if (name.Length == 0)
            {
                error = "Cargo.toml has no [package] name";
            }
        }
        catch (Exception exception) when (exception is RustToolsException or IOException or UnauthorizedAccessException)
        {
            error = "Cargo.toml could not be read: " + exception.Message;
        }

        string packageChecksum = null;
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        var hasChecksumFile = false;
        var checksumPath = Path.Combine(crateDirectory, ChecksumFileName);
        if (File.Exists(checksumPath))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(checksumPath));
                var rootElement = document.RootElement;
                if (rootElement.ValueKind == JsonValueKind.Object)
                {
                    if (rootElement.TryGetProperty("package", out var package) && package.ValueKind == JsonValueKind.String)
                    {
                        packageChecksum = package.GetString().ToLowerInvariant();
                    }

                    if (rootElement.TryGetProperty("files", out var fileMap) && fileMap.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var property in fileMap.EnumerateObject())
                        {
                            if (property.Value.ValueKind == JsonValueKind.String)
                            {
                                files[property.Name.Replace('\\', '/')] = property.Value.GetString().ToLowerInvariant();
                            }
                        }
                    }

                    hasChecksumFile = true;
                }
                else
                {
                    error ??= ChecksumFileName + " is not a JSON object";
                }
            }
            catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
            {
                error ??= ChecksumFileName + " could not be read: " + exception.Message;
            }
        }

        return new VendoredCrate
        {
            Name = name,
            Version = version,
            Directory = crateDirectory,
            DirectoryName = Path.GetFileName(crateDirectory),
            HasChecksumFile = hasChecksumFile,
            PackageChecksum = packageChecksum,
            FileChecksums = files,
            ReadError = error,
        };
    }
}
