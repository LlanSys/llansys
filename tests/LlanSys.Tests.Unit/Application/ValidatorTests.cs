using LlanSys.Web.Application.Features.Products.Admin.SaveProduct;
using LlanSys.Web.Application.Features.Trials.Public.RequestTrial;

namespace LlanSys.Tests.Unit.Application;

public sealed class ValidatorTests
{
    [Fact]
    public void ValidTrialRequestPasses()
    {
        var result = new RequestTrialValidator().Validate(ValidTrial());

        Assert.True(result.IsValid);
    }

    [Fact]
    public void FreeTrialNeedsTermsAccepted()
    {
        var request = ValidTrial();
        request.AcceptTerms = false;

        Assert.False(new RequestTrialValidator().Validate(request).IsValid);
    }

    [Fact]
    public void SalesRequestDoesNotNeedTermsAccepted()
    {
        var request = ValidTrial();
        request.AcceptTerms = false;
        request.Source = LlanSys.Web.Domain.Features.Trials.TrialSource.Sales;

        Assert.True(new RequestTrialValidator().Validate(request).IsValid);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    public void TrialRequestNeedsAValidEmail(string email)
    {
        var request = ValidTrial();
        request.ContactEmail = email;

        Assert.False(new RequestTrialValidator().Validate(request).IsValid);
    }

    [Theory]
    [InlineData("0712 345 678", true)]
    [InlineData("+254712345678", true)]
    [InlineData("call me", false)]
    [InlineData("12", false)]
    public void TrialRequestPhoneIsOptionalButMustLookLikeAPhone(string phone, bool valid)
    {
        var request = ValidTrial();
        request.ContactPhone = phone;

        Assert.Equal(valid, new RequestTrialValidator().Validate(request).IsValid);
    }

    [Fact]
    public void ProductEditorRejectsBadSlugAndColour()
    {
        var model = ValidProduct();
        model.Slug = "Llan Pay";
        model.AccentColor = "green";

        var errors = new ProductEditorValidator().Validate(model).Errors.Select(e => e.PropertyName).ToList();

        Assert.Contains(nameof(ProductEditorModel.Slug), errors);
        Assert.Contains(nameof(ProductEditorModel.AccentColor), errors);
    }

    [Fact]
    public void ProductEditorRequiresNamedRows()
    {
        var model = ValidProduct();
        model.Features.Add(new ProductEditorModel.FeatureRow());
        model.Faqs.Add(new ProductEditorModel.FaqRow { Question = "Why?" });

        var result = new ProductEditorValidator().Validate(model);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == "Every feature needs a title.");
        Assert.Contains(result.Errors, e => e.ErrorMessage == "Every FAQ needs an answer.");
    }

    [Fact]
    public void ValidProductPasses()
    {
        Assert.True(new ProductEditorValidator().Validate(ValidProduct()).IsValid);
    }

    private static RequestTrialRequest ValidTrial()
    {
        return new RequestTrialRequest
        {
            ProductSlug = "llaned",
            CompanyName = "Test College",
            ContactName = "Jane",
            ContactEmail = "jane@example.test",
            AcceptTerms = true
        };
    }

    private static ProductEditorModel ValidProduct()
    {
        return new ProductEditorModel
        {
            Slug = "llanpay",
            Name = "LlanPay",
            Tagline = "Tagline",
            Summary = "Summary",
            ProblemStatement = "Problem",
            Audience = "Audience",
            AccentColor = "#059669"
        };
    }
}
