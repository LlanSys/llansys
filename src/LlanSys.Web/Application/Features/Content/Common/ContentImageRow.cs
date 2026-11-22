namespace LlanSys.Web.Application.Features.Content.Common;

/// <summary>An image in a content editor: the upload plus its alt text and caption.</summary>
public sealed class ContentImageRow
{
    public Guid MediaId
    {
        get; set;
    }

    public string Url { get; set; } = string.Empty;

    public string Alt { get; set; } = string.Empty;

    public string? Caption
    {
        get; set;
    }
}
