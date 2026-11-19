using System;
using System.Linq;
using CodeBrix.RustTools.Licensing;
using CodeBrix.RustTools.Tests.Helpers;
using SilverAssertions;
using Xunit;

namespace CodeBrix.RustTools.Tests.Licensing;

public class BundledLicenseScannerTests
{
    internal const string Gpl2Title = "                    GNU GENERAL PUBLIC LICENSE\n                       Version 2, June 1991\n\n Everyone is permitted to copy and distribute verbatim copies of this license document.\n";

    internal const string MitText = "Permission is hereby granted, free of charge, to any person obtaining a copy\nof this software and associated documentation files (the \"Software\"), to deal\nin the Software without restriction.\n\nThe above copyright notice and this permission notice shall be included in all\ncopies or substantial portions of the Software.\n";

    internal const string ApacheText = "                                 Apache License\n                           Version 2.0, January 2004\n                        http://www.apache.org/licenses/\n";

    internal const string Bsd3Text = "Redistribution and use in source and binary forms, with or without modification, are permitted provided that:\n1. Redistributions of source code must retain the above copyright notice.\n2. Redistributions in binary form must reproduce the above copyright notice.\n3. Neither the name of the copyright holder nor the names of its contributors may be used to endorse or promote products.\n";

    internal const string Gpl1Title = "                    GNU GENERAL PUBLIC LICENSE\n                     Version 1, February 1989\n\n Everyone is permitted to copy and distribute verbatim copies of this license document.\n";

    internal const string Artistic1Text = "The Artistic License\n\nPreamble\n\nThe intent of this document is to state the conditions under which a Package\nmay be copied, such that the Copyright Holder maintains some semblance of\nartistic control over the development of the package, while giving the users of\nthe package the right to use and distribute the Package.\n\n7. C or perl subroutines supplied by you and linked into this Package shall not\nbe considered part of this Package.\n";

    internal const string PerlTermsStatement = "This is free software; you can redistribute it and/or modify it under\nthe same terms as the Perl 5 programming language system itself.\n\nTerms of the Perl programming language system itself\n\na) the GNU General Public License as published by the Free\n   Software Foundation; either version 1, or (at your option) any\n   later version, or\nb) the \"Artistic License\"\n";

    internal const string PerlTermsFile = PerlTermsStatement + "\n--- The GNU General Public License, Version 1, February 1989 ---\n\n" + Gpl1Title + "\n    under the terms of the GNU General Public License as published by\n    the Free Software Foundation; either version 1, or (at your option)\n    any later version.\n\n--- The Artistic License 1.0 ---\n\n" + Artistic1Text;

