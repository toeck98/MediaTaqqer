using MediaTaqqer.Library.History;
using MudBlazor;

namespace MediaTaqqer.Services;

/// <summary>Fragt vor dem Zurücknehmen nach und meldet das Ergebnis. Der Vorgang kann Tage alt sein, ein Versehen wäre teuer.</summary>
public sealed class UndoDialog(OperationHistory history, IDialogService dialogService, ISnackbar snackbar)
{
    /// <summary>Liefert <c>true</c>, wenn etwas zurückgenommen wurde.</summary>
    public async Task<bool> ConfirmAndUndoAsync(Operation operation)
    {
        var confirmed = await dialogService.ShowMessageBoxAsync(
            "Vorgang zurücknehmen?",
            $"{operation.DisplayText} vom {operation.StartedAt.LocalDateTime:dd.MM.yyyy HH:mm}",
            yesText: "Zurücknehmen",
            cancelText: "Abbrechen");
        if (confirmed != true) return false;

        var result = await history.UndoAsync(operation.Id);
        snackbar.Add(result.Message, result.Success ? Severity.Success : Severity.Error);
        return result.RestoredCount > 0;
    }
}
