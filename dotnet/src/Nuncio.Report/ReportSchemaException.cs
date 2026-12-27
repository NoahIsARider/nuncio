namespace Nuncio.Report;

/// <summary>The document is not a valid nuncio report, or does not match the frozen schema.</summary>
public class ReportSchemaException : Exception
{
    /// <summary>Create an exception with a message.</summary>
    /// <param name="message">What is wrong with the document.</param>
    public ReportSchemaException(string message)
        : base(message)
    {
    }

    /// <summary>Create an exception with a message and an underlying cause.</summary>
    /// <param name="message">What is wrong with the document.</param>
    /// <param name="innerException">The parser error that caused it.</param>
    public ReportSchemaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The document declares a schema version this package does not understand. Callers should
/// treat this as "unknown contract", not as a clean report.
/// </summary>
public sealed class UnsupportedReportVersionException : ReportSchemaException
{
    /// <summary>Create an exception for an unsupported version.</summary>
    /// <param name="version">The version found in the document.</param>
    public UnsupportedReportVersionException(int version)
        : base($"unsupported nuncio report schema version {version}; this package understands version {ReportJson.SupportedVersion}.")
    {
        Version = version;
    }

    /// <summary>The schema version found in the document.</summary>
    public int Version { get; }
}
