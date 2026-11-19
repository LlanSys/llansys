using System.Text.Json.Serialization;

namespace LlanSys.Web.SharedKernel.Responses;

public sealed record AppResponse<T>
{
    [JsonConstructor]
    internal AppResponse(bool isSuccess, T? data, string? message, AppError? error)
    {
        IsSuccess = isSuccess;
        Data = data;
        Message = message;
        Error = error;
    }

    public bool IsSuccess
    {
        get;
    }

    public T? Data
    {
        get;
    }

    public string? Message
    {
        get;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AppError? Error
    {
        get;
    }

}
