using Portal.Domain;

namespace Portal.Application;

public static class EligibilityRules
{
    public static bool DegreeMatches(ApplicationCase item) =>
        string.Equals(item.Degree.Trim(), item.Opening.Degree.Trim(), StringComparison.OrdinalIgnoreCase);

    public static bool SemesterMatches(ApplicationCase item) =>
        item.Semester >= item.Opening.MinimumSemester;

    public static void Record(ApplicationCase item, DateTimeOffset now)
    {
        item.DegreeRulePassed = DegreeMatches(item);
        item.SemesterRulePassed = SemesterMatches(item);
        item.EligibilityCheckedAt = now;
    }

    public static string Summary(ApplicationCase item) =>
        $"Published degree ({item.Opening.Degree}): {(item.DegreeRulePassed == true ? "meets" : "review required")}. " +
        $"Minimum semester ({item.Opening.MinimumSemester}): {(item.SemesterRulePassed == true ? "meets" : "review required")}. " +
        "HR verifies skills and documents and records the final eligibility decision.";
}