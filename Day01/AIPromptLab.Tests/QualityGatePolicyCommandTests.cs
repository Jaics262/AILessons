using System.Globalization;

namespace AIPromptLab.Tests;

public sealed class QualityGatePolicyCommandTests
{
    private static DateTimeOffset EvaluatedAt { get; } =
        new(2026, 11, 12, 18, 0, 0, TimeSpan.Zero);

    private const string BaselineJson = """
        {
          "runId": "baseline",
          "evaluatedAt": "2026-11-12T18:00:00+00:00",
          "totalCases": 100,
          "failedCases": 10,
          "failureRate": 10,
          "categoryCounts": {
            "UngroundedClaim": 0,
            "MissingExpectedFact": 0,
            "EmptyAnswer": 0,
            "Other": 10
          }
        }
        """;

    private const string CandidateJson = """
        {
          "runId": "candidate",
          "evaluatedAt": "2026-11-12T18:00:00+00:00",
          "totalCases": 100,
          "failedCases": 16,
          "failureRate": 16,
          "categoryCounts": {
            "UngroundedClaim": 0,
            "MissingExpectedFact": 0,
            "EmptyAnswer": 0,
            "Other": 16
          }
        }
        """;

    private const string MalformedPolicyMessage =
        "Expected depth to be zero at the end of the JSON payload. There is an open JSON object or array that should be closed. LineNumber: 0 | BytePositionInLine: 1.";

    public static IEnumerable<object[]> MissingRequiredFields { get; } =
    [
        [
            """
            {
              "maxAdditionalUngroundedClaimFailures": 0,
              "maxAdditionalMissingExpectedFactFailures": 1
            }
            """,
            "maxFailureRateRegressionPercentagePoints"
        ],
        [
            """
            {
              "maxFailureRateRegressionPercentagePoints": 6,
              "maxAdditionalMissingExpectedFactFailures": 1
            }
            """,
            "maxAdditionalUngroundedClaimFailures"
        ],
        [
            """
            {
              "maxFailureRateRegressionPercentagePoints": 6,
              "maxAdditionalUngroundedClaimFailures": 0
            }
            """,
            "maxAdditionalMissingExpectedFactFailures"
        ]
    ];

    public static IEnumerable<object[]> NegativeThresholds { get; } =
    [
        [
            PolicyJson(-1, 0, 1),
            "'maxFailureRateRegressionPercentagePoints' must be a non-negative number."
        ],
        [
            PolicyJson(6, -1, 1),
            "'maxAdditionalUngroundedClaimFailures' must be a non-negative integer."
        ],
        [
            PolicyJson(6, 0, -1),
            "'maxAdditionalMissingExpectedFactFailures' must be a non-negative integer."
        ]
    ];

    [Fact]
    public void Stricter_policy_fails_the_snapshots_a_custom_policy_passes()
    {
        var baseline = Baseline();
        var candidate = Candidate();
        var passingPolicy = new EvaluationRegressionPolicy(6d, 0, 1);
        var stricterPolicy = new EvaluationRegressionPolicy(5d, 0, 1);
        using var files = new TempFiles();
        var baselinePath = files.Write("baseline.json", BaselineJson);
        var candidatePath = files.Write("candidate.json", CandidateJson);
        var passingPath = files.Write("passing-policy.json", PolicyJson(6, 0, 1));
        var stricterPath = files.Write("stricter-policy.json", PolicyJson(5, 0, 1));

        var passing = Run(Gate(baselinePath, candidatePath, passingPath));
        var stricter = Run(Gate(baselinePath, candidatePath, stricterPath));
        var expectedPass = EvaluationRegressionGate.Evaluate(baseline, candidate, passingPolicy);
        var expectedFail = EvaluationRegressionGate.Evaluate(baseline, candidate, stricterPolicy);

        Assert.True(expectedPass.Passed);
        Assert.False(expectedFail.Passed);
        Assert.Equal(6d, expectedPass.Comparison!.FailureRateChange);
        Assert.Equal(expectedPass.Comparison.FailureRateChange, expectedFail.Comparison!.FailureRateChange);
        AssertReport(expectedPass, passing);
        AssertReport(expectedFail, stricter);
        Assert.NotEqual(passing.Output, stricter.Output);
    }

