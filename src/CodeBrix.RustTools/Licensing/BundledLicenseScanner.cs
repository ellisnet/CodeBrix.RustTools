using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CodeBrix.RustTools.Licensing;

/// <summary>
/// Finds the license, copying and notice files shipped inside a folder (normally one crate's
/// folder in a vendor directory or in cargo's registry cache) and recognises the licenses their
/// text carries. A crate's <c>license</c> field describes the crate as its author declared it;
/// this scan shows what the folder actually contains, which matters for crates that bundle
/// third-party source under another license. Only files that are named like license files are
/// read; source-file headers are not inspected. Nothing is run and nothing is changed.
/// </summary>
public static class BundledLicenseScanner
{
    private static readonly string[] NameStarts = { "LICENSE", "LICENCE", "COPYING", "COPYRIGHT", "UNLICENSE", "NOTICE" };

    private static readonly string[] NameContains = { "LICENSE", "LICENCE" };

    private const string PerlTermsExpression = "Artistic-1.0-Perl OR GPL-1.0-or-later";

    private static readonly string[] FamilyNameStarts = { "GPL", "LGPL", "AGPL", "MPL" };

    private static readonly HashSet<string> SkippedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".rs", ".c", ".h", ".cc", ".cpp", ".cxx", ".hpp", ".hh", ".m", ".mm", ".s", ".asm", ".py", ".js", ".mjs", ".ts", ".go", ".java",
        ".kt", ".cs", ".rb", ".pl", ".sh", ".bat", ".ps1", ".cmake", ".toml", ".json", ".yml", ".yaml", ".xml", ".lock", ".png", ".jpg",
        ".jpeg", ".gif", ".svg", ".ico", ".pdf", ".zip", ".gz", ".a", ".o", ".so", ".dll", ".dylib", ".lib", ".rlib", ".wasm", ".css",
        ".scss", ".ini", ".cfg", ".mk", ".am", ".ac", ".in", ".spdx", ".tpl", ".hbs",
    };

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase) { ".git", "target", "node_modules" };

    /// <summary>
    /// Finds the license files under <paramref name="directory"/> and recognises their text.
    /// Symbolic links are not followed; <c>.git</c>, <c>target</c> and <c>node_modules</c>
    /// folders are skipped. The result is sorted by relative path (ordinal).
    /// </summary>
    /// <param name="directory">The folder to scan (for example a crate's folder).</param>
    /// <param name="options">The scan limits, or <c>null</c> for the defaults.</param>
    /// <returns>One entry per license file; empty when the folder does not exist.</returns>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is blank.</exception>
    public static IReadOnlyList<BundledLicenseFile> Scan(string directory, BundledLicenseScanOptions options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        options ??= new BundledLicenseScanOptions();
        var root = Path.GetFullPath(directory);
        var result = new List<BundledLicenseFile>();
        if (!Directory.Exists(root))
        {
            return result;
        }

        Walk(root, root, 0, options, result);
        result.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        return result;
    }

    /// <summary>
    /// True when a file name looks like a license, copying or notice file: it starts with
    /// LICENSE, LICENCE, COPYING, COPYRIGHT, UNLICENSE or NOTICE, contains LICENSE or LICENCE,
    /// or starts with GPL, LGPL, AGPL or MPL (case-insensitive), and its extension is not that
    /// of a source, data or binary file.
    /// </summary>
    /// <param name="fileName">The file name (a path is reduced to its last part).</param>
    public static bool IsLicenseFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var name = Path.GetFileName(fileName);
        var extension = Path.GetExtension(name);
        if (extension.Length > 0 && SkippedExtensions.Contains(extension))
        {
            return false;
        }

        var upper = name.ToUpperInvariant();
        if (NameStarts.Any(s => upper.StartsWith(s, StringComparison.Ordinal)) || NameContains.Any(s => upper.Contains(s, StringComparison.Ordinal)))
        {
            return true;
        }

        return FamilyNameStarts.Any(s => upper.StartsWith(s, StringComparison.Ordinal)
            && (upper.Length == s.Length || !char.IsAsciiLetter(upper[s.Length])));
    }

    /// <summary>
    /// Recognises the licenses in a text by their characteristic wording. A text can carry
    /// several (a notices file, or a dual-license statement). GNU license texts are reported as
    /// the <c>-only</c> member unless the text itself says "or any later version" in a grant.
    /// A text offered under the terms of Perl 5 is reported as <c>Artistic-1.0-Perl</c> and
    /// <c>GPL-1.0-or-later</c>; <see cref="IdentifyChoice"/> tells that these are alternatives.
    /// </summary>
    /// <param name="text">The text of a license file.</param>
    /// <returns>The recognised licenses, in enum order; empty when none was recognised.</returns>
    public static IReadOnlyList<OpenSourceLicense> IdentifyText(string text)
    {
        var found = new SortedSet<OpenSourceLicense>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<OpenSourceLicense>();
        }

        var t = Normalize(text);
        var perlTerms = IsPerlTerms(t);
        if (perlTerms)
        {
            found.Add(OpenSourceLicense.Artistic10Perl);
            found.Add(OpenSourceLicense.Gpl10OrLater);
        }

        if (t.Contains("gnu affero general public license version 3, 19 november 2007", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Agpl30Only);
        }

        if (t.Contains("gnu lesser general public license version 3", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Lgpl30Only);
        }

        if (t.Contains("gnu lesser general public license version 2.1", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Lgpl21Only);
        }

        if (t.Contains("gnu library general public license version 2", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Lgpl20Only);
        }

        if (t.Contains("gnu general public license version 3, 29 june 2007", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Gpl30Only);
        }

        if (t.Contains("gnu general public license version 2, june 1991", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Gpl20Only);
        }

        if (t.Contains("gnu general public license version 1, february 1989", StringComparison.Ordinal) && !found.Contains(OpenSourceLicense.Gpl10OrLater))
        {
            found.Add(OpenSourceLicense.Gpl10Only);
        }

        AddGnuGrants(t, "under the terms of the gnu general public license", OpenSourceLicense.Gpl10Only, OpenSourceLicense.Gpl10OrLater, OpenSourceLicense.Gpl20Only, OpenSourceLicense.Gpl20OrLater, OpenSourceLicense.Gpl30Only, OpenSourceLicense.Gpl30OrLater, found);
        AddGnuGrants(t, "under the terms of the gnu affero general public license", null, null, null, null, OpenSourceLicense.Agpl30Only, OpenSourceLicense.Agpl30OrLater, found);

        if (t.Contains("mozilla public license version 2.0", StringComparison.Ordinal)
            || t.Contains("mozilla public license, version 2.0", StringComparison.Ordinal)
            || t.Contains("mozilla public license, v. 2.0", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Mpl20);
        }

        if (t.Contains("mozilla public license version 1.1", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Mpl11);
        }

        if (t.Contains("apache license version 2.0", StringComparison.Ordinal)
            || t.Contains("apache license, version 2.0", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Apache20);
        }

        if (t.Contains("permission is hereby granted, free of charge, to any person obtaining a copy of this software", StringComparison.Ordinal))
        {
            found.Add(t.Contains("permission notice shall be included", StringComparison.Ordinal) || t.Contains("permission notice (including the next paragraph) shall be included", StringComparison.Ordinal)
                ? OpenSourceLicense.Mit
                : OpenSourceLicense.Mit0);
        }

        if (t.Contains("redistribution and use in source and binary forms", StringComparison.Ordinal))
        {
            if (t.Contains("all advertising materials mentioning features", StringComparison.Ordinal))
            {
                found.Add(OpenSourceLicense.Bsd4Clause);
            }
            else if (t.Contains("neither the name", StringComparison.Ordinal)
                || t.Contains("may not be used to endorse or promote", StringComparison.Ordinal)
                || t.Contains("may be used to endorse or promote", StringComparison.Ordinal))
            {
                found.Add(OpenSourceLicense.Bsd3Clause);
            }
            else
            {
                found.Add(t.Contains("redistributions in binary form", StringComparison.Ordinal) ? OpenSourceLicense.Bsd2Clause : OpenSourceLicense.Bsd1Clause);
            }
        }

        if (t.Contains("permission to use, copy, modify, and/or distribute this software for any purpose with or without fee is hereby granted", StringComparison.Ordinal)
            || t.Contains("permission to use, copy, modify, and distribute this software for any purpose with or without fee is hereby granted", StringComparison.Ordinal))
        {
            found.Add(t.Contains("provided that the above copyright notice", StringComparison.Ordinal) ? OpenSourceLicense.Isc : OpenSourceLicense.ZeroBsd);
        }

        if (t.Contains("and without a written agreement is hereby granted", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.PostgreSql);
        }

        if (t.Contains("altered source versions must be plainly marked as such", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Zlib);
        }

        if (t.Contains("boost software license - version 1.0", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Bsl10);
        }

        if (t.Contains("this is free and unencumbered software released into the public domain", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Unlicense);
        }

        if (t.Contains("cc0 1.0 universal", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Cc010);
        }

        if (t.Contains("unicode license v3", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Unicode30);
        }

        if (t.Contains("unicode, inc. license agreement - data files and software", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.UnicodeDfs2016);
        }

        if (t.Contains("community data license agreement - permissive - version 2.0", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.CdlaPermissive20);
        }

        if (t.Contains("eclipse public license - v 2.0", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Epl20);
        }

        if (t.Contains("eclipse public license - v 1.0", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Epl10);
        }

        if (t.Contains("common development and distribution license (cddl) version 1.0", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Cddl10);
        }

        if (t.Contains("european union public licence v. 1.2", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Eupl12);
        }

        if (t.Contains("university of illinois/ncsa open source license", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Ncsa);
        }

        if (t.Contains("sil open font license version 1.1", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Ofl11);
        }

        if (t.Contains("blue oak model license", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.BlueOak100);
        }

        if (t.Contains("do what the fuck you want to public license", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Wtfpl);
        }

        if (t.Contains("the artistic license 2.0", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.Artistic20);
        }

        if (t.Contains("copyright holder maintains some semblance of artistic control over the development of the package", StringComparison.Ordinal))
        {
            // The wording Perl 5 itself ships has a clause the plain Artistic License 1.0 lacks.
            // A text offered under "the same terms as Perl" is the Perl license whichever
            // wording is appended to it.
            found.Add(perlTerms || t.Contains("comparably compiled subroutines in other languages", StringComparison.Ordinal)
                ? OpenSourceLicense.Artistic10Perl
                : OpenSourceLicense.Artistic10);
        }

        if (t.Contains("microsoft public license (ms-pl)", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.MsPl);
        }

        if (t.Contains("microsoft reciprocal license (ms-rl)", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.MsRl);
        }

        if (t.Contains("attribution-sharealike 4.0 international", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.CcBySa40);
        }
        else if (t.Contains("attribution 4.0 international", StringComparison.Ordinal))
        {
            found.Add(OpenSourceLicense.CcBy40);
        }

        return found.ToList();
    }

    /// <summary>
    /// Recognises a text that offers its licenses as ALTERNATIVES the recipient chooses
    /// between, and returns that choice as an expression. Only a statement that is a choice by
    /// its own words is recognised: the terms of Perl 5 ("the same terms as Perl itself"; the
    /// GNU General Public License version 1 or later, or the Artistic License), returned as
    /// <c>Artistic-1.0-Perl OR GPL-1.0-or-later</c>. Two license texts that merely sit in the
    /// same file are not a choice.
    /// </summary>
    /// <param name="text">The text of a license file.</param>
    /// <returns>The choice, or <c>null</c> when the text states none.</returns>
    public static SpdxLicenseExpression IdentifyChoice(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return IsPerlTerms(Normalize(text)) ? SpdxLicenseExpression.Parse(PerlTermsExpression) : null;
    }

    /// <summary>
    /// The identifier that groups the versions of one license that differ only in their
    /// "only" / "or later" / exception suffix: the SPDX identifier without a trailing
    /// <c>-only</c>, <c>-or-later</c> or <c>-no-copyleft-exception</c>. A license text cannot
    /// tell these apart, so declared and bundled licenses are compared by family.
    /// </summary>
    /// <param name="license">The license.</param>
    public static string GetFamily(OpenSourceLicense license)
    {
        var id = OpenSourceLicenseInfo.ToSpdxId(license);
        foreach (var suffix in new[] { "-only", "-or-later", "-no-copyleft-exception" })
        {
            if (id.EndsWith(suffix, StringComparison.Ordinal))
            {
                return id.Substring(0, id.Length - suffix.Length);
            }
        }

        return id;
    }

    private static bool IsPerlTerms(string t)
        => t.Contains("the same terms as the perl 5 programming language system itself", StringComparison.Ordinal)
            || t.Contains("under the same terms as perl itself", StringComparison.Ordinal)
            || t.Contains("under the same terms as perl 5 itself", StringComparison.Ordinal)
            || t.Contains("a) the gnu general public license as published by the free software foundation; either version 1, or (at your option) any later version, or b) the \"artistic license\"", StringComparison.Ordinal);

    private static void AddGnuGrants(
        string t,
        string grant,
        OpenSourceLicense? version1Only,
        OpenSourceLicense? version1OrLater,
        OpenSourceLicense? version2Only,
        OpenSourceLicense? version2OrLater,
        OpenSourceLicense version3Only,
        OpenSourceLicense version3OrLater,
        SortedSet<OpenSourceLicense> found)
    {
        // A grant notice ("... under the terms of the GNU General Public License as published by
        // the Free Software Foundation; either version 2 of the License, or (at your option) any
        // later version") rather than the license text itself. The license texts end with a
        // sample of such a notice, so a grant adds nothing when the text of that version is
        // already recognised.
        var index = t.IndexOf(grant, StringComparison.Ordinal);
        while (index >= 0)
        {
            var window = t.Substring(index, Math.Min(260, t.Length - index));
            var later = window.Contains("any later version", StringComparison.Ordinal);
            if (window.Contains("version 3", StringComparison.Ordinal))
            {
                if (!found.Contains(version3Only))
                {
                    found.Add(later ? version3OrLater : version3Only);
                }
            }
            else if (window.Contains("version 2", StringComparison.Ordinal))
            {
                if (version2Only.HasValue && !found.Contains(version2Only.Value))
                {
                    found.Add(later ? version2OrLater.Value : version2Only.Value);
                }
            }
            else if (window.Contains("version 1", StringComparison.Ordinal) && version1Only.HasValue && !found.Contains(version1Only.Value))
            {
                found.Add(later ? version1OrLater.Value : version1Only.Value);
            }

            index = t.IndexOf(grant, index + grant.Length, StringComparison.Ordinal);
        }
    }

    private static void Walk(string root, string directory, int depth, BundledLicenseScanOptions options, List<BundledLicenseFile> result)
    {
        IEnumerable<FileSystemInfo> entries;
        try
        {
            entries = new DirectoryInfo(directory).EnumerateFileSystemInfos().ToList();
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        foreach (var entry in entries)
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            if ((entry.Attributes & FileAttributes.Directory) != 0)
            {
                if (depth < options.MaxDepth && !SkippedDirectories.Contains(entry.Name))
                {
                    Walk(root, entry.FullName, depth + 1, options, result);
                }

                continue;
            }

            if (!IsLicenseFileName(entry.Name))
            {
                continue;
            }

            var file = (FileInfo)entry;
            var tooLarge = file.Length > options.MaxFileBytes;
            IReadOnlyList<OpenSourceLicense> licenses = Array.Empty<OpenSourceLicense>();
            SpdxLicenseExpression choice = null;
            if (!tooLarge)
            {
                try
                {
                    var text = File.ReadAllText(file.FullName, Encoding.UTF8);
                    licenses = IdentifyText(text);
                    choice = IdentifyChoice(text);
                }
                catch (IOException)
                {
                    // Listed as not recognised.
                }
                catch (UnauthorizedAccessException)
                {
                    // Listed as not recognised.
                }
            }

            result.Add(new BundledLicenseFile
            {
                RelativePath = Path.GetRelativePath(root, file.FullName).Replace('\\', '/'),
                FullPath = file.FullName,
                Length = file.Length,
                Licenses = licenses,
                ChoiceExpression = choice,
                WasTooLarge = tooLarge,
            });
        }
    }

    private static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var raw in text)
        {
            var c = raw switch
            {
                '\u2018' or '\u2019' => '\'',
                '\u201C' or '\u201D' => '"',
                _ => raw,
            };
            if (char.IsWhiteSpace(c) || c == '*' || c == '#' || c == '>' || c == '|')
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }
}
