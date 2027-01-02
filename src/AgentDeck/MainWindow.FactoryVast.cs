using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace AgentDeck;

// Content Factory's rented machine: agree a limit, rent one RTX 5090, make the shots that asked for it, end the rental. VastStudio has the models and the graphs.
// Three things end the billing: the last shot plus a few minutes, the agreed limit, and a timer on the machine itself for when this PC is off.
public partial class MainWindow
{
    /// <summary>How often a starting machine is checked. Tests make it short.</summary>
    internal static TimeSpan VastPoll { get; set; } = TimeSpan.FromSeconds(10);
    private DateTimeOffset? factoryIdleSince;
    private bool factoryRenting;
    private Task<bool>? endingFactoryRental;
    private CancellationTokenSource? factoryRender;

    internal RentedGpu? FactoryRental => Rentals().FirstOrDefault(r => r.Use == "factory");
    private const string VastKeyMissing = "Renting needs your Vast.ai key. Add it on your PC, in GPU Manager.";
    private string? VastOff => settings.GoingDark ? "Going Dark is on, so renting is off." : store.Load("gpu-key:Vast.ai", "").Length == 0 ? VastKeyMissing : null;
    private bool HasPicture(FactoryItem item) => item.From is not null || Factory.Who(item.Character)?.Picture is not null;
    private string PackFor(FactoryItem item) => VastStudio.PackFor(item.Engine, HasPicture(item));
    private FactoryItem[] VastLine => [.. Factory.Items.Where(i => i.Rented && i.State is "waiting" or "working")];

    /// <summary>What was agreed and spent. A machine that is gone, however it went, stops counting.</summary>
    internal VastBudget Budget()
    {
        var budget = store.Load("factory-vast", new VastBudget(0, []));
        var live = FactoryRental?.Id;
        if (!budget.Runs.Any(r => r.Ended is null && r.Id != live)) return budget;
        budget = budget with { Runs = [.. budget.Runs.Select(r => r.Ended is null && r.Id != live ? r with { Ended = DateTimeOffset.Now } : r)] };
        store.Save("factory-vast", budget);
        return budget;
    }

