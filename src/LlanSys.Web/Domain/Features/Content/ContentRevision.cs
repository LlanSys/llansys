namespace LlanSys.Web.Domain.Features.Content;

/// <summary>
/// A saved copy of a piece of content (blog post, industry, case study, product) as it was after one save.
/// Append-only; the oldest copies beyond <see cref="KeepPerItem"/> are pruned.
/// </summary>
public sealed class ContentRevision
{
    public const int KeepPerItem = 50;

    private ContentRevision()
    {
    }

    public Guid Id
    {
        get; private set;
    }

    /// <summary>One of <see cref="ContentTypes"/>.</summary>
    public string ContentType { get; private set; } = string.Empty;

    public Guid ContentId
    {
        get; private set;
    }

    /// <summary>1, 2, 3… per item.</summary>
    public int Number
    {
        get; private set;
    }

    /// <summary>The editor's model as JSON, so a revision can be loaded back into the editor.</summary>
    public string Snapshot { get; private set; } = "{}";

    /// <summary>Short label shown in the list, e.g. the title at the time.</summary>
    public string Label { get; private set; } = string.Empty;

    public string? Note
    {
        get; private set;
    }

    public string SavedBy { get; private set; } = string.Empty;

    public DateTimeOffset SavedAt
    {
        get; private set;
    }

    public static ContentRevision Create(string contentType, Guid contentId, int number, string snapshot, string label, string? note, string savedBy, DateTimeOffset savedAt)
    {
        return new()
        {
            Id = Guid.CreateVersion7(),
            ContentType = contentType,
            ContentId = contentId,
            Number = number,
            Snapshot = snapshot,
            Label = label.Length > 200 ? label[..200] : label,
            Note = note,
            SavedBy = savedBy,
            SavedAt = savedAt
        };
    }
}

public static class ContentTypes
{
    public const string BlogPost = "blog-post";
    public const string Industry = "industry";
    public const string CaseStudy = "case-study";
    public const string Product = "product";
}
