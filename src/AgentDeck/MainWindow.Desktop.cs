using System.Text.Json.Nodes;

namespace AgentDeck;

public partial class MainWindow
{
    /// <summary>Screen control tools (desktop_*). Off unless Settings > DesktopControl is on.</summary>
    private Task<string> DesktopToolAsync(string name, JsonObject args, CancellationToken ct) =>
        Task.FromResult("Error: screen control is not available in this build.");
}