    /// <summary>The price of a list before anything is rented. Null price means it can go ahead under what was already agreed in the body.</summary>
    private async Task<(object? Ask, FactoryItem[] Added)> AgreeVastAsync(FactoryItem[] added, JsonElement body)
    {
        if (VastOff is { } off) return (new { status = off }, added);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        string[] packs = [.. added.Select(PackFor).Distinct()];
        var running = FactoryRental is { } r && packs.All(p => r.Packs?.Contains(p) == true) ? r : null;
        VastOffer offer;
        if (running is not null) offer = new(new("Vast.ai", running.Id, running.Gpu, running.VramGb, running.PerHour, ""), 1, 0);
        else offer = Cheapest(await GpuRental.StudioOffersAsync(VastKey(), packs, limit.Token), packs, added) ?? throw new InvalidOperationException("Vast.ai has no suitable RTX 5090 free right now. Try again in a few minutes, or make it on this PC.");
        var quote = VastStudio.Quote(offer, running is null ? packs : [], Shots(added));
        var agreed = body.TryGetProperty("price", out var p) && p.ValueKind == JsonValueKind.String && double.TryParse(p.GetString()!.TrimStart('$'), System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
        if (agreed < quote.Max)
        {
            var what = added.Length == 1 ? added[0].Kind == "video" ? "1 clip" : "1 picture" : $"{added.Length} {(added[0].Kind == "video" ? "clips" : "pictures")}";
            return (new
            {
                status = "", price = VastStudio.Dollars(quote.Max), yes = "Allow up to " + VastStudio.Dollars(quote.Max),
                warning = running is null
                    ? $"Rents an {offer.Offer.Gpu} on Vast.ai at {VastStudio.Dollars(offer.Offer.PerHour)} an hour to make {what}. Setup takes about {quote.SetupMinutes} minutes and the work about {quote.ShotMinutes}. Expect about {VastStudio.Dollars(quote.Estimate)}. AgentDeck ends the rental when the list is done, or at {VastStudio.Dollars(quote.Max)}."
                    : $"The rented {running.Gpu} is still on. Making {what} takes about {quote.ShotMinutes} minutes and adds about {VastStudio.Dollars(quote.Estimate)}, {VastStudio.Dollars(quote.Max)} at most.",
            }, added);
        }
        var budget = Budget();
        store.Save("factory-vast", VastLine.Length == 0 && FactoryRental is null ? new VastBudget(quote.Max, []) : budget with { Allowed = budget.Allowed + quote.Max });
        return (null, added);
    }

    private string VastKey() => store.Load("gpu-key:Vast.ai", "") is { Length: > 0 } saved ? Connectors.Unprotect(saved) : throw new InvalidOperationException(VastKeyMissing);
    private static IEnumerable<(string, int)> Shots(IEnumerable<FactoryItem> items) => items.Select(i => (i.Engine, i.Kind == "video" ? VastStudio.Seconds(i.Engine, i.Seconds) : 0));
    private static VastOffer? Cheapest(IEnumerable<VastOffer> offers, string[] packs, IEnumerable<FactoryItem> items) => offers.MinBy(o => VastStudio.Quote(o, packs, Shots(items)).Estimate);

    private async Task<(string File, string Maker)> MakeOnVastAsync(FactoryItem item, ImagePrompts still, VideoPrompts clip, string? picture, Action<string> say, CancellationToken ct)
    {
        if (VastOff is { } off) throw new InvalidOperationException(off);
        factoryIdleSince = null;
        using var render = factoryRender = CancellationTokenSource.CreateLinkedTokenSource(ct);
        string? start = null, job = null;
        try
        {
            var rental = await FactoryMachineAsync(item, say, render.Token);
            job = rental.NodeId; gpuJobs.Add(job); // counts as work, so the idle rule for rentals leaves it alone
            var video = item.Kind == "video";
            say($"{(video ? "Filming" : "Drawing")} with {VastStudio.Name(item.Engine)} on the rented {rental.Gpu}");
            using var client = ComputeDevices.Client(new ComputeNode(rental.NodeId, rental.Gpu, rental.Url, rental.ProtectedToken, true, "ollama", rental.VramGb, rental.Pin));
            client.Timeout = TimeSpan.FromSeconds(60);
            var server = new Uri(rental.Url);
            if (picture is not null)
            {
                var (w, h) = clip.LtxSize;
                start = video ? await Task.Run(() => ContentFactory.Fit(picture, w, h, Factory.Folder), render.Token) : null;
                picture = await ComfyUi.UploadAsync(client, start ?? picture, render.Token);
            }
            object graph = video ? VastStudio.Graph(item.Engine, clip with { Seconds = VastStudio.Seconds(item.Engine, item.Seconds) }, picture) : ImageGeneration.ComfyGraph("flux-2-klein-4b.safetensors", still, picture);
            var bytes = await ImageGeneration.ComfyRunAsync(client, server, graph, video ? "video" : "image", 1800, (int)Math.Min(2000, VastPoll.TotalMilliseconds), render.Token, keepLoaded: true);
            return (video ? await VideoGeneration.SaveAsync(bytes, Factory.Folder, ct) : await ImageGeneration.SaveAsync(bytes, Factory.Folder, ct), VastStudio.Name(item.Engine) + ", rented");
        }
        catch (OperationCanceledException) when (render.IsCancellationRequested && !ct.IsCancellationRequested) { throw new InvalidOperationException(VastLimitReached); }
        finally
        {
            factoryRender = null; factoryIdleSince = DateTimeOffset.Now;
            if (job is not null) gpuJobs.Remove(job);
            if (start is not null) try { File.Delete(start); } catch (IOException) { }
        }
    }

    private const string VastLimitReached = "The rented GPU reached the limit you agreed to, so this one was not made. Make it again to agree to a new limit.";

    /// <summary>The machine for this shot: the one already up when it has the models and the time, else a new one within what is left of the agreed limit.</summary>
    private async Task<RentedGpu> FactoryMachineAsync(FactoryItem item, Action<string> say, CancellationToken ct)
    {
        var need = TimeSpan.FromSeconds(VastStudio.ShotSeconds(item.Engine, VastStudio.Seconds(item.Engine, item.Seconds)) + 60);
        if (FactoryRental is { } up)
        {
            if (up.Url.Length > 0 && up.Packs?.Contains(PackFor(item)) == true && up.Until > DateTimeOffset.Now + need && Budget() is var b && b.Spent(DateTimeOffset.Now) + need.TotalHours * up.PerHour <= b.Allowed && await FactoryAnswersAsync(up, ct)) return up;
            await EndFactoryRentalAsync(); // wrong models, no time left, no answer, or a start that AgentDeck did not see finish
        }
        var line = VastLine;
        string[] packs = [.. line.Append(item).Select(PackFor).Distinct()];
        var budget = Budget();
        var left = budget.Allowed - budget.Spent(DateTimeOffset.Now);
        say("Looking for a free RTX 5090");
        var key = VastKey();
        var offers = (await GpuRental.StudioOffersAsync(key, packs, ct)).OrderBy(o => VastStudio.Quote(o, packs, Shots(line)).Estimate).Take(3).ToArray();
        if (offers.Length == 0) throw Paused("Vast.ai has no suitable RTX 5090 free right now.");
        if (VastStudio.Quote(offers[0], packs, Shots([item])).Estimate > left) throw new InvalidOperationException(VastLimitReached);
        factoryRenting = true;
        RentedGpu? rental = null;
        try
        {
            var token = ComputeHost.NewKey();
            foreach (var offer in offers)
            {
                var extra = VastStudio.DownloadCost(offer, packs);
                var hours = Math.Max(0.25, (left - extra) / offer.Offer.PerHour);
                try
                {
                    say($"Renting an {offer.Offer.Gpu}");
                    var id = await GpuRental.LaunchAsync(offer.Offer, key, token, ct, label => VastStudio.Machine(token, packs, TimeSpan.FromHours(hours), label));
                    rental = new RentedGpu("Vast.ai", id, "f" + new string([.. id.Where(char.IsLetterOrDigit)]), offer.Offer.Gpu, offer.Offer.PerHour, DateTimeOffset.Now, ProtectedToken: Connectors.Protect(token), VramGb: offer.Offer.VramGb, Use: "factory", Packs: packs, Until: DateTimeOffset.Now.AddHours(hours));
                    store.Save("gpu-rentals", Rentals().Append(rental).ToList()); // saved first, so it can be ended even if this window closes
                    budget = Budget();
                    store.Save("factory-vast", budget with { Runs = [.. budget.Runs, new VastRun(id, rental.Started, rental.PerHour, extra)] });
                    break;
                }
                catch (InvalidOperationException ex) when (ex.InnerException is HttpRequestException { StatusCode: { } code } && (int)code is 400 or 404 or 409 or 410 && offer != offers[^1]) { } // someone else took it
            }
            gpuJobs.Add(rental!.NodeId);
            ShowGpu();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var limit = TimeSpan.FromMinutes(45);
            (string Url, string Pin)? address = null;
            for (int refused = 0, failed = 0; address is null;)
            {
                if (clock.Elapsed > limit) throw new InvalidOperationException($"The machine was not ready after {limit.TotalMinutes:0} minutes.");
                say($"Setting up the rented {rental.Gpu}, {(int)clock.Elapsed.TotalMinutes} min so far. It downloads {VastStudio.Gb(packs):0} GB of models");
                await Task.Delay(VastPoll, ct);
                try { address = await GpuRental.AddressAsync(rental, key, token, ct); refused = failed = 0; }
                catch (UnauthorizedAccessException) when (++refused < 6) { }
                catch (Exception ex) when (GpuRental.Transient(ex, ct) && ++failed < 6) { }
            }
            var ready = rental with { Url = address.Value.Url, Pin = address.Value.Pin };
            store.Save("gpu-rentals", Rentals().Select(r => r.Id == ready.Id ? ready : r).ToList());
            return ready;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A machine that never came up only costs money, and the next shot in line would rent another one.
            var ended = rental is null || await EndFactoryRentalAsync();
            if (ex is OperationCanceledException) throw;
            throw Paused((ended ? "The rented GPU did not start, and its billing has ended. " : "The rented GPU did not start and may still be billing. Check Vast.ai. ") + ShortError(ex));
        }
        finally { factoryRenting = false; if (rental is not null) gpuJobs.Remove(rental.NodeId); }

        InvalidOperationException Paused(string why) { if (VastLine.Any(i => i.Id != item.Id)) { Factory.Pause(true); why += " The list is paused."; } return new(why); }
    }

    private static async Task<bool> FactoryAnswersAsync(RentedGpu rental, CancellationToken ct)
    {
        var node = new ComputeNode(rental.NodeId, rental.Gpu, rental.Url, rental.ProtectedToken, true, "ollama", rental.VramGb, rental.Pin);
        for (var tries = 0; tries < 3; tries++)
            try { if (await GpuRental.AnswersAsync(node, ct, "system_stats")) return true; else await Task.Delay(VastPoll / 2, ct); }
            catch (UnauthorizedAccessException) { return false; }
        return false;
    }

    /// <summary>Ends the rental and its billing. False when Vast did not confirm; the clock keeps trying.</summary>
    internal async Task<bool> EndFactoryRentalAsync()
    {
        if (FactoryRental is not { } rental) return true;
        try { return await (endingFactoryRental ??= EndAsync(rental)); }
        finally { endingFactoryRental = null; }
    }

    private async Task<bool> EndAsync(RentedGpu rental)
    {
        try { await StopRentalAsync(rental); Budget(); return true; }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or OperationCanceledException or JsonException or System.Security.Cryptography.CryptographicException)
        { Log($"Could not end the rented {rental.Gpu}: {ShortError(ex)} End it on the Vast.ai website so billing stops."); return false; }
    }

