using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CodeBrix.RustTools.Licensing;
using CodeBrix.RustTools.Projects;

namespace CodeBrix.RustTools.Notices;

/// <summary>
/// Writes a third-party notices text from license audits: for every crate its version, declared
/// license, the license relied on, where it comes from and its checksum, followed by the text of
/// the crates' license files. The output is deterministic (crates sorted by name and version,
/// line feeds only), so it can be regenerated and compared with a committed copy.
/// </summary>
public static class ThirdPartyNoticesGenerator
{
    /// <summary>
    /// Generates the notices text for one audit.
    /// </summary>
    /// <param name="title">The section heading.</param>
    /// <param name="report">The license audit.</param>
    /// <param name="lockFile">The project's Cargo.lock for checksums, or <c>null</c>.</param>
    /// <param name="options">The options; <c>null</c> uses the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is null.</exception>
    public static string Generate(string title, LicenseAuditReport report, CargoLockFile lockFile = null, ThirdPartyNoticesOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Generate(new[] { new ThirdPartyNoticesSection { Title = title ?? string.Empty, Report = report, LockFile = lockFile } }, options);
    }

    /// <summary>
    /// Generates the notices text for several audits, one section each, sharing one "License
    /// texts" part.
    /// </summary>
    /// <param name="sections">The sections, in output order.</param>
    /// <param name="options">The options; <c>null</c> uses the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sections"/> is null.</exception>
    /// <exception cref="ArgumentException">A section is null or has no report.</exception>
    public static string Generate(IEnumerable<ThirdPartyNoticesSection> sections, ThirdPartyNoticesOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(sections);
        options ??= new ThirdPartyNoticesOptions();
        var sectionList = sections.ToList();
        if (sectionList.Any(s => s?.Report == null))
        {
            throw new ArgumentException("Every section needs a license audit report.", nameof(sections));
        }

        var width = Math.Max(20, options.RuleWidth);
        var texts = new List<LicenseText>();
        var textsByHash = new Dictionary<string, LicenseText>(StringComparer.Ordinal);
        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(options.Header))
        {
            AppendBlock(builder, options.Header);
            builder.Append('\n');
        }

        foreach (var section in sectionList)
        {
            builder.Append(new string('=', width)).Append('\n');
            builder.Append(section.Title ?? string.Empty).Append('\n');
            builder.Append(new string('=', width)).Append('\n');
            if (!string.IsNullOrWhiteSpace(section.Introduction))
            {
                AppendBlock(builder, section.Introduction);
            }

            builder.Append('\n');
            var checksums = BuildChecksumMap(section.LockFile);
            var findings = section.Report.Findings
                .Where(f => options.IncludeWorkspaceMembers || !f.IsWorkspaceMember)
                .OrderBy(f => f.CrateName, StringComparer.Ordinal)
                .ThenBy(f => f.Version, StringComparer.Ordinal);
            foreach (var finding in findings)
            {
                AppendCrate(builder, finding, checksums, section.Report.Policy, options, texts, textsByHash);
            }
        }

