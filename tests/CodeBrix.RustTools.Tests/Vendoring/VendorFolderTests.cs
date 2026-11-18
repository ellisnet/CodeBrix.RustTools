using System;
using System.IO;
using System.Linq;
using CodeBrix.RustTools.Tests.Helpers;
using CodeBrix.RustTools.Vendoring;
using SilverAssertions;
using Xunit;

namespace CodeBrix.RustTools.Tests.Vendoring;

public class VendorFolderTests
{
    [Fact]
    public void Load_reads_each_crate_folder_with_its_recorded_checksums()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        FakeVendorFolder.AddCrate(sandbox, "vendor", "serde", "1.0.229");
        FakeVendorFolder.AddCrate(sandbox, "vendor", "itoa", "1.0.18");
        FakeVendorFolder.AddCrate(sandbox, "vendor", "itoa", "0.4.8", "itoa-0.4.8");
        sandbox.CreateDirectory("vendor/not-a-crate");

        //Act
        var vendor = VendorFolder.Load(Path.Combine(sandbox.Directory, "vendor"));

        //Assert
        vendor.Crates.Select(c => c.ToString()).Should().ContainInOrder("itoa v0.4.8", "itoa v1.0.18", "serde v1.0.229");
        vendor.Crates.Should().HaveCount(3);
        vendor.Find("itoa").Should().HaveCount(2);
        var serde = vendor.Find("serde", "1.0.229");
        serde.HasChecksumFile.Should().BeTrue();
        serde.PackageChecksum.Should().Be(FakeVendorFolder.Checksum("serde", "1.0.229"));
        serde.FileChecksums.Keys.Should().BeEquivalentTo(new[] { "Cargo.toml", "src/lib.rs" });
        serde.DirectoryName.Should().Be("serde");
        serde.ReadError.Should().BeNull();
        vendor.Find("itoa", "0.4.8").DirectoryName.Should().Be("itoa-0.4.8");
        vendor.Find("missing", "1.0.0").Should().BeNull();
    }

    [Fact]
    public void Load_records_why_a_crate_could_not_be_read()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("vendor/no-checksum/Cargo.toml", "[package]\nname = \"no-checksum\"\nversion = \"1.0.0\"\n");
        sandbox.WriteFile("vendor/bad-json/Cargo.toml", "[package]\nname = \"bad-json\"\nversion = \"1.0.0\"\n");
        sandbox.WriteFile("vendor/bad-json/.cargo-checksum.json", "{ not json");
        sandbox.WriteFile("vendor/bad-toml/Cargo.toml", "[package\nname = ");

        //Act
        var vendor = VendorFolder.Load(Path.Combine(sandbox.Directory, "vendor"));

        //Assert
        vendor.Find("no-checksum", "1.0.0").HasChecksumFile.Should().BeFalse();
        vendor.Find("no-checksum", "1.0.0").ReadError.Should().BeNull();
        vendor.Find("bad-json", "1.0.0").HasChecksumFile.Should().BeFalse();
        vendor.Find("bad-json", "1.0.0").ReadError.Should().Contain(".cargo-checksum.json");
        vendor.Crates.Single(c => c.DirectoryName == "bad-toml").ReadError.Should().Contain("Cargo.toml");
    }

    [Fact]
    public void Load_throws_for_a_missing_folder_or_a_blank_path()
    {
        //Arrange
        Action missing = () => VendorFolder.Load("/no/such/vendor/folder");
        Action blank = () => VendorFolder.Load("");

        //Assert
        missing.Should().Throw<DirectoryNotFoundException>();
        blank.Should().Throw<ArgumentException>();
    }
}
