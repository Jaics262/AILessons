namespace AIPromptLab.Tests;

public sealed class EvaluationCaseComparisonTests
{
    [Fact]
    public void Compare_classifies_each_matching_case_by_its_pass_or_fail()
    {
        var baseline = new[]
        {
            Case("CASE-001", passed: true),
            Case("CASE-002", passed: true),
            Case("CASE-003", passed: false),
            Case("CASE-004", passed: false)
        };
        var candidate = new[]
        {
            Case("CASE-004", passed: false),
            Case("CASE-002", passed: false),
            Case("CASE-001", passed: true),
            Case("CASE-003", passed: true)
        };

        var comparison = EvaluationCaseComparison.Compare(baseline, candidate);

        Assert.Equal(["CASE-002"], Ids(comparison.Regressions));
        Assert.Equal(["CASE-003"], Ids(comparison.Improvements));
        Assert.Equal(["CASE-001"], Ids(comparison.UnchangedPasses));
        Assert.Equal(["CASE-004"], Ids(comparison.UnchangedFailures));
        Assert.Equal(EvaluationCaseClassification.Regression, comparison.Regressions[0].Classification);
        Assert.True(comparison.Regressions[0].BaselinePassed);
        Assert.False(comparison.Regressions[0].CandidatePassed);
        Assert.Equal(EvaluationCaseClassification.Improvement, comparison.Improvements[0].Classification);
        Assert.False(comparison.Improvements[0].BaselinePassed);
        Assert.True(comparison.Improvements[0].CandidatePassed);
        Assert.Equal(EvaluationCaseClassification.UnchangedPass, comparison.UnchangedPasses[0].Classification);
        Assert.Equal(EvaluationCaseClassification.UnchangedFailure, comparison.UnchangedFailures[0].Classification);
        Assert.Null(comparison.CategorySummary);
        Assert.Equal(ExpectedSummary, comparison.Report);
        Assert.Equal(comparison.Report, comparison.ToString());
        Assert.DoesNotContain('\r', comparison.Report);
        Assert.DoesNotContain("Category:", comparison.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void Report_appends_the_category_summary_after_the_case_counts()
    {
        var baseline = new[]
        {
            Case("CASE-001", passed: true),
            Case("CASE-002", passed: true),
            Case("CASE-003", passed: false),
            Case("CASE-004", passed: false)
        };
        var candidate = new[]
        {
            Case("CASE-004", passed: false),
            Case("CASE-002", passed: false),
            Case("CASE-001", passed: true),
            Case("CASE-003", passed: true)
        };
        var categories = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CASE-002"] = "Retrieval",
            ["CASE-001"] = "Retrieval",
            ["CASE-004"] = "Groundedness",
            ["CASE-003"] = "Groundedness"
        };

        var comparison = EvaluationCaseComparison.Compare(baseline, candidate);
        var categorized = EvaluationCaseComparison.Compare(baseline, candidate, categories);

        Assert.Equal(["CASE-002"], Ids(categorized.Regressions));
        Assert.Equal(["CASE-003"], Ids(categorized.Improvements));
        Assert.Equal(["CASE-001"], Ids(categorized.UnchangedPasses));
        Assert.Equal(["CASE-004"], Ids(categorized.UnchangedFailures));
        Assert.Equal(["Groundedness", "Retrieval"], categorized.CategorySummary!.Categories.Select(item => item.Category).ToArray());
        Assert.Equal(0, categorized.CategorySummary.Categories[0].Regressions);
        Assert.Equal(1, categorized.CategorySummary.Categories[0].Improvements);
        Assert.Equal(1, categorized.CategorySummary.Categories[0].UnchangedFailures);
        Assert.Equal(2, categorized.CategorySummary.Categories[0].TotalCases);
        Assert.Equal(1, categorized.CategorySummary.Categories[1].Regressions);
        Assert.Equal(1, categorized.CategorySummary.Categories[1].UnchangedPasses);
        Assert.Equal(2, categorized.CategorySummary.Categories[1].TotalCases);
        Assert.Equal(comparison.Report + "\n\n" + categorized.CategorySummary.Report, categorized.Report);
        Assert.Equal(
            string.Join(
                '\n',
                ExpectedSummary,
                "",
                "Category: Groundedness",
                "  Total cases:        2",
                "  Regressions:        0",
                "  Improvements:       1",
                "  Unchanged passes:   0",
                "  Unchanged failures: 1",
                "",
                "Category: Retrieval",
                "  Total cases:        2",
                "  Regressions:        1",
                "  Improvements:       0",
                "  Unchanged passes:   1",
                "  Unchanged failures: 0"),
            categorized.Report);
        Assert.Equal(categorized.Report, categorized.ToString());
        Assert.DoesNotContain('\r', categorized.Report);
    }

    [Fact]
    public void Report_keeps_the_category_summary_empty_when_the_evaluation_has_no_cases()
    {
        var baseline = EvaluationPipeline.Evaluate([]);
        var candidate = EvaluationPipeline.Evaluate([]);

        var categorized = EvaluationCaseComparison.Compare(
            baseline.Results,
            candidate.Results,
            new Dictionary<string, string>());

        Assert.Empty(categorized.Regressions);
        Assert.Empty(categorized.CategorySummary!.Categories);
        Assert.Equal(
            string.Join(
                '\n',
                "Case-level comparison",
                "---------------------",
                "Regressions:        0",
                "Improvements:       0",
                "Unchanged passes:   0",
                "Unchanged failures: 0",
                "",
                "No compared cases."),
            categorized.Report);
    }

    [Fact]
    public void Compare_rejects_an_invalid_category_without_changing_the_case_counts()
    {
        var baseline = new[] { Case("CASE-001", passed: true), Case("CASE-002", passed: false) };
        var candidate = new[] { Case("CASE-001", passed: false), Case("CASE-002", passed: true) };
        var counted = EvaluationCaseComparison.Compare(baseline, candidate);

        var missing = Assert.Throws<ArgumentException>(() =>
            EvaluationCaseComparison.Compare(
                baseline,
                candidate,
                new Dictionary<string, string> { ["CASE-001"] = "Retrieval" }));
        var missingMap = Assert.Throws<ArgumentNullException>(() =>
            EvaluationCaseComparison.Compare(baseline, candidate, null!));

        Assert.Equal("categoryByCaseId", missing.ParamName);
        Assert.Contains("CASE-002", missing.Message, StringComparison.Ordinal);
        Assert.Contains("has no category", missing.Message, StringComparison.Ordinal);
        Assert.Equal("categoryByCaseId", missingMap.ParamName);
        Assert.Equal(["CASE-001"], Ids(counted.Regressions));
        Assert.Equal(["CASE-002"], Ids(counted.Improvements));
        Assert.Null(counted.CategorySummary);
    }

    [Fact]
    public void Report_keeps_unmatched_cases_out_of_the_classification_counts()
    {
        var comparison = EvaluationCaseComparison.Compare(
            [Case("CASE-001", passed: true), Case("CASE-009", passed: true)],
            [Case("CASE-002", passed: false)]);

        Assert.Empty(comparison.Regressions);
        Assert.Empty(comparison.Improvements);
        Assert.Empty(comparison.UnchangedPasses);
        Assert.Empty(comparison.UnchangedFailures);
        Assert.Equal(
            string.Join('\n',
                "Case-level comparison",
                "---------------------",
                "Regressions:        0",
                "Improvements:       0",
                "Unchanged passes:   0",
                "Unchanged failures: 0"),
            comparison.Report);
    }

    [Fact]
    public void Compare_matches_case_ids_when_the_candidate_order_changes()
    {
        var baseline = new[]
        {
            Case("CASE-002", passed: true),
            Case("CASE-001", passed: true)
        };
        var forward = EvaluationCaseComparison.Compare(
            baseline,
            [Case("CASE-001", passed: true), Case("CASE-002", passed: false)]);
        var reversed = EvaluationCaseComparison.Compare(
            baseline,
            [Case("CASE-002", passed: false), Case("CASE-001", passed: true)]);

        Assert.Equal(Ids(forward.Regressions), Ids(reversed.Regressions));
        Assert.Equal(Ids(forward.UnchangedPasses), Ids(reversed.UnchangedPasses));
        Assert.Equal(["CASE-002"], Ids(reversed.Regressions));
        Assert.Equal(["CASE-001"], Ids(reversed.UnchangedPasses));
    }

    [Fact]
    public void Compare_keeps_each_group_in_baseline_order()
    {
        var comparison = EvaluationCaseComparison.Compare(
            [
                Case("CASE-004", passed: false),
                Case("CASE-002", passed: true),
                Case("CASE-001", passed: true),
                Case("CASE-003", passed: false)
            ],
            [
                Case("CASE-001", passed: false),
                Case("CASE-003", passed: true),
                Case("CASE-002", passed: false),
                Case("CASE-004", passed: true)
            ]);

        Assert.Equal(["CASE-002", "CASE-001"], Ids(comparison.Regressions));
        Assert.Equal(["CASE-004", "CASE-003"], Ids(comparison.Improvements));
        Assert.Empty(comparison.UnchangedPasses);
        Assert.Empty(comparison.UnchangedFailures);
    }

    [Fact]
    public void Compare_records_an_unmatched_case_without_inventing_its_missing_outcome()
    {
        var comparison = EvaluationCaseComparison.Compare(
            [
                Case("CASE-009", passed: true),
                Case("CASE-001", passed: true),
                Case("CASE-008", passed: false)
            ],
            [
                Case("CASE-010", passed: false),
                Case("CASE-001", passed: false),
                Case("CASE-011", passed: true)
            ]);

        Assert.Equal(["CASE-001"], Ids(comparison.Regressions));
        Assert.Empty(comparison.Improvements);
        Assert.Empty(comparison.UnchangedPasses);
        Assert.Empty(comparison.UnchangedFailures);
        Assert.Equal(["CASE-009", "CASE-008"], Ids(comparison.UnmatchedBaselineCases));
        Assert.Equal(["CASE-010", "CASE-011"], Ids(comparison.UnmatchedCandidateCases));
        Assert.True(comparison.UnmatchedBaselineCases[0].BaselinePassed);
        Assert.Null(comparison.UnmatchedBaselineCases[0].CandidatePassed);
        Assert.False(comparison.UnmatchedBaselineCases[1].BaselinePassed);
        Assert.Null(comparison.UnmatchedBaselineCases[1].CandidatePassed);
        Assert.Null(comparison.UnmatchedCandidateCases[0].BaselinePassed);
        Assert.False(comparison.UnmatchedCandidateCases[0].CandidatePassed);
        Assert.Null(comparison.UnmatchedCandidateCases[1].BaselinePassed);
        Assert.True(comparison.UnmatchedCandidateCases[1].CandidatePassed);
    }

    [Fact]
    public void Compare_treats_a_different_id_as_unmatched()
    {
        var comparison = EvaluationCaseComparison.Compare(
            [Case("CASE-001", passed: true)],
            [Case("case-001", passed: false)]);

        Assert.Empty(comparison.Regressions);
        Assert.Empty(comparison.Improvements);
        Assert.Empty(comparison.UnchangedPasses);
        Assert.Empty(comparison.UnchangedFailures);
        Assert.Equal(["CASE-001"], Ids(comparison.UnmatchedBaselineCases));
        Assert.Equal(["case-001"], Ids(comparison.UnmatchedCandidateCases));
    }

    [Fact]
    public void Compare_accepts_two_empty_reports()
    {
        var baseline = EvaluationPipeline.Evaluate([]);
        var candidate = EvaluationPipeline.Evaluate([]);

        var comparison = EvaluationCaseComparison.Compare(baseline.Results, candidate.Results);

        Assert.Empty(baseline.Results);
        Assert.Empty(candidate.Results);
        Assert.False(baseline.Passed);
        Assert.Empty(comparison.Regressions);
        Assert.Empty(comparison.Improvements);
        Assert.Empty(comparison.UnchangedPasses);
        Assert.Empty(comparison.UnchangedFailures);
        Assert.Empty(comparison.UnmatchedBaselineCases);
        Assert.Empty(comparison.UnmatchedCandidateCases);
    }

    [Fact]
    public void Compare_leaves_every_case_unmatched_when_the_other_report_is_empty()
    {
        var empty = EvaluationPipeline.Evaluate([]);
        var scored = EvaluationCaseComparison.Compare(
            [Case("CASE-001", passed: true), Case("CASE-002", passed: false)],
            empty.Results);
        var reversed = EvaluationCaseComparison.Compare(
            empty.Results,
            [Case("CASE-003", passed: false), Case("CASE-004", passed: true)]);

        Assert.Empty(scored.UnchangedPasses);
        Assert.Empty(scored.UnchangedFailures);
        Assert.Empty(scored.Regressions);
        Assert.Empty(scored.Improvements);
        Assert.Equal(["CASE-001", "CASE-002"], Ids(scored.UnmatchedBaselineCases));
        Assert.Empty(scored.UnmatchedCandidateCases);
        Assert.Null(scored.UnmatchedBaselineCases[0].CandidatePassed);
        Assert.Empty(reversed.Regressions);
        Assert.Empty(reversed.UnchangedFailures);
        Assert.Equal(["CASE-003", "CASE-004"], Ids(reversed.UnmatchedCandidateCases));
        Assert.Null(reversed.UnmatchedCandidateCases[0].BaselinePassed);
        Assert.Null(reversed.UnmatchedCandidateCases[1].BaselinePassed);
    }

    [Theory]
    [InlineData(true, true, EvaluationCaseClassification.UnchangedPass)]
    [InlineData(true, false, EvaluationCaseClassification.Regression)]
    [InlineData(false, true, EvaluationCaseClassification.Improvement)]
    [InlineData(false, false, EvaluationCaseClassification.UnchangedFailure)]
    public void Classify_names_the_transition_from_the_two_outcomes(
        bool baselinePassed,
        bool candidatePassed,
        EvaluationCaseClassification classification)
    {
        Assert.Equal(classification, EvaluationCaseComparison.Classify(baselinePassed, candidatePassed));
        Assert.Equal(
            classification,
            new EvaluationCaseMatch("CASE-001", baselinePassed, candidatePassed).Classification);
    }

    [Fact]
    public void Compare_rejects_a_repeated_case_id()
    {
        var baselineError = Assert.Throws<ArgumentException>(() =>
            EvaluationCaseComparison.Compare(
                [Case("CASE-001", passed: true), Case("CASE-001", passed: false)],
                [Case("CASE-001", passed: true)]));
        var candidateError = Assert.Throws<ArgumentException>(() =>
            EvaluationCaseComparison.Compare(
                [Case("CASE-001", passed: true)],
                [Case("CASE-001", passed: false), Case(" CASE-001 ", passed: true)]));

        Assert.Contains("listed more than once", baselineError.Message, StringComparison.Ordinal);
        Assert.Contains("CASE-001", baselineError.Message, StringComparison.Ordinal);
        Assert.Contains("listed more than once", candidateError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Compare_rejects_a_null_case_instead_of_scoring_it()
    {
        var baselineError = Assert.Throws<ArgumentException>(() =>
            EvaluationCaseComparison.Compare([Case("CASE-001", passed: true), null!], []));
        var candidateError = Assert.Throws<ArgumentException>(() =>
            EvaluationCaseComparison.Compare([], [null!]));

        Assert.Contains("null", baselineError.Message, StringComparison.Ordinal);
        Assert.Contains("null", candidateError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_outcome_that_disagrees_with_its_failures_is_rejected_before_classification()
    {
        var passedWithFailure = Assert.Throws<ArgumentException>(() =>
            new EvaluationCaseResult("CASE-001", true, [EvaluationFailure.EmptyAnswer()]));
        var failedWithoutFailure = Assert.Throws<ArgumentException>(() =>
            new EvaluationCaseResult("CASE-002", false, []));
        var bothKnown = Assert.Throws<ArgumentException>(() =>
            new EvaluationUnmatchedCase("CASE-001", true, false));
        var bothUnknown = Assert.Throws<ArgumentException>(() =>
            new EvaluationUnmatchedCase("CASE-001", null, null));

        Assert.Contains("Passed must be true only when there are no failure reasons.", passedWithFailure.Message, StringComparison.Ordinal);
        Assert.Contains("Passed must be true only when there are no failure reasons.", failedWithoutFailure.Message, StringComparison.Ordinal);
        Assert.Contains("one recorded outcome and one unknown outcome", bothKnown.Message, StringComparison.Ordinal);
        Assert.Contains("one recorded outcome and one unknown outcome", bothUnknown.Message, StringComparison.Ordinal);
    }

    private static string ExpectedSummary => string.Join('\n',
        "Case-level comparison",
        "---------------------",
        "Regressions:        1",
        "Improvements:       1",
        "Unchanged passes:   1",
        "Unchanged failures: 1");

    private static EvaluationCaseResult Case(string caseId, bool passed) =>
        new(caseId, passed, passed ? [] : [EvaluationFailure.EmptyAnswer()]);

    private static IReadOnlyList<string> Ids(IReadOnlyList<EvaluationCaseMatch> matches) =>
        Ids(matches.Select(match => match.CaseId));

    private static IReadOnlyList<string> Ids(IReadOnlyList<EvaluationUnmatchedCase> cases) =>
        Ids(cases.Select(item => item.CaseId));

    private static IReadOnlyList<string> Ids(IEnumerable<string> ids) => ids.ToArray();
}
