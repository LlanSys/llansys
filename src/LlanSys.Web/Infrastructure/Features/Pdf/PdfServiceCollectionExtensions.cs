using QuestPDF.Infrastructure;

namespace LlanSys.Web.Infrastructure.Features.Pdf;

public static class PdfServiceCollectionExtensions
{
    /// <summary>QuestPDF (Community license) and the PDF renderers built on it.</summary>
    public static IServiceCollection AddPdf(this IServiceCollection services)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        services.AddSingleton<LegalPdfRenderer>();
        return services;
    }
}
