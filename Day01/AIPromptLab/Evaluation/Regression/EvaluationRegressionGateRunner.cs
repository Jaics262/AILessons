using System.Globalization;
using System.Text;
using System.Text.Json;

// Runs EvaluationRegressionGate from two saved snapshot files.
// The gate owns the comparison and the policy. This runner loads the files, prints result.Report,
// and turns that result into a process exit code a pipeline can use.
// 0 means the gate passed. 1 means the gate failed. 2 means a snapshot file is missing or invalid.
// A missing or unreadable file stays 2. The gate does not see a snapshot that failed to load,
// so a broken file is not reported as a quality regression.
// File errors go to the error output. The gate report goes to the standard output.
// A command that omits --policy uses EvaluationRegressionPolicy.Default.
// It does not read a policy file. The gate comparison for that command is unchanged.
// --policy loads those limits from a JSON file and passes that policy to the same gate.
// A policy path is used as given, the same way a snapshot path is used.
// A missing policy file, invalid JSON, a missing field, or a negative limit exits 2.
// The gate does not run on that input, so a broken policy is not a quality regression.
// --validate-policy checks that same policy file and does not read a baseline or candidate snapshot.
// It does not run the gate, and it does not write a quality report.
// A valid policy prints its limits and exits 0.
// A missing or invalid policy exits 2 and names the policy file, using the same file error as a gate run.
// This option requires --policy. It cannot be combined with --baseline, --candidate, or --report.
// --report writes EvaluationQualityReport as JSON. The report copies the gate result.
// It does not apply the policy again.
// Metadata records the baseline and candidate bytes as the dataset fingerprint,
// the policy bytes that were read, and the UTC time of this run.
// A command that omits --policy fingerprints the default policy's canonical JSON.
// A missing input leaves that fingerprint null. The timestamp still records the run.
// --baseline-report loads a saved quality report and compares its fingerprints with this run.
// EvaluationReportComparability owns that comparison. The gate does not apply its policy again.
// Like-for-like comparison requires matching dataset fingerprints. A different dataset is reported
// and does not change the gate's 0 or 1 exit code. A different policy is its own finding:
// the thresholds changed, and the measured rates can still be compared.
// A missing fingerprint is unknown, not a match. A report saved before fingerprints existed
// is insufficient metadata, not a match.
// A missing or invalid baseline report exits 2. The gate does not run, so a broken report
// is not a quality regression. The error output names that file.
// This option cannot be combined with --validate-policy.
// The baseline report path is used as given, the same way a snapshot path is used.
// A missing or invalid snapshot still has an outcome: status Failed, exit code 2, and the file error.
// An invalid policy has the same outcome. Counts from a snapshot that did load are kept.
// The report includes that outcome when a report path was given. A count or rate that was not loaded
// is null, and the failure-rate change stays null because the gate did not run. The error output
// still names the file. Exit code 2 does not change.
// Write creates the report directory when it is missing.
// A relative --report path is resolved from the project directory, the folder that contains
// AIPromptLab.csproj. An absolute report path is used as given.
// If the report file cannot be written, the error output says so and the exit code stays the same.
// A relative path is shown relative to the project.
public static class EvaluationRegressionGateRunner
{
    public const string CommandName = "regression-gate";

    public const int PassedExitCode = 0;

    public const int FailedExitCode = 1;

    public const int InvalidSnapshotExitCode = 2;

    public const string Usage =
        $"Usage: {CommandName} --baseline <snapshot.json> --candidate <snapshot.json> [--policy <policy.json>] [--report <report.json>] [--baseline-report <quality.json>] | {CommandName} --validate-policy --policy <policy.json>";

    private const string BaselineOption = "--baseline";

    private const string CandidateOption = "--candidate";

    private const string PolicyOption = "--policy";

    private const string ReportOption = "--report";

    private const string BaselineReportOption = "--baseline-report";

    private const string ValidatePolicyOption = "--validate-policy";

    public static bool IsInvocation(IReadOnlyList<string>? args) =>
        args is { Count: > 0 } &&
        string.Equals(args[0], CommandName, StringComparison.OrdinalIgnoreCase);

