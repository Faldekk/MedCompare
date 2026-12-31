using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using MedCompare.ViewModels;

namespace MedCompare;

public partial class MainWindow : Window
{
    private bool _isNavigationCollapsed;
    private bool _isAutoCollapsed;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();

        DataContext = viewModel;
        UpdateNavigationState();
        Loaded += FitInitialWindowToScreen;
        SizeChanged += (_, e) => ApplyResponsiveLayout(e.NewSize.Width);
        Presentation.UiLanguage.Current.PropertyChanged += OnLanguageChanged;
        Closed += (_, _) => Presentation.UiLanguage.Current.PropertyChanged -= OnLanguageChanged;
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == WidthProperty && MainTabs is not null && e.NewValue is double width && double.IsFinite(width))
            ApplyResponsiveLayout(width);
    }

    private void ApplyResponsiveLayout(double width)
    {
        if (width <= 0) return;
        MainTabs.Margin = width < 1040 ? new Thickness(16) : new Thickness(28, 24, 28, 24);
        if (width < 1040 && !_isNavigationCollapsed)
        { _isAutoCollapsed = true; SetNavigationCollapsed(true); }
        else if (width >= 1120 && _isAutoCollapsed)
        { _isAutoCollapsed = false; SetNavigationCollapsed(false); }
    }

    private void FitInitialWindowToScreen(object sender, RoutedEventArgs e)
    {
        Loaded -= FitInitialWindowToScreen;
        if (WindowState != WindowState.Normal) return;
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, area.Width);
        MinHeight = Math.Min(MinHeight, area.Height);
        Width = Math.Min(Width, area.Width);
        Height = Math.Min(Height, area.Height);
        Left = Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width));
        Top = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height));
    }

    private void Navigate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element)
        {
            return;
        }

        if (element.Tag is null)
        {
            return;
        }

        if (!int.TryParse(element.Tag.ToString(), out var tabIndex))
        {
            return;
        }

        if (tabIndex >= 0 && tabIndex < MainTabs.Items.Count)
            MainTabs.SetCurrentValue(Selector.SelectedIndexProperty, tabIndex);
    }

    private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.Source, MainTabs)) UpdateNavigationState();
    }

    private void UpdateNavigationState()
    {
        if (MainTabs is null || ExpandedNavigation is null || CollapsedNavigation is null) return;
        foreach (var button in NavigationButtons(ExpandedNavigation).Concat(NavigationButtons(CollapsedNavigation)))
            button.SetCurrentValue(Selector.IsSelectedProperty,
                int.TryParse(button.Tag?.ToString(), out var index) && index == MainTabs.SelectedIndex);
    }

    private static IEnumerable<Button> NavigationButtons(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is Button button) yield return button;
            foreach (var descendant in NavigationButtons(child)) yield return descendant;
        }
    }

    private void ToggleNavigation_Click(object sender, RoutedEventArgs e)
    {
        _isAutoCollapsed = false;
        SetNavigationCollapsed(!_isNavigationCollapsed);
    }

    private void SetNavigationCollapsed(bool collapsed)
    {
        _isNavigationCollapsed = collapsed;
        NavigationToggle.Focus();
        UpdateNavigationLanguage();
        NavigationNotice.Visibility = _isNavigationCollapsed ? Visibility.Collapsed : Visibility.Visible;

        NavigationColumn.Width = _isNavigationCollapsed
            ? new GridLength(64)
            : new GridLength(246);

        ExpandedNavigation.Visibility = _isNavigationCollapsed
            ? Visibility.Collapsed
            : Visibility.Visible;

        CollapsedNavigation.Visibility = _isNavigationCollapsed
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Presentation.UiLanguage.Language)) UpdateNavigationLanguage();
    }

    private void UpdateNavigationLanguage()
    {
        NavigationToggle.ToolTip = _isNavigationCollapsed ? MedCompare.Localization.DiagnosticText.Get("Rozwiń menu") : MedCompare.Localization.DiagnosticText.Get("Zwiń menu");
        AutomationProperties.SetName(NavigationToggle, _isNavigationCollapsed ? MedCompare.Localization.DiagnosticText.Get("Rozwiń menu nawigacyjne") : MedCompare.Localization.DiagnosticText.Get("Zwiń menu nawigacyjne"));
    }
}
