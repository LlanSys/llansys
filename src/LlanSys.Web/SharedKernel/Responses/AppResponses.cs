namespace LlanSys.Web.SharedKernel.Responses;

public static class AppResponses
{
    public static AppResponse<T> Success<T>(T data, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new AppResponse<T>(true, data, message, null);
    }

    public static AppResponse<T> Failure<T>(AppError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new AppResponse<T>(false, default, error.Message, error);
    }
}
