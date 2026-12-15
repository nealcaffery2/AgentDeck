namespace AgentDeck;

// SetBusy (MainWindow.Runtime.cs) reports run start and end here; MainWindow.xaml.cs starts and stops the working dots.
// Integration: keep exactly one defining declaration. If Runtime.cs also declares it, delete one of the two.
public partial class MainWindow
{
    partial void OnBusyChanged(bool busy);
}
