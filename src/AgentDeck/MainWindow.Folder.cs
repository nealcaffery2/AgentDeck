using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;

namespace AgentDeck;

// Setting a chat's folder is always your click or your yes; nothing picks a folder for you.
public partial class MainWindow
{
    private readonly HashSet<string> askedFolder = [];

    internal bool ChooseFolder()
    {
        if (project is null || activeRun is not null) return false;
        var picker = new OpenFolderDialog { Title = "Choose the folder this chat works in", InitialDirectory = project.Root };
        if (picker.ShowDialog(this) != true) return false;
        var current = projects.First(p => p.Id == project.Id);
        var next = current with { Root = picker.FolderName, Repository = current.Root == picker.FolderName ? current.Repository : null };
        projects[projects.IndexOf(current)] = next;
        store.Save("projects", projects);
        ProjectsList.Items.Refresh();
        ProjectsList.SelectedItem = next;
        return true;
    }

    private void PickFolder(object sender, RoutedEventArgs e) => ChooseFolder();

    // A task that talks about files or code in a chat with no folder gets one question, once, before the agent starts.
    private static readonly Regex NeedsFolder = new(@"\b(files?|folders?|repo|repository|code|codebase|project|directory|script|branch|commit|build|refactor)\b", RegexOptions.IgnoreCase);

    private bool AskForFolder(string prompt)
    {
        if (project is null || project.Root is not null || !NeedsFolder.IsMatch(prompt) || !askedFolder.Add(project.Id)) return true;
        if (routineRunning) { ComposerStatus.Text = "Routine needs a project folder. Choose it before the next run."; return false; }
        var answer = MessageBox.Show(this, "This chat has no project folder, so the agent can't read or change your files. Choose a folder now?", "Give the agent a folder?", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel) return false;
        if (answer == MessageBoxResult.Yes) return ChooseFolder() is var picked && (picked || MessageBox.Show(this, "No folder chosen. Continue without one?", "AgentDeck", MessageBoxButton.OKCancel) == MessageBoxResult.OK);
        return true;
    }
}
