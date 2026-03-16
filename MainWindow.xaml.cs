using System.Windows;
using System.Windows.Controls;
using PDFtools.Views;

namespace PDFtools;

public partial class MainWindow : Window
{
    private readonly MergeView    _mergeView    = new();
    private readonly OptimizeView _optimizeView = new();
    private readonly EditView     _editView     = new();
    private Button? _activeNavButton;

    public MainWindow()
    {
        InitializeComponent();
        MainContent.Content = _mergeView;
        _activeNavButton    = BtnNavMerge;
    }

    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;

        if (_activeNavButton != null)
            _activeNavButton.Style = (Style)FindResource("NavButtonStyle");

        button.Style     = (Style)FindResource("NavButtonActiveStyle");
        _activeNavButton = button;

        MainContent.Content = button.Tag?.ToString() switch
        {
            "merge"    => (object)_mergeView,
            "optimize" => _optimizeView,
            "edit"     => _editView,
            _          => _mergeView
        };
    }
}
