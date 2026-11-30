// Compares the fingerprints of a saved baseline quality report with a candidate run.
// Like-for-like comparison requires both dataset fingerprints to be present and equal.
// The measured rates come from the dataset, so a dataset change is not a comparable regression.
// Policy fingerprints are reported on their own. A policy change means the pass/fail thresholds
// changed, which is a different fact from whether the same cases were scored.
// A policy difference does not by itself block like-for-like comparison of the measured rates.
// A missing fingerprint is unknown. Unknown is not a match, and two missing fingerprints are not equal.
// A report with no metadata was saved before fingerprints existed. That is insufficient metadata,
// not a match and not a recorded difference.
// The run timestamp is not compared. The same files at a later time stay comparable.
public sealed class EvaluationReportComparability
{
    public const string DatasetFingerprintsDiffer = "Dataset fingerprints differ.";

    public const string PolicyFingerprintsDiffer = "Policy fingerprints differ.";

    public const string InsufficientMetadata = "Insufficient metadata to compare the reports.";

    public const string DatasetFingerprintNotRecorded = "The dataset fingerprint was not recorded.";

    public const string BaselineDatasetFingerprintNotRecorded =
        "The baseline report did not record a dataset fingerprint.";

    public const string CandidateDatasetFingerprintNotRecorded =
        "The candidate report did not record a dataset fingerprint.";

    public const string PolicyFingerprintNotRecorded = "The policy fingerprint was not recorded.";

    public const string BaselinePolicyFingerprintNotRecorded =
        "The baseline report did not record a policy fingerprint.";

    public const string CandidatePolicyFingerprintNotRecorded =
        "The candidate report did not record a policy fingerprint.";

    public EvaluationReportComparability(
        bool? datasetMatch,
        bool? policyMatch,
        bool canCompareLikeForLike,
        IReadOnlyList<string> findings)
    {
        if (canCompareLikeForLike != (datasetMatch == true))
        {
            throw new ArgumentException(
                "Like-for-like comparison requires matching dataset fingerprints.",
                nameof(canCompareLikeForLike));
        }

        DatasetMatch = datasetMatch;
        PolicyMatch = policyMatch;
        CanCompareLikeForLike = canCompareLikeForLike;
        Findings = CopyFindings(findings);
    }

    public bool? DatasetMatch { get; }

    public bool? PolicyMatch { get; }

    public bool CanCompareLikeForLike { get; }

    public IReadOnlyList<string> Findings { get; }

    public string Report
    {
        get
        {
            var lines = new List<string>
            {
                CanCompareLikeForLike
                    ? "Comparability: like-for-like"
                    : "Comparability: not like-for-like"
            };
            foreach (var finding in Findings)
            {
                lines.Add($"- {finding}");
            }

            return string.Join('\n', lines);
        }
    }

    public static EvaluationReportComparability Compare(
        EvaluationRunMetadata? baseline,
        EvaluationRunMetadata? candidate)
    {
        if (baseline is null || candidate is null)
        {
            return new EvaluationReportComparability(null, null, false, [InsufficientMetadata]);
        }

        var findings = new List<string>();
        var datasetMatch = MatchFingerprint(
            baseline.DatasetFingerprint,
            candidate.DatasetFingerprint,
            DatasetFingerprintsDiffer,
            DatasetFingerprintNotRecorded,
            BaselineDatasetFingerprintNotRecorded,
            CandidateDatasetFingerprintNotRecorded,
            findings);
        var policyMatch = MatchFingerprint(
            baseline.PolicyFingerprint,
            candidate.PolicyFingerprint,
            PolicyFingerprintsDiffer,
            PolicyFingerprintNotRecorded,
            BaselinePolicyFingerprintNotRecorded,
            CandidatePolicyFingerprintNotRecorded,
            findings);
        return new EvaluationReportComparability(datasetMatch, policyMatch, datasetMatch == true, findings);
    }

    private static bool? MatchFingerprint(
        string? baseline,
        string? candidate,
        string differs,
        string neitherRecorded,
        string baselineMissing,
        string candidateMissing,
        List<string> findings)
    {
        if (baseline is null && candidate is null)
        {
            findings.Add(neitherRecorded);
            return null;
        }

        if (baseline is null)
        {
            findings.Add(baselineMissing);
            return null;
        }

        if (candidate is null)
        {
            findings.Add(candidateMissing);
            return null;
        }

        if (!string.Equals(baseline, candidate, StringComparison.Ordinal))
        {
            findings.Add(differs);
            return false;
        }

        return true;
    }

    private static IReadOnlyList<string> CopyFindings(IReadOnlyList<string> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        var copy = new string[findings.Count];
        for (var index = 0; index < findings.Count; index++)
        {
            copy[index] = findings[index] ?? throw new ArgumentException(
                "Comparability findings cannot contain null values.",
                nameof(findings));
        }

        return copy;
    }
}
