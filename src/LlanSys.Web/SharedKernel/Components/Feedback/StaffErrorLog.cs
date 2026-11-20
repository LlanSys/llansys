namespace LlanSys.Web.SharedKernel.Components.Feedback;

internal static partial class StaffErrorLog
{
    [LoggerMessage(
        EventId = 5001,
        Level = LogLevel.Error,
        Message = "Unhandled error on an admin page. Reference {Reference}")]
    public static partial void Unhandled(ILogger logger, Exception exception, string reference);
}
