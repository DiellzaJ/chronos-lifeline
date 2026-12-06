namespace Chronos.Web.Services;

public enum ActionFeedbackStatus { Idle, Running, Succeeded, Warning, Failed }

public sealed record ActionFeedbackState(
    ActionFeedbackStatus Status,
    string Operation,
    string Message,
    string? Scenario = null,
    long Revision = 0,
    string? Inputs = null,
    TimeSpan? AlgorithmElapsed = null,
    DateTimeOffset? CompletedAt = null)
{
    public static ActionFeedbackState Running(string operation, string scenario, long revision, string inputs) =>
        new(ActionFeedbackStatus.Running, operation, $"Running {operation.ToLowerInvariant()}…", scenario, revision, inputs);

    public static ActionFeedbackState Success(string operation, string message, string scenario, long revision,
        string inputs, TimeSpan? algorithmElapsed = null) =>
        new(ActionFeedbackStatus.Succeeded, operation, message, scenario, revision, inputs,
            algorithmElapsed, DateTimeOffset.UtcNow);

    public static ActionFeedbackState Failure(string operation, string error, string scenario, long revision, string inputs) =>
        new(ActionFeedbackStatus.Failed, operation, $"{operation} failed: {error}", scenario, revision, inputs,
            CompletedAt: DateTimeOffset.UtcNow);
}
