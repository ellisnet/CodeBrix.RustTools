using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodeBrix.RustTools.Licensing;
using CodeBrix.RustTools.Projects;
using CodeBrix.RustTools.Tests.Helpers;
using CodeBrix.RustTools.Tests.Projects;
using SilverAssertions;
using Xunit;

namespace CodeBrix.RustTools.Tests.Licensing;

public class LicenseAuditorTests
{
    [Fact]
    public void Audit_approves_rejects_and_exempts_synthetic_packages()
    {
        //Arrange
        var app = TestMetadata.Local("app", "0.1.0");
        var metadata = TestMetadata.Graph(
            new[] { app },
            new[]
            {
                TestMetadata.Registry("itoa", "1.0.18", "MIT OR Apache-2.0"),
                TestMetadata.Registry("gpl-thing", "2.0.0", "GPL-3.0-only"),
                TestMetadata.Registry("unicode-ident", "1.0.26", "(MIT OR Apache-2.0) AND Unicode-3.0"),
            });

        //Act
        var report = LicenseAuditor.Audit(metadata, LicensePolicy.Permissive());

        //Assert
        report.Findings.Select(f => f.CrateName).Should().ContainInOrder("app", "gpl-thing", "itoa", "unicode-ident");
        report.GetFinding("app").Status.Should().Be(CrateLicenseStatus.Exempt);
        report.GetFinding("app").IsWorkspaceMember.Should().BeTrue();
        report.GetFinding("itoa").Status.Should().Be(CrateLicenseStatus.Approved);
        report.GetFinding("itoa").ParsedExpression.Kind.Should().Be(SpdxExpressionKind.Or);
        report.GetFinding("unicode-ident").Status.Should().Be(CrateLicenseStatus.Approved);
        report.GetFinding("gpl-thing").Status.Should().Be(CrateLicenseStatus.Rejected);
        report.GetFinding("gpl-thing").Source.Should().Be(TestMetadata.CratesIo);
        report.Passed.Should().BeFalse();
        report.RejectedCount.Should().Be(1);
        report.ApprovedCount.Should().Be(2);
        report.ExemptCount.Should().Be(1);
    }

    [Fact]
    public void Audit_gives_each_unresolved_kind_a_distinct_reason()
    {
        //Arrange
        var metadata = TestMetadata.Graph(
            new[] { TestMetadata.Local("app", "0.1.0", "MIT") },
            new[]
            {
                TestMetadata.Local("none", "0.1.0"),
                TestMetadata.Local("file-only", "0.1.0", licenseFile: "LICENSE.txt"),
                TestMetadata.Local("unknown", "0.1.0", "Proprietary-Acme-1.0"),
                TestMetadata.Local("garbage", "0.1.0", "see the LICENSE file"),
            });

        //Act
        var report = LicenseAuditor.Audit(metadata, LicensePolicy.Permissive());

        //Assert
        report.UnresolvedCount.Should().Be(4);
        report.GetFinding("none").Reason.Should().Contain("neither");
        report.GetFinding("file-only").Reason.Should().Contain("license-file");
        report.GetFinding("file-only").LicenseFile.Should().EndWith("LICENSE.txt");
        report.GetFinding("unknown").Reason.Should().Contain("unknown license identifier");
        report.GetFinding("garbage").Reason.Should().Contain("could not be parsed");
        report.GetFinding("garbage").ParsedExpression.Should().BeNull();
        report.Unresolved.Select(f => f.Reason).Distinct().Count().Should().Be(4);
        report.Passed.Should().BeFalse();
    }

