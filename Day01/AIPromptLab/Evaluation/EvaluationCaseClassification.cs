// How one case's pass or fail changed from the baseline run to the candidate run.
// The match is the case id. The position of the case in either list is not used.
public enum EvaluationCaseClassification
{
    UnchangedPass,
    Regression,
    Improvement,
    UnchangedFailure
}
