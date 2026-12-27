using System.Text;

namespace Nuncio.Report;

/// <summary>One broken safety invariant, with just enough context to point at the report.</summary>
public sealed class SafetyViolation
{
    /// <summary>Code for an unknown lost count that does not name the objects it could not inspect.</summary>
    public const string LostIncompleteWithoutMissing = "lost-incomplete-without-missing";

    /// <summary>Code for a force-push or delete-ref without a preceding snapshot.</summary>
    public const string DestructiveWithoutSnapshot = "destructive-without-snapshot";

    /// <summary>Code for a divergence without any snapshot ref.</summary>
    public const string DivergenceWithoutSnapshot = "divergence-without-snapshot";

    /// <summary>Create a violation.</summary>
    /// <param name="code">Stable machine-readable code.</param>
    /// <param name="refName">Ref the violation is about, when it is about one.</param>
    /// <param name="platform">Platform the violation is about, when it is about one.</param>
    /// <param name="message">Human-readable explanation.</param>
    public SafetyViolation(string code, string? refName, string? platform, string message)
    {
        Code = code;
        Ref = refName;
        Platform = platform;
        Message = message;
    }

    /// <summary>Stable machine-readable code.</summary>
    public string Code { get; }

    /// <summary>Ref the violation is about, when it is about one.</summary>
    public string? Ref { get; }

    /// <summary>Platform the violation is about, when it is about one.</summary>
    public string? Platform { get; }

    /// <summary>Human-readable explanation.</summary>
    public string Message { get; }

    /// <inheritdoc />
    public override string ToString()
    {
        var where = new StringBuilder();
        if (!string.IsNullOrEmpty(Platform))
        {
            where.Append(' ').Append(Platform);
        }

        if (!string.IsNullOrEmpty(Ref))
        {
            where.Append(' ').Append(Ref);
        }

        return where.Length == 0
            ? $"{Code}: {Message}"
            : $"{Code}{where}: {Message}";
    }
}

/// <summary>Thrown by <see cref="Report.AssertSafe"/> when one or more invariants are broken.</summary>
public sealed class ReportSafetyException : Exception
{
    /// <summary>Create an exception from every violation found.</summary>
    /// <param name="violations">The broken invariants.</param>
    public ReportSafetyException(IReadOnlyList<SafetyViolation> violations)
        : base(BuildMessage(violations))
    {
        Violations = violations;
    }

    /// <summary>Every broken invariant found in the report.</summary>
    public IReadOnlyList<SafetyViolation> Violations { get; }

    private static string BuildMessage(IReadOnlyList<SafetyViolation> violations)
    {
        var builder = new StringBuilder("nuncio report violates its safety invariants:");
        foreach (var violation in violations)
        {
            builder.Append("\n  - ").Append(violation);
        }

        return builder.ToString();
    }
}
