using FluentValidation;
using LlanSys.Web.Application.Features.Blog.Admin.EditBlog;
using LlanSys.Web.Application.Features.Blog.Public.GetBlog;
using LlanSys.Web.Application.Features.Content.Common;
using LlanSys.Web.Application.Features.Industries.Admin.EditIndustries;
using LlanSys.Web.Application.Features.Industries.Public.GetIndustries;
using LlanSys.Web.Application.Features.Company.Admin.EditCompany;
using LlanSys.Web.Application.Features.Company.Public.GetCompany;
using LlanSys.Web.Application.Features.Legal.Admin.EditLegal;
using LlanSys.Web.Application.Features.Legal.Public.GetLegal;
using LlanSys.Web.Application.Features.Proof.Admin.EditProof;
using LlanSys.Web.Application.Features.Proof.Public.GetProof;
using LlanSys.Web.Application.Features.Leads.Admin.WorkLead;
using LlanSys.Web.Application.Features.Leads.Public.SubmitLead;
using LlanSys.Web.Application.Features.Products.Admin.SaveProduct;
using LlanSys.Web.Application.Features.Staff.Admin.ChangeStaffAccess;
using LlanSys.Web.Application.Features.Staff.Admin.GetStaff;
using LlanSys.Web.Application.Features.Staff.Admin.InviteStaff;
using LlanSys.Web.Application.Features.Staff.Admin.ManageRoles;
using LlanSys.Web.Application.Features.Staff.Public.AccountRecovery;
using LlanSys.Web.Application.Features.Products.Public.GetProductDetail;
using LlanSys.Web.Application.Features.Products.Public.GetProducts;
using LlanSys.Web.Application.Features.Trials.Admin.GetTrialRequests;
using LlanSys.Web.Application.Features.Trials.Admin.ProvisionTrial;
using LlanSys.Web.Application.Features.Trials.Admin.TransitionTrial;
using LlanSys.Web.Application.Features.Trials.Public.RequestTrial;

namespace LlanSys.Web.Application.Extensions;

public static class ApplicationServiceCollectionExtensions
{
    /// <summary>Registers each application operation explicitly, grouped by feature.</summary>
    public static IServiceCollection AddApplicationOperations(this IServiceCollection services)
    {
        // Products
        services.AddScoped<GetProducts>();
        services.AddScoped<GetProductDetail>();
        services.AddScoped<SaveProduct>();
        services.AddScoped<IValidator<ProductEditorModel>, ProductEditorValidator>();

        // Trials
        services.AddScoped<RequestTrial>();
        services.AddScoped<IValidator<RequestTrialRequest>, RequestTrialValidator>();
        services.AddScoped<GetTrialRequests>();
        services.AddScoped<TransitionTrial>();
        services.AddScoped<ProvisionTrial>();

        // Leads
        services.AddScoped<SubmitLead>();
        services.AddScoped<IValidator<SubmitLeadRequest>, SubmitLeadValidator>();
        services.AddScoped<WorkLead>();

        // Staff
        services.AddScoped<GetStaff>();
        services.AddScoped<InviteStaff>();
        services.AddScoped<ChangeStaffAccess>();
        services.AddScoped<ManageRoles>();
        services.AddScoped<AccountRecovery>();

        // Company content, legal pages, testimonials and case studies
        services.AddScoped<EditCompany>();
        services.AddScoped<GetCompany>();
        services.AddScoped<EditLegal>();
        services.AddScoped<GetLegal>();
        services.AddScoped<EditProof>();
        services.AddScoped<GetProof>();

        // Blog, industries, edit history and preview links
        services.AddScoped<EditBlog>();
        services.AddScoped<GetBlog>();
        services.AddScoped<EditIndustries>();
        services.AddScoped<GetIndustries>();
        services.AddScoped<ContentHistory>();
        services.AddSingleton<PreviewLinks>();

        return services;
    }
}
