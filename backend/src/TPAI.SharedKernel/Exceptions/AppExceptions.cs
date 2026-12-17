using Microsoft.AspNetCore.Http;

namespace TPAI.SharedKernel.Exceptions;

public abstract class AppException : Exception
{
    protected AppException(string code, string message, int statusCode, object? details = null)
        : base(message)
    {
        Code = code;
        StatusCode = statusCode;
        Details = details;
    }

    public string Code { get; }
    public int StatusCode { get; }
    public object? Details { get; }
}

public sealed class ValidationAppException : AppException
{
    public ValidationAppException(string message, object? details = null)
        : base("VALIDATION_ERROR", message, StatusCodes.Status400BadRequest, details) { }
}

public sealed class UnauthorizedAppException : AppException
{
    public UnauthorizedAppException(string message = "Authentication is required.")
        : base("UNAUTHORIZED", message, StatusCodes.Status401Unauthorized) { }
}

public sealed class ForbiddenAppException : AppException
{
    public ForbiddenAppException(string message = "You do not have permission to perform this action.")
        : base("FORBIDDEN", message, StatusCodes.Status403Forbidden) { }
}

public sealed class NotFoundAppException : AppException
{
    public NotFoundAppException(string code, string message)
        : base(code, message, StatusCodes.Status404NotFound) { }
}

public sealed class ConflictAppException : AppException
{
    public ConflictAppException(string code, string message, object? details = null)
        : base(code, message, StatusCodes.Status409Conflict, details) { }
}

public sealed class LockedAppException : AppException
{
    public LockedAppException(string code, string message, object? details = null)
        : base(code, message, StatusCodes.Status423Locked, details) { }
}