    public static int Run(
        IReadOnlyList<string>? args,
        TextWriter? output = null,
        TextWriter? error = null,
        DateTimeOffset? runTimestampUtc = null)
    {
        error ??= Console.Error;
        if (!TryParse(
                args,
                out var baselinePath,
                out var candidatePath,
                out var policyPath,
                out var reportPath,
                out var baselineReportPath,
                out var validatePolicy,
                out var parseError))
        {
            error.WriteLine(parseError);
            return InvalidSnapshotExitCode;
        }

        if (validatePolicy)
        {
            return ValidatePolicy(policyPath, output, error);
        }

        if (policyPath is null)
        {
            return Run(
                baselinePath,
                candidatePath,
                output,
                error,
                reportPath: reportPath,
                runTimestampUtc: runTimestampUtc,
                baselineReportPath: baselineReportPath);
        }

        if (reportPath is not null && string.IsNullOrWhiteSpace(reportPath))
        {
            error.WriteLine($"The {ReportOption} file was not provided. {Usage}");
            return InvalidSnapshotExitCode;
        }

        if (string.IsNullOrWhiteSpace(policyPath))
        {
            error.WriteLine($"The {PolicyOption} file was not provided. {Usage}");
            return InvalidSnapshotExitCode;
        }

        if (!TryReadPolicy(policyPath, out var policy, out var policyContent, out var policyError) || policy is null)
        {
            return FailInvalidPolicy(
                policyError,
                baselinePath,
                candidatePath,
                reportPath,
                output,
                error,
                policyContent,
                runTimestampUtc,
                baselineReportPath);
        }

        return Run(
            baselinePath,
            candidatePath,
            output,
            error,
            policy,
            reportPath: reportPath,
            policyContent: policyContent,
            runTimestampUtc: runTimestampUtc,
            baselineReportPath: baselineReportPath);
    }

    public static string ProjectDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (IsProject(directory.FullName))
            {
                return directory.FullName;
            }

            var child = Path.Combine(directory.FullName, "AIPromptLab");
            if (IsProject(child))
            {
                return child;
            }

            var dayChild = Path.Combine(directory.FullName, "Day01", "AIPromptLab");
            if (IsProject(dayChild))
            {
                return dayChild;
            }

