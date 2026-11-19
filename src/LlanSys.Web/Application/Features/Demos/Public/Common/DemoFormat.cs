using System.Globalization;

namespace LlanSys.Web.Application.Features.Demos.Public.Common;

public static class DemoFormat
{
    public static string Kes(decimal amount)
    {
        return "KES " + amount.ToString("N0", CultureInfo.InvariantCulture);
    }
}
