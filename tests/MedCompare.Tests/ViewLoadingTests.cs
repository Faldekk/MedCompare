using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.Input;
using MedCompare.Presentation.Behaviors;
using MedCompare.Features.ChPLNavigator;
using MedCompare.Features.EvidenceAssistant;
using MedCompare.Features.IcdLooker;
using MedCompare.Features.InteractionChecker;
using MedCompare.Features.PolishRegistry;
using MedCompare.Views;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MedCompare.Tests;

[TestClass]
public sealed class ViewLoadingTests
{
    [TestMethod]
    public void FeatureViews_LoadAndLayoutWithSharedApplicationResources()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                // Load the actual shared theme without constructing production App:
                // pumping WPF must not execute DI, migrations or database startup.
                var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                using var themeStream = typeof(ViewLoadingTests).Assembly.GetManifestResourceStream("MedCompare.Tests.AppTheme.xaml")!;
                var theme = XDocument.Load(themeStream);
                XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
                var dictionary = new XElement(presentation + "ResourceDictionary",
                    theme.Root!.Attributes().Where(attribute => attribute.IsNamespaceDeclaration),
                    theme.Root.Element(presentation + "Application.Resources")!.Elements());
                app.Resources = (ResourceDictionary)XamlReader.Parse(dictionary.ToString());

                UserControl[] views =
                [
                    new EvidenceAssistantView(),
                    new ChPLNavigatorView(),
                    new InteractionCheckerView(),
                    new PolishRegistryView(),
                    new IcdLookerView(),
                    new DataManagementView(),
                    new DatabaseStatusView(),
                    new AuditLogView(),
                    new HistoryView(),
                    new SettingsView()
                ];

                foreach (var view in views)
                {
                    view.Measure(new Size(1100, 760));
                    view.Arrange(new Rect(0, 0, 1100, 760));
                    view.UpdateLayout();
                }

                var registryView = views.OfType<PolishRegistryView>().Single();
                var registryFixture = new PolishDrugRegistryViewModel(null!, null!);
                registryFixture.CompositionPreview = RegistryCompositionUiTests.Result(10);
                registryView.DataContext = registryFixture;
                registryView.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                foreach (var size in new[] { new Size(620, 480), new Size(900, 600), new Size(1100, 760) })
                {
                    registryView.Measure(size); registryView.Arrange(new Rect(new Point(), size)); registryView.UpdateLayout();
                    var page = (ScrollViewer)registryView.FindName("RegistryPageScroll");
                    Assert.IsTrue(page.ScrollableHeight > 0, "Small windows must scroll instead of overlapping the preview/results.");
                    var components = (ScrollViewer)registryView.FindName("CompositionComponentsScroll");
                    // This is a detached visual tree, so IsVisible is false until attached to a window.
                    Assert.AreEqual(Visibility.Visible, ((FrameworkElement)components.Parent).Visibility);
                    Assert.IsTrue(components.ActualHeight > 0 && components.ActualHeight <= 180,
                        $"Preview height must be bounded and nonzero: {components.ActualHeight}");
                    Assert.IsFalse(((Button)registryView.FindName("ConfirmCompositionButton")).IsEnabled,
                        "A visual preview alone must not enable an unconfigured handoff.");
                }

                registryFixture.CompositionPreview = RegistryCompositionUiTests.FormResult(10);
                registryView.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                foreach (var size in new[] { new Size(620, 480), new Size(900, 600) })
                {
                    registryView.Measure(size); registryView.Arrange(new Rect(new Point(), size)); registryView.UpdateLayout();
                    var acknowledgement = (CheckBox)registryView.FindName("ChemicalFormAcknowledgement");
                    Assert.AreEqual(Visibility.Visible, acknowledgement.Visibility);
                    Assert.AreEqual(false, acknowledgement.IsChecked);
                    Assert.IsTrue(acknowledgement.ActualHeight > 0);
                    Assert.IsTrue(acknowledgement.ActualWidth <= size.Width, "Form acknowledgement must stay within the small-window width.");
                    Assert.IsFalse(((Button)registryView.FindName("ConfirmCompositionButton")).IsEnabled);
                }

