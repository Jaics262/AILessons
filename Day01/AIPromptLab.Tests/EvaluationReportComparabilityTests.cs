using System.Text.Json;

namespace AIPromptLab.Tests;

public sealed class EvaluationReportComparabilityTests
{
    private static readonly DateTimeOffset RunAt = new(2026, 11, 30, 10, 20, 0, TimeSpan.Zero);

    [Fact]
    public void Matching_fingerprints_are_like_for_like()
    {
        var baseline = Metadata("dataset", "policy");
        var candidate = new EvaluationRunMetadata(
            baseline.DatasetFingerprint,
            baseline.PolicyFingerprint,
            RunAt.AddHours(3));

        var result = EvaluationReportComparability.Compare(baseline, candidate);

        Assert.True(result.DatasetMatch);
        Assert.True(result.PolicyMatch);
        Assert.True(result.CanCompareLikeForLike);
        Assert.Empty(result.Findings);
        Assert.Equal("Comparability: like-for-like", result.Report);
    }

    [Fact]
    public void A_changed_dataset_is_flagged_and_blocks_like_for_like_comparison()
    {
        var result = EvaluationReportComparability.Compare(
            Metadata("dataset", "policy"),
            Metadata("dataset-changed", "policy"));

        Assert.False(result.DatasetMatch);
        Assert.True(result.PolicyMatch);
        Assert.False(result.CanCompareLikeForLike);
        Assert.Equal(["Dataset fingerprints differ."], result.Findings);
        Assert.Contains("Comparability: not like-for-like", result.Report, StringComparison.Ordinal);
        Assert.Contains("Dataset fingerprints differ.", result.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void A_changed_policy_is_its_own_finding_and_leaves_the_dataset_comparable()
    {
        var result = EvaluationReportComparability.Compare(
            Metadata("dataset", "policy"),
            Metadata("dataset", "policy-changed"));

        Assert.True(result.DatasetMatch);
        Assert.False(result.PolicyMatch);
        Assert.True(result.CanCompareLikeForLike);
        Assert.Equal(["Policy fingerprints differ."], result.Findings);
        Assert.Contains("Comparability: like-for-like", result.Report, StringComparison.Ordinal);
        Assert.Contains("Policy fingerprints differ.", result.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void Dataset_and_policy_changes_are_both_reported()
    {
        var result = EvaluationReportComparability.Compare(
            Metadata("dataset", "policy"),
            Metadata("other-dataset", "other-policy"));

        Assert.False(result.DatasetMatch);
        Assert.False(result.PolicyMatch);
        Assert.False(result.CanCompareLikeForLike);
        Assert.Equal(
            ["Dataset fingerprints differ.", "Policy fingerprints differ."],
            result.Findings);
    }

    [Fact]
    public void A_missing_fingerprint_is_unknown_rather_than_a_match()
    {
        var neither = EvaluationReportComparability.Compare(
            Metadata(null, "policy"),
            Metadata(null, "policy"));
        var baselineOnly = EvaluationReportComparability.Compare(
            Metadata(null, null),
            Metadata("dataset", "policy"));
        var candidateOnly = EvaluationReportComparability.Compare(
            Metadata("dataset", "policy"),
            Metadata("dataset", null));

        Assert.Null(neither.DatasetMatch);
        Assert.True(neither.PolicyMatch);
        Assert.False(neither.CanCompareLikeForLike);
        Assert.Equal(["The dataset fingerprint was not recorded."], neither.Findings);
        Assert.Null(baselineOnly.DatasetMatch);
        Assert.Null(baselineOnly.PolicyMatch);
        Assert.Equal(
            [
                "The baseline report did not record a dataset fingerprint.",
                "The baseline report did not record a policy fingerprint."
            ],
            baselineOnly.Findings);
        Assert.True(candidateOnly.DatasetMatch);
        Assert.Null(candidateOnly.PolicyMatch);
        Assert.True(candidateOnly.CanCompareLikeForLike);
        Assert.Equal(["The candidate report did not record a policy fingerprint."], candidateOnly.Findings);
        Assert.NotEqual(false, neither.DatasetMatch);
    }

    [Fact]
    public void A_legacy_report_without_metadata_is_insufficient_metadata()
    {
        var recorded = Metadata("dataset", "policy");

        var baselineLegacy = EvaluationReportComparability.Compare(null, recorded);
        var candidateLegacy = EvaluationReportComparability.Compare(recorded, null);
        var bothLegacy = EvaluationReportComparability.Compare(null, null);

        Assert.Null(baselineLegacy.DatasetMatch);
        Assert.Null(baselineLegacy.PolicyMatch);
        Assert.False(baselineLegacy.CanCompareLikeForLike);
        Assert.Equal(["Insufficient metadata to compare the reports."], baselineLegacy.Findings);
        Assert.Equal(baselineLegacy.Findings, candidateLegacy.Findings);
        Assert.Equal(baselineLegacy.Findings, bothLegacy.Findings);
        Assert.DoesNotContain("differ", baselineLegacy.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void Like_for_like_must_agree_with_the_dataset_fingerprint()
    {
        var error = Assert.Throws<ArgumentException>(() =>
            new EvaluationReportComparability(false, true, true, ["Dataset fingerprints differ."]));

        Assert.Contains("matching dataset fingerprints", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Comparability_round_trips_through_the_quality_report()
    {
        var comparability = EvaluationReportComparability.Compare(
            Metadata("dataset", null),
            Metadata("dataset-changed", "policy"));
        var report = EvaluationQualityReport.FromStored(
            EvaluationQualityReport.PassedStatus,
            100,
            100,
            10d,
            15d,
            5d,
            [],
            EvaluationRegressionGateRunner.PassedExitCode,
            Metadata("dataset-changed", "policy"),
            comparability);

        var json = EvaluationQualityReportJson.Serialize(report);
        var again = EvaluationQualityReportJson.Deserialize(json);

        Assert.Contains("\"datasetMatch\": false", json, StringComparison.Ordinal);
        Assert.Contains("\"policyMatch\": null", json, StringComparison.Ordinal);
        Assert.Contains("\"canCompareLikeForLike\": false", json, StringComparison.Ordinal);
        Assert.False(again.Comparability!.DatasetMatch);
        Assert.Null(again.Comparability.PolicyMatch);
        Assert.False(again.Comparability.CanCompareLikeForLike);
        Assert.Equal(comparability.Findings, again.Comparability.Findings);
        Assert.Equal(json, EvaluationQualityReportJson.Serialize(again));
        Assert.Equal(
            EvaluationQualitySummary.Render(report),
            EvaluationQualitySummary.Render(again));
        Assert.Contains("Like-for-like: no", EvaluationQualitySummary.Render(report), StringComparison.Ordinal);
        Assert.Contains("Dataset fingerprints: differ", EvaluationQualitySummary.Render(report), StringComparison.Ordinal);
        Assert.Contains("Policy fingerprints: not recorded", EvaluationQualitySummary.Render(report), StringComparison.Ordinal);
        Assert.Contains("- Dataset fingerprints differ.", EvaluationQualitySummary.Render(report), StringComparison.Ordinal);
    }

    [Fact]
    public void A_report_without_comparability_keeps_its_json_and_markdown()
    {
        var report = EvaluationQualityReport.FromStored(
            EvaluationQualityReport.PassedStatus,
            100,
            100,
            10d,
            15d,
            5d,
            [],
            EvaluationRegressionGateRunner.PassedExitCode);
        var json = EvaluationQualityReportJson.Serialize(report);
        var legacy = EvaluationQualityReportJson.Deserialize(json);

        Assert.DoesNotContain("comparability", json, StringComparison.Ordinal);
        Assert.Null(legacy.Comparability);
        Assert.DoesNotContain("## Comparability", EvaluationQualitySummary.Render(report), StringComparison.Ordinal);
    }

    [Fact]
    public void Stored_comparability_must_keep_like_for_like_tied_to_the_dataset()
    {
        var json = EvaluationQualityReportJson.Serialize(
            EvaluationQualityReport.FromStored(
                EvaluationQualityReport.PassedStatus,
                100,
                100,
                10d,
                15d,
                5d,
                [],
                EvaluationRegressionGateRunner.PassedExitCode,
                comparability: EvaluationReportComparability.Compare(
                    Metadata("dataset", "policy"),
                    Metadata("dataset", "policy"))));
        json = json.Replace("\"canCompareLikeForLike\": true", "\"canCompareLikeForLike\": false", StringComparison.Ordinal);

        var error = Assert.Throws<JsonException>(() => EvaluationQualityReportJson.Deserialize(json));

        Assert.Contains("matching dataset fingerprints", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Command_line_recognises_matching_fingerprints_without_changing_the_exit_code()
    {
        using var files = new TempFiles();
        var baseline = files.Write("baseline.json", SnapshotJson("baseline", 100, 10));
        var candidate = files.Write("candidate.json", SnapshotJson("candidate", 100, 15));
        var policy = files.Write("policy.json", PolicyJson(5, 0, 1));
        var firstPath = files.PathOf("first.json");
        var secondPath = files.PathOf("second.json");
        var first = Run(baseline, candidate, policy, firstPath);
        var second = Run(baseline, candidate, policy, secondPath, firstPath);
        var firstReport = EvaluationQualityReportJson.Deserialize(File.ReadAllText(firstPath));
        var secondReport = EvaluationQualityReportJson.Deserialize(File.ReadAllText(secondPath));

        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, first.ExitCode);
        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, second.ExitCode);
        Assert.DoesNotContain("comparability", File.ReadAllText(firstPath), StringComparison.Ordinal);
        Assert.True(secondReport.Comparability!.DatasetMatch);
        Assert.True(secondReport.Comparability.PolicyMatch);
        Assert.True(secondReport.Comparability.CanCompareLikeForLike);
        Assert.Empty(secondReport.Comparability.Findings);
        Assert.Empty(secondReport.FailureReasons);
        Assert.Equal(firstReport.Metadata!.DatasetFingerprint, secondReport.Metadata!.DatasetFingerprint);
        Assert.Contains("Regression gate: PASSED", second.Output, StringComparison.Ordinal);
        Assert.Contains("Comparability: like-for-like", second.Output, StringComparison.Ordinal);
        var gateAt = second.Output.IndexOf("Regression gate:", StringComparison.Ordinal);
        var compareAt = second.Output.IndexOf("Comparability:", StringComparison.Ordinal);
        Assert.True(gateAt >= 0 && gateAt < compareAt);
        Assert.Equal(string.Empty, second.Error);
    }

    [Fact]
    public void Command_line_flags_a_changed_dataset_without_failing_a_passing_gate()
    {
        using var files = new TempFiles();
        var baseline = files.Write("baseline.json", SnapshotJson("baseline", 100, 10));
        var policy = files.Write("policy.json", PolicyJson(5, 0, 1));
        var firstCandidate = files.Write("candidate-a.json", SnapshotJson("candidate-a", 100, 15));
        var secondCandidate = files.Write("candidate-b.json", SnapshotJson("candidate-b", 100, 15));
        var firstPath = files.PathOf("first.json");
        var secondPath = files.PathOf("second.json");
        Run(baseline, firstCandidate, policy, firstPath);

        var second = Run(baseline, secondCandidate, policy, secondPath, firstPath);
        var report = EvaluationQualityReportJson.Deserialize(File.ReadAllText(secondPath));

        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, second.ExitCode);
        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, report.ExitCode);
        Assert.False(report.Comparability!.DatasetMatch);
        Assert.True(report.Comparability.PolicyMatch);
        Assert.False(report.Comparability.CanCompareLikeForLike);
        Assert.Equal(["Dataset fingerprints differ."], report.Comparability.Findings);
        Assert.Empty(report.FailureReasons);
        Assert.Contains("\"datasetMatch\": false", File.ReadAllText(secondPath), StringComparison.Ordinal);
        Assert.Contains("Dataset fingerprints differ.", second.Output, StringComparison.Ordinal);
        Assert.Contains("Regression gate: PASSED", second.Output, StringComparison.Ordinal);
        Assert.Equal(string.Empty, second.Error);
    }

    [Fact]
    public void Command_line_shows_a_changed_policy_separately()
    {
        using var files = new TempFiles();
        var baseline = files.Write("baseline.json", SnapshotJson("baseline", 100, 10));
        var candidate = files.Write("candidate.json", SnapshotJson("candidate", 100, 15));
        var firstPolicy = files.Write("policy-a.json", PolicyJson(5, 0, 1));
        var secondPolicy = files.Write("policy-b.json", PolicyJson(6, 0, 1));
        var firstPath = files.PathOf("first.json");
        var secondPath = files.PathOf("second.json");
        Run(baseline, candidate, firstPolicy, firstPath);

        var second = Run(baseline, candidate, secondPolicy, secondPath, firstPath);
        var report = EvaluationQualityReportJson.Deserialize(File.ReadAllText(secondPath));

        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, second.ExitCode);
        Assert.True(report.Comparability!.DatasetMatch);
        Assert.False(report.Comparability.PolicyMatch);
        Assert.True(report.Comparability.CanCompareLikeForLike);
        Assert.Equal(["Policy fingerprints differ."], report.Comparability.Findings);
        Assert.Contains("Policy fingerprints differ.", second.Output, StringComparison.Ordinal);
        Assert.Contains("Comparability: like-for-like", second.Output, StringComparison.Ordinal);
        Assert.Contains(
            "Policy fingerprints differ.",
            EvaluationQualitySummary.Render(report),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Command_line_reports_a_legacy_baseline_report_as_insufficient_metadata()
    {
        using var files = new TempFiles();
        var legacyPath = files.Write("legacy.json", LegacyReportJson);
        var reportPath = files.PathOf("quality.json");

        var run = Run(
            files.Write("baseline.json", SnapshotJson("baseline", 100, 10)),
            files.Write("candidate.json", SnapshotJson("candidate", 100, 15)),
            files.Write("policy.json", PolicyJson(5, 0, 1)),
            reportPath,
            legacyPath);
        var report = EvaluationQualityReportJson.Deserialize(File.ReadAllText(reportPath));

        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, run.ExitCode);
        Assert.Null(report.Comparability!.DatasetMatch);
        Assert.Null(report.Comparability.PolicyMatch);
        Assert.False(report.Comparability.CanCompareLikeForLike);
        Assert.Equal(["Insufficient metadata to compare the reports."], report.Comparability.Findings);
        Assert.Contains("\"datasetMatch\": null", File.ReadAllText(reportPath), StringComparison.Ordinal);
        Assert.Contains("\"policyMatch\": null", File.ReadAllText(reportPath), StringComparison.Ordinal);
        Assert.Contains("Insufficient metadata to compare the reports.", run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("fingerprints differ", run.Output, StringComparison.Ordinal);
        Assert.Empty(report.FailureReasons);
    }

    [Fact]
    public void Command_line_does_not_treat_a_missing_dataset_fingerprint_as_a_match()
    {
        using var files = new TempFiles();
        var partialPath = files.PathOf("partial.json");
        var partial = Run(
            files.PathOf("missing-baseline.json"),
            files.Write("candidate.json", SnapshotJson("candidate", 100, 15)),
            files.Write("policy.json", PolicyJson(5, 0, 1)),
            partialPath);
        var reportPath = files.PathOf("quality.json");
        var run = Run(
            files.Write("baseline.json", SnapshotJson("baseline", 100, 10)),
            files.Write("next-candidate.json", SnapshotJson("candidate", 100, 15)),
            files.Write("same-policy.json", PolicyJson(5, 0, 1)),
            reportPath,
            partialPath);
        var partialReport = EvaluationQualityReportJson.Deserialize(File.ReadAllText(partialPath));
        var report = EvaluationQualityReportJson.Deserialize(File.ReadAllText(reportPath));

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, partial.ExitCode);
        Assert.Null(partialReport.Metadata!.DatasetFingerprint);
        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, run.ExitCode);
        Assert.Null(report.Comparability!.DatasetMatch);
        Assert.True(report.Comparability.PolicyMatch);
        Assert.False(report.Comparability.CanCompareLikeForLike);
        Assert.Equal(
            ["The baseline report did not record a dataset fingerprint."],
            report.Comparability.Findings);
        Assert.Contains("The baseline report did not record a dataset fingerprint.", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Command_line_returns_two_when_the_baseline_report_cannot_be_read()
    {
        using var files = new TempFiles();
        var missing = files.PathOf("missing-report.json");
        var malformed = files.Write("malformed.json", "{");
        var reportPath = files.PathOf("quality.json");
        var baseline = files.Write("baseline.json", SnapshotJson("baseline", 100, 10));
        var candidate = files.Write("candidate.json", SnapshotJson("candidate", 100, 15));
        var policy = files.Write("policy.json", PolicyJson(5, 0, 1));

        var missingRun = Run(baseline, candidate, policy, reportPath, missing);
        var malformedRun = Run(baseline, candidate, policy, files.PathOf("second.json"), malformed);

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, missingRun.ExitCode);
        Assert.Equal(string.Empty, missingRun.Output);
        Assert.Contains($"The baseline report '{missing}' was not found.", missingRun.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("like-for-like", File.ReadAllText(reportPath), StringComparison.Ordinal);
        Assert.DoesNotContain("\"comparability\"", File.ReadAllText(reportPath), StringComparison.Ordinal);
        Assert.Equal(2, EvaluationQualityReportJson.Deserialize(File.ReadAllText(reportPath)).ExitCode);
        Assert.Contains("was not found", File.ReadAllText(reportPath), StringComparison.Ordinal);
        Assert.Null(EvaluationQualityReportJson.Deserialize(File.ReadAllText(reportPath)).Comparability);
        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, malformedRun.ExitCode);
        Assert.Contains($"The baseline report '{malformed}' is not valid.", malformedRun.Error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, malformedRun.Output);
    }

    [Fact]
    public void Command_line_returns_two_for_a_missing_or_repeated_baseline_report_path()
    {
        using var files = new TempFiles();
        var baseline = files.Write("baseline.json", SnapshotJson("baseline", 100, 10));
        var candidate = files.Write("candidate.json", SnapshotJson("candidate", 100, 15));
        var omitted = Execute(
            "regression-gate",
            "--baseline",
            baseline,
            "--candidate",
            candidate,
            "--baseline-report");
        var repeated = Execute(
            "regression-gate",
            "--baseline",
            baseline,
            "--candidate",
            candidate,
            "--baseline-report",
            files.PathOf("one.json"),
            "--baseline-report",
            files.PathOf("two.json"));
        var blank = Execute(
            "regression-gate",
            "--baseline",
            files.PathOf("missing-baseline.json"),
            "--candidate",
            files.PathOf("missing-candidate.json"),
            "--baseline-report=");

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, omitted.ExitCode);
        Assert.Contains("The --baseline-report file was not provided.", omitted.Error, StringComparison.Ordinal);
        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, repeated.ExitCode);
        Assert.Contains("The --baseline-report option was provided more than once.", repeated.Error, StringComparison.Ordinal);
        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, blank.ExitCode);
        Assert.Contains("The --baseline-report file was not provided.", blank.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("was not found", blank.Error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, omitted.Output);
        Assert.Equal(string.Empty, repeated.Output);
        Assert.Equal(string.Empty, blank.Output);
    }

    private static EvaluationRunMetadata Metadata(string? dataset, string? policy) =>
        new(dataset is null ? null : ContentFingerprint.FromBytes(System.Text.Encoding.UTF8.GetBytes(dataset)),
            policy is null ? null : ContentFingerprint.FromBytes(System.Text.Encoding.UTF8.GetBytes(policy)),
            RunAt);

    private static (int ExitCode, string Output, string Error) Run(
        string baseline,
        string candidate,
        string policy,
        string report,
        string? baselineReport = null)
    {
        var args = new List<string>
        {
            "regression-gate",
            "--baseline",
            baseline,
            "--candidate",
            candidate,
            "--policy",
            policy,
            "--report",
            report
        };
        if (baselineReport is not null)
        {
            args.Add("--baseline-report");
            args.Add(baselineReport);
        }

        return Execute([.. args]);
    }

    private static (int ExitCode, string Output, string Error) Execute(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = EvaluationRegressionGateRunner.Run(args, output, error, RunAt);
        return (code, output.ToString(), error.ToString());
    }

    private static string SnapshotJson(string runId, int totalCases, int failedCases)
    {
        var rate = failedCases * 100d / totalCases;
        return string.Join('\n',
            "{",
            $"  \"runId\": \"{runId}\",",
            "  \"evaluatedAt\": \"2026-11-12T18:00:00+00:00\",",
            $"  \"totalCases\": {totalCases.ToString(System.Globalization.CultureInfo.InvariantCulture)},",
            $"  \"failedCases\": {failedCases.ToString(System.Globalization.CultureInfo.InvariantCulture)},",
            $"  \"failureRate\": {rate.ToString(System.Globalization.CultureInfo.InvariantCulture)},",
            "  \"categoryCounts\": {",
            "    \"UngroundedClaim\": 0,",
            "    \"MissingExpectedFact\": 0,",
            "    \"EmptyAnswer\": 0,",
            $"    \"Other\": {failedCases.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
            "  }",
            "}");
    }

    private static string PolicyJson(double failureRate, int ungrounded, int missing) =>
        string.Join('\n',
            "{",
            $"  \"maxFailureRateRegressionPercentagePoints\": {failureRate.ToString(System.Globalization.CultureInfo.InvariantCulture)},",
            $"  \"maxAdditionalUngroundedClaimFailures\": {ungrounded.ToString(System.Globalization.CultureInfo.InvariantCulture)},",
            $"  \"maxAdditionalMissingExpectedFactFailures\": {missing.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
            "}");

    private static string LegacyReportJson => string.Join('\n',
        "{",
        "  \"status\": \"Passed\",",
        "  \"baselineCaseCount\": 100,",
        "  \"candidateCaseCount\": 100,",
        "  \"baselineFailureRate\": 10,",
        "  \"candidateFailureRate\": 15,",
        "  \"failureRateChangePercentagePoints\": 5,",
        "  \"failureReasons\": [],",
        "  \"exitCode\": 0",
        "}");

    private sealed class TempFiles : IDisposable
    {
        public TempFiles()
        {
            Directory.CreateDirectory(DirectoryPath);
        }

        public string DirectoryPath { get; } = Path.Combine(
            Path.GetTempPath(),
            "evaluation-comparability-" + Guid.NewGuid().ToString("N"));

        public string Write(string name, string text)
        {
            var path = PathOf(name);
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, text);
            return path;
        }

        public string PathOf(string name) => Path.Combine(DirectoryPath, name);

        public void Dispose()
        {
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }
    }
}
