namespace AIPromptLab.Tests;

public sealed class EvaluationCategorySummaryTests
{
    [Fact]
    public void Summarize_counts_multiple_cases_in_the_same_category()
    {
        var comparison = EvaluationCaseComparison.Compare(
            [
                Case("CASE-001", passed: true),
                Case("CASE-002", passed: true),
                Case("CASE-003", passed: false),
                Case("CASE-004", passed: true),
                Case("CASE-005", passed: true),
                Case("CASE-006", passed: true),
                Case("CASE-007", passed: true),
                Case("CASE-008", passed: true),
                Case("CASE-009", passed: true),
                Case("CASE-010", passed: false)
            ],
            [
                Case("CASE-001", passed: false),
                Case("CASE-002", passed: false),
                Case("CASE-003", passed: true),
                Case("CASE-004", passed: true),
                Case("CASE-005", passed: true),
                Case("CASE-006", passed: true),
                Case("CASE-007", passed: true),
                Case("CASE-008", passed: true),
                Case("CASE-009", passed: true),
                Case("CASE-010", passed: false)
            ]);

        var summary = EvaluationCategorySummary.Summarize(comparison, Assigned("Retrieval", comparison));

        var retrieval = Assert.Single(summary.Categories);
        Assert.Equal("Retrieval", retrieval.Category);
        Assert.Equal(10, retrieval.TotalCases);
        Assert.Equal(2, retrieval.Regressions);
        Assert.Equal(1, retrieval.Improvements);
        Assert.Equal(6, retrieval.UnchangedPasses);
        Assert.Equal(1, retrieval.UnchangedFailures);
        Assert.Equal(retrieval.TotalCases, Sum(retrieval));
        Assert.Equal(ExpectedRetrievalReport, retrieval.Report);
        Assert.Equal(retrieval.Report, summary.Report);
        Assert.Equal(summary.Report, summary.ToString());
        Assert.DoesNotContain('\r', summary.Report);
    }

    [Fact]
    public void Summarize_counts_each_category_separately()
    {
        var comparison = EvaluationCaseComparison.Compare(
            [
                Case("CASE-001", passed: true),
                Case("CASE-002", passed: false),
                Case("CASE-003", passed: true),
                Case("CASE-004", passed: false)
            ],
            [
                Case("CASE-001", passed: false),
                Case("CASE-002", passed: true),
                Case("CASE-003", passed: true),
                Case("CASE-004", passed: false)
            ]);
        var categories = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CASE-001"] = "Retrieval",
            ["CASE-003"] = "Retrieval",
            ["CASE-002"] = "Groundedness",
            ["CASE-004"] = "Groundedness"
        };

        var summary = EvaluationCategorySummary.Summarize(comparison, categories);

