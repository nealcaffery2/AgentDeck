using System.IO;

namespace AgentDeck;

internal static class MeshCode
{
    internal static async Task RunAsync(string folder, TeamWorkRequest request, string machine, string root,
        string storage, string? validation, LocalModel model, Action<string> progress, CancellationToken ct)
    {
        if (request.Kind != MeshJobKind.Code || request.BaseCommit is null || !LocalWorker.Supports(model))
            throw new InvalidOperationException("Select a tool-capable local model and a coding job with a Git base.");

        var tree = await GitWorkspace.CreateAtHeadAsync(root, request.BaseCommit, storage, ct);
        // Only the local operator can supply this command. A remote request cannot configure validation.
        try
        {
        var sandbox = new WorkerSandbox(tree, storage, validation);
        var task = new WorkTask("mesh", "Team coding job", request.Prompt,
            "Make the requested changes within this worktree. Summarize the changes and report checks and open issues.", []);
        var reply = await LocalWorker.RunAsync(model, sandbox, task, [], progress, ct);

        int? validationExit = null;
        var evidence = "\n\nNo validation was run.";
        if (sandbox.Validation is not null)
        {
            var (exit, output) = await sandbox.ValidateAsync(ct);
            validationExit = exit;
            evidence = $"\n\nValidation exited {exit}.\n{output}";
        }

        var edits = await ExportAsync(sandbox, ct);
        ct.ThrowIfCancellationRequested();
        TeamWorkers.Complete(folder, request, machine, reply.Text + evidence, model: model.Name, edits: edits,
            validationExit: validationExit);
        }
        // The result travels as file text, so the scratch checkout and its branch are done with either way.
        finally { await GitWorkspace.TryRemoveAsync(root, tree, storage); }
    }

    internal static async Task<MeshEdit[]> ExportAsync(WorkerSandbox sandbox, CancellationToken ct)
    {
        var edits = new List<MeshEdit>();
        foreach (var path in sandbox.Changed)
        {
            var full = sandbox.Resolve(path);
            if (new FileInfo(full).Length > TeamWorkers.BundleLimit)
                throw new InvalidOperationException("One changed file exceeds the shared result size limit.");
            var text = await File.ReadAllTextAsync(full, ct);
            if (text.Contains('\0') || TextSafety.Clean(text) != text)
                throw new InvalidOperationException("A changed file contains binary data or credential-like text.");
            edits.Add(new MeshEdit(path, text));
            if (!TeamWorkers.ValidEdits(edits.ToArray()))
                throw new InvalidOperationException("The project's proposed edits are too large to share. Split the task into smaller jobs.");
        }
        return edits.ToArray();
    }

    internal static async Task<WorkerSandbox> ImportAsync(string root, string storage, string commit, MeshEdit[] edits, CancellationToken ct)
    {
        if (edits.Length == 0 || !TeamWorkers.ValidEdits(edits))
            throw new InvalidOperationException("This result does not contain a valid set of proposed edits.");
        var tree = await GitWorkspace.CreateAtHeadAsync(root, commit, storage, ct);
        var sandbox = new WorkerSandbox(tree, storage, null);
        try
        {
            foreach (var edit in edits)
            {
                ct.ThrowIfCancellationRequested();
                var canonical = Path.GetRelativePath(sandbox.Root, sandbox.Resolve(edit.Path)).Replace('\\', '/');
                if (canonical != edit.Path) throw new InvalidOperationException("The proposed file path is not canonical.");
                sandbox.Write(edit.Path, edit.Text);
            }
            return sandbox;
        }
        catch
        {
            await GitWorkspace.TryRemoveAsync(root, tree, storage);
            throw;
        }
    }
}