    [Theory]
    [InlineData(UnresolvedLicenseHandling.Reject, false, 0)]
    [InlineData(UnresolvedLicenseHandling.Warn, true, 1)]
    [InlineData(UnresolvedLicenseHandling.Allow, true, 0)]
    public void Audit_applies_the_unresolved_handling(UnresolvedLicenseHandling handling, bool passed, int warnings)
    {
        //Arrange
        var metadata = TestMetadata.Graph(
            new[] { TestMetadata.Local("app", "0.1.0") },
            new[] { TestMetadata.Local("none", "0.1.0") });
        var policy = LicensePolicy.Permissive();
        policy.UnresolvedLicenseHandling = handling;

        //Act
        var report = LicenseAuditor.Audit(metadata, policy);

        //Assert
        report.Passed.Should().Be(passed);
        report.Warnings.Should().HaveCount(warnings);
        report.GetFinding("none").Status.Should().Be(CrateLicenseStatus.Unresolved);
        report.GetFinding("none").IsBlocking.Should().Be(!passed);
    }

    [Fact]
    public void Audit_turns_any_status_into_exempt_for_a_crate_override()
    {
        //Arrange
        var metadata = TestMetadata.Graph(
            new[] { TestMetadata.Local("app", "0.1.0") },
            new[] { TestMetadata.Registry("gpl-thing", "2.0.0", "GPL-3.0-only"), TestMetadata.Local("none", "0.1.0") });
        var policy = LicensePolicy.Permissive().Override("gpl-thing", "used only by a dev tool").Override("none", "internal crate");

        //Act
        var report = LicenseAuditor.Audit(metadata, policy);

        //Assert
        report.Passed.Should().BeTrue();
        report.GetFinding("gpl-thing").Status.Should().Be(CrateLicenseStatus.Exempt);
        report.GetFinding("gpl-thing").Reason.Should().Contain("used only by a dev tool");
        report.ExemptCount.Should().Be(3);
    }

    [Fact]
    public void Audit_checks_workspace_members_when_not_exempt()
    {
        //Arrange
        var metadata = TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0", "GPL-3.0-only") }, Array.Empty<CargoMetadataPackage>());
        var policy = LicensePolicy.Permissive();
        policy.ExemptWorkspaceMembers = false;

        //Act
        var report = LicenseAuditor.Audit(metadata, policy);

        //Assert
        report.GetFinding("app").Status.Should().Be(CrateLicenseStatus.Rejected);
        report.GetFinding("app").IsWorkspaceMember.Should().BeTrue();
    }

    [Fact]
    public async Task AuditAsync_rejects_the_gpl_workspace_member_only_when_members_are_checked()
    {
        //Arrange
        using var sandbox = SampleSandbox.FromSample(4);
        var metadata = await TestMetadata.GetMetadataAsync(sandbox);
        var strict = LicensePolicy.Permissive();
        strict.ExemptWorkspaceMembers = false;

        //Act
        var exempt = LicenseAuditor.Audit(metadata, LicensePolicy.Permissive());
        var checkedMembers = LicenseAuditor.Audit(metadata, strict);

        //Assert
        exempt.Passed.Should().BeTrue();
        exempt.GetFinding("unitconv_report").Status.Should().Be(CrateLicenseStatus.Exempt);
        checkedMembers.Passed.Should().BeFalse();
        checkedMembers.Rejected.Should().ContainSingle().Which.CrateName.Should().Be("unitconv_report");
        checkedMembers.GetFinding("unitconv_core").Status.Should().Be(CrateLicenseStatus.Approved);
        checkedMembers.GetFinding("unitconv_cli").Status.Should().Be(CrateLicenseStatus.Approved);
    }