                var databaseView = views.OfType<DatabaseStatusView>().Single();
                var databaseFixture = new MedCompare.Application.Models.DatabaseStatusResult
                {
                    DatabasePath = @"C:\synthetic-copy\data\medcompare.db",
                    Tables = [new() { Table = "drugs", Rows = 7 }, new() { Table = "optional_missing", Rows = null }]
                };
                databaseView.DataContext = new { DatabaseStatusDetails = databaseFixture, DatabaseStatusText = "Odczyt testowy" };
                databaseView.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                foreach (var size in new[] { new Size(620, 480), new Size(900, 600), new Size(1100, 760) })
                {
                    databaseView.Measure(size); databaseView.Arrange(new Rect(new Point(), size)); databaseView.UpdateLayout();
                    var path = (TextBox)databaseView.FindName("DatabasePathTextBox");
                    Assert.AreEqual(databaseFixture.DatabasePath, path.Text);
                    Assert.IsTrue(path.ActualWidth > 0);
                    Assert.AreEqual(2, ((DataGrid)databaseView.FindName("DatabaseTablesGrid")).Items.Count);
                }

                var evidenceView = (EvidenceAssistantView)views[0];
                var feedbackFixture = new EvidenceAnswerFixture();
                evidenceView.DataContext = feedbackFixture;
                evidenceView.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                evidenceView.UpdateLayout();
                var answerBox = (TextBox)evidenceView.FindName("RagAnswerTextBox");
                var sourceFilters = (Expander)evidenceView.FindName("SourceFiltersExpander");
                Assert.IsFalse(sourceFilters.IsExpanded, "Opcjonalne filtry nie powinny przesuwać odpowiedzi poza ekran przy starcie.");
                sourceFilters.IsExpanded = true;
                evidenceView.UpdateLayout();
                Assert.IsTrue(sourceFilters.ActualHeight > 0);
                sourceFilters.IsExpanded = false;
                answerBox.GetBindingExpression(TextBox.TextProperty)!.UpdateTarget();
                Assert.AreEqual("Test widoczności odpowiedzi RAG", answerBox.Text);
                Assert.IsTrue(answerBox.ActualHeight > 0, "Pole odpowiedzi musi mieć niezerową wysokość.");
                feedbackFixture.GeneratedAnswer = string.Join(" ", Enumerable.Repeat("Długi wynik operacji RAG.", 250));
                feedbackFixture.StatusMessage = string.Join(" ", Enumerable.Repeat("Brak zatwierdzonych źródeł.", 30));
                evidenceView.DataContext = null;
                evidenceView.DataContext = feedbackFixture;
                evidenceView.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                foreach (var size in new[] { new Size(620, 480), new Size(800, 600), new Size(1100, 760) })
                {
                    evidenceView.Measure(size);
                    evidenceView.Arrange(new Rect(new Point(), size));
                    evidenceView.UpdateLayout();
                    answerBox.ApplyTemplate();
                    answerBox.UpdateLayout();
                    Assert.AreEqual(feedbackFixture.GeneratedAnswer, answerBox.Text,
                        "Widok musi zachować pełny tekst odpowiedzi.");
                    Assert.AreEqual(ScrollBarVisibility.Visible, answerBox.VerticalScrollBarVisibility);
                    var answerScroll = (ScrollViewer)answerBox.Template.FindName("PART_ContentHost", answerBox);
                    Assert.IsTrue(answerScroll.ScrollableHeight > 0,
                        "Długa odpowiedź musi mieć przewijalną zawartość, a nie być ucięta.");
                    Assert.AreEqual(Visibility.Visible, answerScroll.ComputedVerticalScrollBarVisibility);
                    answerBox.ScrollToEnd();
                    answerBox.UpdateLayout();
                    Assert.IsTrue(answerScroll.VerticalOffset > 0,
                        "Użytkownik musi móc przewinąć odpowiedź do końca.");
                    answerBox.ScrollToHome();
                    var queryPanel = (FrameworkElement)evidenceView.FindName("RagQueryPanel");
                    var responsePanel = (FrameworkElement)evidenceView.FindName("RagResponsePanel");
                    var sourcesPanel = (FrameworkElement)evidenceView.FindName("RagSourcesPanel");
                    var queryTop = queryPanel.TranslatePoint(new Point(), evidenceView).Y;
                    var responseTop = responsePanel.TranslatePoint(new Point(), evidenceView).Y;
                    var sourcesTop = sourcesPanel.TranslatePoint(new Point(), evidenceView).Y;
                    Assert.IsTrue(responseTop >= queryTop + queryPanel.ActualHeight, "Formularz i odpowiedź nie mogą na siebie nachodzić.");
                    Assert.IsTrue(sourcesTop >= responseTop + responsePanel.ActualHeight, "Tabela źródeł i odpowiedź nie mogą na siebie nachodzić.");
                }

