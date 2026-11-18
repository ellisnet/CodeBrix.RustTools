using System;
using System.IO;
using System.Linq;
using CodeBrix.RustTools.Projects;
using CodeBrix.RustTools.Tests.Helpers;
using CodeBrix.RustTools.Vendoring;
using SilverAssertions;
using Xunit;

namespace CodeBrix.RustTools.Tests.Vendoring;

public class VendorVerifierTests
{
    private static (VendorFolder Vendor, CargoLockFile Lock) Arrange(SampleSandbox sandbox)
    {
        FakeVendorFolder.AddCrate(sandbox, "vendor", "serde", "1.0.229");
        FakeVendorFolder.AddCrate(sandbox, "vendor", "itoa", "1.0.18");
        var lockPath = sandbox.WriteFile("Cargo.lock", FakeVendorFolder.LockText(("serde", "1.0.229"), ("itoa", "1.0.18")));
        return (VendorFolder.Load(Path.Combine(sandbox.Directory, "vendor")), CargoLockFile.Load(lockPath));
    }

    [Fact]
    public void Verify_passes_for_an_untouched_folder_that_matches_the_lock_file()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var (vendor, lockFile) = Arrange(sandbox);

        //Act
        var report = VendorVerifier.Verify(vendor, lockFile);

        //Assert
        report.Passed.Should().BeTrue(report.ToSummaryText());
        report.CratesChecked.Should().Be(2);
        report.FilesChecked.Should().Be(4);
        report.LockFilePath.Should().EndWith("Cargo.lock");
        report.ToSummaryText().Should().StartWith("Vendor verification PASSED");
        ((Action)report.ThrowIfFailed).Should().NotThrow();
    }

    [Fact]
    public void Verify_reports_modified_missing_and_extra_files()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        Arrange(sandbox);
        sandbox.WriteFile("vendor/serde/src/lib.rs", "pub fn answer() -> u32 { 43 }\n");
        File.Delete(Path.Combine(sandbox.Directory, "vendor", "itoa", "src", "lib.rs"));
        sandbox.WriteFile("vendor/itoa/UPGRADE-README.txt", "notes");

        //Act
        var report = VendorVerifier.Verify(Path.Combine(sandbox.Directory, "vendor"), Path.Combine(sandbox.Directory, "Cargo.lock"));

        //Assert
        report.Passed.Should().BeFalse();
        report.OfKind(VendorIssueKind.ModifiedFile).Should().ContainSingle().Which.RelativePath.Should().Be("src/lib.rs");
        report.OfKind(VendorIssueKind.ModifiedFile).Single().CrateName.Should().Be("serde");
        report.OfKind(VendorIssueKind.MissingFile).Should().ContainSingle().Which.CrateName.Should().Be("itoa");
        report.OfKind(VendorIssueKind.ExtraFile).Should().ContainSingle().Which.RelativePath.Should().Be("UPGRADE-README.txt");
        report.Issues.Should().HaveCount(3);
        report.ToSummaryText().Should().Contain("ModifiedFile: serde v1.0.229: src/lib.rs");
    }

    [Fact]
    public void Verify_reports_crates_that_do_not_match_the_lock_file()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        FakeVendorFolder.AddCrate(sandbox, "vendor", "serde", "1.0.229");
        FakeVendorFolder.AddCrate(sandbox, "vendor", "stale", "0.1.0");
        FakeVendorFolder.AddCrate(sandbox, "vendor", "swapped", "2.0.0");
        var lockText = FakeVendorFolder.LockText(("serde", "1.0.229"), ("absent", "3.0.0"), ("swapped", "2.0.0"))
            .Replace(FakeVendorFolder.Checksum("swapped", "2.0.0"), new string('a', 64), StringComparison.Ordinal);
        var lockFile = CargoLockFile.Parse(lockText);
        var vendor = VendorFolder.Load(Path.Combine(sandbox.Directory, "vendor"));

        //Act
        var report = VendorVerifier.Verify(vendor, lockFile);
        var lenient = VendorVerifier.Verify(vendor, lockFile, new VendorVerificationOptions { ReportUnexpectedCrates = false });

        //Assert
        report.OfKind(VendorIssueKind.MissingCrate).Should().ContainSingle().Which.CrateName.Should().Be("absent");
        report.OfKind(VendorIssueKind.UnexpectedCrate).Should().ContainSingle().Which.CrateName.Should().Be("stale");
        report.OfKind(VendorIssueKind.PackageChecksumMismatch).Should().ContainSingle().Which.CrateName.Should().Be("swapped");
        report.Issues.Should().HaveCount(3);
        lenient.OfKind(VendorIssueKind.UnexpectedCrate).Should().BeEmpty();
    }

    [Fact]
    public void Verify_reports_a_crate_without_a_checksum_file_and_can_skip_file_hashing()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        FakeVendorFolder.AddCrate(sandbox, "vendor", "serde", "1.0.229");
        sandbox.WriteFile("vendor/serde/src/lib.rs", "changed\n");
        sandbox.WriteFile("vendor/bare/Cargo.toml", "[package]\nname = \"bare\"\nversion = \"1.0.0\"\n");
        var vendor = VendorFolder.Load(Path.Combine(sandbox.Directory, "vendor"));

        //Act
        var withoutLock = VendorVerifier.Verify(vendor, null);
        var presenceOnly = VendorVerifier.Verify(vendor, null, new VendorVerificationOptions { VerifyFileContents = false, ReportExtraFiles = false });

        //Assert
        withoutLock.OfKind(VendorIssueKind.UnreadableCrate).Should().ContainSingle().Which.CrateName.Should().Be("bare");
        withoutLock.OfKind(VendorIssueKind.ModifiedFile).Should().ContainSingle();
        withoutLock.LockFilePath.Should().BeNull();
        presenceOnly.Issues.Should().ContainSingle().Which.Kind.Should().Be(VendorIssueKind.UnreadableCrate);
        presenceOnly.FilesChecked.Should().Be(0);
    }

    [Fact]
    public void Verify_does_not_expect_local_packages_in_the_vendor_folder()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var (vendor, lockFile) = Arrange(sandbox);

        //Assert
        lockFile.Packages.Should().Contain(p => p.Name == "app" && p.IsLocal);
        VendorVerifier.Verify(vendor, lockFile).OfKind(VendorIssueKind.MissingCrate).Should().BeEmpty();
    }

    [Fact]
    public void ThrowIfFailed_throws_with_the_report_attached()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var (vendor, lockFile) = Arrange(sandbox);
        sandbox.WriteFile("vendor/serde/src/lib.rs", "changed\n");
        var report = VendorVerifier.Verify(vendor, lockFile);

        //Act
        Action act = report.ThrowIfFailed;

        //Assert
        var exception = act.Should().Throw<VendorVerificationException>().Which;
        exception.Report.Should().BeSameAs(report);
        exception.Summary.Should().Contain("ModifiedFile");
        exception.Message.Should().Contain("1 issue(s)");
    }

    [Fact]
    public void Verify_rejects_null_and_blank_arguments()
    {
        //Arrange
        Action noVendor = () => VendorVerifier.Verify((VendorFolder)null, null);
        Action blankLock = () => VendorVerifier.Verify("/anywhere", " ");

        //Assert
        noVendor.Should().Throw<ArgumentNullException>();
        blankLock.Should().Throw<ArgumentException>();
    }
}
