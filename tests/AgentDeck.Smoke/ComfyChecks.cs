using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgentDeck;

// Each ComfyUI graph is wired end to end; `--comfy klein,ideogram` also renders them on a running ComfyUI.
internal static class ComfyChecks
{
    public static async Task RunAsync(string[]? live = null)
    {
        Require(ImageGeneration.ComfyFamily("") == "klein" && ImageGeneration.ComfyFamily("auto") == "klein" && ImageGeneration.ComfyFamily("ideogram") == "ideogram"
            && ImageGeneration.ComfyFamily("flux-schnell") == "flux-schnell" && ImageGeneration.ComfyFamily("realisticStockPhoto_v10.safetensors") == "sdxl"
            && ImageGeneration.ComfyFamily("flux3-image-klein-nvfp4.safetensors") == "klein", "Image model names pick the right ComfyUI graph, FLUX 3 Klein by default");
        foreach (var family in new[] { "klein", "ideogram", "flux-schnell", "sdxl" })
        {
            var graph = JsonSerializer.SerializeToNode(ImageGeneration.ComfyGraph(family, "a red barn", 1))!.AsObject();
            var links = graph.SelectMany(n => n.Value!["inputs"]!.AsObject()).Select(i => i.Value).OfType<JsonArray>().Select(a => a[0]!.ToString()).ToArray();
            Require(links.All(graph.ContainsKey) && graph["9"]!["class_type"]!.ToString() == "SaveImage" && graph.Count >= 7, $"The {family} graph links only to nodes it has and ends in a saved image");
        }
        foreach (var family in live ?? [])
        {
            var started = DateTime.Now;
            var path = await ImageGeneration.ComfyAsync(new Uri("http://127.0.0.1:8188/"), family, "A sunlit red barn with a vintage pickup truck parked in front, golden hour, wide shot, photorealistic, a painted sign on the barn that reads HOME PROS", Path.GetTempPath(), CancellationToken.None);
            Require(new FileInfo(path).Length > 100_000, $"ComfyUI rendered {family} in {(DateTime.Now - started).TotalSeconds:0} s: {path}");
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Console.WriteLine("PASS " + message);
    }
}