    [Fact]
    public async Task AuditAsync_reports_the_three_vendor_fixtures_as_unresolved()
    {
        //Arrange
        CargoAvailability.SkipIfMissing();
        using var sandbox = SampleSandbox.FromSample(5);
        var project = CargoProject.Open(sandbox.Directory);
        CargoAvailability.SkipIfMissing();

        //Act
        var report = await LicenseAuditor.AuditAsync(project, LicensePolicy.Permissive(), new CargoMetadataOptions { Locked = true }, TestContext.Current.CancellationToken);

        //Assert
        report.Passed.Should().BeFalse();
        report.Unresolved.Select(f => f.CrateName).Should().ContainInOrder("licensed_by_file", "no_license_at_all", "unknown_license_id");
        report.GetFinding("licensed_by_file").Reason.Should().Contain("license-file");
        report.GetFinding("no_license_at_all").Reason.Should().Contain("neither");
        report.GetFinding("unknown_license_id").Reason.Should().Contain("Proprietary-Acme-1.0");
        report.GetFinding("test_project_05").Status.Should().Be(CrateLicenseStatus.Exempt);
        report.ToSummaryText().Should().Contain("UNRESOLVED");
    }

    [Fact]
    public async Task AuditAsync_flags_the_transitive_mpl_crate_unless_weak_copyleft_is_allowed()
    {
        //Arrange
        using var sandbox = SampleSandbox.FromSample(7);
        var metadata = await TestMetadata.GetMetadataAsync(sandbox);

        //Act
        var permissive = LicenseAuditor.Audit(metadata, LicensePolicy.Permissive());
        var weak = LicenseAuditor.Audit(metadata, LicensePolicy.PermissiveAndWeakCopyleft());

        //Assert
        permissive.Passed.Should().BeFalse();
        var optionExt = permissive.Rejected.Should().ContainSingle().Which;
        optionExt.CrateName.Should().Be("option-ext");
        optionExt.DeclaredExpression.Should().Be("MPL-2.0");
        weak.Passed.Should().BeTrue();
        weak.GetFinding("option-ext").Status.Should().Be(CrateLicenseStatus.Approved);
    }

    [Fact]
    public async Task AuditAsync_rejects_no_dependencies_metadata_options()
    {
        //Arrange
        var project = CargoProject.Open(RepoPaths.Sample(6));

        //Act
        Func<Task> act = () => LicenseAuditor.AuditAsync(project, LicensePolicy.Permissive(), new CargoMetadataOptions { NoDependencies = true }, TestContext.Current.CancellationToken);

        //Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void Audit_throws_for_null_arguments()
    {
        //Arrange
        Action noMetadata = () => LicenseAuditor.Audit(null, LicensePolicy.Permissive());
        Action noPolicy = () => LicenseAuditor.Audit(new CargoMetadata(), null);

        //Assert
        noMetadata.Should().Throw<ArgumentNullException>();
        noPolicy.Should().Throw<ArgumentNullException>();
    }

    private static CargoMetadataPackage InFolder(string name, string license, string directory)
        => new CargoMetadataPackage
        {
            Id = TestMetadata.RegistryId(name, "1.0.0"),
            Name = name,
            Version = "1.0.0",
            License = license,
            Source = TestMetadata.CratesIo,
            ManifestPath = Path.Combine(directory, "Cargo.toml"),
        };

    [Fact]
    public void Evaluate_records_the_elected_license_of_a_choice()
    {
        //Arrange
        var package = TestMetadata.Registry("itoa", "1.0.18", "MIT OR Apache-2.0");
        var policy = LicensePolicy.Permissive().Prefer(OpenSourceLicense.Apache20);

        //Act
        var preferred = LicenseAuditor.Evaluate(package, false, policy);
        var asWritten = LicenseAuditor.Evaluate(package, false, LicensePolicy.Permissive());
        var rejected = LicenseAuditor.Evaluate(TestMetadata.Registry("gpl", "1.0.0", "GPL-3.0-only"), false, policy);

        //Assert
        preferred.ElectedExpression.ToString().Should().Be("Apache-2.0");
        preferred.Reason.Should().Contain("Apache-2.0 is allowed");
        asWritten.ElectedExpression.ToString().Should().Be("MIT");
        rejected.ElectedExpression.Should().BeNull();
    }

    [Fact]
    public void Evaluate_does_not_scan_crate_folders_by_default()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("clib/COPYING", BundledLicenseScannerTests.Gpl2Title);

        //Act
        var finding = LicenseAuditor.Evaluate(InFolder("wrapper-sys", "MIT OR Apache-2.0", sandbox.Directory), false, LicensePolicy.Permissive());

        //Assert
        finding.Status.Should().Be(CrateLicenseStatus.Approved);
        finding.BundledLicensesScanned.Should().BeFalse();
        finding.BundledLicenses.Should().BeEmpty();
        finding.CrateDirectory.Should().Be(sandbox.Directory);
    }

