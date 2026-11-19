using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.RustTools.Projects;

namespace CodeBrix.RustTools.Licensing;

/// <summary>
/// Checks the license of every crate in a project's resolved dependency graph against a
/// <see cref="LicensePolicy"/>.
/// </summary>
public static class LicenseAuditor
{
    /// <summary>
    /// Runs <c>cargo metadata</c> for the project and audits the result.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="policy">The policy.</param>
    /// <param name="cancellationToken">Cancels the cargo run.</param>
    /// <exception cref="ToolchainNotFoundException">cargo is not installed.</exception>
    /// <exception cref="CargoCommandException">cargo metadata failed.</exception>
    public static Task<LicenseAuditReport> AuditAsync(CargoProject project, LicensePolicy policy, CancellationToken cancellationToken = default)
        => AuditAsync(project, policy, null, cancellationToken);

    /// <summary>
    /// Runs <c>cargo metadata</c> with the given options (for example
    /// <see cref="CargoMetadataOptions.Offline"/>) and audits the result.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="policy">The policy.</param>
    /// <param name="metadataOptions">Options for <c>cargo metadata</c>, or <c>null</c>.</param>
    /// <param name="cancellationToken">Cancels the cargo run.</param>
    /// <exception cref="ArgumentException"><paramref name="metadataOptions"/> sets
    /// <see cref="CargoMetadataOptions.NoDependencies"/> (the audit needs the dependency graph).</exception>
    /// <exception cref="ToolchainNotFoundException">cargo is not installed.</exception>
    /// <exception cref="CargoCommandException">cargo metadata failed.</exception>
    public static async Task<LicenseAuditReport> AuditAsync(CargoProject project, LicensePolicy policy, CargoMetadataOptions metadataOptions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(policy);
        if (metadataOptions?.NoDependencies == true)
        {
            throw new ArgumentException("A license audit needs the dependency graph; NoDependencies must be false.", nameof(metadataOptions));
        }

        var metadata = await project.GetMetadataAsync(metadataOptions, cancellationToken).ConfigureAwait(false);
        return Audit(metadata, policy);
    }

    /// <summary>
    /// Runs <c>cargo metadata</c> with the given options and audits the packages in
    /// <paramref name="scope"/>. For <see cref="LicenseAuditScope.BuildClosure"/> and
    /// <see cref="LicenseAuditScope.LinkedClosure"/> the packages in scope come from a second
    /// run, <c>cargo tree</c> (<see cref="CargoProject.GetTreePackagesAsync"/>), which applies
    /// cargo's real feature resolution and is therefore exact; set
    /// <see cref="CargoMetadataOptions.FilterPlatform"/> to the build's target triple so that
    /// other platforms' dependencies are not counted.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="policy">The policy.</param>
    /// <param name="metadataOptions">Options for <c>cargo metadata</c>, or <c>null</c>.</param>
    /// <param name="scope">Which packages to audit.</param>
    /// <param name="cancellationToken">Cancels the cargo run.</param>
    /// <exception cref="ArgumentException"><paramref name="metadataOptions"/> sets
    /// <see cref="CargoMetadataOptions.NoDependencies"/> (the audit needs the dependency graph).</exception>
    /// <exception cref="ToolchainNotFoundException">cargo is not installed.</exception>
    /// <exception cref="CargoCommandException">cargo metadata failed.</exception>
    public static async Task<LicenseAuditReport> AuditAsync(CargoProject project, LicensePolicy policy, CargoMetadataOptions metadataOptions, LicenseAuditScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(policy);
        if (metadataOptions?.NoDependencies == true)
        {
            throw new ArgumentException("A license audit needs the dependency graph; NoDependencies must be false.", nameof(metadataOptions));
        }

        var metadata = await project.GetMetadataAsync(metadataOptions, cancellationToken).ConfigureAwait(false);
        if (scope == LicenseAuditScope.AllPackages)
        {
            return Audit(metadata, policy, scope);
        }

        var tree = await project.GetTreePackagesAsync(metadataOptions, scope == LicenseAuditScope.LinkedClosure, cancellationToken).ConfigureAwait(false);
        var inScope = new HashSet<string>(tree.Select(p => p.Name + "\n" + p.Version), StringComparer.Ordinal);
        return AuditPackages(metadata, metadata.Packages.Where(p => inScope.Contains(p.Name + "\n" + p.Version)), policy, scope);
    }

