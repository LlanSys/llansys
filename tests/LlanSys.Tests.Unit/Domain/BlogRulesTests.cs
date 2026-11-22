using LlanSys.Web.Application.Features.Blog.Admin.EditBlog;
using LlanSys.Web.Domain.Features.Blog;
using LlanSys.Web.Domain.Features.Industries;

namespace LlanSys.Tests.Unit.Domain;

public sealed class BlogRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 22, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("Schools", "schools")]
    [InlineData("  M-Pesa ", "m-pesa")]
    [InlineData("Health & Pharmacy", "health-pharmacy")]
    [InlineData("--", "")]
    public void TagsAreNormalisedForAddresses(string input, string expected)
    {
        Assert.Equal(expected, BlogPost.NormaliseTag(input));
    }

    [Fact]
    public void TagListDropsEmptiesAndDuplicates()
    {
        Assert.Equal(["schools", "m-pesa"], EditBlog.ParseTags("Schools, m-pesa, , SCHOOLS,"));
    }

    [Fact]
    public void FirstPublicationDateIsKeptWhenRepublished()
    {
        var post = BlogPost.Create();
        post.SetPublished(true, Now);
        post.SetPublished(false, Now.AddDays(1));
        post.SetPublished(true, Now.AddDays(2));

        Assert.True(post.IsPublished);
        Assert.Equal(Now, post.PublishedAt);

        var industry = Industry.Create();
        industry.SetPublished(false, Now);
        Assert.Null(industry.PublishedAt);
    }
}
