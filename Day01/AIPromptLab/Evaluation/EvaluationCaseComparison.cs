using System.Globalization;

// Classifies cases that appear in both an earlier run and a later run.
// A case is matched by EvaluationCaseResult.CaseId, compared ordinally.
// The position of a case in either list does not decide the match.
// Regression: the baseline passed and the candidate failed.
// Improvement: the baseline failed and the candidate passed.
// Unchanged pass: both passed. Unchanged failure: both failed.
// A case id that appears on only one side is unmatched. Its missing outcome stays unknown.
// Unknown is not a pass and not a failure, so it is not put in one of the four groups.
// The evaluation pipeline and a saved snapshot reject a repeated case id.
// This comparison rejects one too, because two outcomes for one id cannot be classified.
// An empty run has no cases. It is still a run, and every case on the other side is unmatched.
// A null case is invalid. It is not scored as a pass or a failure.
// Report lists the four classification counts. Unmatched cases stay out of those counts.
// When the caller assigns a category to each case, that same report appends the category summary.
// The summary is diagnostic. This comparison does not apply the regression-gate policy and does not change its exit code.
public sealed class EvaluationCaseComparison
{
    private EvaluationCaseComparison(
        IReadOnlyList<EvaluationCaseMatch> regressions,
        IReadOnlyList<EvaluationCaseMatch> improvements,
        IReadOnlyList<EvaluationCaseMatch> unchangedPasses,
        IReadOnlyList<EvaluationCaseMatch> unchangedFailures,
        IReadOnlyList<EvaluationUnmatchedCase> unmatchedBaselineCases,
        IReadOnlyList<EvaluationUnmatchedCase> unmatchedCandidateCases,
        EvaluationCategorySummary? categorySummary = null)
    {
        Regressions = regressions;
        Improvements = improvements;
        UnchangedPasses = unchangedPasses;
        UnchangedFailures = unchangedFailures;
        UnmatchedBaselineCases = unmatchedBaselineCases;
        UnmatchedCandidateCases = unmatchedCandidateCases;
        CategorySummary = categorySummary;
    }

    public IReadOnlyList<EvaluationCaseMatch> Regressions { get; }

    public IReadOnlyList<EvaluationCaseMatch> Improvements { get; }

    public IReadOnlyList<EvaluationCaseMatch> UnchangedPasses { get; }

    public IReadOnlyList<EvaluationCaseMatch> UnchangedFailures { get; }

    public IReadOnlyList<EvaluationUnmatchedCase> UnmatchedBaselineCases { get; }

    public IReadOnlyList<EvaluationUnmatchedCase> UnmatchedCandidateCases { get; }

    public EvaluationCategorySummary? CategorySummary { get; }

    public string Report
    {
        get
        {
            const string title = "Case-level comparison";
            var lines = new[]
            {
                title,
                new string('-', title.Length),
                CountLine("Regressions:", Regressions.Count),
                CountLine("Improvements:", Improvements.Count),
                CountLine("Unchanged passes:", UnchangedPasses.Count),
                CountLine("Unchanged failures:", UnchangedFailures.Count)
            };
            var report = string.Join('\n', lines);
            if (CategorySummary is null)
            {
                return report;
            }

            return report + "\n\n" + CategorySummary.Report;
        }
    }

    public override string ToString() => Report;

    public static EvaluationCaseClassification Classify(bool baselinePassed, bool candidatePassed)
    {
        if (baselinePassed && candidatePassed)
        {
            return EvaluationCaseClassification.UnchangedPass;
        }

        if (baselinePassed)
        {
            return EvaluationCaseClassification.Regression;
        }

        if (candidatePassed)
        {
            return EvaluationCaseClassification.Improvement;
        }

        return EvaluationCaseClassification.UnchangedFailure;
    }

