using PersonalDeck.Core.Entities;
using PersonalDeck.Core.Enums;

namespace PersonalDeck.Mobile.ViewModels;

public sealed class DeckButtonViewModel : ObservableBase
{
    private Color _currentBackground;
    private bool _isBusy;

    public DeckButton Model { get; }
    public string ButtonId => Model.ButtonId;
    public string Label => Model.Label;
    public int Row => Model.Row;
    public int Column => Model.Column;
    public int RowSpan => Model.RowSpan;
    public int ColumnSpan => Model.ColumnSpan;
    public bool IsFolder => !string.IsNullOrWhiteSpace(Model.TargetFolderId);
    public bool IsProfileSwitch => !string.IsNullOrWhiteSpace(Model.TargetProfileId);

    public Color BaseBackground { get; }
    public Color ForegroundColor { get; }

    public Color CurrentBackground
    {
        get => _currentBackground;
        private set => SetProperty(ref _currentBackground, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public DeckButtonViewModel(DeckButton model)
    {
        Model = model;
        BaseBackground = ParseColor(model.Style.BackgroundHex, Color.FromArgb("#1E293B"));
        ForegroundColor = ParseColor(model.Style.ForegroundHex, Color.FromArgb("#F8FAFC"));
        _currentBackground = BaseBackground;
    }

    public void SetExecuting()
    {
        IsBusy = true;
        CurrentBackground = Color.FromArgb("#0284C7");
    }

    public async Task FlashResultAsync(ExecutionStatus status)
    {
        IsBusy = false;
        CurrentBackground = status == ExecutionStatus.Succeeded
            ? Color.FromArgb("#16A34A")
            : Color.FromArgb("#DC2626");

        await Task.Delay(140).ConfigureAwait(true);
        CurrentBackground = BaseBackground;
    }

    private static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;
        try { return Color.FromArgb(hex); }
        catch { return fallback; }
    }
}