    [Fact]
    public void Evaluate_rejects_a_crate_that_bundles_an_undeclared_disallowed_license_when_enforcing()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("LICENSE-MIT", BundledLicenseScannerTests.MitText);
        sandbox.WriteFile("LICENSE-APACHE", BundledLicenseScannerTests.ApacheText);
        sandbox.WriteFile("clib/COPYING", BundledLicenseScannerTests.Gpl2Title);
        sandbox.WriteFile("clib/deps/LICENSE", BundledLicenseScannerTests.Bsd3Text);
        var policy = LicensePolicy.Permissive();
        policy.BundledLicenseHandling = BundledLicenseHandling.Enforce;

        //Act
        var finding = LicenseAuditor.Evaluate(InFolder("wrapper-sys", "MIT OR Apache-2.0", sandbox.Directory), false, policy);

        //Assert
        finding.Status.Should().Be(CrateLicenseStatus.Rejected);
        finding.IsBlocking.Should().BeTrue();
        finding.BundledLicensesScanned.Should().BeTrue();
        finding.BundledLicenses.Should().HaveCount(4);
        finding.DisallowedBundledLicenses.Should().ContainSingle().Which.File.RelativePath.Should().Be("clib/COPYING");
        finding.Reason.Should().Contain("clib/COPYING (GPL-2.0-only)");
        finding.BundledLicenses.Single(b => b.File.RelativePath == "clib/deps/LICENSE").UndeclaredLicenses.Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Bsd3Clause);
        finding.BundledLicenses.Single(b => b.File.RelativePath == "clib/deps/LICENSE").IsDisallowed.Should().BeFalse();
        finding.BundledLicenses.Single(b => b.File.RelativePath == "LICENSE-MIT").UndeclaredLicenses.Should().BeEmpty();
    }

    [Fact]
    public void Evaluate_passes_a_bundled_choice_when_the_policy_allows_one_alternative()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("LICENSE-MIT", BundledLicenseScannerTests.MitText);
        sandbox.WriteFile("clib/perl/LICENSE", BundledLicenseScannerTests.PerlTermsFile);
        var policy = LicensePolicy.Permissive().Allow(OpenSourceLicense.Artistic10Perl);
        policy.BundledLicenseHandling = BundledLicenseHandling.Enforce;

        //Act
        var finding = LicenseAuditor.Evaluate(InFolder("wrapper-sys", "MIT", sandbox.Directory), false, policy);

        //Assert
        finding.Status.Should().Be(CrateLicenseStatus.Approved);
        finding.DisallowedBundledLicenses.Should().BeEmpty();
        var bundled = finding.BundledLicenses.Single(b => b.File.RelativePath == "clib/perl/LICENSE");
        bundled.ElectedExpression.ToString().Should().Be("Artistic-1.0-Perl");
        bundled.UndeclaredLicenses.Should().BeEquivalentTo(new[] { OpenSourceLicense.Artistic10Perl, OpenSourceLicense.Gpl10OrLater });
        bundled.ToString().Should().Be("clib/perl/LICENSE: a choice (Artistic-1.0-Perl OR GPL-1.0-or-later); used under Artistic-1.0-Perl");
    }

    [Fact]
    public void Evaluate_rejects_a_bundled_choice_when_the_policy_allows_no_alternative()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("LICENSE-MIT", BundledLicenseScannerTests.MitText);
        sandbox.WriteFile("clib/perl/LICENSE", BundledLicenseScannerTests.PerlTermsFile);
        var policy = LicensePolicy.Permissive();
        policy.BundledLicenseHandling = BundledLicenseHandling.Enforce;

        //Act
        var finding = LicenseAuditor.Evaluate(InFolder("wrapper-sys", "MIT", sandbox.Directory), false, policy);

        //Assert
        finding.Status.Should().Be(CrateLicenseStatus.Rejected);
        finding.Reason.Should().Contain("clib/perl/LICENSE (Artistic-1.0-Perl, GPL-1.0-or-later)");
        finding.BundledLicenses.Single(b => b.File.RelativePath == "clib/perl/LICENSE").ElectedExpression.Should().BeNull();
    }

    [Fact]
    public void Evaluate_reports_but_passes_a_bundled_license_in_report_mode()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("clib/COPYING", BundledLicenseScannerTests.Gpl2Title);
        var policy = LicensePolicy.Permissive();
        policy.BundledLicenseHandling = BundledLicenseHandling.Report;
        var package = InFolder("wrapper-sys", "MIT", sandbox.Directory);
        var metadata = TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, new[] { package });

        //Act
        var report = LicenseAuditor.Audit(metadata, policy);

        //Assert
        report.Passed.Should().BeTrue();
        report.GetFinding("wrapper-sys").Status.Should().Be(CrateLicenseStatus.Approved);
        report.WithDisallowedBundledLicenses.Should().ContainSingle();
        report.Warnings.Should().ContainSingle().Which.Should().Contain("clib/COPYING (GPL-2.0-only)");
    }

    [Fact]
    public void Evaluate_accepts_bundled_files_of_a_crate_with_an_override()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("clib/COPYING", BundledLicenseScannerTests.Gpl2Title);
        var policy = LicensePolicy.Permissive().AcceptBundledLicenses("wrapper-sys", "dual licensed; the BSD side is used");
        policy.BundledLicenseHandling = BundledLicenseHandling.Enforce;

        //Act
        var finding = LicenseAuditor.Evaluate(InFolder("wrapper-sys", "MIT", sandbox.Directory), false, policy);

        //Assert
        finding.Status.Should().Be(CrateLicenseStatus.Approved);
        finding.BundledLicenseOverrideReason.Should().Be("dual licensed; the BSD side is used");
        finding.Reason.Should().Contain("accepted by an override");
        finding.DisallowedBundledLicenses.Should().ContainSingle();
    }

    [Fact]
    public void Evaluate_treats_a_declared_gnu_choice_as_covering_its_bundled_text()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("LICENSE-GPL", BundledLicenseScannerTests.Gpl2Title);
        var policy = LicensePolicy.Permissive();
        policy.BundledLicenseHandling = BundledLicenseHandling.Enforce;

        //Act
        var finding = LicenseAuditor.Evaluate(InFolder("dual", "MIT OR GPL-2.0-or-later", sandbox.Directory), false, policy);

        //Assert
        finding.Status.Should().Be(CrateLicenseStatus.Approved);
        finding.ElectedExpression.ToString().Should().Be("MIT");
        finding.BundledLicenses.Should().ContainSingle().Which.UndeclaredLicenses.Should().BeEmpty();
    }

    [Fact]
    public void Evaluate_skips_the_scan_when_the_crate_folder_is_not_on_this_machine()
    {
        //Arrange
        var policy = LicensePolicy.Permissive();
        policy.BundledLicenseHandling = BundledLicenseHandling.Enforce;

        //Act
        var finding = LicenseAuditor.Evaluate(TestMetadata.Registry("itoa", "1.0.18"), false, policy);

        //Assert
        finding.Status.Should().Be(CrateLicenseStatus.Approved);
        finding.BundledLicensesScanned.Should().BeFalse();
    }

    [Fact]
    public void Audit_with_a_scope_checks_only_the_packages_in_that_closure()
    {
        //Arrange
        var app = TestMetadata.Local("app", "0.1.0");
        var runtime = TestMetadata.Registry("runtime", "1.0.0", "MIT");
        var buildOnly = TestMetadata.Registry("build-only", "1.0.0", "GPL-3.0-only");
        var otherPlatform = TestMetadata.Registry("unused", "1.0.0", "GPL-3.0-only");
        var metadata = TestMetadata.Graph(
            new[] { app },
            new[] { runtime, buildOnly, otherPlatform },
            new CargoResolveNode
            {
                Id = app.Id,
                Deps = new[]
                {
                    new CargoResolveDependency { Name = "runtime", PackageId = runtime.Id, DepKinds = new[] { new CargoResolveDependencyKind { Kind = CargoDependencyKind.Normal } } },
                    new CargoResolveDependency { Name = "build_only", PackageId = buildOnly.Id, DepKinds = new[] { new CargoResolveDependencyKind { Kind = CargoDependencyKind.Build } } },
                },
            },
            TestMetadata.Node(runtime),
            TestMetadata.Node(buildOnly),
            TestMetadata.Node(otherPlatform));

        //Act
        var all = LicenseAuditor.Audit(metadata, LicensePolicy.Permissive(), LicenseAuditScope.AllPackages);
        var build = LicenseAuditor.Audit(metadata, LicensePolicy.Permissive(), LicenseAuditScope.BuildClosure);
        var linked = LicenseAuditor.Audit(metadata, LicensePolicy.Permissive(), LicenseAuditScope.LinkedClosure);

        //Assert
        all.Findings.Should().HaveCount(4);
        all.Scope.Should().Be(LicenseAuditScope.AllPackages);
        build.Findings.Select(f => f.CrateName).Should().ContainInOrder("app", "build-only", "runtime");
        build.Passed.Should().BeFalse();
        linked.Findings.Select(f => f.CrateName).Should().ContainInOrder("app", "runtime");
        linked.Findings.Should().HaveCount(2);
        linked.Passed.Should().BeTrue();
        linked.Scope.Should().Be(LicenseAuditScope.LinkedClosure);
    }

    [Fact]
    public void Audit_with_a_closure_scope_needs_a_resolve_graph()
    {
        //Arrange
        var metadata = TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, Array.Empty<CargoMetadataPackage>());
        Action act = () => LicenseAuditor.Audit(metadata, LicensePolicy.Permissive(), LicenseAuditScope.LinkedClosure);

        //Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task AuditAsync_with_the_linked_scope_leaves_out_build_time_crates_of_a_real_project()
    {
        //Arrange
        CargoAvailability.SkipIfMissing();
        using var sandbox = SampleSandbox.FromSample(7);
        var project = CargoProject.Open(sandbox.Directory);
        var options = new CargoMetadataOptions { Locked = true };

        //Act
        var all = await LicenseAuditor.AuditAsync(project, LicensePolicy.Permissive(), options, LicenseAuditScope.AllPackages, TestContext.Current.CancellationToken);
        var build = await LicenseAuditor.AuditAsync(project, LicensePolicy.Permissive(), options, LicenseAuditScope.BuildClosure, TestContext.Current.CancellationToken);
        var linked = await LicenseAuditor.AuditAsync(project, LicensePolicy.Permissive(), options, LicenseAuditScope.LinkedClosure, TestContext.Current.CancellationToken);

        //Assert
        linked.Findings.Should().NotBeEmpty();
        linked.Findings.Count.Should().BeLessThanOrEqualTo(build.Findings.Count);
        build.Findings.Count.Should().BeLessThanOrEqualTo(all.Findings.Count);
        linked.GetFinding("regex").Should().NotBeNull();
        linked.GetFinding("test_project_07").Should().NotBeNull();
        linked.Findings.Select(f => f.PackageId).Should().BeSubsetOf(all.Findings.Select(f => f.PackageId));
    }
}
