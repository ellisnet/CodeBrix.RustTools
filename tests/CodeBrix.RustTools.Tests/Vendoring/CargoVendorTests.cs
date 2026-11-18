using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodeBrix.RustTools.Projects;
using CodeBrix.RustTools.Tests.Helpers;
using CodeBrix.RustTools.Vendoring;
using SilverAssertions;
using Xunit;

namespace CodeBrix.RustTools.Tests.Vendoring;

public class CargoVendorTests
{
    [Fact]
    public void BuildArguments_puts_the_flags_before_the_vendor_folder()
    {
        //Arrange
        var options = new CargoVendorOptions { Locked = true, Offline = true, VersionedDirectories = true, NoDelete = true, RespectSourceConfig = true };
        options.AdditionalManifests.Add("../tools/Cargo.toml");
        options.ExtraArguments.Add("--quiet");

        //Act
        var arguments = CargoVendor.BuildArguments("/w/app/Cargo.toml", "/w/app", "/w/vendor", options);
        var plain = CargoVendor.BuildArguments("/w/app/Cargo.toml", "/w/app", "/w/app/vendor", new CargoVendorOptions { Frozen = true });

        //Assert
        arguments.Should().ContainInOrder("vendor", "--manifest-path", "/w/app/Cargo.toml", "--locked", "--offline", "--versioned-dirs", "--no-delete", "--respect-source-config", "--sync", Path.GetFullPath("/w/tools/Cargo.toml"), "--quiet", "/w/vendor");
        arguments.Last().Should().Be("/w/vendor");
        plain.Should().ContainInOrder("vendor", "--manifest-path", "/w/app/Cargo.toml", "--frozen", "/w/app/vendor");
        plain.Should().HaveCount(5);
    }

    [Fact]
    public void BuildSourceConfig_writes_the_crates_io_replacement()
    {
        //Arrange
        Action blank = () => CargoVendor.BuildSourceConfig(" ");

        //Act
        var text = CargoVendor.BuildSourceConfig("..\\vendor");

        //Assert
        text.Should().Be("[source.crates-io]\nreplace-with = \"vendored-sources\"\n\n[source.vendored-sources]\ndirectory = \"../vendor\"\n");
        blank.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task RunAsync_vendors_a_real_project_into_a_folder_that_verifies_and_builds_offline()
    {
        //Arrange
        CargoAvailability.SkipIfMissing();
        using var sandbox = SampleSandbox.FromSample(5);
        var workbench = new RustWorkbench();
        var project = workbench.OpenProject(sandbox.Directory);
        var lockPath = Path.Combine(sandbox.Directory, "Cargo.lock");

        //Act
        var result = await workbench.VendorAsync(project, new CargoVendorOptions { Locked = true, VendorDirectory = "third-party" }, TestContext.Current.CancellationToken);
        var report = VendorVerifier.Verify(result.VendorDirectory, lockPath);
        sandbox.WriteFile(".cargo/config.toml", result.SourceConfig + "\n");
        var metadata = await project.GetMetadataAsync(new CargoMetadataOptions { Frozen = true, AllFeatures = true }, TestContext.Current.CancellationToken);

        //Assert
        result.Success.Should().BeTrue(result.StandardError);
        result.VendorDirectory.Should().Be(Path.Combine(sandbox.Directory, "third-party"));
        result.SourceConfig.Should().Contain("[source.vendored-sources]").And.Contain("third-party");
        report.Passed.Should().BeTrue(report.ToSummaryText());
        report.CratesChecked.Should().BeGreaterThan(0);
        VendorFolder.Load(result.VendorDirectory).Find("serde").Should().NotBeEmpty();
        metadata.FindPackages("serde").Single().ManifestPath.Should().StartWith(result.VendorDirectory);
    }

    [Fact]
    public async Task RunAsync_returns_a_failed_result_when_cargo_fails()
    {
        //Arrange
        CargoAvailability.SkipIfMissing();
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("Cargo.toml", "[package]\nname = \"tiny\"\nversion = \"0.1.0\"\nedition = \"2021\"\n\n[dependencies]\nno-such-crate-codebrix-rusttools-test = \"=9.9.9\"\n");
        sandbox.WriteFile("src/main.rs", "fn main() {}\n");
        var project = CargoProject.Open(sandbox.Directory);

        //Act
        var result = await CargoVendor.RunAsync(project, new CargoVendorOptions { Offline = true }, TestContext.Current.CancellationToken);

        //Assert
        result.Success.Should().BeFalse();
        result.ExitCode.Should().NotBe(0);
        result.ErrorMessage.Should().StartWith("error");
        result.SourceConfig.Should().BeEmpty();
        result.ToString().Should().Contain("cargo vendor failed");
    }

    [Fact]
    public async Task RunAsync_rejects_a_null_project()
    {
        //Arrange
        Func<Task> act = () => CargoVendor.RunAsync(null, cancellationToken: TestContext.Current.CancellationToken);

        //Assert
        await act.Should().ThrowAsync<ArgumentNullException>();
    }
}