    /// <summary>AgentDeck is closing. The machine's own timer is the backstop when this cannot get through.</summary>
    private void EndFactoryRentalNow()
    {
        if (FactoryRental is not { } rental) return;
        try
        {
            var key = VastKey();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            Task.Run(() => GpuRental.StopAsync(rental, key, limit.Token)).GetAwaiter().GetResult(); // off this thread, which is busy closing
            store.Save("gpu-rentals", Rentals().Where(r => r.Id != rental.Id).ToList());
            Budget();
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or OperationCanceledException or JsonException or System.Security.Cryptography.CryptographicException) { }
    }

    /// <summary>Every 30 seconds: ends a rental nothing is using, and stops the work at the agreed limit.</summary>
    internal async Task WatchFactoryRentalAsync()
    {
        if (FactoryRental is null)
        {
            if (!factoryRenting && VastLine.Length == 0 && Budget().Allowed > 0) store.Save("factory-vast", new VastBudget(0, []));
            return;
        }
        var budget = Budget();
        if (budget.Spent(DateTimeOffset.Now) >= budget.Allowed) { factoryRender?.Cancel(); if (!factoryRenting) await EndFactoryRentalAsync(); return; }
        if (factoryRenting || factoryRender is not null) return;
        factoryIdleSince ??= DateTimeOffset.Now;
        if (DateTimeOffset.Now - factoryIdleSince >= VastStudio.Linger) await EndFactoryRentalAsync();
    }

    /// <summary>What the page shows while a machine is on the bill.</summary>
    private object? FactoryRentalFacts() => FactoryRental is not { } r ? null : new
    {
        gpu = r.Gpu, rate = VastStudio.Dollars(r.PerHour), spent = VastStudio.Dollars(Budget().Spent(DateTimeOffset.Now)), allowed = VastStudio.Dollars(Budget().Allowed), ready = r.Url.Length > 0,
        ends = factoryRender is null && !factoryRenting && factoryIdleSince is { } idle ? idle + VastStudio.Linger : (DateTimeOffset?)null,
    };
}
