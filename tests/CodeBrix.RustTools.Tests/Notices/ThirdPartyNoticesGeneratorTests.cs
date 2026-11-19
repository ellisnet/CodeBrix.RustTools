using System;
using System.IO;
using System.Linq;
using CodeBrix.RustTools.Licensing;
using CodeBrix.RustTools.Notices;
using CodeBrix.RustTools.Projects;
using CodeBrix.RustTools.Tests.Helpers;
using CodeBrix.RustTools.Tests.Licensing;
using CodeBrix.RustTools.Tests.Projects;
using CodeBrix.RustTools.Tests.Vendoring;
using SilverAssertions;
using Xunit;

namespace CodeBrix.RustTools.Tests.Notices;

public class ThirdPartyNoticesGeneratorTests
{
    private static CargoMetadataPackage Crate(SampleSandbox sandbox, string name, string license, params (string Path, string Text)[] files)
    {
        foreach (var (path, text) in files)
        {
            sandbox.WriteFile(Path.Combine("vendor", name, path), text);
        }

        return new CargoMetadataPackage
        {
            Id = TestMetadata.RegistryId(name, "1.0.0"),
            Name = name,
            Version = "1.0.0",
            License = license,
            Source = TestMetadata.CratesIo,
            ManifestPath = Path.Combine(sandbox.Directory, "vendor", name, "Cargo.toml"),
        };
    }

    private static LicensePolicy Policy()
    {
        var policy = LicensePolicy.Permissive().Prefer(OpenSourceLicense.Apache20);
        policy.BundledLicenseHandling = BundledLicenseHandling.Enforce;
        return policy;
    }

