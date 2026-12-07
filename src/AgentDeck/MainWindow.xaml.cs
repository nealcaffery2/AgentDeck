using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentDeck;

public partial class MainWindow : Window
{
    private readonly DeckStore store;
    private readonly string data;
    private readonly List<Project> projects;
    private readonly List<Attachment> draft = [];
    private List<Entry> entries = [];
    private Settings settings;
    private Project? project;

    internal MainWindow(DeckStore store, string data)
    {
        this.store = store;
        this.data = data;
        settings = store.Load("settings", new Settings());
        projects = store.Load<List<Project>>("projects", [new("general", "General", null, "General")]);
        InitializeComponent();
        InitializeRuntime();
        RunMode.ItemsSource = RunModes;
        RunMode.SelectedItem = RunModes.Contains(settings.PermissionMode) ? settings.PermissionMode : "Ask";
        ProjectsList.ItemsSource = projects;
        ProjectsList.SelectedItem = projects.FirstOrDefault(p => p.Id == store.Load("selected-project", "general")) ?? projects[0];
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateHealth();
        if (!settings.SetupComplete)
            EditSettings(true);
    }

    private void ProjectChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProjectsList.SelectedItem is not Project selected)
            return;
        project = selected;
        ObjectiveTasks.Text = "";
        ProjectTitle.Text = selected.Name;
        ProjectDetail.Text = selected.Root is null ? selected.Profile : $"{selected.Profile}  ·  {selected.Root}";
        store.Save("selected-project", selected.Id);
        entries = store.Load<List<Entry>>($"entries:{selected.Id}", []);
        Conversation.Children.Clear();
        WelcomePanel.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var entry in entries)
            RenderEntry(entry);
        ConversationScroll.ScrollToEnd();
        selectedSkills = [];
        RefreshSkillsLabel();
        draft.Clear();
        Prompt.Clear();
        RefreshDraft();
    }

    private void AddProject(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose a development project" };
        if (activeRun is not null || dialog.ShowDialog(this) != true)
            return;
        var root = dialog.FolderName;
        var added = projects.FirstOrDefault(p => string.Equals(p.Root, root, StringComparison.OrdinalIgnoreCase));
        if (added is null)
        {
            added = new Project(Guid.NewGuid().ToString("N"), Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar)), root, "General");
            projects.Add(added);
            store.Save("projects", projects);
            ProjectsList.Items.Refresh();
        }
        ProjectsList.SelectedItem = added;
    }

    private void ToggleProjects(object sender, RoutedEventArgs e) => TogglePanel(ProjectsColumn, ProjectsPanel, ProjectsSplitter, 225);
    private void ToggleMonitor(object sender, RoutedEventArgs e) => TogglePanel(MonitorColumn, MonitorPanel, MonitorSplitter, 265);

    private static void TogglePanel(ColumnDefinition column, UIElement panel, UIElement splitter, double width)
    {
        var visible = panel.Visibility == Visibility.Visible;
        panel.Visibility = splitter.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        if (visible)
            panel.SetValue(FrameworkElement.TagProperty, column.Width.Value);
        column.Width = new GridLength(visible ? 0 : ((FrameworkElement)panel).Tag as double? ?? width);
    }

    private void ShowSettings(object sender, RoutedEventArgs e) => EditSettings(false);

    private void EditSettings(bool setup)
    {
        var dialog = new Window { Owner = this, Title = setup ? "Set up AgentDeck" : "AgentDeck settings",
            Width = 475, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize };
        var body = new StackPanel { Margin = new Thickness(20) };
        body.Children.Add(new TextBlock { Text = setup ? "Choose available agents" : "Provider controls", FontSize = 22, Margin = new Thickness(0, 0, 0, 10) });
        body.Children.Add(new TextBlock { Text = "Provider credentials stay with their installed CLI. Claude starts paused. Projects and conversations are stored on this PC.", TextWrapping = TextWrapping.Wrap });
        var codex = new CheckBox { Content = "Pause Codex", IsChecked = settings.CodexPaused };
        var claude = new CheckBox { Content = "Pause Claude Code", IsChecked = settings.ClaudePaused };
        var local = new CheckBox { Content = "Pause Ollama", IsChecked = settings.LocalPaused };
        body.Children.Add(codex);
        body.Children.Add(claude);
        var credits = new CheckBox { Content = "I confirmed usage credits are off in Claude Code", IsChecked = settings.ClaudeCreditsOff,
            ToolTip = "Check /usage in the Claude Code CLI before enabling AgentDeck runs." };
        body.Children.Add(credits);
        body.Children.Add(local);
        var mode = new ComboBox { ItemsSource = Coordinator.Modes, SelectedItem = settings.Mode, Margin = new Thickness(0, 4, 0, 6) };
        var manual = new ComboBox { ItemsSource = Enum.GetValues<Agent>(), SelectedItem = settings.ManualAgent, Margin = new Thickness(0, 4, 0, 6) };
        var models = roster.Models.Select(x => x.Name).Prepend("Automatic").ToArray();
        var model = new ComboBox { ItemsSource = models, SelectedItem = settings.LocalModel ?? "Automatic", Margin = new Thickness(0, 4, 0, 10) };
        body.Children.Add(new TextBlock { Text = "Routing mode" });
        body.Children.Add(mode);
        body.Children.Add(new TextBlock { Text = "Agent for manual assignment" });
        body.Children.Add(manual);
        body.Children.Add(new TextBlock { Text = "Ollama model" });
        body.Children.Add(model);
        var concurrency = new ComboBox { ItemsSource = new[] { 1, 2, 3 },
            SelectedItem = Math.Clamp(settings.ObjectiveConcurrency, 1, 3), Margin = new Thickness(0, 4, 0, 10) };
        body.Children.Add(new TextBlock { Text = "Orchestrate parallel tasks" });
        body.Children.Add(concurrency);
        var save = new Button { Content = setup ? "Finish setup" : "Save settings", IsDefault = true };
        save.Click += (_, _) =>
        {
            settings = settings with { CodexPaused = codex.IsChecked == true, ClaudePaused = claude.IsChecked == true, ClaudeCreditsOff = credits.IsChecked == true,
                LocalPaused = local.IsChecked == true, SetupComplete = true, Mode = mode.SelectedItem as string ?? settings.Mode,
                ObjectiveConcurrency = concurrency.SelectedItem is int count ? count : settings.ObjectiveConcurrency,
                ManualAgent = manual.SelectedItem is Agent choice ? choice : settings.ManualAgent,
                LocalModel = model.SelectedItem is string name ? name == "Automatic" ? null : name : settings.LocalModel };
            store.Save("settings", settings);
            dialog.DialogResult = true;
        };
        body.Children.Add(save);
        dialog.Content = body;
        dialog.ShowDialog();
        UpdateHealth();
    }

    private void RefreshHealth(object sender, RoutedEventArgs e) => UpdateHealth();

    private static string HealthText(string label, string command, bool paused) =>
        $"{label} · {(paused ? "Paused" : ToolPath.Find(command) is null ? "CLI missing" : "CLI found")}";

    private void AddFiles(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = "Attach files" };
        if (dialog.ShowDialog(this) == true)
            ImportFiles(dialog.FileNames);
    }

    private void DragAttachment(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void DropAttachment(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            ImportFiles(paths);
        e.Handled = true;
    }

    private void ImportFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                draft.Add(Media.Import(path, data));
                ComposerStatus.Text = "";
            }
            catch (Exception ex) { ComposerStatus.Text = ex.Message; break; }
        }
        RefreshDraft();
    }

    private void PasteImage(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.GetImage() is not BitmapSource image)
            {
                ComposerStatus.Text = "Copy an image or use Win+Shift+S to capture a screenshot, then paste it here.";
                return;
            }
            draft.Add(Media.ImportClipboard(image, data));
            ComposerStatus.Text = "";
            RefreshDraft();
        }
        catch (Exception ex) { ComposerStatus.Text = ex.Message; }
    }

    private void PromptKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
            return;
        if (e.Key == Key.V && Clipboard.ContainsImage())
        {
            e.Handled = true;
            PasteImage(sender, e);
        }
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Submit(sender, e);
        }
    }

    private void RefreshDraft()
    {
        DraftAttachments.Children.Clear();
        foreach (var attachment in draft)
        {
            DraftAttachments.Children.Add(AttachmentButton(attachment));
            var remove = new Button { Content = "×", ToolTip = $"Remove {attachment.Name}", Padding = new Thickness(6, 2, 6, 2) };
            remove.Click += (_, _) => { draft.Remove(attachment); RefreshDraft(); };
            DraftAttachments.Children.Add(remove);
        }
    }

    private Button AttachmentButton(Attachment attachment)
    {
        var button = new Button { Content = $"{attachment.Name}  ·  {attachment.Detail}", ToolTip = attachment.Path, MaxWidth = 300 };
        if (attachment.IsImage)
            button.Click += (_, _) => ShowImages([attachment]);
        else
            button.IsEnabled = false;
        return button;
    }

    private void CompareImages(object sender, RoutedEventArgs e)
    {
        var images = draft.Where(a => a.IsImage).Concat(entries.AsEnumerable().Reverse().SelectMany(x => x.Attachments).Where(a => a.IsImage))
            .DistinctBy(a => a.Path).Take(2).ToArray();
        if (images.Length != 2)
            ComposerStatus.Text = "Attach two images to compare them.";
        else
            ShowImages(images);
    }

    private void ShowImages(Attachment[] attachments)
    {
        try { Media.Preview(this, attachments); }
        catch (Exception ex) { ComposerStatus.Text = ex.Message; }
    }

    private void AddEntry(Entry entry)
    {
        if (project is null)
            return;
        entries.Add(entry);
        store.Save($"entries:{project.Id}", entries);
        RenderEntry(entry);
        ConversationScroll.ScrollToEnd();
    }

    private TextBox RenderEntry(Entry entry)
    {
        WelcomePanel.Visibility = Visibility.Collapsed;
        var card = new StackPanel { Margin = new Thickness(16) };
        card.Children.Add(new TextBlock { Text = entry.Author, Foreground = (Brush)FindResource("Mint"), FontWeight = FontWeights.SemiBold });
        var content = new TextBox { Text = entry.Text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0, 8, 0, 0) };
        card.Children.Add(content);
        var files = new WrapPanel();
        foreach (var attachment in entry.Attachments)
            files.Children.Add(AttachmentButton(attachment));
        card.Children.Add(files);
        Conversation.Children.Add(new Border { Background = (Brush)FindResource("Panel"), Child = card,
            CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 12) });
        return content;
    }



}
