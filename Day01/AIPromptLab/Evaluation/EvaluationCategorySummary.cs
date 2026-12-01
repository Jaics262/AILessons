using System.Globalization;

// Counts compared cases by the category assigned to each case id.
// A case result has no category of its own, so the caller assigns one.
// Only the four comparison groups are counted. An unmatched case stays out.
// TotalCases is the four classification counts added together.
// Categories are listed in ordinal order, so the same assignments produce the same report.
// The case-level comparison report appends this summary when categories are assigned.
// This summary does not apply the regression-gate policy and does not change its exit code.
public sealed class EvaluationCategorySummary
{
    private EvaluationCategorySummary(IReadOnlyList<EvaluationCategoryCounts> categories)
    {
        Categories = categories;
    }

    public IReadOnlyList<EvaluationCategoryCounts> Categories { get; }

    public string Report
    {
        get
        {
            if (Categories.Count == 0)
            {
                return "No compared cases.";
            }

            var blocks = new string[Categories.Count];
            for (var index = 0; index < Categories.Count; index++)
            {
                blocks[index] = Categories[index].Report;
            }

            return string.Join("\n\n", blocks);
        }
    }

    public override string ToString() => Report;

    public static EvaluationCategorySummary Summarize(
        EvaluationCaseComparison comparison,
        IReadOnlyDictionary<string, string> categoryByCaseId)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(categoryByCaseId);
        var assigned = Index(categoryByCaseId);
        var totals = new Dictionary<string, Counts>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Count(comparison.Regressions, assigned, totals, seen);
        Count(comparison.Improvements, assigned, totals, seen);
        Count(comparison.UnchangedPasses, assigned, totals, seen);
        Count(comparison.UnchangedFailures, assigned, totals, seen);

        var names = new List<string>(totals.Keys);
        names.Sort(StringComparer.Ordinal);
        var categories = new EvaluationCategoryCounts[names.Count];
        for (var index = 0; index < names.Count; index++)
        {
            var name = names[index];
            var counts = totals[name];
            categories[index] = new EvaluationCategoryCounts(
                name,
                counts.Regressions,
                counts.Improvements,
                counts.UnchangedPasses,
                counts.UnchangedFailures);
        }

        return new EvaluationCategorySummary(categories);
    }

    private static void Count(
        IReadOnlyList<EvaluationCaseMatch> matches,
        Dictionary<string, string> assigned,
        Dictionary<string, Counts> totals,
        HashSet<string> seen)
    {
        for (var index = 0; index < matches.Count; index++)
        {
            var match = matches[index] ?? throw new ArgumentException(
                "Cases cannot contain null values.",
                "comparison");
            if (!seen.Add(match.CaseId))
            {
                throw new ArgumentException(
                    $"The case '{match.CaseId}' is listed more than once.",
                    "comparison");
            }

            if (!assigned.TryGetValue(match.CaseId, out var category))
            {
                throw new ArgumentException(
                    $"The case '{match.CaseId}' has no category.",
                    "categoryByCaseId");
            }

            if (!totals.TryGetValue(category, out var counts))
            {
                counts = new Counts();
                totals.Add(category, counts);
            }

            switch (match.Classification)
            {
                case EvaluationCaseClassification.Regression:
                    counts.Regressions++;
                    break;
                case EvaluationCaseClassification.Improvement:
                    counts.Improvements++;
                    break;
                case EvaluationCaseClassification.UnchangedPass:
                    counts.UnchangedPasses++;
                    break;
                case EvaluationCaseClassification.UnchangedFailure:
                    counts.UnchangedFailures++;
                    break;
                default:
                    throw new InvalidOperationException("The case classification is not defined.");
            }
        }
    }

    private static Dictionary<string, string> Index(IReadOnlyDictionary<string, string> categoryByCaseId)
    {
        var assigned = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in categoryByCaseId)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                throw new ArgumentException(
                    "A case id cannot be null or blank.",
                    nameof(categoryByCaseId));
            }

            var caseId = pair.Key.Trim();
            if (string.IsNullOrWhiteSpace(pair.Value))
            {
                throw new ArgumentException(
                    $"The case '{caseId}' needs a category.",
                    nameof(categoryByCaseId));
            }

            if (!assigned.TryAdd(caseId, pair.Value.Trim()))
            {
                throw new ArgumentException(
                    $"The case '{caseId}' is listed more than once.",
                    nameof(categoryByCaseId));
            }
        }

        return assigned;
    }

    private sealed class Counts
    {
        public int Regressions { get; set; }

        public int Improvements { get; set; }

        public int UnchangedPasses { get; set; }

        public int UnchangedFailures { get; set; }
    }
}

// The four classification counts for one category.
// TotalCases is those counts added together, so it is the number of compared cases in the category.
public sealed class EvaluationCategoryCounts
{
    public EvaluationCategoryCounts(
        string category,
        int regressions,
        int improvements,
        int unchangedPasses,
        int unchangedFailures)
    {
        Category = RequireCategory(category);
        Regressions = RequireCount(regressions, nameof(regressions));
        Improvements = RequireCount(improvements, nameof(improvements));
        UnchangedPasses = RequireCount(unchangedPasses, nameof(unchangedPasses));
        UnchangedFailures = RequireCount(unchangedFailures, nameof(unchangedFailures));
        TotalCases = checked(Regressions + Improvements + UnchangedPasses + UnchangedFailures);
    }

    public string Category { get; }

    public int TotalCases { get; }

    public int Regressions { get; }

    public int Improvements { get; }

    public int UnchangedPasses { get; }

    public int UnchangedFailures { get; }

    public string Report
    {
        get
        {
            var lines = new[]
            {
                $"Category: {Category}",
                CountLine("  Total cases:", TotalCases),
                CountLine("  Regressions:", Regressions),
                CountLine("  Improvements:", Improvements),
                CountLine("  Unchanged passes:", UnchangedPasses),
                CountLine("  Unchanged failures:", UnchangedFailures)
            };
            return string.Join('\n', lines);
        }
    }

    public override string ToString() => Report;

    public int Count(EvaluationCaseClassification classification)
    {
        return classification switch
        {
            EvaluationCaseClassification.Regression => Regressions,
            EvaluationCaseClassification.Improvement => Improvements,
            EvaluationCaseClassification.UnchangedPass => UnchangedPasses,
            EvaluationCaseClassification.UnchangedFailure => UnchangedFailures,
            _ => throw new ArgumentOutOfRangeException(
                nameof(classification),
                "The case classification is not defined.")
        };
    }

    private static string RequireCategory(string category)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        return category.Trim();
    }

    private static int RequireCount(int count, string paramName)
    {
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, "A case count cannot be negative.");
        }

        return count;
    }

    private static string CountLine(string label, int count)
    {
        const int labelWidth = 21;
        return label.PadRight(labelWidth) + " " + count.ToString(CultureInfo.InvariantCulture);
    }
}
