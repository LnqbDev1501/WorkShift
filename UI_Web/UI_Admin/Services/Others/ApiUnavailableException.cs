namespace UI_Admin.Services;

/// <summary>
/// Raised when the WorkShift backend API cannot be reached or times out.
/// </summary>
public sealed class ApiUnavailableException : Exception
{
    public ApiUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
