using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CodeBrix.RustTools.Tests.Helpers;

namespace CodeBrix.RustTools.Tests.Vendoring;

/// <summary>
/// Writes crate folders shaped like the ones cargo vendor produces (Cargo.toml, files and a
/// .cargo-checksum.json with real SHA-256 values) into a sandbox.
/// </summary>
internal static class FakeVendorFolder
{
    public static string Checksum(string name, string version) => Hash("archive of " + name + " " + version);

    public static string AddCrate(SampleSandbox sandbox, string vendor, string name, string version, string directoryName = null, IDictionary<string, string> extraFiles = null)
    {
        var folder = Path.Combine(vendor, directoryName ?? name);
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Cargo.toml"] = $"[package]\nname = \"{name}\"\nversion = \"{version}\"\nedition = \"2021\"\n",
            ["src/lib.rs"] = "pub fn answer() -> u32 { 42 }\n",
        };
        if (extraFiles != null)
        {
            foreach (var pair in extraFiles)
            {
                files[pair.Key] = pair.Value;
            }
        }

        foreach (var pair in files)
        {
            sandbox.WriteFile(Path.Combine(folder, pair.Key), pair.Value);
        }

        var entries = string.Join(",", files.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"\"{f.Key}\":\"{Hash(f.Value)}\""));
        sandbox.WriteFile(Path.Combine(folder, ".cargo-checksum.json"), $"{{\"files\":{{{entries}}},\"package\":\"{Checksum(name, version)}\"}}");
        return Path.Combine(sandbox.Directory, folder);
    }

    public static string LockText(params (string Name, string Version)[] packages)
    {
        var builder = new StringBuilder("version = 4\n\n[[package]]\nname = \"app\"\nversion = \"0.1.0\"\n");
        foreach (var (name, version) in packages)
        {
            builder.Append("\n[[package]]\nname = \"").Append(name).Append("\"\nversion = \"").Append(version)
                .Append("\"\nsource = \"registry+https://github.com/rust-lang/crates.io-index\"\nchecksum = \"").Append(Checksum(name, version)).Append("\"\n");
        }

        return builder.ToString();
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}
