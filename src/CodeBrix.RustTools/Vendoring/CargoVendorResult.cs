using System;

namespace CodeBrix.RustTools.Vendoring;

/// <summary>
/// The outcome of a <c>cargo vendor</c> run.
/// </summary>
public sealed class CargoVendorResult
{
    /// <summary>True when cargo exited with code 0.</summary>
    public bool Success { get; init; }

    /// <summary>cargo's exit code.</summary>
    public int ExitCode { get; init; }

    /// <summary>The full path of the vendor folder.</summary>
    public string VendorDirectory { get; init; } = string.Empty;

    /// <summary>The source-replacement configuration cargo printed (TOML for
    /// <c>.cargo/config.toml</c>); empty when the run failed.</summary>
    public string SourceConfig { get; init; } = string.Empty;

    /// <summary>cargo's standard error text (its progress and any error).</summary>
    public string StandardError { get; init; } = string.Empty;

    /// <summary>The first <c>error</c> line of <see cref="StandardError"/>, or <c>null</c>.</summary>
    public string ErrorMessage { get; init; }

    /// <summary>The command line that was run.</summary>
    public string CommandLine { get; init; } = string.Empty;

    /// <summary>How long cargo ran.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>True when cargo was stopped because it ran longer than the timeout.</summary>
    public bool TimedOut { get; init; }

    /// <inheritdoc />
    public override string ToString() => Success ? $"vendored to {VendorDirectory}" : $"cargo vendor failed (exit code {ExitCode}): {ErrorMessage}";
}