            directory = directory.Parent;
        }

        return Directory.GetCurrentDirectory();
    }

    public static int Run(
        string? baselinePath,
        string? candidatePath,
        TextWriter? output = null,
        TextWriter? error = null,
        EvaluationRegressionPolicy? policy = null,
        string? reportPath = null,
        string? reportBaseDirectory = null,
        byte[]? policyContent = null,
        DateTimeOffset? runTimestampUtc = null,
        string? baselineReportPath = null)
    {
        output ??= Console.Out;
        error ??= Console.Error;
        policy ??= EvaluationRegressionPolicy.Default;
        var timestamp = ToUtc(runTimestampUtc);
        if (reportPath is not null && string.IsNullOrWhiteSpace(reportPath))
        {
            error.WriteLine($"The {ReportOption} file was not provided. {Usage}");
            return InvalidSnapshotExitCode;
        }

        if (baselineReportPath is not null && string.IsNullOrWhiteSpace(baselineReportPath))
        {
            error.WriteLine($"The {BaselineReportOption} file was not provided. {Usage}");
            return InvalidSnapshotExitCode;
        }

        var reportDisplayPath = reportPath;
        if (reportPath is not null)
        {
            reportPath = ResolveReportPath(reportPath, reportBaseDirectory);
        }

        var baselineReady = TryRead(baselinePath, "baseline", out var baseline, out var baselineContent, out var baselineError);
        var candidateReady = TryRead(candidatePath, "candidate", out var candidate, out var candidateContent, out var candidateError);
        var baselineReportReady = true;
        EvaluationQualityReport? baselineReport = null;
        var baselineReportError = "";
        if (baselineReportPath is not null)
        {
            baselineReportReady = TryReadBaselineReport(
                baselineReportPath,
                out baselineReport,
                out baselineReportError);
        }

        if (!baselineReady || !candidateReady || !baselineReportReady || baseline is null || candidate is null)
        {
            var reasons = new List<string>();
            if (!baselineReady)
            {
                error.WriteLine(baselineError);
                reasons.Add(baselineError);
            }

            if (!candidateReady)
            {
                error.WriteLine(candidateError);
                reasons.Add(candidateError);
            }

            if (!baselineReportReady)
            {
                error.WriteLine(baselineReportError);
                reasons.Add(baselineReportError);
            }

            var detailed = PrepareReport(
                EvaluationQualityReport.FromInvalidInput(baseline, candidate, reasons),
                baselineContent,
                candidateContent,
                policyContent,
                policy,
                timestamp,
                baselineReport);
            WriteComparability(output, detailed);
            if (reportPath is not null)
            {
                TryWriteReport(reportPath, reportDisplayPath ?? reportPath, detailed, error);
            }

            return InvalidSnapshotExitCode;
        }

        var result = EvaluationRegressionGate.Evaluate(baseline, candidate, policy);
        output.WriteLine(result.Report);
        var exitCode = result.Passed ? PassedExitCode : FailedExitCode;
        var recorded = PrepareReport(
            EvaluationQualityReport.From(result),
            baselineContent,
            candidateContent,
            policyContent,
            policy,
            timestamp,
            baselineReport);
        WriteComparability(output, recorded);
        if (reportPath is not null)
        {
            TryWriteReport(reportPath, reportDisplayPath ?? reportPath, recorded, error);
        }

        return exitCode;
    }

    private static bool TryParse(
        IReadOnlyList<string>? args,
        out string baselinePath,
        out string candidatePath,
        out string? policyPath,
        out string? reportPath,
        out string? baselineReportPath,
        out bool validatePolicy,
        out string error)
    {
        baselinePath = "";
        candidatePath = "";
        policyPath = null;
        reportPath = null;
        baselineReportPath = null;
        validatePolicy = false;
        if (!IsInvocation(args))
        {
            error = Usage;
            return false;
        }

        var arguments = args ?? [];
        string? baseline = null;
        string? candidate = null;
        string? policy = null;
        string? report = null;
        string? baselineReport = null;
        var validate = false;
        for (var index = 1; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (IsOption(argument, BaselineOption))
            {
                if (!TryTakeOption(arguments, ref index, argument, BaselineOption, ref baseline, out error))
                {
                    return false;
                }

                continue;
            }

            if (IsOption(argument, CandidateOption))
            {
                if (!TryTakeOption(arguments, ref index, argument, CandidateOption, ref candidate, out error))
                {
                    return false;
                }

                continue;
            }

            if (IsOption(argument, PolicyOption))
            {
                if (!TryTakeOption(arguments, ref index, argument, PolicyOption, ref policy, out error))
                {
                    return false;
                }

                continue;
            }

            if (IsOption(argument, ReportOption))
            {
                if (!TryTakeOption(arguments, ref index, argument, ReportOption, ref report, out error))
                {
                    return false;
                }

                continue;
            }

            if (IsOption(argument, BaselineReportOption))
            {
                if (!TryTakeOption(arguments, ref index, argument, BaselineReportOption, ref baselineReport, out error))
                {
                    return false;
                }

                continue;
            }

            if (IsOption(argument, ValidatePolicyOption))
            {
                if (validate)
                {
                    error = $"The {ValidatePolicyOption} option was provided more than once. {Usage}";
                    return false;
                }

                if (argument.StartsWith(ValidatePolicyOption + "=", StringComparison.OrdinalIgnoreCase))
                {
                    error = $"The {ValidatePolicyOption} option does not take a value. {Usage}";
                    return false;
                }

                validate = true;
                continue;
            }

            error = $"Unknown argument '{argument}'. {Usage}";
            return false;
        }

        if (validate)
        {
            if (baseline is not null || candidate is not null || report is not null || baselineReport is not null)
            {
                error =
                    $"The {ValidatePolicyOption} option cannot be used with {BaselineOption}, {CandidateOption}, {ReportOption}, or {BaselineReportOption}. {Usage}";
                return false;
            }

            if (policy is null)
            {
                error = $"The {PolicyOption} file was not provided. {Usage}";
                return false;
            }

            validatePolicy = true;
            policyPath = policy;
            error = "";
            return true;
        }

        if (baseline is null || candidate is null)
        {
            error = Usage;
            return false;
        }

        baselinePath = baseline;
        candidatePath = candidate;
        policyPath = policy;
        reportPath = report;
        baselineReportPath = baselineReport;
        error = "";
        return true;
    }

    private static bool TryTakeOption(
        IReadOnlyList<string> arguments,
        ref int index,
        string argument,
        string name,
        ref string? value,
        out string error)
    {
        if (value is not null)
        {
            error = $"The {name} option was provided more than once. {Usage}";
            return false;
        }

        var prefix = name + "=";
        if (argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            value = argument[prefix.Length..];
            error = "";
            return true;
        }

        if (index + 1 >= arguments.Count || IsKnownOption(arguments[index + 1]))
        {
            error = $"The {name} file was not provided. {Usage}";
            return false;
        }

        index++;
        value = arguments[index];
        error = "";
        return true;
    }

    private static bool IsOption(string argument, string name) =>
        string.Equals(argument, name, StringComparison.OrdinalIgnoreCase) ||
        argument.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase);

    private static bool IsKnownOption(string argument) =>
        IsOption(argument, BaselineOption) ||
        IsOption(argument, CandidateOption) ||
        IsOption(argument, PolicyOption) ||
        IsOption(argument, ReportOption) ||
        IsOption(argument, BaselineReportOption) ||
        IsOption(argument, ValidatePolicyOption);

    private static string ResolveReportPath(string path, string? baseDirectory)
    {
        if (Path.IsPathFullyQualified(path))
        {
            return Path.GetFullPath(path);
        }

        var root = Path.GetFullPath(baseDirectory ?? ProjectDirectory());
        return Path.GetFullPath(path, root);
    }

    private static bool IsProject(string directory) =>
        File.Exists(Path.Combine(directory, "AIPromptLab.csproj"));

    private static EvaluationQualityReport PrepareReport(
        EvaluationQualityReport report,
        byte[]? baselineContent,
        byte[]? candidateContent,
        byte[]? policyContent,
        EvaluationRegressionPolicy? appliedPolicy,
        DateTimeOffset runTimestampUtc,
        EvaluationQualityReport? baselineReport)
    {
        var detailed = report.WithMetadata(new EvaluationRunMetadata(
            DatasetFingerprint(baselineContent, candidateContent),
            PolicyFingerprint(policyContent, appliedPolicy),
            runTimestampUtc));
        if (baselineReport is null)
        {
            return detailed;
        }

        return detailed.WithComparability(
            EvaluationReportComparability.Compare(baselineReport.Metadata, detailed.Metadata));
    }

    private static void WriteComparability(TextWriter output, EvaluationQualityReport report)
    {
        if (report.Comparability is EvaluationReportComparability comparability)
        {
            output.WriteLine(comparability.Report);
        }
    }

    private static void TryWriteReport(
        string path,
        string displayPath,
        EvaluationQualityReport report,
        TextWriter error)
    {
        try
        {
            EvaluationQualityReportJson.Write(path, report);
        }
        catch (IOException exception)
        {
            var message = exception.Message;
            if (!string.Equals(path, displayPath, StringComparison.OrdinalIgnoreCase))
            {
                message = message.Replace(path, displayPath, StringComparison.OrdinalIgnoreCase);
            }

            error.WriteLine(message);
        }
    }

    private static int FailInvalidPolicy(
        string policyError,
        string baselinePath,
        string candidatePath,
        string? reportPath,
        TextWriter? output,
        TextWriter error,
        byte[]? policyContent,
        DateTimeOffset? runTimestampUtc,
        string? baselineReportPath)
    {
        output ??= Console.Out;
        error.WriteLine(policyError);
        var reasons = new List<string> { policyError };
        var baselineReady = TryRead(baselinePath, "baseline", out var baseline, out var baselineContent, out var baselineError);
        var candidateReady = TryRead(candidatePath, "candidate", out var candidate, out var candidateContent, out var candidateError);
        if (!baselineReady)
        {
            error.WriteLine(baselineError);
            reasons.Add(baselineError);
        }

        if (!candidateReady)
        {
            error.WriteLine(candidateError);
            reasons.Add(candidateError);
        }

        EvaluationQualityReport? baselineReport = null;
        if (baselineReportPath is not null)
        {
            if (string.IsNullOrWhiteSpace(baselineReportPath))
            {
                var missing = $"The {BaselineReportOption} file was not provided. {Usage}";
                error.WriteLine(missing);
                reasons.Add(missing);
            }
            else if (!TryReadBaselineReport(baselineReportPath, out baselineReport, out var baselineReportError))
            {
                error.WriteLine(baselineReportError);
                reasons.Add(baselineReportError);
            }
        }

        var detailed = PrepareReport(
            EvaluationQualityReport.FromInvalidInput(baseline, candidate, reasons),
            baselineContent,
            candidateContent,
            policyContent,
            appliedPolicy: null,
            ToUtc(runTimestampUtc),
            baselineReport);
        WriteComparability(output, detailed);
        if (reportPath is not null)
        {
            var reportDisplayPath = reportPath;
            TryWriteReport(ResolveReportPath(reportPath, null), reportDisplayPath, detailed, error);
        }

        return InvalidSnapshotExitCode;
    }

    private static int ValidatePolicy(string? policyPath, TextWriter? output, TextWriter? error)
    {
        output ??= Console.Out;
        error ??= Console.Error;
        if (string.IsNullOrWhiteSpace(policyPath))
        {
            error.WriteLine($"The {PolicyOption} file was not provided. {Usage}");
            return InvalidSnapshotExitCode;
        }

        if (!TryReadPolicy(policyPath, out var policy, out _, out var policyError) || policy is null)
        {
            error.WriteLine(policyError);
            return InvalidSnapshotExitCode;
        }

        output.WriteLine(FormatValidPolicy(policy));
        return PassedExitCode;
    }

    private static string FormatValidPolicy(EvaluationRegressionPolicy policy)
    {
        return string.Join('\n',
            "Quality gate policy: VALID",
            $"Maximum failure-rate regression: {FormatPoints(policy.MaximumFailureRateRegression)} percentage points",
            $"Maximum additional ungrounded-claim failures: {policy.MaximumUngroundedClaimIncrease.ToString(CultureInfo.InvariantCulture)}",
            $"Maximum additional missing-fact failures: {policy.MaximumMissingExpectedFactIncrease.ToString(CultureInfo.InvariantCulture)}");
    }

    private static string FormatPoints(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    private static bool TryReadPolicy(
        string path,
        out EvaluationRegressionPolicy? policy,
        out byte[]? content,
        out string error)
    {
        policy = null;
        if (!TryReadFile(path, $"The policy file '{path}'", out content, out var json, out error))
        {
            return false;
        }

        try
        {
            policy = EvaluationRegressionPolicyJson.Deserialize(json);
        }
        catch (JsonException exception)
        {
            error = $"The policy file '{path}' is not valid. {exception.Message}";
            return false;
        }

        error = "";
        return true;
    }

    private static bool TryReadBaselineReport(
        string path,
        out EvaluationQualityReport? report,
        out string error)
    {
        report = null;
        if (!TryReadFile(path, $"The baseline report '{path}'", out _, out var json, out error))
        {
            return false;
        }

        try
        {
            report = EvaluationQualityReportJson.Deserialize(json);
        }
        catch (JsonException exception)
        {
            error = $"The baseline report '{path}' is not valid. {exception.Message}";
            return false;
        }

        error = "";
        return true;
    }

    private static bool TryRead(
        string? path,
        string role,
        out EvaluationSnapshot? snapshot,
        out byte[]? content,
        out string error)
    {
        snapshot = null;
        content = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            error = $"The {role} snapshot file was not provided.";
            return false;
        }

        if (!TryReadFile(path, $"The {role} snapshot file '{path}'", out content, out var json, out error))
        {
            return false;
        }

        try
        {
            snapshot = EvaluationSnapshotJson.Deserialize(json);
        }
        catch (JsonException exception)
        {
            error = $"The {role} snapshot file '{path}' is not valid. {exception.Message}";
            return false;
        }

        error = "";
        return true;
    }

    private static bool TryReadFile(
        string path,
        string label,
        out byte[]? content,
        out string json,
        out string error)
    {
        content = null;
        json = "";
        try
        {
            content = File.ReadAllBytes(path);
            json = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(content);
            if (json.Length > 0 && json[0] == '\uFEFF')
            {
                json = json[1..];
            }
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            error = $"{label} was not found.";
            return false;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or DecoderFallbackException)
        {
            error = $"{label} could not be read. {exception.Message}";
            return false;
        }

        error = "";
        return true;
    }

    private static string? DatasetFingerprint(byte[]? baselineContent, byte[]? candidateContent)
    {
        if (baselineContent is null || candidateContent is null)
        {
            return null;
        }

        return EvaluationInputFingerprints.Dataset(baselineContent, candidateContent);
    }

    private static string? PolicyFingerprint(byte[]? policyContent, EvaluationRegressionPolicy? appliedPolicy)
    {
        if (policyContent is not null)
        {
            return EvaluationInputFingerprints.Policy(policyContent);
        }

        if (appliedPolicy is not null)
        {
            return EvaluationInputFingerprints.Policy(EvaluationRegressionPolicyJson.CanonicalBytes(appliedPolicy));
        }

        return null;
    }

    private static DateTimeOffset ToUtc(DateTimeOffset? runTimestampUtc) =>
        (runTimestampUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
}