    [Fact]
    public void IdentifyText_recognises_the_gpl_version_1_title()
        => BundledLicenseScanner.IdentifyText(Gpl1Title).Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Gpl10Only);

    [Fact]
    public void IdentifyText_reads_a_version_1_grant_notice_on_its_own()
    {
        //Arrange
        var text = "This program is free software; you can redistribute it under the terms of the GNU General Public License as published by the Free Software Foundation; either version 1, or (at your option) any later version.";

        //Act
        var licenses = BundledLicenseScanner.IdentifyText(text);

        //Assert
        licenses.Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Gpl10OrLater);
    }

    [Fact]
    public void IdentifyText_tells_the_plain_artistic_license_from_the_perl_wording()
    {
        //Arrange
        var perlWording = Artistic1Text + "\n7. C subroutines (or comparably compiled subroutines in other languages) supplied by you and linked into this Package shall not be considered part of this Package.\n";

        //Assert
        BundledLicenseScanner.IdentifyText(Artistic1Text).Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Artistic10);
        BundledLicenseScanner.IdentifyText(perlWording).Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Artistic10Perl);
        BundledLicenseScanner.IdentifyText("The Artistic License 2.0\n\nThe intent is that the Copyright Holder maintains some artistic control over the development of that Package.").Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Artistic20);
    }

    [Fact]
    public void IdentifyText_reads_a_perl_terms_file_as_its_two_alternatives()
    {
        //Act
        var licenses = BundledLicenseScanner.IdentifyText(PerlTermsFile);

        //Assert
        licenses.Should().BeEquivalentTo(new[] { OpenSourceLicense.Artistic10Perl, OpenSourceLicense.Gpl10OrLater });
    }

    [Theory]
    [InlineData("You may use this module under the same terms as Perl itself.")]
    [InlineData("it under the same terms as Perl 5 itself")]
    public void IdentifyChoice_recognises_the_terms_of_perl(string text)
        => BundledLicenseScanner.IdentifyChoice(text).ToString().Should().Be("Artistic-1.0-Perl OR GPL-1.0-or-later");

    [Fact]
    public void IdentifyChoice_recognises_the_statement_in_a_perl_terms_file()
        => BundledLicenseScanner.IdentifyChoice(PerlTermsFile).ToString().Should().Be("Artistic-1.0-Perl OR GPL-1.0-or-later");

    [Fact]
    public void IdentifyChoice_is_null_for_texts_that_state_no_choice()
    {
        //Assert
        BundledLicenseScanner.IdentifyChoice(MitText + "\n" + Gpl2Title).Should().BeNull();
        BundledLicenseScanner.IdentifyChoice(Gpl1Title + "\n" + Artistic1Text).Should().BeNull();
        BundledLicenseScanner.IdentifyChoice(" ").Should().BeNull();
        BundledLicenseScanner.IdentifyChoice(null).Should().BeNull();
    }

    [Fact]
    public void ElectChoice_elects_the_allowed_alternative_and_refuses_a_file_with_a_license_outside_the_choice()
    {
        //Arrange
        var choice = BundledLicenseScanner.IdentifyChoice(PerlTermsStatement);
        var pure = new BundledLicenseFile { RelativePath = "LICENSE", Licenses = new[] { OpenSourceLicense.Artistic10Perl, OpenSourceLicense.Gpl10OrLater }, ChoiceExpression = choice };
        var mixed = new BundledLicenseFile { RelativePath = "NOTICE", Licenses = new[] { OpenSourceLicense.Mit, OpenSourceLicense.Artistic10Perl, OpenSourceLicense.Gpl10OrLater }, ChoiceExpression = choice };
        var none = new BundledLicenseFile { RelativePath = "COPYING", Licenses = new[] { OpenSourceLicense.Gpl20Only } };
        var artistic = LicensePolicy.Permissive().Allow(OpenSourceLicense.Artistic10Perl);

        //Assert
        pure.ElectChoice(artistic).ToString().Should().Be("Artistic-1.0-Perl");
        pure.ElectChoice(LicensePolicy.Permissive()).Should().BeNull();
        mixed.ElectChoice(artistic).Should().BeNull();
        none.ElectChoice(artistic).Should().BeNull();
    }

    [Fact]
    public void Scan_records_the_choice_a_file_states()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("perl/LICENSE", PerlTermsFile);
        sandbox.WriteFile("LICENSE", MitText);

        //Act
        var files = BundledLicenseScanner.Scan(sandbox.Directory);

        //Assert
        files.Single(f => f.RelativePath == "LICENSE").ChoiceExpression.Should().BeNull();
        files.Single(f => f.RelativePath == "perl/LICENSE").ChoiceExpression.ToString().Should().Be("Artistic-1.0-Perl OR GPL-1.0-or-later");
        files.Single(f => f.RelativePath == "perl/LICENSE").ToString().Should().Be("perl/LICENSE (a choice: Artistic-1.0-Perl OR GPL-1.0-or-later)");
    }

    [Theory]
    [InlineData("LICENSE", true)]
    [InlineData("license.md", true)]
    [InlineData("LICENSE-APACHE", true)]
    [InlineData("LICENCE.txt", true)]
    [InlineData("MIT-LICENSE", true)]
    [InlineData("COPYING", true)]
    [InlineData("COPYING.LESSER", true)]
    [InlineData("COPYRIGHT", true)]
    [InlineData("UNLICENSE", true)]
    [InlineData("NOTICE", true)]
    [InlineData("GPL-3.0.txt", true)]
    [InlineData("LGPL-2.1", true)]
    [InlineData("README.md", false)]
    [InlineData("license.rs", false)]
    [InlineData("licenses.json", false)]
    [InlineData("gplot.txt", false)]
    [InlineData("", false)]
    public void IsLicenseFileName_recognises_license_file_names(string name, bool expected)
        => BundledLicenseScanner.IsLicenseFileName(name).Should().Be(expected);

    [Fact]
    public void IdentifyText_recognises_the_gpl_title()
        => BundledLicenseScanner.IdentifyText(Gpl2Title).Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Gpl20Only);

    [Fact]
    public void IdentifyText_does_not_add_or_later_for_the_sample_grant_inside_the_gpl_text()
    {
        //Arrange
        var text = Gpl2Title + "\nHow to Apply These Terms: This program is free software; you can redistribute it and/or modify it under the terms of the GNU General Public License as published by the Free Software Foundation; either version 2 of the License, or (at your option) any later version.\n";

        //Act
        var licenses = BundledLicenseScanner.IdentifyText(text);

        //Assert
        licenses.Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Gpl20Only);
    }

    [Fact]
    public void IdentifyText_reads_a_grant_notice_on_its_own()
    {
        //Arrange
        var orLater = "This file is free software; you can redistribute it under the terms of the GNU General Public License as published by the Free Software Foundation; either version 3 of the License, or (at your option) any later version.";
        var only = "You may use this under the terms of the GNU General Public License version 2 as published by the Free Software Foundation.";

        //Act
        var first = BundledLicenseScanner.IdentifyText(orLater);
        var second = BundledLicenseScanner.IdentifyText(only);

        //Assert
        first.Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Gpl30OrLater);
        second.Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Gpl20Only);
    }

    [Fact]
    public void IdentifyText_does_not_take_the_mpl_text_for_a_gnu_license()
    {
        //Arrange
        var text = "Mozilla Public License Version 2.0\n\n1.12. \"Secondary License\" means either the GNU General Public License, Version 2.0, the GNU Lesser General Public License, Version 2.1, the GNU Affero General Public License, Version 3.0, or any later versions of those licenses.\n";

        //Act
        var licenses = BundledLicenseScanner.IdentifyText(text);

        //Assert
        licenses.Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Mpl20);
    }

    [Fact]
    public void IdentifyText_does_not_take_the_unicode_license_for_mit()
    {
        //Arrange
        var text = "UNICODE LICENSE V3\n\nPermission is hereby granted, free of charge, to any person obtaining a copy of data files and any associated documentation (the \"Data Files\") or software and associated documentation (the \"Software\").\n";

        //Act
        var licenses = BundledLicenseScanner.IdentifyText(text);

        //Assert
        licenses.Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Unicode30);
    }

    [Fact]
    public void IdentifyText_recognises_the_common_permissive_texts()
    {
        //Assert
        BundledLicenseScanner.IdentifyText(MitText).Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Mit);
        BundledLicenseScanner.IdentifyText(ApacheText).Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Apache20);
        BundledLicenseScanner.IdentifyText(Bsd3Text).Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Bsd3Clause);
        BundledLicenseScanner.IdentifyText("Redistribution and use in source and binary forms are permitted provided that:\n1. Redistributions of source code must retain the notice.\n2. Redistributions in binary form must reproduce the notice.")
            .Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Bsd2Clause);
        BundledLicenseScanner.IdentifyText("Permission to use, copy, modify, and/or distribute this software for any purpose with or without fee is hereby granted, provided that the above copyright notice and this permission notice appear in all copies.")
            .Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Isc);
        BundledLicenseScanner.IdentifyText("This software is provided 'as-is', without any express or implied warranty.\n2. Altered source versions must be plainly marked as such, and must not be misrepresented.")
            .Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Zlib);
        BundledLicenseScanner.IdentifyText("Boost Software License - Version 1.0 - August 17th, 2003").Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Bsl10);
        BundledLicenseScanner.IdentifyText("This is free and unencumbered software released into the public domain.").Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Unlicense);
        BundledLicenseScanner.IdentifyText("Creative Commons Legal Code\n\nCC0 1.0 Universal").Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Cc010);
    }

    [Fact]
    public void IdentifyText_finds_several_licenses_in_one_text_and_ignores_line_wrapping()
    {
        //Arrange
        var text = "This crate is dual licensed.\n\n" + ApacheText + "\n----\n\n" + MitText.Replace(" a copy\nof this software", "\n   a   copy of\n this software", StringComparison.Ordinal);

        //Act
        var licenses = BundledLicenseScanner.IdentifyText(text);

        //Assert
        licenses.Should().BeEquivalentTo(new[] { OpenSourceLicense.Mit, OpenSourceLicense.Apache20 });
    }

    [Fact]
    public void IdentifyText_returns_nothing_for_unrecognised_or_blank_text()
    {
        //Assert
        BundledLicenseScanner.IdentifyText("This project is dual-licensed; see the other files.").Should().BeEmpty();
        BundledLicenseScanner.IdentifyText("  ").Should().BeEmpty();
        BundledLicenseScanner.IdentifyText(null).Should().BeEmpty();
    }

    [Theory]
    [InlineData(OpenSourceLicense.Gpl20Only, "GPL-2.0")]
    [InlineData(OpenSourceLicense.Gpl20OrLater, "GPL-2.0")]
    [InlineData(OpenSourceLicense.Lgpl21OrLater, "LGPL-2.1")]
    [InlineData(OpenSourceLicense.Mpl20NoCopyleftException, "MPL-2.0")]
    [InlineData(OpenSourceLicense.Mit, "MIT")]
    public void GetFamily_drops_the_only_or_later_and_exception_suffixes(OpenSourceLicense license, string expected)
        => BundledLicenseScanner.GetFamily(license).Should().Be(expected);

    [Fact]
    public void Scan_finds_license_files_at_any_depth_and_skips_other_files()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("LICENSE-MIT", MitText);
        sandbox.WriteFile("src/lib.rs", "// GNU GENERAL PUBLIC LICENSE Version 2, June 1991\n");
        sandbox.WriteFile("src/license.rs", MitText);
        sandbox.WriteFile("clib/deps/COPYING", Gpl2Title);
        sandbox.WriteFile("clib/NOTICE", "Portions copyright someone.");
        sandbox.WriteFile("target/debug/LICENSE", ApacheText);

        //Act
        var files = BundledLicenseScanner.Scan(sandbox.Directory);

        //Assert
        files.Select(f => f.RelativePath).Should().ContainInOrder("LICENSE-MIT", "clib/NOTICE", "clib/deps/COPYING");
        files.Should().HaveCount(3);
        files.Single(f => f.RelativePath == "clib/deps/COPYING").Licenses.Should().ContainSingle().Which.Should().Be(OpenSourceLicense.Gpl20Only);
        files.Single(f => f.RelativePath == "clib/NOTICE").IsIdentified.Should().BeFalse();
        files.Single(f => f.RelativePath == "LICENSE-MIT").FullPath.Should().EndWith("LICENSE-MIT");
    }

    [Fact]
    public void Scan_honours_the_depth_and_size_limits()
    {
        //Arrange
        using var sandbox = SampleSandbox.CreateEmpty();
        sandbox.WriteFile("LICENSE", MitText);
        sandbox.WriteFile("a/b/COPYING", Gpl2Title);

        //Act
        var shallow = BundledLicenseScanner.Scan(sandbox.Directory, new BundledLicenseScanOptions { MaxDepth = 1 });
        var tiny = BundledLicenseScanner.Scan(sandbox.Directory, new BundledLicenseScanOptions { MaxFileBytes = 10 });

        //Assert
        shallow.Select(f => f.RelativePath).Should().BeEquivalentTo(new[] { "LICENSE" });
        tiny.Should().HaveCount(2);
        tiny.All(f => f.WasTooLarge && !f.IsIdentified).Should().BeTrue();
    }

    [Fact]
    public void Scan_returns_nothing_for_a_missing_folder_and_rejects_a_blank_path()
    {
        //Arrange
        Action blank = () => BundledLicenseScanner.Scan(" ");

        //Assert
        BundledLicenseScanner.Scan("/no/such/folder/anywhere").Should().BeEmpty();
        blank.Should().Throw<ArgumentException>();
    }
}