        Assert.Equal(["Groundedness", "Retrieval"], Names(summary));
        var groundedness = summary.Categories[0];
        var retrieval = summary.Categories[1];
        Assert.Equal(1, groundedness.Improvements);
        Assert.Equal(1, groundedness.UnchangedFailures);
        Assert.Equal(0, groundedness.Regressions);
        Assert.Equal(0, groundedness.UnchangedPasses);
        Assert.Equal(2, groundedness.TotalCases);
        Assert.Equal(1, retrieval.Regressions);
        Assert.Equal(1, retrieval.UnchangedPasses);
        Assert.Equal(0, retrieval.Improvements);
        Assert.Equal(0, retrieval.UnchangedFailures);
        Assert.Equal(2, retrieval.TotalCases);
        Assert.Equal(4, summary.Categories.Sum(item => item.TotalCases));
        Assert.Equal(groundedness.Report + "\n\n" + retrieval.Report, summary.Report);
    }

    [Fact]
    public void Summarize_keeps_a_category_that_has_no_regressions()
    {
        var summary = EvaluationCategorySummary.Summarize(
            EvaluationCaseComparison.Compare(
                [
                    Case("CASE-001", passed: false),
                    Case("CASE-002", passed: false),
                    Case("CASE-003", passed: true),
                    Case("CASE-004", passed: true)
                ],
                [
                    Case("CASE-001", passed: true),
                    Case("CASE-002", passed: true),
                    Case("CASE-003", passed: true),
                    Case("CASE-004", passed: false)
                ]),
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["CASE-001"] = "Groundedness",
                ["CASE-002"] = "Groundedness",
                ["CASE-003"] = "Groundedness",
                ["CASE-004"] = "Retrieval"
            });

        var groundedness = summary.Categories[0];
        var retrieval = summary.Categories[1];
        Assert.Equal("Groundedness", groundedness.Category);
        Assert.Equal(0, groundedness.Regressions);
        Assert.Equal(2, groundedness.Improvements);
        Assert.Equal(1, groundedness.UnchangedPasses);
        Assert.Equal(0, groundedness.UnchangedFailures);
        Assert.Equal(3, groundedness.TotalCases);
        Assert.Equal(groundedness.TotalCases, Sum(groundedness));
        Assert.Equal(1, retrieval.Regressions);
        Assert.Equal(
            string.Join(
                '\n',
                "Category: Groundedness",
                "  Total cases:        3",
                "  Regressions:        0",
                "  Improvements:       2",
                "  Unchanged passes:   1",
                "  Unchanged failures: 0"),
            groundedness.Report);
    }

    [Fact]
    public void Summarize_reports_no_compared_cases_for_an_empty_evaluation()
    {
        var baseline = EvaluationPipeline.Evaluate([]);
        var candidate = EvaluationPipeline.Evaluate([]);
        var comparison = EvaluationCaseComparison.Compare(baseline.Results, candidate.Results);

        var unused = EvaluationCategorySummary.Summarize(
            comparison,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["CASE-001"] = "Retrieval"
            });
        var empty = EvaluationCategorySummary.Summarize(comparison, new Dictionary<string, string>());

        Assert.Empty(baseline.Results);
        Assert.Empty(candidate.Results);
        Assert.Empty(unused.Categories);
        Assert.Empty(empty.Categories);
        Assert.Equal("No compared cases.", unused.Report);
        Assert.Equal(unused.Report, empty.Report);
        Assert.Equal(unused.Report, unused.ToString());
    }

    [Fact]
    public void Summarize_leaves_an_unmatched_case_out_of_its_category()
    {
        var comparison = EvaluationCaseComparison.Compare(
            [Case("CASE-001", passed: true), Case("CASE-009", passed: false)],
            [Case("CASE-001", passed: false), Case("CASE-010", passed: true)]);
        var categories = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CASE-001"] = "Retrieval",
            ["CASE-009"] = "Retrieval",
            ["CASE-010"] = "Groundedness"
        };

        var summary = EvaluationCategorySummary.Summarize(comparison, categories);

        var retrieval = Assert.Single(summary.Categories);
        Assert.Equal("Retrieval", retrieval.Category);
        Assert.Equal(1, retrieval.TotalCases);
        Assert.Equal(1, retrieval.Regressions);
        Assert.Equal(0, retrieval.Improvements);
        Assert.Equal(0, retrieval.UnchangedPasses);
        Assert.Equal(0, retrieval.UnchangedFailures);
    }

    [Fact]
    public void Summarize_does_not_merge_categories_that_differ_by_more_than_surrounding_whitespace()
    {
        var summary = EvaluationCategorySummary.Summarize(
            EvaluationCaseComparison.Compare(
                [
                    Case("CASE-001", passed: true),
                    Case("CASE-002", passed: true),
                    Case("CASE-003", passed: false),
                    Case("CASE-004", passed: false)
                ],
                [
                    Case("CASE-001", passed: false),
                    Case("CASE-002", passed: true),
                    Case("CASE-003", passed: true),
                    Case("CASE-004", passed: false)
                ]),
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [" CASE-001 "] = " Retrieval ",
                ["CASE-002"] = "Retrieval",
                ["CASE-003"] = "retrieval",
                ["CASE-004"] = "Grounded ness"
            });

        Assert.Equal(["Grounded ness", "Retrieval", "retrieval"], Names(summary));
        Assert.Equal(2, summary.Categories[1].TotalCases);
        Assert.Equal(1, summary.Categories[1].Regressions);
        Assert.Equal(1, summary.Categories[1].UnchangedPasses);
        Assert.Equal(1, summary.Categories[2].Improvements);
        Assert.Equal(1, summary.Categories[0].UnchangedFailures);
        Assert.Equal(4, summary.Categories.Sum(item => item.TotalCases));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Summarize_rejects_a_blank_or_invalid_category(string? category)
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            EvaluationCategorySummary.Summarize(
                Compared("CASE-001"),
                new Dictionary<string, string> { ["CASE-001"] = category! }));

        Assert.Equal("categoryByCaseId", exception.ParamName);
        Assert.Contains("CASE-001", exception.Message, StringComparison.Ordinal);
        Assert.Contains("needs a category", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Summarize_rejects_a_missing_category_instead_of_borrowing_another()
    {
        var comparison = EvaluationCaseComparison.Compare(
            [Case("CASE-001", passed: true), Case("CASE-002", passed: false)],
            [Case("CASE-001", passed: false), Case("CASE-002", passed: true)]);

        var exception = Assert.Throws<ArgumentException>(() =>
            EvaluationCategorySummary.Summarize(
                comparison,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["CASE-001"] = "Retrieval"
                }));

        Assert.Equal("categoryByCaseId", exception.ParamName);
        Assert.Contains("CASE-002", exception.Message, StringComparison.Ordinal);
        Assert.Contains("has no category", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Retrieval", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Summarize_rejects_one_blank_category_without_keeping_the_other_cases()
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            EvaluationCategorySummary.Summarize(
                EvaluationCaseComparison.Compare(
                    [Case("CASE-001", passed: true), Case("CASE-002", passed: false)],
                    [Case("CASE-001", passed: false), Case("CASE-002", passed: true)]),
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["CASE-001"] = "Retrieval",
                    ["CASE-002"] = "   "
                }));

        Assert.Equal("categoryByCaseId", exception.ParamName);
        Assert.Contains("CASE-002", exception.Message, StringComparison.Ordinal);
        Assert.Contains("needs a category", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Summarize_rejects_a_blank_case_id(string caseId)
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            EvaluationCategorySummary.Summarize(
                Compared("CASE-001"),
                new Dictionary<string, string> { [caseId] = "Retrieval" }));

        Assert.Equal("categoryByCaseId", exception.ParamName);
        Assert.Contains("blank", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Summarize_rejects_a_repeated_case_id_with_two_categories()
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            EvaluationCategorySummary.Summarize(
                Compared("CASE-001"),
                new Dictionary<string, string>
                {
                    ["CASE-001"] = "Retrieval",
                    [" CASE-001 "] = "Groundedness"
                }));

        Assert.Equal("categoryByCaseId", exception.ParamName);
        Assert.Contains("listed more than once", exception.Message, StringComparison.Ordinal);
        Assert.Contains("CASE-001", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Summarize_rejects_an_invalid_category_on_an_empty_evaluation()
    {
        var comparison = EvaluationCaseComparison.Compare(
            EvaluationPipeline.Evaluate([]).Results,
            EvaluationPipeline.Evaluate([]).Results);

        var exception = Assert.Throws<ArgumentException>(() =>
            EvaluationCategorySummary.Summarize(
                comparison,
                new Dictionary<string, string> { ["CASE-001"] = "   " }));

        Assert.Equal("categoryByCaseId", exception.ParamName);
        Assert.Contains("needs a category", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Summarize_uses_the_same_order_when_the_input_order_changes()
    {
        var cases = new (string CaseId, bool BaselinePassed, bool CandidatePassed, string Category)[]
        {
            ("CASE-001", true, false, "Retrieval"),
            ("CASE-002", true, true, "Retrieval"),
            ("CASE-003", false, true, "Answers"),
            ("CASE-004", false, false, "Groundedness")
        };

        var forward = SummarizeInOrder(cases);
        var reversedCases = SummarizeInOrder(cases.Reverse().ToArray());
        var reversedAssignments = SummarizeInOrder(cases, reverseAssignments: true);

        Assert.Equal(["Answers", "Groundedness", "Retrieval"], Names(forward));
        Assert.Equal(forward.Report, reversedCases.Report);
        Assert.Equal(forward.Report, reversedAssignments.Report);
        Assert.Equal(forward.Report, forward.ToString());
        Assert.DoesNotContain('\r', forward.Report);
        Assert.Equal(2, forward.Categories[2].TotalCases);
        Assert.Equal(1, forward.Categories[2].Regressions);
        Assert.Equal(1, forward.Categories[2].UnchangedPasses);
        Assert.Equal(0, forward.Categories[0].Regressions);
        Assert.Equal(1, forward.Categories[0].Improvements);
    }

    [Fact]
    public void Summarize_rejects_null_input()
    {
        var comparison = Compared("CASE-001");
        var categories = new Dictionary<string, string> { ["CASE-001"] = "Retrieval" };
        var missingComparison = Assert.Throws<ArgumentNullException>(() =>
            EvaluationCategorySummary.Summarize(null!, categories));
        var missingCategories = Assert.Throws<ArgumentNullException>(() =>
            EvaluationCategorySummary.Summarize(comparison, null!));

        Assert.Equal("comparison", missingComparison.ParamName);
        Assert.Equal("categoryByCaseId", missingCategories.ParamName);
    }

    [Fact]
    public void A_category_count_rejects_a_blank_name_or_a_negative_count()
    {
        var blank = Assert.Throws<ArgumentException>(() =>
            new EvaluationCategoryCounts(" ", 0, 0, 0, 0));
        var negative = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new EvaluationCategoryCounts("Retrieval", -1, 0, 0, 0));

        Assert.Equal("category", blank.ParamName);
        Assert.Equal("regressions", negative.ParamName);
        Assert.Contains("negative", negative.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Count_rejects_an_undefined_classification()
    {
        var counts = new EvaluationCategoryCounts("Retrieval", 1, 0, 0, 0);

        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            counts.Count((EvaluationCaseClassification)99));

        Assert.Equal("classification", error.ParamName);
        Assert.Contains("not defined", error.Message, StringComparison.Ordinal);
    }

    private static string ExpectedRetrievalReport => string.Join(
        '\n',
        "Category: Retrieval",
        "  Total cases:        10",
        "  Regressions:        2",
        "  Improvements:       1",
        "  Unchanged passes:   6",
        "  Unchanged failures: 1");

    private static EvaluationCategorySummary SummarizeInOrder(
        IReadOnlyList<(string CaseId, bool BaselinePassed, bool CandidatePassed, string Category)> cases,
        bool reverseAssignments = false)
    {
        var baseline = new EvaluationCaseResult[cases.Count];
        var candidate = new EvaluationCaseResult[cases.Count];
        var categories = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < cases.Count; index++)
        {
            var item = cases[index];
            baseline[index] = Case(item.CaseId, item.BaselinePassed);
            candidate[index] = Case(item.CaseId, item.CandidatePassed);
        }

        var assignments = reverseAssignments ? cases.Reverse() : cases;
        foreach (var item in assignments)
        {
            categories.Add(item.CaseId, item.Category);
        }

        return EvaluationCategorySummary.Summarize(
            EvaluationCaseComparison.Compare(baseline, candidate),
            categories);
    }

    private static EvaluationCaseComparison Compared(string caseId) =>
        EvaluationCaseComparison.Compare(
            [Case(caseId, passed: true)],
            [Case(caseId, passed: false)]);

    private static Dictionary<string, string> Assigned(string category, EvaluationCaseComparison comparison)
    {
        var assigned = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var match in comparison.Regressions)
        {
            assigned.Add(match.CaseId, category);
        }

        foreach (var match in comparison.Improvements)
        {
            assigned.Add(match.CaseId, category);
        }

        foreach (var match in comparison.UnchangedPasses)
        {
            assigned.Add(match.CaseId, category);
        }

        foreach (var match in comparison.UnchangedFailures)
        {
            assigned.Add(match.CaseId, category);
        }

        return assigned;
    }

    private static string[] Names(EvaluationCategorySummary summary) =>
        summary.Categories.Select(item => item.Category).ToArray();

    private static int Sum(EvaluationCategoryCounts counts) =>
        counts.Regressions + counts.Improvements + counts.UnchangedPasses + counts.UnchangedFailures;

    private static EvaluationCaseResult Case(string caseId, bool passed) =>
        new(caseId, passed, passed ? [] : [EvaluationFailure.EmptyAnswer()]);
}
