using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using AgentDeck;

internal static class TrayChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
    public static void Run()
    {
        var folder=Directory.CreateTempSubdirectory("DeckExit").FullName;
        TestWindow.Run(folder,async (w,store)=>{
            var project=new Project("p","P",null,"");
            w.SetProjectsForTests(project);
            var pick=(ComboBox)w.Invoke("CloseBehaviorPick")!;
            var host=typeof(App).GetProperty("IsTestHost",BindingFlags.Instance|BindingFlags.NonPublic)!;
            var app=(App)Application.Current;
            using var stop=new CancellationTokenSource();
            w.Invoke("BeginRun",project,new List<Entry>(),stop,false);
            var gone=new TaskCompletionSource();
            w.Closed+=(_,_)=>gone.TrySetResult();
            try
            {
                host.SetValue(app,false);
                pick.SelectedIndex=1;
                w.Close();
                Check(!stop.IsCancellationRequested && !w.IsVisible && store.Load("close-behavior","ask")=="tray" && w.Field<System.Windows.Forms.NotifyIcon>("tray").Visible,"Background X hides without cancellation");
                w.RestoreFromTray();
                pick.SelectedIndex=2;
                w.Close();
                Check(stop.IsCancellationRequested,"Single Quit cancels active task");
                w.Invoke("EndRun",project.Id);
                await gone.Task.WaitAsync(TimeSpan.FromSeconds(20));
                Check(!w.IsVisible && w.Field<object?>("tray")==null,"Quit completed without second click and removed tray icon");
            } finally {host.SetValue(app,true);}
        },new Settings(CodexPaused:true,LocalPaused:true,SetupComplete:true,UpdateNotify:false),show:true);
    }

    internal static void BrowserGate()
    {
        var folder=Directory.CreateTempSubdirectory("DeckGate").FullName;
        var normal=new Settings(CodexPaused:true,LocalPaused:true,SetupComplete:true,UpdateNotify:false);
        TestWindow.Run(folder,async (w,store)=>{
            w.SetProjectsForTests(new Project("p","P",null,""));
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            using var server=new TcpListener(IPAddress.Loopback,0);
            server.Start();
            var token=new CancellationTokenSource();
            w.Field("settings",normal with {GoingDark=true,GoingDarkTor=true});
            w.Field("browserCheck",token);
            w.Field("checkedBrowserPort",9150);
            Task Open()=> (Task)w.Invoke("AgentTabAsync",true)!;
            async Task Blocked(string reason)
            {
                try {await Open();throw new Exception("Browser was allowed");}
                catch(InvalidOperationException ex) when(ex.Message.Contains("locked",StringComparison.OrdinalIgnoreCase)) {}
                Check(!server.Pending() && w.BrowserWeb?.CoreWebView2==null,reason);
            }
            Task Monitor(Func<CancellationToken,Task<bool?>> verify)=> (Task)w.Invoke("MonitorBrowserAsync",verify,token.Token)!;
            await Blocked("Pending verification blocks WebView");
            await Monitor(_=>Task.FromResult<bool?>(null));
            await Blocked("Unavailable verification blocks WebView");
            await Monitor(_=>Task.FromResult<bool?>(false));
            await Blocked("Failed verification blocks WebView");
            var good=Monitor(_=>Task.FromResult<bool?>(true));
            await Open();
            var web=w.BrowserWeb!.CoreWebView2!;
            web.Navigate("http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port+"/live");
            using var peer=await server.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(12));
            var net=peer.GetStream();
            var data=new byte[4096];
            Check(await net.ReadAsync(data.AsMemory()).AsTask().WaitAsync(TimeSpan.FromSeconds(10))>0,"Passed verification allowed a real WebView2 request");
            await net.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: 9000000\r\nConnection: close\r\n\r\n<html><body>streaming"));
            await Task.Delay(300);
            Check(!peer.Client.Poll(0,SelectMode.SelectRead),"Response is still connected");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            await Monitor(_=>Task.FromResult<bool?>(false));
            Check(w.BrowserTabCount==0,"All browser tabs disposed upon failure");
            try {Check(await net.ReadAsync(data.AsMemory()).AsTask().WaitAsync(TimeSpan.FromSeconds(5))==0,"Stream ended after "+watch.ElapsedMilliseconds+" ms");}
            catch(IOException){Check(true,"Stream reset after "+watch.ElapsedMilliseconds+" ms");}
            // Chromium can speculatively connect before the failed check. Every queued socket
            // must also be closed and must carry no additional request.
            while (server.Pending())
            {
                using var spare = await server.AcceptTcpClientAsync();
                try { Check(await spare.GetStream().ReadAsync(data.AsMemory()).AsTask().WaitAsync(TimeSpan.FromSeconds(5))==0,"Preconnected socket closed without traffic"); }
                catch(IOException) { Check(true,"Preconnected socket reset"); }
            }
            await Blocked("No reopening after revocation");
            await Task.Delay(500);
            Check(!server.Pending(),"No new connections after tab disposal");
            token.Cancel();
            await good;
            w.Field("browserCheck",null);
            token.Dispose();
            w.Field("settings",normal);
        },normal,show:true);
    }
}
