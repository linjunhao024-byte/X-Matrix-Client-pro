using Avalonia.Controls;

namespace XMatrix.Desktop.Views;

/// <summary>
/// The honest placeholder for the nine pages P2 slice 2+ will build. It says
/// what will land there and offers no control at all — no fake toggles.
/// </summary>
public partial class PlaceholderView : UserControl
{
    public PlaceholderView()
    {
        InitializeComponent();
    }

    public void SetNote(string note) => NoteText.Text = note;
}
