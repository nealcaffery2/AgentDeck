using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AgentDeck;

// Double-click copies a whole message or name, not one word.
internal static class ChatCopyChecks
{
    public static void Run(string folder)
    {
        using var store = new DeckStore(Path.Combine(folder, "copy.db"));
        store.Save("settings", new Settings(SetupComplete: true, CodexPaused: true, ClaudePaused: true, LocalPaused: true));
        var window = new MainWindow(store, folder);
        var copied = "untouched";
        MainWindow.CopyText = text => { copied = text; return true; };
        try
        {
            static bool Click(UIElement target, int count)
            {
                var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent };
                typeof(MouseButtonEventArgs).GetProperty("ClickCount")!.SetValue(args, count); // internal setter; a real double-click sets 2
                target.RaiseEvent(args);
                return args.Handled;
            }
            const string text = "First line of the reply.\nSecond line, with punctuation!";
            var message = window.CopyOnDoubleClick(new TextBox { Text = text, IsReadOnly = true }, t => t.Text);
            Require(!Click(message, 1) && copied == "untouched", "A single click on a message copies nothing");
            Require(Click(message, 2) && copied == text && message.SelectedText == text, "Double-clicking a message selects and copies the whole message");
            var name = window.CopyOnDoubleClick(new TextBlock { Text = "Builder · Codex" }, t => t.Text);
            Require(Click(name, 2) && copied == "Builder · Codex", "Double-clicking an agent or author name copies the whole name");
            string Source(string file) => File.ReadAllText(RoutingIntentChecks.SourceFile(file));
            Require(Source("MainWindow.xaml.cs").Contains("CopyOnDoubleClick(content, t => t.Text);") && Source("MainWindow.xaml.cs").Contains("CopyOnDoubleClick(rich,")
                && Source("MainWindow.Agents.cs").Contains("CopyOnDoubleClick(new TextBlock { Text = agent.Name") && Source("MainWindow.Overview.cs").Contains("CopyOnDoubleClick(new TextBlock { Text = agent.Name"),
                "Chat bubbles, author names and agent names all copy whole on double-click");
        }
        finally
        {
            MainWindow.CopyText = MainWindow.TryCopy;
            window.Close();
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
}
