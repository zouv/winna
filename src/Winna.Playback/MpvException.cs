namespace Winna.Playback;

public sealed class MpvException : Exception
{
    public MpvException(string message, int errorCode)
        : base(message)
    {
        ErrorCode = errorCode;
    }

    public MpvException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public int? ErrorCode { get; }
}
