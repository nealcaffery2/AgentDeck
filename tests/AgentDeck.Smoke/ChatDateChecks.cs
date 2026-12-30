using System.IO;
using System.Windows.Controls;
using System.Windows.Data;
using AgentDeck;

internal static class ChatDateChecks
{
    public static void Run()
    {
        void Check(bool ok,string label)
        {
            if (!ok) throw new InvalidOperationException(label);
            Console.WriteLine("PASS: "+label);
        }
        var root=Directory.CreateTempSubdirectory("deck-calendar");
        TestWindow.Run(root.FullName,(w,store)=>{
            Project Chat(string id)=>new(id,id,null,"General");
            var first=Chat("current") with {ChatCreatedAt=DateTimeOffset.Now};
            var older=Chat("earlier");
            var yesterday=Chat("yesterday");
            var early=Chat("early");
            var folder=Chat("folder") with {ProjectName="Research"};
            var child=Chat("child") with {Parent=folder.Id};
            var hidden=Chat("hidden") with {Hidden=true};
            var old=Chat("old") with {Archived=true};
            var unknown=Chat("undated");
            var d=DateTime.Today;
            void Stamp(Project p, DateTime time) =>
                store.Save("entries:"+p.Id,new List<Entry>{new("You","saved",[],new DateTimeOffset(time).ToUniversalTime())});
            Stamp(older,d.AddDays(-10));
            Stamp(yesterday,d.AddMinutes(-1));
            Stamp(early,d);
            Stamp(child,d.AddDays(-2));
            w.SetProjectsForTests(first,unknown,older,early,folder,child,old,hidden,yesterday);
            w.RefreshSidebar();
            var list=(ListBox)w.FindName("ProjectsList");
            string[] Groups()=>list.Items.Groups!.Cast<CollectionViewGroup>().Select(g=>(string)g.Name).ToArray();
            Check(Groups().SequenceEqual(new[]{"Projects","Today","Yesterday",older.Section,"Undated"}),"Date headings in visible WPF list");
            Check(list.Items.Cast<Project>().Select(p=>p.Id).SequenceEqual(new[]{"folder","child","current","early","yesterday","earlier","undated"}),"Projects stay together, chats sort newest first and hidden or archived stay out");
            Check(SidebarState.ChatSection(first.Id,d.AddDays(1))=="Yesterday","Midnight rollover");
            Check(SidebarState.ChatSection(first.Id,d.AddYears(1)).Contains(d.Year.ToString()),"Prior year visible");
            ((TextBox)w.FindName("SidebarSearch")).Text="earlier";
            Check(Groups().SequenceEqual(new[]{older.Section}),"Search removes empty headings");
            ((TextBox)w.FindName("SidebarSearch")).Clear();
            Stamp(older,d.AddMinutes(3));
            w.RefreshSidebar();
            Check(older.Section=="Today" && Groups().Length==4,"New activity moves a conversation to Today");
            return Task.CompletedTask;
        },new Settings(CodexPaused:true,LocalPaused:true,SetupComplete:true,UpdateNotify:false),show:true);
    }
}