    public static EvaluationCaseComparison Compare(
        IReadOnlyList<EvaluationCaseResult> baseline,
        IReadOnlyList<EvaluationCaseResult> candidate)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(candidate);
        var candidateById = Index(candidate, nameof(candidate));
        var regressions = new List<EvaluationCaseMatch>();
        var improvements = new List<EvaluationCaseMatch>();
        var unchangedPasses = new List<EvaluationCaseMatch>();
        var unchangedFailures = new List<EvaluationCaseMatch>();
        var unmatchedBaseline = new List<EvaluationUnmatchedCase>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < baseline.Count; index++)
        {
            var item = RequireCase(baseline, index, nameof(baseline));
            if (!seen.Add(item.CaseId))
            {
                throw new ArgumentException(
                    $"The case '{item.CaseId}' is listed more than once.",
                    nameof(baseline));
            }

            if (!candidateById.TryGetValue(item.CaseId, out var other))
            {
                unmatchedBaseline.Add(new EvaluationUnmatchedCase(item.CaseId, item.Passed, null));
                continue;
            }

            var match = new EvaluationCaseMatch(item.CaseId, item.Passed, other.Passed);
            switch (match.Classification)
            {
                case EvaluationCaseClassification.Regression:
                    regressions.Add(match);
                    break;
                case EvaluationCaseClassification.Improvement:
                    improvements.Add(match);
                    break;
                case EvaluationCaseClassification.UnchangedPass:
                    unchangedPasses.Add(match);
                    break;
                case EvaluationCaseClassification.UnchangedFailure:
                    unchangedFailures.Add(match);
                    break;
                default:
                    throw new InvalidOperationException("The case classification is not defined.");
            }
        }

        var unmatchedCandidate = new List<EvaluationUnmatchedCase>();
        for (var index = 0; index < candidate.Count; index++)
        {
            var item = candidate[index];
            if (!seen.Contains(item.CaseId))
            {
                unmatchedCandidate.Add(new EvaluationUnmatchedCase(item.CaseId, null, item.Passed));
            }
        }

        return new EvaluationCaseComparison(
            regressions,
            improvements,
            unchangedPasses,
            unchangedFailures,
            unmatchedBaseline,
            unmatchedCandidate);
    }

    public static EvaluationCaseComparison Compare(
        IReadOnlyList<EvaluationCaseResult> baseline,
        IReadOnlyList<EvaluationCaseResult> candidate,
        IReadOnlyDictionary<string, string> categoryByCaseId)
    {
        var comparison = Compare(baseline, candidate);
        return comparison.WithCategorySummary(
            EvaluationCategorySummary.Summarize(comparison, categoryByCaseId));
    }

    private EvaluationCaseComparison WithCategorySummary(EvaluationCategorySummary categorySummary)
    {
        ArgumentNullException.ThrowIfNull(categorySummary);
        return new EvaluationCaseComparison(
            Regressions,
            Improvements,
            UnchangedPasses,
            UnchangedFailures,
            UnmatchedBaselineCases,
            UnmatchedCandidateCases,
            categorySummary);
    }

    private static Dictionary<string, EvaluationCaseResult> Index(
        IReadOnlyList<EvaluationCaseResult> cases,
        string paramName)
    {
        var indexed = new Dictionary<string, EvaluationCaseResult>(StringComparer.Ordinal);
        for (var index = 0; index < cases.Count; index++)
        {
            var item = RequireCase(cases, index, paramName);
            if (!indexed.TryAdd(item.CaseId, item))
            {
                throw new ArgumentException(
                    $"The case '{item.CaseId}' is listed more than once.",
                    paramName);
            }
        }

        return indexed;
    }

    private static string CountLine(string label, int count)
    {
        const int labelWidth = 19;
        return label.PadRight(labelWidth) + " " + count.ToString(CultureInfo.InvariantCulture);
    }

    private static EvaluationCaseResult RequireCase(
        IReadOnlyList<EvaluationCaseResult> cases,
        int index,
        string paramName)
    {
        return cases[index] ?? throw new ArgumentException(
            "Cases cannot contain null values.",
            paramName);
    }
}

// One case that was scored in both runs.
// Classification follows the two pass or fail outcomes. It is not stored independently of them.
public sealed class EvaluationCaseMatch
{
    public EvaluationCaseMatch(string caseId, bool baselinePassed, bool candidatePassed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caseId);
        CaseId = caseId.Trim();
        BaselinePassed = baselinePassed;
        CandidatePassed = candidatePassed;
        Classification = EvaluationCaseComparison.Classify(baselinePassed, candidatePassed);
    }

    public string CaseId { get; }

    public bool BaselinePassed { get; }

    public bool CandidatePassed { get; }

    public EvaluationCaseClassification Classification { get; }
}

// A case id scored on only one side.
// The missing outcome is null. Null is unknown, so this case is not a pass, a failure,
// a regression, or an improvement.
public sealed class EvaluationUnmatchedCase
{
    public EvaluationUnmatchedCase(string caseId, bool? baselinePassed, bool? candidatePassed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caseId);
        if (baselinePassed is null == candidatePassed is null)
        {
            throw new ArgumentException(
                "An unmatched case has one recorded outcome and one unknown outcome.",
                nameof(baselinePassed));
        }

        CaseId = caseId.Trim();
        BaselinePassed = baselinePassed;
        CandidatePassed = candidatePassed;
    }

    public string CaseId { get; }

    public bool? BaselinePassed { get; }

    public bool? CandidatePassed { get; }
}