    [Fact]
    public void Missing_policy_file_exits_two_and_does_not_run_the_gate()
    {
        using var files = new TempFiles();
        var missing = files.PathOf("missing-policy.json");

        var (code, output, error) = Run(Gate(
            files.Write("baseline.json", BaselineJson),
            files.Write("candidate.json", CandidateJson),
            missing));

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, code);
        Assert.Equal(string.Empty, output);
        Assert.Equal($"The policy file '{missing}' was not found.{Environment.NewLine}", error);
    }

    [Fact]
    public void Malformed_policy_json_exits_two_and_does_not_run_the_gate()
    {
        using var files = new TempFiles();
        var policyPath = files.Write("policy.json", "{");

        var (code, output, error) = Run(Gate(
            files.Write("baseline.json", BaselineJson),
            files.Write("candidate.json", CandidateJson),
            policyPath));

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, code);
        Assert.Equal(string.Empty, output);
        Assert.Equal(
            $"The policy file '{policyPath}' is not valid. {MalformedPolicyMessage}{Environment.NewLine}",
            error);
    }

    [Theory]
    [MemberData(nameof(MissingRequiredFields))]
    public void Missing_required_policy_field_exits_two(string json, string fieldName)
    {
        using var files = new TempFiles();
        var policyPath = files.Write("policy.json", json);

        var (code, output, error) = Run(Gate(
            files.Write("baseline.json", BaselineJson),
            files.Write("candidate.json", CandidateJson),
            policyPath));

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, code);
        Assert.Equal(string.Empty, output);
        Assert.Equal(
            $"The policy file '{policyPath}' is not valid. The quality gate policy is missing '{fieldName}'.{Environment.NewLine}",
            error);
    }

    [Theory]
    [MemberData(nameof(NegativeThresholds))]
    public void Negative_policy_threshold_exits_two(string json, string message)
    {
        using var files = new TempFiles();
        var policyPath = files.Write("policy.json", json);

        var (code, output, error) = Run(Gate(
            files.Write("baseline.json", BaselineJson),
            files.Write("candidate.json", CandidateJson),
            policyPath));

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, code);
        Assert.Equal(string.Empty, output);
        Assert.Equal(
            $"The policy file '{policyPath}' is not valid. {message}{Environment.NewLine}",
            error);
    }

    [Fact]
    public void Command_without_policy_uses_the_default_policy()
    {
        var baseline = Baseline();
        var candidate = Candidate();
        using var files = new TempFiles();
        var baselinePath = files.Write("baseline.json", BaselineJson);
        var candidatePath = files.Write("candidate.json", CandidateJson);
        var unusedLoosePolicy = files.Write("loose-policy.json", PolicyJson(6, 0, 1));
        var reportPath = files.PathOf("quality.json");

        var omitted = Run(
            "regression-gate",
            "--baseline",
            baselinePath,
            "--candidate",
            candidatePath,
            "--report",
            reportPath);
        var expected = EvaluationRegressionGate.Evaluate(
            baseline,
            candidate,
            EvaluationRegressionPolicy.Default);
        var report = EvaluationQualityReportJson.Deserialize(File.ReadAllText(reportPath));
        var loose = Run(Gate(baselinePath, candidatePath, unusedLoosePolicy));

        Assert.False(expected.Passed);
        Assert.Equal(5d, EvaluationRegressionPolicy.Default.MaximumFailureRateRegression);
        AssertReport(expected, omitted);
        Assert.Equal(
            EvaluationQualityReportJson.Serialize(EvaluationQualityReport.From(expected)),
            EvaluationQualityReportJson.Serialize(
                EvaluationQualityReportJson.Deserialize(File.ReadAllText(reportPath)).WithoutMetadata()));
        Assert.Equal(expected.FailureReasons, report.FailureReasons);
        Assert.Equal(EvaluationRegressionGateRunner.FailedExitCode, report.ExitCode);
        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, loose.ExitCode);
        Assert.NotEqual(omitted.Output, loose.Output);
        Assert.True(File.Exists(unusedLoosePolicy));
    }

    [Fact]
    public void Repeated_runs_with_the_same_inputs_produce_the_same_result()
    {
        var baseline = Baseline();
        var candidate = Candidate();
        var passingPolicy = new EvaluationRegressionPolicy(6d, 0, 1);
        var stricterPolicy = new EvaluationRegressionPolicy(5d, 0, 1);
        using var files = new TempFiles();
        var baselinePath = files.Write("baseline.json", BaselineJson);
        var candidatePath = files.Write("candidate.json", CandidateJson);
        var passingPath = files.Write("passing-policy.json", PolicyJson(6, 0, 1));
        var stricterPath = files.Write("stricter-policy.json", PolicyJson(5, 0, 1));
        var missing = files.PathOf("missing-policy.json");

        var passing = RunTwice(Gate(baselinePath, candidatePath, passingPath, files.PathOf("pass-a.json")), Gate(
            baselinePath,
            candidatePath,
            passingPath,
            files.PathOf("pass-b.json")));
        var stricter = RunTwice(Gate(baselinePath, candidatePath, stricterPath, files.PathOf("fail-a.json")), Gate(
            baselinePath,
            candidatePath,
            stricterPath,
            files.PathOf("fail-b.json")));
        var omitted = RunTwice(
            Gate(baselinePath, candidatePath, report: files.PathOf("default-a.json")),
            Gate(baselinePath, candidatePath, report: files.PathOf("default-b.json")));
        var invalid = RunTwice(
            Gate(baselinePath, candidatePath, missing),
            Gate(baselinePath, candidatePath, missing));

        AssertSameRun(passing);
        AssertSameRun(stricter);
        AssertSameRun(omitted);
        AssertSameRun(invalid);
        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, passing.First.ExitCode);
        Assert.Equal(EvaluationRegressionGateRunner.FailedExitCode, stricter.First.ExitCode);
        Assert.Equal(EvaluationRegressionGateRunner.FailedExitCode, omitted.First.ExitCode);
        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, invalid.First.ExitCode);
        Assert.Equal(
            EvaluationRegressionGate.Evaluate(baseline, candidate, passingPolicy).Report + Environment.NewLine,
            passing.First.Output);
        Assert.Equal(
            EvaluationRegressionGate.Evaluate(baseline, candidate, stricterPolicy).Report + Environment.NewLine,
            stricter.First.Output);
        Assert.Equal(
            EvaluationRegressionGate.Evaluate(baseline, candidate, EvaluationRegressionPolicy.Default).Report + Environment.NewLine,
            omitted.First.Output);
        Assert.Equal(stricter.First.Output, omitted.First.Output);
        Assert.Equal(string.Empty, invalid.First.Output);
        AssertSameRecordedInputs(files.PathOf("pass-a.json"), files.PathOf("pass-b.json"));
        AssertSameRecordedInputs(files.PathOf("fail-a.json"), files.PathOf("fail-b.json"));
        AssertSameRecordedInputs(files.PathOf("default-a.json"), files.PathOf("default-b.json"));
        Assert.Equal(
            EvaluationQualityReportJson.Serialize(EvaluationQualityReport.From(
                EvaluationRegressionGate.Evaluate(baseline, candidate, passingPolicy))),
            EvaluationQualityReportJson.Serialize(
                EvaluationQualityReportJson.Deserialize(File.ReadAllText(files.PathOf("pass-a.json"))).WithoutMetadata()));
    }

    [Fact]
    public void Validate_policy_prints_the_checked_in_limits()
    {
        var policyPath = Path.Combine(
            EvaluationRegressionGateRunner.ProjectDirectory(),
            "Evaluation",
            "quality-gate-policy.json");

        var spaced = Run(
            "regression-gate",
            "--validate-policy",
            "--policy",
            policyPath);
        var equals = Run(
            "Regression-Gate",
            "--policy=" + policyPath,
            "--Validate-Policy");

        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, spaced.ExitCode);
        Assert.Equal(ValidPolicyOutput(5d, 0, 1), spaced.Output);
        Assert.Equal(string.Empty, spaced.Error);
        Assert.Equal(spaced, equals);
        Assert.DoesNotContain("Regression gate:", spaced.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_policy_prints_the_limits_from_the_file()
    {
        using var files = new TempFiles();
        var policyPath = files.Write("policy.json", PolicyJson(5.5, 2, 0));

        var (code, output, error) = Run(
            "regression-gate",
            "--policy",
            policyPath,
            "--validate-policy");

        Assert.Equal(EvaluationRegressionGateRunner.PassedExitCode, code);
        Assert.Equal(ValidPolicyOutput(5.5d, 2, 0), output);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void Validate_policy_exits_two_when_the_policy_file_is_missing_or_malformed()
    {
        using var files = new TempFiles();
        var missing = files.PathOf("missing-policy.json");
        var policyPath = files.Write("policy.json", "{");
        var baselinePath = files.Write("baseline.json", BaselineJson);
        var candidatePath = files.Write("candidate.json", CandidateJson);

        var missingResult = Run("regression-gate", "--validate-policy", "--policy", missing);
        var malformed = Run("regression-gate", "--validate-policy", "--policy", policyPath);
        var gate = Run(Gate(baselinePath, candidatePath, policyPath));

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, missingResult.ExitCode);
        Assert.Equal(string.Empty, missingResult.Output);
        Assert.Equal($"The policy file '{missing}' was not found.{Environment.NewLine}", missingResult.Error);
        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, malformed.ExitCode);
        Assert.Equal(string.Empty, malformed.Output);
        Assert.Equal(gate.Error, malformed.Error);
        Assert.Equal(
            $"The policy file '{policyPath}' is not valid. {MalformedPolicyMessage}{Environment.NewLine}",
            malformed.Error);
    }

    [Theory]
    [MemberData(nameof(MissingRequiredFields))]
    public void Validate_policy_exits_two_when_a_required_field_is_missing(string json, string fieldName)
    {
        using var files = new TempFiles();
        var policyPath = files.Write("policy.json", json);

        var (code, output, error) = Run("regression-gate", "--validate-policy", "--policy", policyPath);

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, code);
        Assert.Equal(string.Empty, output);
        Assert.Equal(
            $"The policy file '{policyPath}' is not valid. The quality gate policy is missing '{fieldName}'.{Environment.NewLine}",
            error);
    }

    [Theory]
    [MemberData(nameof(NegativeThresholds))]
    public void Validate_policy_exits_two_when_a_threshold_is_negative(string json, string message)
    {
        using var files = new TempFiles();
        var policyPath = files.Write("policy.json", json);

        var (code, output, error) = Run("regression-gate", "--validate-policy", "--policy", policyPath);

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, code);
        Assert.Equal(string.Empty, output);
        Assert.Equal(
            $"The policy file '{policyPath}' is not valid. {message}{Environment.NewLine}",
            error);
    }

    [Fact]
    public void Validate_policy_requires_a_policy_file_and_does_not_read_snapshots()
    {
        using var files = new TempFiles();
        var policyPath = files.Write("policy.json", PolicyJson(5, 0, 1));
        var missingSnapshot = files.PathOf("missing-snapshot.json");

        var omitted = Run("regression-gate", "--validate-policy");
        var blank = Run("regression-gate", "--validate-policy", "--policy=");
        var repeated = Run(
            "regression-gate",
            "--validate-policy",
            "--validate-policy",
            "--policy",
            policyPath);
        var valued = Run("regression-gate", "--validate-policy=true", "--policy", policyPath);
        var combined = Run(
            "regression-gate",
            "--validate-policy",
            "--policy",
            policyPath,
            "--baseline",
            missingSnapshot,
            "--candidate",
            missingSnapshot,
            "--report",
            files.PathOf("quality.json"));

        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, omitted.ExitCode);
        Assert.Contains("The --policy file was not provided.", omitted.Error, StringComparison.Ordinal);
        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, blank.ExitCode);
        Assert.Contains("The --policy file was not provided.", blank.Error, StringComparison.Ordinal);
        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, repeated.ExitCode);
        Assert.Contains("The --validate-policy option was provided more than once.", repeated.Error, StringComparison.Ordinal);
        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, valued.ExitCode);
        Assert.Contains("The --validate-policy option does not take a value.", valued.Error, StringComparison.Ordinal);
        Assert.Equal(EvaluationRegressionGateRunner.InvalidSnapshotExitCode, combined.ExitCode);
        Assert.Contains(
            "The --validate-policy option cannot be used with --baseline, --candidate, --report, or --baseline-report.",
            combined.Error,
            StringComparison.Ordinal);
        Assert.DoesNotContain(missingSnapshot, combined.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("was not found", omitted.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("was not found", blank.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("was not found", combined.Error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, omitted.Output);
        Assert.Equal(string.Empty, blank.Output);
        Assert.Equal(string.Empty, repeated.Output);
        Assert.Equal(string.Empty, valued.Output);
        Assert.Equal(string.Empty, combined.Output);
        Assert.False(File.Exists(files.PathOf("quality.json")));
    }

    private static string ValidPolicyOutput(double failureRate, int ungrounded, int missing)
    {
        var points = failureRate.ToString("0.###", CultureInfo.InvariantCulture);
        return string.Join('\n',
            "Quality gate policy: VALID",
            $"Maximum failure-rate regression: {points} percentage points",
            $"Maximum additional ungrounded-claim failures: {ungrounded.ToString(CultureInfo.InvariantCulture)}",
            $"Maximum additional missing-fact failures: {missing.ToString(CultureInfo.InvariantCulture)}")
            + Environment.NewLine;
    }

    private static (int ExitCode, string Output, string Error) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = EvaluationRegressionGateRunner.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    private static (CommandResult First, CommandResult Second) RunTwice(string[] firstArgs, string[] secondArgs)
    {
        var first = Run(firstArgs);
        var second = Run(secondArgs);
        return (
            new CommandResult(first.ExitCode, first.Output, first.Error),
            new CommandResult(second.ExitCode, second.Output, second.Error));
    }

    private static void AssertSameRecordedInputs(string leftPath, string rightPath)
    {
        var left = EvaluationQualityReportJson.Deserialize(File.ReadAllText(leftPath));
        var right = EvaluationQualityReportJson.Deserialize(File.ReadAllText(rightPath));
        Assert.Equal(
            EvaluationQualityReportJson.Serialize(left.WithoutMetadata()),
            EvaluationQualityReportJson.Serialize(right.WithoutMetadata()));
        Assert.Equal(left.Metadata!.DatasetFingerprint, right.Metadata!.DatasetFingerprint);
        Assert.Equal(left.Metadata.PolicyFingerprint, right.Metadata.PolicyFingerprint);
    }

    private static void AssertSameRun((CommandResult First, CommandResult Second) run)
    {
        Assert.Equal(run.First.ExitCode, run.Second.ExitCode);
        Assert.Equal(run.First.Output, run.Second.Output);
        Assert.Equal(run.First.Error, run.Second.Error);
    }

    private static void AssertReport(
        EvaluationRegressionResult expected,
        (int ExitCode, string Output, string Error) actual)
    {
        var expectedCode = expected.Passed
            ? EvaluationRegressionGateRunner.PassedExitCode
            : EvaluationRegressionGateRunner.FailedExitCode;
        Assert.Equal(expectedCode, actual.ExitCode);
        Assert.Equal(expected.Report + Environment.NewLine, actual.Output);
        Assert.Equal(string.Empty, actual.Error);
    }

    private static string[] Gate(
        string baseline,
        string candidate,
        string? policy = null,
        string? report = null)
    {
        var args = new List<string>
        {
            "regression-gate",
            "--baseline",
            baseline,
            "--candidate",
            candidate
        };
        if (policy is not null)
        {
            args.Add("--policy");
            args.Add(policy);
        }

        if (report is not null)
        {
            args.Add("--report");
            args.Add(report);
        }

        return [.. args];
    }

    private static string PolicyJson(double failureRate, int ungrounded, int missing) =>
        string.Join('\n',
            "{",
            $"  \"{EvaluationRegressionPolicyJson.MaximumFailureRateRegressionProperty}\": {failureRate.ToString(CultureInfo.InvariantCulture)},",
            $"  \"{EvaluationRegressionPolicyJson.MaximumUngroundedClaimIncreaseProperty}\": {ungrounded.ToString(CultureInfo.InvariantCulture)},",
            $"  \"{EvaluationRegressionPolicyJson.MaximumMissingExpectedFactIncreaseProperty}\": {missing.ToString(CultureInfo.InvariantCulture)}",
            "}");

    private static EvaluationSnapshot Baseline() => Snapshot("baseline", 100, 10, other: 10);

    private static EvaluationSnapshot Candidate() => Snapshot("candidate", 100, 16, other: 16);

    private static EvaluationSnapshot Snapshot(
        string runId,
        int totalCases,
        int failedCases,
        int ungrounded = 0,
        int missing = 0,
        int empty = 0,
        int other = 0)
    {
        return new EvaluationSnapshot(
            runId,
            EvaluatedAt,
            totalCases,
            failedCases,
            failedCases * 100d / totalCases,
            new Dictionary<EvaluationFailureCategory, int>
            {
                [EvaluationFailureCategory.UngroundedClaim] = ungrounded,
                [EvaluationFailureCategory.MissingExpectedFact] = missing,
                [EvaluationFailureCategory.EmptyAnswer] = empty,
                [EvaluationFailureCategory.Other] = other
            });
    }

    private readonly record struct CommandResult(int ExitCode, string Output, string Error);

    private sealed class TempFiles : IDisposable
    {
        private readonly string _directory = Path.Combine(
            Path.GetTempPath(),
            "quality-gate-policy-" + Guid.NewGuid().ToString("N"));

        public TempFiles()
        {
            Directory.CreateDirectory(_directory);
        }

        public string Write(string name, string json)
        {
            var path = Path.Combine(_directory, name);
            File.WriteAllText(path, json);
            return path;
        }

        public string PathOf(string name) => Path.Combine(_directory, name);

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
    }
}
