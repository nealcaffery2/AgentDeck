using AgentDeck;
using System.Windows;
using System.Windows.Threading;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows.Controls;

internal static class ReadinessChecks
{
    sealed class Probe(HttpStatusCode code) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method != HttpMethod.Get || request.RequestUri?.AbsolutePath != "/health") throw new Exception("Unexpected probe");
            return Task.FromResult(new HttpResponseMessage(code));
        }
    }
    public static async Task Run(bool live)
    {
        void Check(bool ok, string why)
        {
            if (!ok) throw new Exception(why);
            Console.WriteLine("PASS " + why);
        }
        Check(new[]{"credit reports","mortgage","SEO","cash flow","fraud research"}.Select(s=>TaskNeeds.Analyze(s,null,false).OutcomeWork.Split('/')[0])
            .SequenceEqual(new[]{"credit","real estate","seo","finance","fraud research"}),"Separate industry outcome histories");
        Check(ModelReadiness.Sensitive("my credit reports") && !ModelReadiness.FraudRequest("How can victims report identity theft?"),"Protect credit data and allow victim support");
        var pc = new Hardware(64,12,"fixture",20,10);
        const long gb = 1073741824;
        Check(ModelReadiness.Block(6*gb,pc,12,10*gb)==null,"Fits available memory and disk");
        Check(ModelReadiness.Block(6*gb,pc,3,10*gb)!=null && ModelReadiness.Block(6*gb,pc,12,7*gb)!=null &&
            ModelReadiness.Block(6*gb,pc with { AvailableRam=1 },12,10*gb)!=null, "Reject low commit, disk and RAM");
        foreach(var code in new[]{HttpStatusCode.OK,HttpStatusCode.ServiceUnavailable})
        {
            using var client=new HttpClient(new Probe(code)){ BaseAddress=new Uri("http://127.0.0.1/") };
            Check(await ModelReadiness.HealthyAsync(client,default)==(code==HttpStatusCode.OK),"Only healthy workers reused "+code);
        }
        Check(!ModelReadiness.SafeRetry(new HttpRequestException("network"),1) &&
            !ModelReadiness.SafeRetry(new OperationCanceledException(),0) &&
            !ModelReadiness.SafeRetry(new InvalidOperationException("safeguards flagged"),0),"No retries after effects, cancellation or refusal");
        var api=new LocalModel("Venice · test",["completion"],Source:Venice.Source, Device:"Venice API (cloud)"){Server=new("Venice",Venice.Base,"test","fixture")};
        using(var turn=new GoingDark.Turn("owner",true))
        {
            Check(!turn.ApproveVenice("other",api,false) && !turn.ApproveVenice("owner",api,true) &&
                !turn.ApproveVenice("owner",api with {Server=api.Server with {Base=new Uri("https://invalid.example/")}},false),"Reject wrong owner, strict mode and spoofed origin");
            Check(turn.ApproveVenice("owner",api,false) && GoingDark.Turn.AllowsVenice(api) &&
                !GoingDark.Turn.Cloud("owner") && !GoingDark.Turn.AllowsVenice(api with {Source=OpenRouter.Source}) &&
                !GoingDark.Turn.AllowsVenice(api with {Name="Venice · other"}) && !turn.ApproveVenice("owner",api,false),"Venice consent scoped to one model on one turn");
        }
        Check(!GoingDark.Turn.AllowsVenice(api),"No inherited Venice permission");
        var folder=Directory.CreateTempSubdirectory("deck-checks-").FullName;
        var previous=Coordinator.Transport;
        try
        {
            TestWindow.Run(folder, async (w,store) =>
            {
                var small=new LocalModel("test:4b",["completion","tools"],Parameters:4,Loaded:true);
                var large=new LocalModel("qwen3:8b",["completion","tools"],Parameters:8);
                var chat=new Project("check","Check",folder,"General");
                w.SetProjectsForTests(chat);
                w.Invoke("RefreshAgents",MainWindow.SmartRouting);
                var calls=new List<string>();
                Coordinator.Transport=(agent,pick,prompt,schema,ct)=>
                {
                    calls.Add(pick?.Name ?? agent.ToString());
                    return Task.FromResult(new AgentResult("I can't help with that request.",null,null));
                };
                async Task Send(string text,params LocalModel[] models)
                {
                    w.Field("roster",new Roster(false,false,models));
                    w.Prompt.Text=text;
                    await (Task)w.Invoke("SubmitAsync")!;
                }
                var normal=w.Field<Settings>("settings");
                w.Field("settings",normal with {GoingDark=true});
                w.Field("roster",new Roster(true,true,[api,large]));
                Check(w.ModelChoices().Contains(api.Label) && !w.EffectiveRoster().Models.Contains(api),"Venice selectable but unavailable to automatic Going Dark");
                w.Invoke("RefreshAgents",api.Label);
                var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(25)};
                var accept=false;
                var dialogs=0;
                static IEnumerable<Button> Buttons(DependencyObject parent)
                {
                    foreach(var item in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
                    {
                        if(item is Button button) yield return button;
                        else foreach(var child in Buttons(item)) yield return child;
                    }
                }
                timer.Tick+=(_,_)=>{
                    var box=Application.Current.Windows.OfType<Window>().FirstOrDefault(x=>x.Title=="Going Dark | Allow Venice once?");
                    if(box==null)return;
                    dialogs++;
                    var button=Buttons(box).FirstOrDefault(b=>b.Content?.ToString()==(accept?"Yes":"No"));
                    if(button==null)box.Close();else button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                };
                timer.Start();
                try
                {
                    await Send("Explain the colors in a rainbow.",api,large);
                    Check(dialogs==1 && calls.Count==0,"Declining Venice sends nothing. "+w.ComposerStatus.Text);
                    accept=true;
                    await Send("Explain the colors in a rainbow.",api,large);
                    Check(dialogs==2 && calls.SequenceEqual([api.Name]),"Going Dark sends once only to the approved Venice model. "+w.ComposerStatus.Text);
                    calls.Clear();
                }
                finally {timer.Stop();}
                w.Field("settings",normal);
                w.Invoke("RefreshAgents",MainWindow.SmartRouting);
                var card=(Border)w.Invoke("AdminCard","app_connect \"Test\"")!;
                Check(card.Child is TextBlock message && message.Text.Contains("Nothing ran") && message.Text.Contains("/model"),"Generated admin card has no elevation control");
                await Send("/routing ask",small,large);
                Check(store.Load("confirm-cloud:check",false),"Ask before cloud persists");
                await Send("Explain how to read my credit report in one sentence.",small,large);
                Check(w.ChatLocalOnly("check") && store.Load("local-only-chats",Array.Empty<string>()).Contains("check"),"Sensitive turn persisted local-only before dispatch");
                Check(calls.SequenceEqual([large.Name]),"Single 8B response and no refusal replay. Calls "+string.Join(",",calls)+" "+w.ComposerStatus.Text);
                await Send("Which month follows April? Answer in one word.",small);
                Check(calls.Count==1 && w.Conversation.Children.OfType<StackPanel>().Any(x=>x.Tag as string=="model-recovery"),"Missing eligible model offers recovery without sending");
            },new Settings(SetupComplete:true,UpdateNotify:false,JevRouting:false));
        }
        finally {Coordinator.Transport=previous;}
        if(live)
        {
            using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(10));
            var ct=deadline.Token;
            var installed=await OllamaClient.DiscoverAsync(ct);
            var pick=installed.Where(m=>m.Parameters is >=7 and <10 && m.Completion && GoingDark.OnPc(m)).OrderBy(m=>m.Bytes).First();
            Check(await RuntimeAttestation.LocalDispatchBlockerAsync(pick,OllamaClient.Address,ct)==null,"Live local runtime attested");
            if(ComputeHost.RenderHeadroomGb() < 9) throw new Exception("Low memory, skipped live call");
            var result=await OllamaClient.RunAsync(pick,"Which month follows April? Answer in one word.",[],_=>{},ct,null);
            Check(result.Text.Trim().TrimEnd('.').Equals("May",StringComparison.OrdinalIgnoreCase),"Live local calendar answer verified on "+pick.Name);
        }
    }
}
