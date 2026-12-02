using MicroinvestConvert.Core.Model;

namespace MicroinvestConvert.App.Forms;

/// <summary>
/// „Отмени“ (Ctrl+Z): the documents as they were before each of the last corrections. A correction
/// is announced before it is made (<see cref="Begin"/>) and kept once something did change
/// (<see cref="Commit"/>), so a value that was refused leaves nothing to undo.
/// </summary>
internal sealed class EditHistory
{
    /// <summary>How many corrections can be undone.</summary>
    public const int Steps = 20;

    private readonly LinkedList<List<(OperationDocument Document, DocumentState State)>> _steps = new();
    private List<(OperationDocument Document, DocumentState State)>? _pending;

    public bool CanUndo => _steps.Count > 0;

    public event Action? Changed;

    /// <summary>The documents are about to be corrected: how they are now.</summary>
    public void Begin(IEnumerable<OperationDocument> documents) =>
        _pending = [.. documents.Distinct().Select(d => (d, d.Capture()))];

    /// <summary>The documents were corrected: the step announced for them is kept.</summary>
    public void Commit(IReadOnlyList<OperationDocument> corrected)
    {
        var step = _pending;
        _pending = null;
        if (step is not { Count: > 0 } || !step.Exists(s => corrected.Contains(s.Document))) return;

        _steps.AddLast(step);
        if (_steps.Count > Steps) _steps.RemoveFirst();
        Changed?.Invoke();
    }

    /// <summary>Puts back the last correction; the documents it touched, none when there is nothing to undo.</summary>
    public IReadOnlyList<OperationDocument> Undo()
    {
        _pending = null;
        if (_steps.Last is not { } last) return [];

        _steps.RemoveLast();
        foreach (var (document, state) in last.Value) document.Restore(state);
        Changed?.Invoke();
        return [.. last.Value.Select(s => s.Document)];
    }
}
