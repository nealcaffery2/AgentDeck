using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace AgentDeck;

public partial class MainWindow
{
    private ListBox? changeList;
    private TextBox? changeFilter;
    private RichTextBox? changeView;
    private TextBlock? changeTitle, changeSummary;
    private ComboBox? changeCompare;
    private Button? changeExpand;
    private ChangeSnapshot? changeSnapshot;
    private int changeGeneration, diffGeneration;
    private double diffNaturalWidth = 300;

    private FrameworkElement ChangesView()
    {
        var view = new DockPanel { Margin = new Thickness(6) };
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        changeCompare = new ComboBox { ItemsSource = new[] { "Working changes", "Branch + working changes" }, SelectedIndex = 0, Style = (Style)FindResource("DeckComboBox"), Width = 190, Margin = new Thickness(0, 0, 8, 0) };
        System.Windows.Automation.AutomationProperties.SetName(changeCompare, "Diff comparison");
        changeCompare.SelectionChanged += async (_, _) => await LoadChanges();
        var refresh = new Button { Content = "Refresh", Style = (Style)FindResource("QuietButton") };
        refresh.Click += async (_, _) => await LoadChanges();
        changeExpand = new Button { Content = "Expand", Style = (Style)FindResource("QuietButton") };
        changeExpand.Click += (_, _) => ToggleChangesExpanded();
        toolbar.Children.Add(changeCompare); toolbar.Children.Add(refresh); toolbar.Children.Add(changeExpand);
        DockPanel.SetDock(toolbar, Dock.Top); view.Children.Add(toolbar);
        changeSummary = new TextBlock { Text = "Reading repository…", TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(changeSummary, Dock.Top); view.Children.Add(changeSummary);
        var panes = new Grid();
        panes.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        panes.RowDefinitions.Add(new() { Height = new GridLength(0) });
        panes.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        panes.ColumnDefinitions.Add(new() { Width = new GridLength(280) });
        var files = new DockPanel { Margin = new Thickness(12, 0, 0, 0) };
        changeFilter = new TextBox { Style = (Style)FindResource("PillBox"), Margin = new Thickness(0, 0, 0, 8), ToolTip = "Filter changed files" };
        System.Windows.Automation.AutomationProperties.SetName(changeFilter, "Filter changed files");
        var filterBox = new Grid();
        var hint = new TextBlock { Text = "Filter files…", Foreground = (Brush)FindResource("Muted"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 8), Opacity = 0.8 };
        changeFilter.TextChanged += (_, _) => { hint.Visibility = changeFilter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; FilterChanges(); };
        filterBox.Children.Add(changeFilter); filterBox.Children.Add(hint);
        DockPanel.SetDock(filterBox, Dock.Top); files.Children.Add(filterBox);
        changeList = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        ScrollViewer.SetHorizontalScrollBarVisibility(changeList, ScrollBarVisibility.Disabled);
        changeList.SelectionChanged += async (_, _) => await ShowSelectedDiff();
        files.Children.Add(changeList);
        var diff = new DockPanel();
        changeTitle = Caption("Select a changed file."); DockPanel.SetDock(changeTitle, Dock.Top); diff.Children.Add(changeTitle);
        changeView = new RichTextBox { IsReadOnly = true, IsDocumentEnabled = false, Background = Brushes.Transparent, Foreground = (Brush)FindResource("Text"), BorderThickness = new Thickness(0),
            FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Padding = new Thickness(8), HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        diff.Children.Add(changeView); panes.Children.Add(Card(diff, new Thickness(4)));  panes.Children.Add(files); view.Children.Add(panes);
        changeView.SizeChanged += (_, e) => changeView.Document.PageWidth = Math.Max(diffNaturalWidth, e.NewSize.Width - 32);
        panes.SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < 800;
            panes.ColumnDefinitions[1].Width = new GridLength(narrow ? 0 : 280);
            panes.RowDefinitions[0].Height = narrow ? new GridLength(160) : new GridLength(1, GridUnitType.Star);
            panes.RowDefinitions[1].Height = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Grid.SetColumn(files, narrow ? 0 : 1); Grid.SetRow(diff, narrow ? 1 : 0);
            files.Margin = narrow ? new Thickness(0, 0, 0, 12) : new Thickness(12, 0, 0, 0);
        };
        _ = LoadChanges();
        return view;
    }

    private void ToggleChangesExpanded()
    {
        if (!tools.TryGetValue("Changes", out var view)) return;
        var expand = ChangesOverlay.Visibility != Visibility.Visible;
        if (expand) { ToolHost.Children.Remove(view); ChangesOverlay.Child = view; }
        else { ChangesOverlay.Child = null; ToolHost.Children.Add(view); }
        ChangesOverlay.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
        if (changeExpand is not null) changeExpand.Content = expand ? "Return to chat" : "Expand";
    }

    internal async Task LoadChanges()
    {
        if (changeList is null || changeSummary is null) return;
        var generation = ++changeGeneration;
        var root = project?.Root;
        try
        {
            if (root is null) throw new InvalidOperationException("Choose a project folder to review its changes.");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var snapshot = await GitChanges.ReadAsync(root, changeCompare?.SelectedIndex == 1, timeout.Token);
            if (generation != changeGeneration) return;
            changeSnapshot = snapshot;
            changeSummary.Inlines.Clear();
            changeSummary.Inlines.Add(new Run($"{Path.GetFileName(snapshot.Root)} · {snapshot.Branch}") { FontWeight = FontWeights.SemiBold });
            if (snapshot.Upstream is { } upstream) changeSummary.Inlines.Add(new Run($" → {upstream}"));
            changeSummary.Inlines.Add(new LineBreak());
            changeSummary.Inlines.Add(new Run($"{snapshot.Files.Length} changed files   "));
            changeSummary.Inlines.Add(new Run($"+{snapshot.Files.Sum(f => f.Added):N0}") { Foreground = (Brush)FindResource("Mint") });
            changeSummary.Inlines.Add(new Run($" −{snapshot.Files.Sum(f => f.Removed):N0}") { Foreground = Brushes.IndianRed });
            FilterChanges();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            if (generation != changeGeneration) return;
            changeSnapshot = null; changeList.Items.Clear(); changeSummary.Text = ShortError(ex);
            if (changeView is not null) changeView.Document.Blocks.Clear();
            if (changeTitle is not null) changeTitle.Text = "Changes unavailable";
        }
    }

    private void FilterChanges()
    {
        if (changeList is null || changeSnapshot is null) return;
        var selected = (changeList.SelectedItem as ListBoxItem)?.Tag as ChangedFile;
        changeList.Items.Clear();
        foreach (var file in changeSnapshot.Files.Where(f => f.Path.Contains(changeFilter?.Text ?? "", StringComparison.OrdinalIgnoreCase)))
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var counts = new TextBlock { FontSize = 11, Margin = new Thickness(8, 0, 0, 0), Foreground = (Brush)FindResource("Muted") };
            if (file.Binary) counts.Text = file.Counts;
            else { counts.Inlines.Add(new Run($"+{file.Added}") { Foreground = (Brush)FindResource("Mint") }); counts.Inlines.Add(new Run($" −{file.Removed}") { Foreground = Brushes.IndianRed }); }
            DockPanel.SetDock(counts, Dock.Right); row.Children.Add(counts);
            row.Children.Add(new TextBlock { Text = file.Status.Trim() + "  " + file.Path, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 });
            var item = new ListBoxItem { Tag = file, Content = row, ToolTip = file.Path, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            System.Windows.Automation.AutomationProperties.SetName(item, file.Path + ", " + file.Counts);
            changeList.Items.Add(item);
            if (selected?.Path == file.Path) changeList.SelectedItem = item;
        }
        if (changeList.SelectedItem is null && changeList.Items.Count > 0) changeList.SelectedIndex = 0;
        if (changeList.Items.Count == 0)
        {
            if (changeTitle is not null) changeTitle.Text = changeSnapshot.Files.Length == 0 ? "Working tree is clean." : "No files match the filter.";
            if (changeView is not null) changeView.Document.Blocks.Clear();
        }
    }

    private async Task ShowSelectedDiff()
    {
        var generation = ++diffGeneration;
        if ((changeList?.SelectedItem as ListBoxItem)?.Tag is not ChangedFile file || changeSnapshot is not { } snapshot || changeView is null || changeTitle is null) return;
        try
        {
            changeTitle.Text = file.Path + "  ·  " + file.Counts;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var diff = await GitChanges.DiffAsync(snapshot, file, timeout.Token);
            if (generation != diffGeneration || snapshot != changeSnapshot) return;
            changeView.Document = RenderDiff(diff);
            changeView.Document.PageWidth = Math.Max(diffNaturalWidth, changeView.ActualWidth - 32);
            changeView.ScrollToHome();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or OperationCanceledException or System.ComponentModel.Win32Exception)
        { if (generation == diffGeneration) changeTitle.Text = ShortError(ex); }
    }

    internal FlowDocument RenderDiff(string text)
    {
        var doc = new FlowDocument { PagePadding = new Thickness(8), FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, ColumnWidth = double.PositiveInfinity };
        var lines = text.Replace("\r", "").Split('\n');
        var oldLine = 0; var newLine = 0;
        foreach (var line in lines.Take(3000))
        {
            var hunk = System.Text.RegularExpressions.Regex.Match(line, @"^@@ -(\d+)(?:,\d+)? \+(\d+)");
            if (hunk.Success) { oldLine = int.Parse(hunk.Groups[1].Value); newLine = int.Parse(hunk.Groups[2].Value); }
            var add = line.StartsWith('+') && !line.StartsWith("+++"); var remove = line.StartsWith('-') && !line.StartsWith("---");
            var context = line.StartsWith(' ');
            var paragraph = new Paragraph { Margin = new Thickness(0), LineHeight = 20 };
            var numbers = add ? $"     {newLine++,5}" : remove ? $"{oldLine++,5}      " : context ? $"{oldLine++,5} {newLine++,5}" : "           ";
            paragraph.Inlines.Add(new Run(numbers + "  ") { Foreground = (Brush)FindResource("Muted") });
            paragraph.Inlines.Add(new Run(line));
            if (add || remove)
            {
                var color = add ? ((SolidColorBrush)FindResource("Mint")).Color : Colors.IndianRed;
                paragraph.Background = new SolidColorBrush(Color.FromArgb(28, color.R, color.G, color.B));
                paragraph.Foreground = add ? (Brush)FindResource("Mint") : Brushes.IndianRed;
            }
            else if (hunk.Success) paragraph.Foreground = (Brush)FindResource("Muted");
            doc.Blocks.Add(paragraph);
        }
        if (lines.Length > 3000) doc.Blocks.Add(new Paragraph(new Run("Preview limited to 3,000 lines. Open the file for the full content.")));
        doc.PageWidth = diffNaturalWidth = Math.Clamp(lines.Take(3000).Max(line => line.Length) * 8 + 140, 300, 30000);
        return doc;
    }
}
