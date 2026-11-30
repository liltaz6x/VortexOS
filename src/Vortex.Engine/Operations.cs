using Vortex.Core;

namespace Vortex.Engine;

public interface IOperationHandler
{
    string Key { get; }
    Privilege Privilege { get; }
    bool Accepts(string desired);
    Task<string> DetectAsync(CancellationToken token);
    Task<string> ResolveAsync(string desired, CancellationToken token);
    bool IsEqual(string expected, string actual) => string.Equals(expected, actual, StringComparison.Ordinal);
    Task WriteAsync(string value, CancellationToken token);
}

public enum PreviewState { Ready, AlreadySet, Blocked }
public sealed record PreviewItem(string Id, string Name, string Explanation, string Category, Risk Risk,
    Privilege Privilege, bool RestartRequired, PreviewState State, string Reason);
public sealed record OperationEvent(string Operation, string Stage, string Message);
public sealed record ApplyResult(Guid TransactionId, int Applied, int AlreadySet, bool RestartRequired);
