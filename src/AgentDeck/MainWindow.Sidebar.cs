using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace AgentDeck;

// Left sidebar state the list binds to: a preview of each chat's last message and blue unread dots.
internal static class SidebarState
{
    public static readonly Dictionary<string, string> Preview = [];
    public static readonly HashSet<string> Unread = [];
    public static readonly HashSet<string> UnreadAgents = [];
    public static readonly Dictionary<string, string> AgentNames = [];
}

public partial class MainWindow
{
    internal static string PreviewOf(Entry entry) =>
        (entry.Author == "You" ? "You: " : "") + Cap(TextSafety.Answer(entry.Text).Replace('\n', ' ').Trim(), 90);

    // Chats keep room for up to six rows; with fewer chats the agents and models below get the space.
    private void SizeSidebar() => SidebarBottom.MaxHeight = Math.Max(140, ProjectsPanel.ActualHeight - 112 - Math.Clamp(ProjectsList.Items.Count * 48, 64, 288));

    private static readonly System.Text.RegularExpressions.Regex DatedName = new(@"^Chat [A-Z][a-z]{2} \d{1,2}, \d{1,2}:\d{2} [AP]M$");

    /// <summary>A short title from the first message, the way Codex and Claude name a session.</summary>
    internal static string AutoTitle(string text)
    {
        var line = TextSafety.Answer(text).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        line = System.Text.RegularExpressions.Regex.Replace(line, @"^(please|pls|can you|could you|hey|hi|hello)[ ,]+", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim(' ', '.', '?', '!');
        if (line.Length == 0) return "";
        line = char.ToUpper(line[0]) + line[1..];
        return line.Length <= 42 ? line : line[..42].TrimEnd(' ', ',', ';', ':') + "…";
    }

    internal void RefreshSidebar()
    {
        Dispatcher.BeginInvoke(SizeSidebar, System.Windows.Threading.DispatcherPriority.Loaded);
        var renamed = false;
        foreach (var named in projects.Where(p => DatedName.IsMatch(p.Name)).ToList())
        {
            var first = (named.Id == project?.Id ? entries : store.Load<List<Entry>>($"entries:{named.Id}", [])).FirstOrDefault(e => e.Author == "You" && e.Text.Trim().Length > 0);
            if (first is null || AutoTitle(first.Text) is not { Length: > 0 } title) continue;
            var next = named with { Name = title };
            projects[projects.IndexOf(named)] = next;
            if (project?.Id == named.Id) project = next;
            renamed = true;
        }
        if (renamed) store.Save("projects", projects);
        foreach (var p in projects)
        {
            var list = p.Id == project?.Id ? entries : store.Load<List<Entry>>($"entries:{p.Id}", []);
            SidebarState.Preview[p.Id] = list.LastOrDefault(e => e.Text.Trim().Length > 0) is { } last ? PreviewOf(last) : p.Root ?? p.Profile;
            SidebarState.AgentNames[p.Id] = string.Join(", ", (p.Agents ?? []).Select(id => agentProfiles.FirstOrDefault(a => a.Id == id)?.Name).OfType<string>());
        }
        ProjectsList.Items.Refresh();
        KeepProjectSelected();
        RefreshAgents();
    }

    // Replacing a chat's record (rename, project settings) drops the list's selection. Put it back without treating it as a chat switch.
    private bool keepingSelection;
    internal void KeepProjectSelected()
    {
        if (project is null || ProjectsList.SelectedItem is Project { } shown && shown.Id == project.Id) return;
        keepingSelection = true;
        try { ProjectsList.SelectedItem = projects.FirstOrDefault(p => p.Id == project.Id); }
        finally { keepingSelection = false; }
    }

    // A reply that lands while you're elsewhere gets a blue dot on its chat and its agent.
    internal void MarkUnread(string projectId, AgentProfile? agent)
    {
        if (IsActive && project?.Id == projectId) return;
        SidebarState.Unread.Add(projectId);
        if (agent is { Id: not "model" }) SidebarState.UnreadAgents.Add(agent.Id);
        RefreshSidebar();
    }

    private void SidebarAdd(object sender, RoutedEventArgs e) => SidebarAddMenu((UIElement)sender).IsOpen = true;

    internal ContextMenu SidebarAddMenu(UIElement target)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Add(string header, Action act) { var item = new MenuItem { Header = header }; item.Click += (_, _) => act(); menu.Items.Add(item); }
        Add("New chat", NewChat);
        Add("New project from a folder…", () => AddProject(this, new RoutedEventArgs()));
        Add("New agent…", () => EditAgent(null));
        Add("New team (planner + worker)…", () => NewTeam(this, new RoutedEventArgs()));
        return menu;
    }

    // A chat without a folder, for one-off tasks; it asks for the goal first.
    internal void NewChat()
    {
        if (preparing || activeRun is not null) return;
        var chat = new Project(Guid.NewGuid().ToString("N"), $"Chat {DateTime.Now:MMM d, h:mm tt}", null, "General", Agents: ActiveAgent is { Id: not "model" } a ? [a.Id] : null);
        if (GitLinks.FirstOrDefault(r => r.Id == ActiveAgent?.Repository) is { } repository) chat = chat with { Repository = repository.Id, Root = repository.Folder };
        projects.Insert(0, chat);
        store.Save("projects", projects);
        RefreshSidebar();
        ProjectsList.SelectedItem = chat;
    }

