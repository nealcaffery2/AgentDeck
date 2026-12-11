using System.Reflection;

namespace AgentDeck;

public partial class MainWindow
{
    /// <summary>"v0.7.0 · a62e2a5": the version plus the commit the build came from, so two installs can be told apart.</summary>
    internal static string BuildLabel
    {
        get
        {
            var parts = (typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "").Split('+');
            return "v" + parts[0] + (parts.Length > 1 && parts[1].Length >= 7 ? " · " + parts[1][..7] : "");
        }
    }
}
