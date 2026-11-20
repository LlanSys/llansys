namespace LlanSys.Web.Application.Features.Demos.Public.LlanEdDemo;

public sealed record RubricQuestion(int Number, string Prompt, int MaxMarks, IReadOnlyList<string> Criteria);

public sealed class DemoScript(string student, string admission, IReadOnlyList<int> suggested, IReadOnlyList<string> feedback, bool lowConfidence)
{
    public string Student { get; } = student;
    public string Admission { get; } = admission;
    public IReadOnlyList<int> Suggested { get; } = suggested;
    public int[] Final { get; } = [.. suggested];
    public IReadOnlyList<string> Feedback { get; } = feedback;
    public bool LowConfidence { get; } = lowConfidence;

    public bool Confirmed
    {
        get; set;
    }

    public int Total => Final.Sum();
}

/// <summary>Fictional class and scripts for the public LlanEd demo. All names are invented.</summary>
public static class LlanEdDemoData
{
    public const string Course = "BCM 210 · Principles of Marketing · CAT 1";

    public static IReadOnlyList<RubricQuestion> Rubric
    {
        get;
    } =
    [
        new(1, "Define the marketing mix and explain each of the 4 Ps.", 8, ["Correct definition (2)", "Each P explained with an example (6)"]),
        new(2, "Distinguish between market segmentation and targeting.", 6, ["Segmentation defined (2)", "Targeting defined (2)", "Clear contrast (2)"]),
        new(3, "Apply the product life cycle to M-Pesa in Kenya.", 6, ["Stages named (2)", "Applied to the case with evidence (4)"])
    ];

    public static int MaxTotal => Rubric.Sum(q => q.MaxMarks);

    public static List<DemoScript> CreateScripts()
    {
        return [
        new("Achieng Otieno", "BCM/0412/23", [8, 5, 5], ["Excellent, well-illustrated 4 Ps.", "Good contrast; add an example of a target segment.", "Strong use of M-Pesa growth evidence."], false),
        new("Brian Kiprotich", "BCM/0388/23", [6, 4, 3], ["Place and promotion lack examples.", "Targeting definition is incomplete.", "Stages named but not linked to M-Pesa's history."], false),
        new("Cynthia Wanjiru", "BCM/0450/23", [7, 6, 4], ["Price example is generic — use a Kenyan product.", "Full marks: clear and concise.", "Maturity stage needs evidence (e.g. subscriber numbers)."], false),
        new("David Mutua", "BCM/0397/23", [3, 2, 2], ["Only two Ps explained.", "Segmentation and targeting treated as the same thing.", "Life-cycle stages missing; revisit lecture 4."], true),
        new("Esther Nyambura", "BCM/0421/23", [8, 6, 6], ["Model answer.", "Model answer.", "Insightful link to Fuliza as an extension strategy."], false),
        new("Felix Omondi", "BCM/0433/23", [5, 3, 4], ["Definition missing.", "Contrast unclear.", "Good application, but name the decline risks."], true)
    ];
    }
}
