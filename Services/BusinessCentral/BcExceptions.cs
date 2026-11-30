namespace student_portal_api_cs.Services.BusinessCentral;

/// <summary>
/// A problem our AL code reported ON PURPOSE: a validation error, "student not found", or an
/// edit conflict. The message is safe to show to the user.
/// </summary>
public sealed class BcBusinessException : Exception
{
    public BcBusinessException(string code, string message, IReadOnlyDictionary<string, string> fields)
        : base(message)
    {
        Code = code;
        Fields = fields;
    }

    /// <summary>VALIDATION_ERROR, NOT_FOUND, CONFLICT or BAD_REQUEST.</summary>
    public string Code { get; }

    /// <summary>Messages per field, keyed by the JSON name (for example "firstName").</summary>
    public IReadOnlyDictionary<string, string> Fields { get; }

    public bool IsNotFound => Code == "NOT_FOUND";
    public bool IsConflict => Code == "CONFLICT";
}

/// <summary>
/// Something went wrong reaching or understanding Business Central itself: it is down, the
/// password is wrong, it answered with a SOAP fault, and so on. The details are for the log
/// only. Never show them to the user.
/// </summary>
public sealed class BcUpstreamException : Exception
{
    public BcUpstreamException(string kind, string detail, Exception? inner = null)
        : base($"{kind}: {detail}", inner)
    {
        Kind = kind;
        Detail = detail;
    }

    /// <summary>"unavailable", "timeout", "auth", "fault" or "protocol".</summary>
    public string Kind { get; }

    public string Detail { get; }
}