        if (options.IncludeLicenseTexts && texts.Count > 0)
        {
            builder.Append(new string('=', width)).Append('\n');
            builder.Append("License texts\n");
            builder.Append(new string('=', width)).Append('\n');
            builder.Append("Each distinct license file text is reproduced once; the crates above refer to it\nby its number.\n");
            foreach (var text in texts)
            {
                builder.Append('\n').Append(new string('-', width)).Append('\n');
                builder.Append('[').Append(text.Id).Append("] ").Append(text.FirstSource).Append('\n');
                builder.Append(new string('-', width)).Append('\n');
                builder.Append(text.Content).Append('\n');
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Chooses the license files of a crate whose text belongs in the notices: every file that
    /// was not recognised (copyright and notice files), and every recognised file that carries
    /// a license the policy allows and that is either relied on (part of the elected
    /// expression) or not named by the declared expression at all (bundled third-party code).
    /// The text of a declared alternative that was not elected (the other side of an
    /// <c>OR</c>) and of a license the policy does not allow is left out.
    /// </summary>
    /// <param name="finding">The crate's audit finding.</param>
    /// <param name="files">The license files found in the crate's folder.</param>
    /// <param name="policy">The audit's policy, or <c>null</c> to keep every file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="finding"/> or
    /// <paramref name="files"/> is null.</exception>
    public static IReadOnlyList<BundledLicenseFile> SelectLicenseFiles(CrateLicenseFinding finding, IEnumerable<BundledLicenseFile> files, LicensePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(files);
        var declared = Families(finding.ParsedExpression);
        var elected = Families(finding.ElectedExpression);
        return files.Where(file =>
        {
            if (!file.IsIdentified || policy == null)
            {
                return true;
            }

            return file.Licenses.Any(license =>
            {
                var family = BundledLicenseScanner.GetFamily(license);
                return policy.IsAllowed(license) && (elected.Contains(family) || !declared.Contains(family));
            });
        }).ToList();
    }

    private static void AppendCrate(
        StringBuilder builder,
        CrateLicenseFinding finding,
        Dictionary<string, string> checksums,
        LicensePolicy policy,
        ThirdPartyNoticesOptions options,
        List<LicenseText> texts,
        Dictionary<string, LicenseText> textsByHash)
    {
        builder.Append(finding.CrateName).Append(' ').Append(finding.Version).Append('\n');
        builder.Append("  Declared license: ").Append(finding.DeclaredExpression ?? "(none declared)").Append('\n');
        var elected = finding.ElectedExpression?.ToString();
        if (elected != null && !string.Equals(elected, finding.ParsedExpression?.ToString(), StringComparison.Ordinal))
        {
            builder.Append("  Used under:       ").Append(elected).Append('\n');
        }

        if (finding.Status == CrateLicenseStatus.Exempt)
        {
            builder.Append("  Note:             ").Append(finding.Reason).Append('\n');
        }

        if (finding.BundledLicenseOverrideReason != null)
        {
            builder.Append("  Bundled files:    ").Append(finding.BundledLicenseOverrideReason).Append('\n');
        }

        builder.Append("  Source:           ").Append(DescribeSource(finding)).Append('\n');
        if (options.IncludeChecksums && checksums.TryGetValue(finding.CrateName + "\n" + finding.Version, out var checksum))
        {
            builder.Append("  Checksum:         sha256:").Append(checksum).Append('\n');
        }

        if (options.IncludeLicenseTexts && !string.IsNullOrEmpty(finding.CrateDirectory) && Directory.Exists(finding.CrateDirectory))
        {
            var files = finding.BundledLicensesScanned
                ? finding.BundledLicenses.Select(b => b.File).ToList()
                : BundledLicenseScanner.Scan(finding.CrateDirectory);
            var references = new List<string>();
            foreach (var file in SelectLicenseFiles(finding, files, policy))
            {
                if (file.Length > options.MaxLicenseTextBytes)
                {
                    references.Add($"{file.RelativePath} (not reproduced: {file.Length} bytes)");
                    continue;
                }

                string content;
                try
                {
                    content = NormalizeText(File.ReadAllText(file.FullPath, Encoding.UTF8));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    references.Add($"{file.RelativePath} (not reproduced: {exception.Message})");
                    continue;
                }

                if (content.Length == 0)
                {
                    continue;
                }

                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
                if (!textsByHash.TryGetValue(hash, out var text))
                {
                    text = new LicenseText
                    {
                        Id = "T" + (texts.Count + 1).ToString("0000", System.Globalization.CultureInfo.InvariantCulture),
                        Content = content,
                        FirstSource = $"{finding.CrateName} {finding.Version}: {file.RelativePath}",
                    };
                    texts.Add(text);
                    textsByHash[hash] = text;
                }

                var electedChoice = policy == null ? null : file.ElectChoice(policy);
                references.Add(electedChoice == null
                    ? $"{file.RelativePath} [{text.Id}]"
                    : $"{file.RelativePath} [{text.Id}] (offers a choice: {file.ChoiceExpression}; used under {electedChoice})");
            }

            if (references.Count > 0)
            {
                builder.Append("  License files:    ").Append(references[0]).Append('\n');
                foreach (var reference in references.Skip(1))
                {
                    builder.Append("                    ").Append(reference).Append('\n');
                }
            }
        }

        builder.Append('\n');
    }

    private static string DescribeSource(CrateLicenseFinding finding)
    {
        var source = finding.Source;
        if (source == null)
        {
            return finding.IsWorkspaceMember ? "this workspace" : "local path";
        }

        if (string.Equals(source, CargoMetadata.CratesIoSource, StringComparison.Ordinal) || string.Equals(source, CargoMetadata.CratesIoSparseSource, StringComparison.Ordinal))
        {
            return $"https://crates.io/crates/{finding.CrateName}/{finding.Version}";
        }

        return source;
    }

    private static Dictionary<string, string> BuildChecksumMap(CargoLockFile lockFile)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (lockFile != null)
        {
            foreach (var package in lockFile.Packages.Where(p => p.Checksum != null))
            {
                map[package.Name + "\n" + package.Version] = package.Checksum;
            }
        }

        return map;
    }

    private static HashSet<string> Families(SpdxLicenseExpression expression)
        => new HashSet<string>(
            expression == null ? Enumerable.Empty<string>() : expression.Licenses.Select(BundledLicenseScanner.GetFamily),
            StringComparer.Ordinal);

    private static void AppendBlock(StringBuilder builder, string text)
        => builder.Append(NormalizeText(text)).Append('\n');

    private static string NormalizeText(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd()).ToList();
        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        while (lines.Count > 0 && lines[0].Length == 0)
        {
            lines.RemoveAt(0);
        }

        return string.Join("\n", lines);
    }

    private sealed class LicenseText
    {
        public string Id { get; init; }

        public string Content { get; init; }

        public string FirstSource { get; init; }
    }
}
