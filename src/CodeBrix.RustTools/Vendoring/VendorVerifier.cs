using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using CodeBrix.RustTools.Projects;

namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// Checks that a vendor folder is a faithful, untouched copy of what a Cargo.lock names: the
/// right crates at the right releases, and every file as cargo wrote it. cargo itself refuses to
/// build from a vendored crate whose files no longer match their recorded checksums; this check
/// reports the same thing, and more, without building. Nothing is run and nothing is changed.
/// </summary>
public static class VendorVerifier
{
    /// <summary>
    /// Verifies a vendor folder against a lock file.
    /// </summary>
    /// <param name="vendorDirectory">The vendor folder.</param>
    /// <param name="lockFilePath">The Cargo.lock to check against.</param>
    /// <param name="options">The options; <c>null</c> uses the defaults.</param>
    /// <exception cref="ArgumentException">A path is blank.</exception>
    /// <exception cref="DirectoryNotFoundException">The vendor folder does not exist.</exception>
    /// <exception cref="FileNotFoundException">The lock file does not exist.</exception>
    /// <exception cref="RustToolsException">The lock file is not valid TOML.</exception>
    public static VendorVerificationReport Verify(string vendorDirectory, string lockFilePath, VendorVerificationOptions options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lockFilePath);
        return Verify(VendorFolder.Load(vendorDirectory), CargoLockFile.Load(lockFilePath), options);
    }

    /// <summary>
    /// Verifies an already-read vendor folder against an already-read lock file. Packages of
    /// the lock file without a source (workspace members and path dependencies) are not
    /// expected in the vendor folder.
    /// </summary>
    /// <param name="vendor">The vendor folder.</param>
    /// <param name="lockFile">The lock file, or <c>null</c> to check only the folder's own
    /// recorded checksums.</param>
    /// <param name="options">The options; <c>null</c> uses the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="vendor"/> is null.</exception>
    public static VendorVerificationReport Verify(VendorFolder vendor, CargoLockFile lockFile, VendorVerificationOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(vendor);
        options ??= new VendorVerificationOptions();
        var issues = new List<VendorIssue>();
        var filesChecked = 0;

        if (lockFile != null)
        {
            var locked = lockFile.Packages.Where(p => !p.IsLocal).ToList();
            foreach (var package in locked)
            {
                var crate = vendor.Find(package.Name, package.Version);
                if (crate == null)
                {
                    issues.Add(Issue(VendorIssueKind.MissingCrate, package.Name, package.Version, null, $"{package.Name} v{package.Version} is in Cargo.lock but not in the vendor folder"));
                }
                else if (package.Checksum != null && crate.HasChecksumFile
                    && !string.Equals(package.Checksum, crate.PackageChecksum, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(Issue(VendorIssueKind.PackageChecksumMismatch, crate.Name, crate.Version, null,
                        $"{crate.Name} v{crate.Version}: Cargo.lock records checksum {package.Checksum} but the vendored crate records {crate.PackageChecksum ?? "none"}"));
                }
            }

            if (options.ReportUnexpectedCrates)
            {
                var lockedKeys = new HashSet<string>(locked.Select(p => p.Name + "\n" + p.Version), StringComparer.Ordinal);
                foreach (var crate in vendor.Crates.Where(c => c.Name.Length > 0 && !lockedKeys.Contains(c.Name + "\n" + c.Version)))
                {
                    issues.Add(Issue(VendorIssueKind.UnexpectedCrate, crate.Name, crate.Version, null, $"{crate.Name} v{crate.Version} ({crate.DirectoryName}) is in the vendor folder but not in Cargo.lock"));
                }
            }
        }

        foreach (var crate in vendor.Crates)
        {
            var name = crate.Name.Length > 0 ? crate.Name : crate.DirectoryName;
            if (crate.ReadError != null || !crate.HasChecksumFile)
            {
                issues.Add(Issue(VendorIssueKind.UnreadableCrate, name, crate.Version, null,
                    $"{name}: {crate.ReadError ?? "has no " + VendorFolder.ChecksumFileName}"));
                if (!crate.HasChecksumFile)
                {
                    continue;
                }
            }

            if (options.VerifyFileContents)
            {
                foreach (var pair in crate.FileChecksums.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    var path = Path.Combine(crate.Directory, pair.Key.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(path))
                    {
                        issues.Add(Issue(VendorIssueKind.MissingFile, name, crate.Version, pair.Key, $"{name} v{crate.Version}: {pair.Key} is recorded but missing"));
                        continue;
                    }

                    filesChecked++;
                    if (!string.Equals(HashFile(path), pair.Value, StringComparison.OrdinalIgnoreCase))
                    {
                        issues.Add(Issue(VendorIssueKind.ModifiedFile, name, crate.Version, pair.Key, $"{name} v{crate.Version}: {pair.Key} does not match its recorded checksum"));
                    }
                }
            }

            if (options.ReportExtraFiles)
            {
                foreach (var file in Directory.EnumerateFiles(crate.Directory, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(crate.Directory, file).Replace('\\', '/');
                    if (!string.Equals(relative, VendorFolder.ChecksumFileName, StringComparison.Ordinal) && !crate.FileChecksums.ContainsKey(relative))
                    {
                        issues.Add(Issue(VendorIssueKind.ExtraFile, name, crate.Version, relative, $"{name} v{crate.Version}: {relative} is not recorded in {VendorFolder.ChecksumFileName}"));
                    }
                }
            }
        }

        var sorted = issues
            .OrderBy(i => i.CrateName, StringComparer.Ordinal)
            .ThenBy(i => i.Version, StringComparer.Ordinal)
            .ThenBy(i => i.Kind)
            .ThenBy(i => i.RelativePath, StringComparer.Ordinal)
            .ToList();
        return new VendorVerificationReport
        {
            VendorDirectory = vendor.Directory,
            LockFilePath = lockFile?.FilePath,
            Issues = sorted,
            CratesChecked = vendor.Crates.Count,
            FilesChecked = filesChecked,
        };
    }

    private static VendorIssue Issue(VendorIssueKind kind, string crateName, string version, string relativePath, string message)
        => new VendorIssue { Kind = kind, CrateName = crateName ?? string.Empty, Version = version ?? string.Empty, RelativePath = relativePath, Message = message };

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