    /// <summary>
    /// Audits every package in already-collected metadata. Nothing is run.
    /// </summary>
    /// <param name="metadata">The cargo metadata.</param>
    /// <param name="policy">The policy.</param>
    public static LicenseAuditReport Audit(CargoMetadata metadata, LicensePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(policy);
        return Audit(metadata, policy, LicenseAuditScope.AllPackages);
    }

    /// <summary>
    /// Audits the packages of already-collected metadata that are in <paramref name="scope"/>.
    /// Nothing is run. The report holds findings for the packages in scope only. The closures
    /// are computed from the metadata's resolve graph, which never leaves out a package the
    /// build uses but can list optional crates the build does not compile (cargo metadata
    /// unifies features across build-time and run-time uses); the asynchronous overload that
    /// takes a scope asks <c>cargo tree</c> instead and is exact.
    /// </summary>
    /// <param name="metadata">The cargo metadata.</param>
    /// <param name="policy">The policy.</param>
    /// <param name="scope">Which packages to audit.</param>
    /// <param name="rootPackageIds">The package ids the build and linked closures start from;
    /// <c>null</c> uses <see cref="CargoMetadata.GetDefaultRootPackageIds"/>. Ignored for
    /// <see cref="LicenseAuditScope.AllPackages"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="scope"/> is a closure and the
    /// metadata has no resolve graph (it was collected with <c>--no-deps</c>).</exception>
    public static LicenseAuditReport Audit(CargoMetadata metadata, LicensePolicy policy, LicenseAuditScope scope, IEnumerable<string> rootPackageIds = null)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(policy);
        IEnumerable<CargoMetadataPackage> packages = metadata.Packages;
        if (scope != LicenseAuditScope.AllPackages)
        {
            if (!metadata.HasResolve)
            {
                throw new ArgumentException($"A {scope} audit needs the resolve graph; the metadata has none.", nameof(metadata));
            }

            var roots = rootPackageIds ?? metadata.GetDefaultRootPackageIds();
            var closure = scope == LicenseAuditScope.LinkedClosure ? metadata.GetLinkedClosure(roots) : metadata.GetBuildClosure(roots);
            var inScope = new HashSet<string>(closure, StringComparer.Ordinal);
            packages = metadata.Packages.Where(p => inScope.Contains(p.Id));
        }

