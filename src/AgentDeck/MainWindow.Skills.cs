using System.Windows;
using System.Windows.Controls;

namespace AgentDeck;

public partial class MainWindow
{
    private Capability[] selectedSkills = [];

    private async void ShowSkills(object sender, RoutedEventArgs e)
    {
        if (activeRun is not null) return;
        var currentProject = project?.Id;
        var root = project?.Root;
        SkillsButton.IsEnabled = false;
        Capability[] items;
        try { items = await Task.Run(() => CapabilityRegistry.Discover(root)); }
        catch (Exception ex) { ComposerStatus.Text = ShortError(ex); return; }
        finally { SkillsButton.IsEnabled = true; }
        if (project?.Id != currentProject || activeRun is not null) return;
        var draftSelection = selectedSkills.ToHashSet();
        var dialog = new Window { Owner = this, Title = "Skills and capabilities", Width = 820, Height = 580,
            MinWidth = 560, MinHeight = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new DockPanel { Margin = new Thickness(14) };
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(search, "Search capabilities");
        DockPanel.SetDock(search, Dock.Top);
        panel.Children.Add(search);
        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(footer);
        var detail = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
        footer.Children.Add(detail);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        footer.Children.Add(buttons);
        var toggle = new Button { IsEnabled = false, Content = "Toggle for this task" };
        var apply = new Button { Content = "Use selection", IsDefault = true };
        buttons.Children.Add(toggle);
        buttons.Children.Add(apply);
        var list = new ListBox();
        panel.Children.Add(list);
        dialog.Content = panel;
        void Refresh()
        {
            var query = search.Text.Trim();
            var previous = list.SelectedItem as ListBoxItem;
            list.ItemsSource = items.Where(x => $"{x.Label} {x.Description} {x.Kind}".Contains(query, StringComparison.OrdinalIgnoreCase))
                .Select(x => new ListBoxItem { Tag = x, Content = $"{(draftSelection.Contains(x) ? "✓ " : "")}{x.Label}  /  {x.Kind}" }).ToArray();
            if (previous?.Tag is Capability selected)
                list.SelectedItem = list.Items.OfType<ListBoxItem>().FirstOrDefault(x => Equals(x.Tag, selected));
        }
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: Capability item })
            {
                toggle.IsEnabled = false;
                detail.Text = $"{items.Length} discovered · {draftSelection.Count} selected. Choose an entry to inspect it.";
                return;
            }
            toggle.IsEnabled = item.Portable;
            toggle.Content = draftSelection.Contains(item) ? "Remove from task" : "Enable for task";
            detail.Text = $"{item.Description}\nSource: {item.Path}\nDependencies: {item.Dependencies} · Tools: {item.Tools}\n" +
                (item.Portable ? "Shareable instructions · Codex, Claude Code, Ollama · text only"
                    : "Discovery only · native permission and dependency review required");
        };
        toggle.Click += (_, _) =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: Capability item } || !item.Portable) return;
            if (!draftSelection.Remove(item) && draftSelection.Count < 3) draftSelection.Add(item);
            Refresh();
        };
        search.TextChanged += (_, _) => Refresh();
        apply.Click += (_, _) =>
        {
            selectedSkills = draftSelection.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            RefreshSkillsLabel();
            dialog.DialogResult = true;
        };
        detail.Text = $"{items.Length} discovered · {draftSelection.Count} selected. Choose an entry to inspect it.";
        Refresh();
        dialog.ShowDialog();
    }

    private void RefreshSkillsLabel() => SelectedSkillsText.Text = selectedSkills.Length == 0
        ? "" : "Skills · " + string.Join(", ", selectedSkills.Select(x => x.Name));
}