                var searchCalls = 0;
                var clearCalls = 0;
                var search = new RelayCommand(() => searchCalls++);
                var clear = new RelayCommand(() => clearCalls++);
                var icd = (IcdLookerView)views[4];
                icd.DataContext = new KeyboardFixture(search, clear);
                var icdInput = (TextBox)icd.FindName("IcdSearchTextBox");
                ExecuteKeyBinding(icdInput, Key.Return, search);
                ExecuteKeyBinding(icdInput, Key.Escape, clear);
                var interaction = (InteractionCheckerView)views[2];
                interaction.DataContext = new { SubstanceMatchMessage = "Niejednoznaczna nazwa: sprzeczne identyfikatory DDInter. Brak dopasowania nie oznacza bezpieczeństwa." };
                interaction.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                var matchWarning = (TextBlock)interaction.FindName("SubstanceMatchWarning");
                StringAssert.Contains(matchWarning.Text, "sprzeczne identyfikatory DDInter");
                Assert.AreEqual(Visibility.Visible, matchWarning.Visibility);
                Assert.AreEqual(TextWrapping.Wrap, matchWarning.TextWrapping);
                interaction.DataContext = new { SubstanceMatchMessage = "" };
                interaction.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                Assert.AreEqual(Visibility.Collapsed, matchWarning.Visibility);
                interaction.DataContext = new KeyboardFixture(search, clear);
                ExecuteKeyBinding((TextBox)interaction.FindName("DrugSearchTextBox"), Key.Return, search);
                var registry = (PolishRegistryView)views[3];
                registry.DataContext = new KeyboardFixture(search, clear);
                ExecuteKeyBinding((TextBox)registry.FindName("RegistrySearchTextBox"), Key.Escape, clear);
                Assert.AreEqual(2, searchCalls);
                Assert.AreEqual(2, clearCalls);
                foreach (var view in new UserControl[] { icd, interaction, registry })
                {
                    view.Measure(new Size(786, 630));
                    view.Arrange(new Rect(0, 0, 786, 630));
                    view.UpdateLayout();
                }
                Assert.IsTrue(icdInput.ActualWidth >= 150, "ICD input must remain usable at minimum window width.");
                var interactionLayout = (Grid)interaction.FindName("InteractionLayout");
                Assert.IsTrue(interactionLayout.ColumnDefinitions.All(column => column.ActualWidth >= 200),
                    "Interaction results must not collapse behind fixed-width input panels.");

