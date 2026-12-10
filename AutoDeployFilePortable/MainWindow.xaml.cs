using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using AutoDeployFilePortable.ViewModels;
namespace AutoDeployFilePortable;
public partial class MainWindow : Window
{
    // The application requests administrator rights so it can write to protected deployment targets.
    // An elevated process cannot take part in OLE drag-and-drop with Explorer, which runs without
    // elevation, so the WPF Drop event never fires. The window therefore accepts the older shell
    // drop protocol instead: User Interface Privilege Isolation is told to let these messages through,
    // DragAcceptFiles registers the window as a shell drop target, and WM_DROPFILES is handled below.
    const int WM_DROPFILES = 0x0233;
    const uint WM_COPYDATA = 0x004A;
    const uint WM_COPYGLOBALDATA = 0x0049;
    const uint MSGFLT_ALLOW = 1;
    const uint DRAGQUERY_COUNT = 0xFFFFFFFF;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint message, uint action, IntPtr changeInfo);

    [DllImport("shell32.dll")]
    static extern void DragAcceptFiles(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool fAccept);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern uint DragQueryFileW(IntPtr hDrop, uint iFile, StringBuilder? lpszFile, uint cch);

    [DllImport("shell32.dll")]
    static extern void DragFinish(IntPtr hDrop);

    [DllImport("ole32.dll")]
    static extern int RevokeDragDrop(IntPtr hWnd);

    readonly MainViewModel _viewModel = new();
    public MainWindow() { InitializeComponent(); DataContext = _viewModel; }

    IntPtr Handle => new WindowInteropHelper(this).Handle;

    void Window_SourceInitialized(object sender, EventArgs e)
    {
        var handle = Handle;
        if (handle == IntPtr.Zero) return;
        foreach (var message in new[] { (uint)WM_DROPFILES, WM_COPYDATA, WM_COPYGLOBALDATA }) ChangeWindowMessageFilterEx(handle, message, MSGFLT_ALLOW, IntPtr.Zero);
        HwndSource.FromHwnd(handle)?.AddHook(WndProc);
    }

    void Window_Loaded(object sender, RoutedEventArgs e) => EnableShellDrop();
    void Window_ContentRendered(object sender, EventArgs e)
    {
        EnableShellDrop();
        // Deferred so the main window is painted before the interrupted-deployment prompt appears over it.
        Dispatcher.BeginInvoke(new Action(_viewModel.CheckInterruptedDeployments), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    /// Hands the whole window back to the shell drop protocol.
    ///
    /// RegisterDragDrop applies to the window handle, not to one element, so a single control that
    /// accepts drops makes WPF claim an OLE drop target for the entire window. That target cannot be
    /// reached from Explorer at a lower integrity level, so the pointer shows the no-drop cursor
    /// everywhere, and ole32 never falls back to WM_DROPFILES. Controls that accept drops by default
    /// live inside control templates as well, where an implicit style cannot reach them, so the
    /// registration is revoked at the window level instead of being suppressed control by control.
    /// Revoking a window that was never registered simply reports that and changes nothing.
    /// </summary>
    void EnableShellDrop()
    {
        var handle = Handle;
        if (handle == IntPtr.Zero) return;
        RevokeDragDrop(handle);
        DragAcceptFiles(handle, true);
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_DROPFILES) return IntPtr.Zero;
        handled = true;
        var paths = new List<string>();
        try
        {
            var count = DragQueryFileW(wParam, DRAGQUERY_COUNT, null, 0);
            for (uint i = 0; i < count; i++)
            {
                var length = DragQueryFileW(wParam, i, null, 0);
                if (length == 0) continue;
                var buffer = new StringBuilder((int)length + 1);
                if (DragQueryFileW(wParam, i, buffer, (uint)buffer.Capacity) > 0) paths.Add(buffer.ToString());
            }
        }
        finally { DragFinish(wParam); }
        // The drop must return before any dialog is shown, or Explorer stays blocked waiting on this message.
        if (paths.Count > 0) Dispatcher.BeginInvoke(async () => await _viewModel.HandlePathsAsync(paths));
        return IntPtr.Zero;
    }

    // Opening the drop-down realizes the editable text box inside the combo box template, which accepts
    // drops by default and would register an OLE drop target again, so the shell drop is re-asserted.
    void SavedTargets_DropDownOpened(object sender, EventArgs e) { _viewModel.ResetTargetSearch(); EnableShellDrop(); }
    void SavedTargets_DropDownClosed(object sender, EventArgs e) => EnableShellDrop();
}