        return AuditPackages(metadata, packages, policy, scope);
    }

    /// <summary>
    /// Evaluates one package against the policy.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="isWorkspaceMember">True when the package is a workspace member.</param>
    /// <param name="policy">The policy.</param>
    public static CrateLicenseFinding Evaluate(CargoMetadataPackage package, bool isWorkspaceMember, LicensePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(policy);

        var declared = string.IsNullOrWhiteSpace(package.License) ? null : package.License.Trim();
        SpdxLicenseExpression parsed = null;
        string parseError = null;
        if (declared != null)
        {
            SpdxLicenseExpression.TryParse(declared, out parsed, out parseError);
        }

        CrateLicenseStatus status;
        string reason;
        if (policy.CrateOverrides.TryGetValue(package.Name, out var overrideReason))
        {
            status = CrateLicenseStatus.Exempt;
            reason = "crate override: " + overrideReason;
        }
        else if (isWorkspaceMember && policy.ExemptWorkspaceMembers)
        {
            status = CrateLicenseStatus.Exempt;
            reason = "workspace member (exempt by policy)";
        }
        else if (declared == null && package.LicenseFile == null)
        {
            status = CrateLicenseStatus.Unresolved;
            reason = "declares neither a license expression nor a license-file";
        }
        else if (declared == null)
        {
            status = CrateLicenseStatus.Unresolved;
            reason = $"declares only a license-file ({package.LicenseFile}); its license cannot be identified automatically";
        }
        else if (parsed == null)
        {
            status = CrateLicenseStatus.Unresolved;
            reason = "the license expression could not be parsed: " + parseError;
        }
        else
        {
            var evaluation = parsed.Evaluate(policy);
            status = evaluation.Outcome switch
            {
                LicenseEvaluationOutcome.Approved => CrateLicenseStatus.Approved,
                LicenseEvaluationOutcome.Rejected => CrateLicenseStatus.Rejected,
                _ => CrateLicenseStatus.Unresolved,
            };
            reason = evaluation.Outcome == LicenseEvaluationOutcome.Unresolved && evaluation.UnknownIdentifiers.Count > 0
                ? $"unknown license identifier(s): {string.Join(", ", evaluation.UnknownIdentifiers)} ({evaluation.Reason})"
                : evaluation.Reason;
        }

        var elected = status == CrateLicenseStatus.Approved ? parsed.Elect(policy) : null;
        var scanned = false;
        IReadOnlyList<BundledLicenseFinding> bundled = Array.Empty<BundledLicenseFinding>();
        string bundledOverride = null;
        var directory = package.ManifestDirectory;
        if (policy.BundledLicenseHandling != BundledLicenseHandling.Ignore
            && status != CrateLicenseStatus.Exempt
            && !string.IsNullOrEmpty(directory)
            && Directory.Exists(directory))
        {
            scanned = true;
            bundled = JudgeBundledFiles(BundledLicenseScanner.Scan(directory), parsed, policy);
            var disallowed = bundled.Where(b => b.IsDisallowed).ToList();
            if (disallowed.Count > 0)
            {
                if (policy.BundledLicenseOverrides.TryGetValue(package.Name, out bundledOverride))
                {
                    reason += "; bundled license files accepted by an override: " + bundledOverride;
                }
                else
                {
                    var detail = "ships files under a license that the license expression does not declare and the policy does not allow: "
                        + string.Join("; ", disallowed.Select(b => $"{b.File.RelativePath} ({string.Join(", ", b.DisallowedLicenses.Select(OpenSourceLicenseInfo.ToSpdxId))})"));
                    if (policy.BundledLicenseHandling == BundledLicenseHandling.Enforce && status == CrateLicenseStatus.Approved)
                    {
                        status = CrateLicenseStatus.Rejected;
                        reason = detail;
                    }
                    else
                    {
                        reason += "; " + detail;
                    }
                }
            }
        }

        var blocking = status == CrateLicenseStatus.Rejected
            || (status == CrateLicenseStatus.Unresolved && policy.UnresolvedLicenseHandling == UnresolvedLicenseHandling.Reject);

        return new CrateLicenseFinding
        {
            CrateName = package.Name,
            Version = package.Version,
            DeclaredExpression = declared,
            ParsedExpression = parsed,
            ElectedExpression = status == CrateLicenseStatus.Approved ? elected : null,
            CrateDirectory = directory,
            BundledLicensesScanned = scanned,
            BundledLicenses = bundled,
            BundledLicenseOverrideReason = bundledOverride,
            LicenseFile = package.LicenseFilePath,
            Status = status,
            Reason = reason,
            IsWorkspaceMember = isWorkspaceMember,
            Source = package.Source,
            ManifestPath = package.ManifestPath,
            PackageId = package.Id,
            IsBlocking = blocking,
        };
    }

    private static LicenseAuditReport AuditPackages(CargoMetadata metadata, IEnumerable<CargoMetadataPackage> packages, LicensePolicy policy, LicenseAuditScope scope)
    {
        var findings = packages
            .Select(p => Evaluate(p, metadata.IsWorkspaceMember(p.Id), policy))
            .OrderBy(f => f.CrateName, StringComparer.Ordinal)
            .ThenBy(f => f.Version, StringComparer.Ordinal)
            .ToList();
        return new LicenseAuditReport { Findings = findings, Policy = policy, WorkspaceRoot = metadata.WorkspaceRoot, Scope = scope };
    }

    private static IReadOnlyList<BundledLicenseFinding> JudgeBundledFiles(IReadOnlyList<BundledLicenseFile> files, SpdxLicenseExpression declared, LicensePolicy policy)
    {
        var declaredFamilies = new HashSet<string>(
            declared == null ? Enumerable.Empty<string>() : declared.Licenses.Select(BundledLicenseScanner.GetFamily),
            StringComparer.Ordinal);
        return files.Select(file =>
        {
            var undeclared = file.Licenses.Where(l => !declaredFamilies.Contains(BundledLicenseScanner.GetFamily(l))).ToList();
            var elected = file.ElectChoice(policy);
            return new BundledLicenseFinding
            {
                File = file,
                UndeclaredLicenses = undeclared,
                ElectedExpression = elected,
                DisallowedLicenses = elected != null
                    ? Array.Empty<OpenSourceLicense>()
                    : undeclared.Where(l => !policy.IsAllowed(l)).ToList(),
            };
        }).ToList();
    }
}