                // Window resources are also resolved without opening a UI.
                // No ViewModel/services: these checks exercise only the window's navigation.
                var mainWindow = new MainWindow(null!);
                var tabs = (TabControl)mainWindow.FindName("MainTabs");
                var expanded = (ScrollViewer)mainWindow.FindName("ExpandedNavigation");
                var collapsed = (StackPanel)mainWindow.FindName("CollapsedNavigation");
                var toggle = (Button)mainWindow.FindName("NavigationToggle");
                var expandedButtons = Buttons(expanded).Where(button => button.Tag is not null).ToArray();
                var collapsedButtons = Buttons(collapsed).Where(button => button.Tag is not null).ToArray();
                Assert.AreEqual(9, tabs.Items.Count);
                Assert.AreEqual(9, expandedButtons.Length);
                Assert.AreEqual(9, collapsedButtons.Length);
                foreach (var button in expandedButtons)
                {
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.AreEqual(int.Parse(button.Tag.ToString()!), tabs.SelectedIndex);
                    Assert.AreEqual(1, expandedButtons.Count(Selector.GetIsSelected));
                    Assert.AreEqual(1, collapsedButtons.Count(Selector.GetIsSelected));
                }
                toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.AreEqual(Visibility.Visible, collapsed.Visibility);
                Assert.AreEqual("Rozwiń menu", toggle.ToolTip);
                collapsedButtons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.AreEqual(0, tabs.SelectedIndex);
                toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.AreEqual(Visibility.Visible, expanded.Visibility);
                foreach (var size in new[] { new Size(960, 640), new Size(1100, 700), new Size(1400, 900) })
                {
                    mainWindow.Width = size.Width;
                    mainWindow.Height = size.Height;
                    mainWindow.Measure(size);
                    mainWindow.Arrange(new Rect(new Point(), size));
                    mainWindow.UpdateLayout();
                    if (size.Width < 1040)
                        Assert.AreEqual(Visibility.Visible, collapsed.Visibility, "Narrow windows need a compact navigation rail.");
                    if (size.Width >= 1120)
                        Assert.AreEqual(Visibility.Visible, expanded.Visibility, "Auto-collapsed navigation should return on a wide window.");
                }
                var rawTextWindow = new RawChplTextWindow("Przykładowy tekst ChPL");
                rawTextWindow.Close();
                mainWindow.Close();
                app.Shutdown();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "WPF view loading did not finish.");

        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static IEnumerable<Button> Buttons(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is Button button) yield return button;
            foreach (var descendant in Buttons(child)) yield return descendant;
        }
    }

    private static void ExecuteKeyBinding(TextBox input, Key key, ICommand expected)
    {
        var property = key == Key.Escape ? SearchInputBehavior.ClearCommandProperty : SearchInputBehavior.SubmitCommandProperty;
        // Resolve the declared command path against a fixture without requiring a live window.
        var declared = System.Windows.Data.BindingOperations.GetBinding(input, property);
        Assert.IsNotNull(declared);
        var path = declared.Path.Path;
        Assert.IsTrue(path is "SearchCommand" or "ClearCommand" or "FindDrugCommand");
        System.Windows.Data.BindingOperations.SetBinding(input, property,
            new System.Windows.Data.Binding(path) { Source = new KeyboardFixture(expected) }).UpdateTarget();
        Assert.AreSame(expected, input.GetValue(property), "Keyboard actions must use the same ViewModel command as buttons.");
        Assert.IsTrue(SearchInputBehavior.TryExecute(input, key));
    }

    public sealed class KeyboardFixture(ICommand command, ICommand? clear = null)
    {
        public ICommand SearchCommand => command;
        public ICommand ClearCommand => clear ?? command;
        public ICommand FindDrugCommand => command;
        public string SearchText { get; set; } = string.Empty;
        public string DrugNameInput { get; set; } = string.Empty;
    }

    public sealed class EvidenceAnswerFixture
    {
        public string GeneratedAnswer { get; set; } = "Test widoczności odpowiedzi RAG";
        public string StatusMessage { get; set; } = "Gotowe.";
    }
}