    private void ToggleSidebarExtras(object sender, RoutedEventArgs e) =>
        SidebarBottom.Visibility = SidebarBottom.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void SidebarSearchToggle(object sender, RoutedEventArgs e)
    {
        SidebarSearch.Visibility = SidebarSearch.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (SidebarSearch.Visibility == Visibility.Visible) SidebarSearch.Focus();
        else SidebarSearch.Clear();
    }

    private void SidebarFilter(object sender, TextChangedEventArgs e)
    {
        var q = SidebarSearch.Text.Trim();
        CollectionViewSource.GetDefaultView(ProjectsList.ItemsSource).Filter = q.Length == 0 ? null
            : x => x is Project p && (p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Preview.Contains(q, StringComparison.OrdinalIgnoreCase) || p.AgentList.Contains(q, StringComparison.OrdinalIgnoreCase));
        foreach (var row in AgentProfiles.Children.OfType<Button>())
            row.Visibility = q.Length == 0 || (row.Tag as string ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
    }

    // Right-click a chat: choose which agents work in it, rename it, or open its tools.
    private void ProjectMenu(object sender, ContextMenuEventArgs e)
    {
        if (ProjectsList.SelectedItem is not Project selected) { e.Handled = true; return; }
        var menu = new ContextMenu();
        var agentsItem = new MenuItem { Header = "Agents in this chat" };
        foreach (var agent in agentProfiles)
        {
            var item = new MenuItem { Header = agent.Name, IsCheckable = true, IsChecked = selected.Agents?.Contains(agent.Id) == true, StaysOpenOnClick = true };
            var id = agent.Id;
            item.Click += (_, _) => SetProjectAgents(selected.Id, item.IsChecked ? (Current(selected.Id).Agents ?? []).Append(id).Distinct().ToArray() : (Current(selected.Id).Agents ?? []).Where(x => x != id).ToArray());
            agentsItem.Items.Add(item);
        }
        if (agentProfiles.Count == 0) agentsItem.Items.Add(new MenuItem { Header = "Make an agent first (+ above)", IsEnabled = false });
        var suggest = new MenuItem { Header = "Suggest agents for this chat" };
        suggest.Click += (_, _) => SetProjectAgents(selected.Id, SuggestAgents(Current(selected.Id)));
        var rename = new MenuItem { Header = "Rename…" };
        rename.Click += (_, _) => RenameProject(selected.Id);
        var tools = new MenuItem { Header = "Project tools…" };
        tools.Click += (_, _) => ShowProjectTools(this, new RoutedEventArgs());
        menu.Items.Add(agentsItem);
        menu.Items.Add(suggest);
        menu.Items.Add(new Separator());
        menu.Items.Add(rename);
        menu.Items.Add(tools);
        ProjectsList.ContextMenu = menu;
    }

    private Project Current(string id) => projects.First(p => p.Id == id);

    internal void SetProjectAgents(string id, string[] agents)
    {
        var current = Current(id);
        var next = current with { Agents = agents.Length == 0 ? null : agents };
        projects[projects.IndexOf(current)] = next;
        store.Save("projects", projects);
        if (project?.Id == id)
        {
            project = next;
            if (agents.Length > 0 && !agents.Contains(ActiveAgent?.Id ?? "") && agentProfiles.FirstOrDefault(a => agents.Contains(a.Id)) is { } first)
                AgentPick.SelectedItem = first.Name;
        }
        RefreshSidebar();
        ProjectsList.SelectedItem = projects.First(p => p.Id == id);
    }

    // Agents whose name, role or skills share words with the chat's name, folder or recent messages.
    internal string[] SuggestAgents(Project p)
    {
        var text = string.Join(" ", p.Name, p.Root ?? "", p.Profile, SidebarState.Preview.GetValueOrDefault(p.Id, "")).ToLowerInvariant();
        var words = text.Split([' ', '\\', '/', '-', '_', '.', ',', ':'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3).ToHashSet();
        var ranked = agentProfiles.Select(a => (a.Id, Score: string.Join(" ", a.Name, a.Role, string.Join(" ", a.Skills ?? [])).ToLowerInvariant()
                .Split([' ', ',', '.', '-', '·', '/'], StringSplitOptions.RemoveEmptyEntries).Count(words.Contains)))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).Select(x => x.Id).Take(3).ToArray();
        return ranked.Length > 0 ? ranked : p.Agents ?? [];
    }

    private void RenameProject(string id)
    {
        var current = Current(id);
        var box = new TextBox { Text = current.Name, MinWidth = 260, Margin = new Thickness(0, 8, 0, 8) };
        var ok = new Button { Content = "Rename", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 6, 14, 6) };
        var dialog = new Window { Owner = LiveOwner(this), Title = "Rename chat", SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Content = new StackPanel { Margin = new Thickness(16), Children = { box, ok } } };
        ok.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        dialog.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) dialog.Close(); };
        if (dialog.ShowDialog() != true || box.Text.Trim().Length == 0) return;
        projects[projects.IndexOf(current)] = current with { Name = box.Text.Trim() };
        store.Save("projects", projects);
        if (project?.Id == id) { project = projects.First(p => p.Id == id); ProjectTitle.Text = project.Name; }
        RefreshSidebar();
    }
}
