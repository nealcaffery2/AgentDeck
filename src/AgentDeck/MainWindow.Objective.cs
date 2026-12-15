using System.IO;
using System.Windows;

namespace AgentDeck;

public partial class MainWindow
{
    private static string ObjectiveKey(string projectId) => $"objective:{projectId}";

    private async void ResumeObjective(object sender, RoutedEventArgs e)
    {
        // preparing: a message being set up in this chat has no run yet, and resuming then started a second one.
        if (project is null || activeRun is not null || preparing) return;
        await RunObjectiveAsync(project, null);
    }

    /// <param name="stop">The submit path's Stop, so Stop during setup and during the run are the same button.</param>
    /// <param name="said">What the chat shows as your message (a question-card answer, not the composer); null shows nothing.</param>
    private async Task RunObjectiveAsync(Project owner, string? context, CancellationTokenSource? stop = null, string? said = null, Attachment[]? sent = null, bool answer = false)
    {
        string key = ObjectiveKey(owner.Id);
        try
        {
            // The OS releases this lease even if the application is terminated.
            using var lease = new FileStream(Path.Combine(data, $"objective-{owner.Id}.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
            var previous = store.Load<ObjectiveRun?>(key, null);
            if (context is null && (previous is null || previous.Status is "Completed" or "Failed" or "Needs correction"))
            {
                ComposerStatus.Text = "There is no resumable objective for this project.";
                return;
            }
            if (context is not null && previous?.Status is "Running" or "Planning" or "Interrupted" &&
                DeckBox.Show(this, "Replace the latest resumable objective? AgentDeck will archive its checkpoint.",
                    "Start a new objective", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                return;
            var snapshot = Effective(); // local-only and over-limit providers count as paused here too
            var (providers, model) = SelectObjectiveProviders(snapshot, EffectiveRoster(),
                !LocalOnly && ToolPath.Find("gemini") is not null, !LocalOnly && ToolPath.Find("grok") is not null);
            if (providers.Length == 0)
            {
                ComposerStatus.Text = "No eligible providers. Check Settings and refresh provider health.";
                return;
            }

            var current = context is null ? previous! : new ObjectiveRun(Guid.NewGuid().ToString("N"), context, [], []);
            if (context is not null && previous is not null)
                store.Save($"objective-run:{previous.Id}", previous);
            using var own = stop is null ? new CancellationTokenSource() : null;
            var user = stop ?? own!;
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(user.Token);
            cancellation.CancelAfter(TimeSpan.FromMinutes(12));
            BeginRun(owner, entries, user, true);
            ProjectsList.IsEnabled = false;
            try
            {
                if (context is not null && said is not null)
                    AddEntry(new Entry("You", said, sent ?? [], Answer: answer));
                if (context is not null && !answer) // an answer leaves whatever you are writing in the composer alone
                {
                    Prompt.Clear();
                    selectedSkills = [];
                    RefreshSkillsLabel();
                    draft.Clear();
                    RefreshDraft();
                }

                var eventCount = context is null ? current.Events.Length : 0;
                if (context is null)
                    foreach (var item in current.Events.TakeLast(16))
                        Log($"{item.Stage} · {item.Provider} · {item.Detail}");

                void Save(ObjectiveRun state)
                {
                    store.Save(key, state);
                    current = state;
                    ExecutionStatus.Text = $"{state.Status} · {state.Calls}/{ObjectiveWorkflow.MaxCalls} calls";
                    foreach (var item in state.Events.Skip(eventCount))
                        Log($"{item.Stage} · {item.Provider} · {item.Detail}" +
                            (item.ElapsedMs is long elapsed ? $" · {elapsed:N0} ms" : ""));
                    eventCount = state.Events.Length;
                    ObjectiveTasks.Text = string.Join("\n", state.Steps.Select(s =>
                        $"{s.Task.Id} · {s.Task.Status}{(s.Provider is Agent agent ? $" · {agent}" : "")}" +
                        (s.Task.DependsOn.Length > 0 ? $" · after {string.Join(", ", s.Task.DependsOn)}" : "")));
                }

                // Text only: Orchestrate has no session, so with tools on Codex and Claude got every connector and your Chrome,
                // and nothing was there to ask before they acted.
                var engine = new ObjectiveWorkflow(providers, snapshot.Mode,
                    (agent, prompt, schema, ct) => Coordinator.ExecuteAsync(agent, agent == Agent.Ollama ? model : null,
                        "Objective", prompt, [], schema, Workspace, _ => { }, RecordAssignment, ct, useTools: false),
                    Save, usage.ToArray(), Math.Clamp(snapshot.ObjectiveConcurrency, 1, 3),
                    priorEvents: context is null ? [] : previous?.Events);
                try { await engine.RunAsync(current, cancellation.Token); }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }

                var status = $"{current.Status} · {current.ReportedTokens:N0} reported tokens";
                var details = string.Join("\n", current.Steps.Select(s =>
                    $"{s.Task.Id} · {s.Task.Status} · {s.Provider}\n{s.Task.Result}"));
                var summary = string.Join("\n\n", new[] { status, current.Answer, current.Feedback, details }
                    .Where(part => !string.IsNullOrWhiteSpace(part)));
                AddEntry(new Entry("AgentDeck · Orchestrate", summary, []));
                ComposerStatus.Text = status;
            }
            finally
            {
                EndRun(owner.Id);
                ProjectsList.IsEnabled = !ChatListLocked;
            }
        }
        catch (Exception ex) { ComposerStatus.Text = ShortError(ex); }
    }

    // Gemini CLI and Grok Build join when installed: read-only, one-shot agents that suit research and drafting steps.
    internal static (ObjectiveProvider[] Providers, LocalModel? Model) SelectObjectiveProviders(Settings settings, Roster roster, bool gemini = false, bool grok = false)
    {
        var model = settings.LocalPaused ? null : roster.Models.FirstOrDefault(m => m.Completion &&
            (m.Id == (settings.LocalModel ?? "qwen3.5:9b") || m.Name == (settings.LocalModel ?? "qwen3.5:9b")));
        var providers = new List<ObjectiveProvider>();
        if (roster.Codex && !settings.CodexPaused) providers.Add(new(Agent.Codex, "Codex"));
        if (roster.Claude && !settings.ClaudePaused && settings.ClaudeCreditsOff) providers.Add(new(Agent.Claude, "Claude Code"));
        if (model is not null) providers.Add(new(Agent.Ollama, model.Name));
        if (gemini) providers.Add(new(Agent.Gemini, "Gemini CLI"));
        if (grok) providers.Add(new(Agent.Grok, "Grok Build"));

        return (providers.Where(p => settings.Mode switch
        {
            "GPT only" => p.Agent == Agent.Codex,
            "Claude only" => p.Agent == Agent.Claude,
            "Manual assignment" => p.Agent == settings.ManualAgent,
            _ => true
        }).ToArray(), model);
    }
}
