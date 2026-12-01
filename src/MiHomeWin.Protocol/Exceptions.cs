namespace MiHomeWin.Protocol;

/// <summary>
/// Base exception for all Mi Home protocol errors.
/// </summary>
public class MiHomeException : Exception
{
    public MiHomeException(string message) : base(message) { }
    public MiHomeException(string message, Exception? innerException) : base(message, innerException) { }
}

/// <summary>
/// Underlying HTTP, TLS, or network connectivity failure.
/// </summary>
public class MiHomeNetworkException : MiHomeException
{
    public MiHomeNetworkException(string message) : base(message) { }
    public MiHomeNetworkException(string message, Exception? innerException) : base(message, innerException) { }
}

/// <summary>
/// Authentication or authorization error (expired serviceToken, HTTP 403, missing credentials).
/// </summary>
public class MiHomeAuthException : MiHomeException
{
    public MiHomeAuthException(string message) : base(message) { }
    public MiHomeAuthException(string message, Exception? innerException) : base(message, innerException) { }
}

/// <summary>
/// Wire-level protocol failure (invalid Base64, RC4 decryption error, malformed GZIP or JSON).
/// </summary>
public class MiHomeProtocolException : MiHomeException
{
    public MiHomeProtocolException(string message) : base(message) { }
    public MiHomeProtocolException(string message, Exception? innerException) : base(message, innerException) { }
}

/// <summary>
/// Error returned by a Xiaomi device or MIoT service with a non-zero error code.
/// </summary>
public class MiHomeDeviceException : MiHomeException
{
    public int Code { get; }

    public MiHomeDeviceException(int code, string message)
        : base($"Device error {code}: {message}")
    {
        Code = code;
    }
}