    [Fact]
    public void Generate_lists_each_crate_with_its_license_election_source_and_checksum()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var dual = Crate(sandbox, "dual", "MIT OR Apache-2.0", ("LICENSE-MIT", BundledLicenseScannerTests.MitText), ("LICENSE-APACHE", BundledLicenseScannerTests.ApacheText));
        var single = Crate(sandbox, "alpha", "BSD-3-Clause", ("LICENSE", BundledLicenseScannerTests.Bsd3Text));
        var metadata = TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, new[] { dual, single });
        var report = LicenseAuditor.Audit(metadata, Policy());
        var lockFile = CargoLockFile.Parse(FakeVendorFolder.LockText(("dual", "1.0.0"), ("alpha", "1.0.0")));

        //Act
        var text = ThirdPartyNoticesGenerator.Generate("Compiled into the application", report, lockFile, new ThirdPartyNoticesOptions { Header = "Third-party notices\n\n" });

        //Assert
        text.Should().StartWith("Third-party notices\n\n" + new string('=', 80) + "\nCompiled into the application\n");
        text.Should().NotContain("\r");
        text.IndexOf("alpha 1.0.0", StringComparison.Ordinal).Should().BeLessThan(text.IndexOf("dual 1.0.0", StringComparison.Ordinal));
        text.Should().Contain("dual 1.0.0\n  Declared license: MIT OR Apache-2.0\n  Used under:       Apache-2.0\n  Source:           https://crates.io/crates/dual/1.0.0\n  Checksum:         sha256:" + FakeVendorFolder.Checksum("dual", "1.0.0") + "\n  License files:    LICENSE-APACHE [T");
        text.Should().Contain("alpha 1.0.0\n  Declared license: BSD-3-Clause\n  Source:");
        text.Should().NotContain("app 0.1.0");
        text.Should().Contain("License texts");
        text.Should().Contain("Version 2.0, January 2004");
        text.Should().Contain("Neither the name of the copyright holder");
    }

    [Fact]
    public void Generate_leaves_out_the_text_of_the_alternative_that_was_not_elected()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var dual = Crate(sandbox, "dual", "MIT OR Apache-2.0", ("LICENSE-MIT", BundledLicenseScannerTests.MitText), ("LICENSE-APACHE", BundledLicenseScannerTests.ApacheText), ("NOTICE", "Copyright the dual authors."));
        var report = LicenseAuditor.Audit(TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, new[] { dual }), Policy());

        //Act
        var text = ThirdPartyNoticesGenerator.Generate("Crates", report);

        //Assert
        text.Should().Contain("LICENSE-APACHE [T0001]");
        text.Should().Contain("NOTICE [T0002]");
        text.Should().NotContain("LICENSE-MIT");
        text.Should().NotContain("Permission is hereby granted");
        text.Should().Contain("Copyright the dual authors.");
        text.Should().NotContain("Checksum:");
    }

    [Fact]
    public void Generate_reproduces_an_identical_text_once_for_all_crates_that_share_it()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var first = Crate(sandbox, "first", "Apache-2.0", ("LICENSE", BundledLicenseScannerTests.ApacheText));
        var second = Crate(sandbox, "second", "Apache-2.0", ("LICENSE-APACHE", BundledLicenseScannerTests.ApacheText.Replace("\n", "  \r\n", StringComparison.Ordinal) + "\n\n"));
        var report = LicenseAuditor.Audit(TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, new[] { first, second }), Policy());

        //Act
        var text = ThirdPartyNoticesGenerator.Generate("Crates", report);

        //Assert
        text.Should().Contain("first 1.0.0").And.Contain("LICENSE [T0001]").And.Contain("LICENSE-APACHE [T0001]");
        text.Should().NotContain("[T0002]");
        text.Split("Version 2.0, January 2004").Length.Should().Be(2);
        text.Should().Contain("[T0001] first 1.0.0: LICENSE");
    }

    [Fact]
    public void Generate_names_the_alternative_used_for_a_bundled_file_that_offers_a_choice()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var wrapper = Crate(sandbox, "wrapper-sys", "MIT", ("LICENSE", BundledLicenseScannerTests.MitText), ("clib/perl/LICENSE", BundledLicenseScannerTests.PerlTermsFile));
        var policy = Policy().Allow(OpenSourceLicense.Artistic10Perl);
        var report = LicenseAuditor.Audit(TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, new[] { wrapper }), policy);

        //Act
        var text = ThirdPartyNoticesGenerator.Generate("Crates", report);

        //Assert
        report.Passed.Should().BeTrue();
        text.Should().Contain("clib/perl/LICENSE [T0002] (offers a choice: Artistic-1.0-Perl OR GPL-1.0-or-later; used under Artistic-1.0-Perl)");
        text.Should().NotContain("Bundled files:");
    }

    [Fact]
    public void Generate_includes_allowed_bundled_third_party_text_and_omits_disallowed_text()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var wrapper = Crate(sandbox, "wrapper-sys", "MIT", ("LICENSE", BundledLicenseScannerTests.MitText), ("clib/LICENSE", BundledLicenseScannerTests.Bsd3Text), ("clib/COPYING", BundledLicenseScannerTests.Gpl2Title));
        var policy = Policy().AcceptBundledLicenses("wrapper-sys", "the C library is BSD-3-Clause OR GPL-2.0-only; BSD-3-Clause is used");
        var report = LicenseAuditor.Audit(TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, new[] { wrapper }), policy);

        //Act
        var text = ThirdPartyNoticesGenerator.Generate("Crates", report);

        //Assert
        report.Passed.Should().BeTrue();
        text.Should().Contain("  Bundled files:    the C library is BSD-3-Clause OR GPL-2.0-only; BSD-3-Clause is used");
        text.Should().Contain("clib/LICENSE [T");
        text.Should().NotContain("clib/COPYING");
        text.Should().NotContain("GNU GENERAL PUBLIC LICENSE");
    }

    [Fact]
    public void Generate_writes_one_section_per_audit_and_can_leave_out_the_texts()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var app = Crate(sandbox, "linked", "MIT", ("LICENSE", BundledLicenseScannerTests.MitText));
        var tool = Crate(sandbox, "tool", "MPL-2.0", ("LICENSE", "Mozilla Public License Version 2.0"));
        var appReport = LicenseAuditor.Audit(TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, new[] { app }), Policy());
        var toolReport = LicenseAuditor.Audit(TestMetadata.Graph(new[] { TestMetadata.Local("cli", "0.1.0") }, new[] { tool }), LicensePolicy.PermissiveAndWeakCopyleft());
        var sections = new[]
        {
            new ThirdPartyNoticesSection { Title = "Application", Introduction = "Linked into the application.", Report = appReport },
            new ThirdPartyNoticesSection { Title = "Tooling", Report = toolReport },
        };

        //Act
        var text = ThirdPartyNoticesGenerator.Generate(sections, new ThirdPartyNoticesOptions { IncludeLicenseTexts = false, IncludeWorkspaceMembers = true, RuleWidth = 30 });

        //Assert
        text.Should().Contain(new string('=', 30) + "\nApplication\n" + new string('=', 30) + "\nLinked into the application.\n\n");
        text.IndexOf("Application", StringComparison.Ordinal).Should().BeLessThan(text.IndexOf("Tooling", StringComparison.Ordinal));
        text.Should().Contain("tool 1.0.0\n  Declared license: MPL-2.0\n");
        text.Should().Contain("app 0.1.0").And.Contain("this workspace");
        text.Should().NotContain("License texts").And.NotContain("License files:");
    }

    [Fact]
    public void Generate_is_deterministic()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var crates = new[] { "zeta", "alpha", "mid" }.Select(n => Crate(sandbox, n, "MIT", ("LICENSE", BundledLicenseScannerTests.MitText + n))).ToArray();
        var report = LicenseAuditor.Audit(TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, crates), Policy());

        //Act
        var first = ThirdPartyNoticesGenerator.Generate("Crates", report);
        var second = ThirdPartyNoticesGenerator.Generate("Crates", report);

        //Assert
        second.Should().Be(first);
        first.IndexOf("alpha 1.0.0", StringComparison.Ordinal).Should().BeLessThan(first.IndexOf("mid 1.0.0", StringComparison.Ordinal));
        first.IndexOf("mid 1.0.0", StringComparison.Ordinal).Should().BeLessThan(first.IndexOf("zeta 1.0.0", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_names_but_does_not_reproduce_an_oversized_license_file()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        var crate = Crate(sandbox, "big", "MIT", ("LICENSE", BundledLicenseScannerTests.MitText));
        var report = LicenseAuditor.Audit(TestMetadata.Graph(new[] { TestMetadata.Local("app", "0.1.0") }, new[] { crate }), Policy());

        //Act
        var text = ThirdPartyNoticesGenerator.Generate("Crates", report, options: new ThirdPartyNoticesOptions { MaxLicenseTextBytes = 10 });

        //Assert
        text.Should().Contain("LICENSE (not reproduced: ");
        text.Should().NotContain("Permission is hereby granted");
    }

    [Fact]
    public void SelectLicenseFiles_keeps_everything_without_a_policy()
    {
        //Arrange
        var finding = new CrateLicenseFinding { CrateName = "x", Version = "1.0.0" };
        var files = new[]
        {
            new BundledLicenseFile { RelativePath = "COPYING", Licenses = new[] { OpenSourceLicense.Gpl20Only } },
            new BundledLicenseFile { RelativePath = "NOTICE" },
        };

        //Assert
        ThirdPartyNoticesGenerator.SelectLicenseFiles(finding, files, null).Should().HaveCount(2);
    }

    [Fact]
    public void Generate_rejects_null_arguments_and_sections_without_a_report()
    {
        //Arrange
        Action noReport = () => ThirdPartyNoticesGenerator.Generate("x", null);
        Action noSections = () => ThirdPartyNoticesGenerator.Generate(null);
        Action emptySection = () => ThirdPartyNoticesGenerator.Generate(new[] { new ThirdPartyNoticesSection { Title = "x" } });

        //Assert
        noReport.Should().Throw<ArgumentNullException>();
        noSections.Should().Throw<ArgumentNullException>();
        emptySection.Should().Throw<ArgumentException>();
    }
}
