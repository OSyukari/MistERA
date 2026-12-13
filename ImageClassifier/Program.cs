using System.IO.Pipes;
using System.Runtime.InteropServices;
using Newtonsoft.Json;

/// <summary>Command line: --root "&lt;Mods&gt;" [--folder "&lt;root-relative work folder or parent path&gt;"] (the Unity window's Exe buttons).</summary>
sealed class LaunchRequest
{
    public string root;
    public string folder;

    public static LaunchRequest Parse(string[] args)
    {
        var request = new LaunchRequest();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--root") request.root = args[++i];
            else if (args[i] == "--folder") request.folder = args[++i];
        }
        return request.root == null && request.folder == null ? null : request;
    }
}

static class Program
{
    const string InstanceName = "MistEra.ImageClassifier";

    [DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int processId);

    [STAThread]
    static void Main(string[] args)
    {
        var launch = LaunchRequest.Parse(args);
        using var mutex = new Mutex(true, InstanceName, out bool first);
        // one window: a second launch hands its request to the running one, which comes to the front
        if (!first && SendToRunning(launch)) return;
        ApplicationConfiguration.Initialize();
        var window = new MainWindow(launch);
        if (first) ListenForLaunches(window);
        Application.Run(window);
    }

    static bool SendToRunning(LaunchRequest launch)
    {
        try
        {
            AllowSetForegroundWindow(-1);   // ASFW_ANY: the running window may take the focus this launch was given
            using var pipe = new NamedPipeClientStream(".", InstanceName, PipeDirection.Out);
            pipe.Connect(3000);
            using var writer = new StreamWriter(pipe);
            writer.WriteLine(JsonConvert.SerializeObject(launch ?? new LaunchRequest()));
            return true;
        }
        catch (Exception e) when (e is TimeoutException || e is IOException) { return false; }
    }

    static void ListenForLaunches(MainWindow window)
    {
        var thread = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(InstanceName, PipeDirection.In, 1);
                    pipe.WaitForConnection();
                    using var reader = new StreamReader(pipe);
                    var request = JsonConvert.DeserializeObject<LaunchRequest>(reader.ReadLine() ?? "null");
                    if (window.IsHandleCreated) window.BeginInvoke(() => window.ApplyLaunch(request));
                }
                catch (Exception e) when (e is IOException || e is JsonException) { }
            }
        }) { IsBackground = true, Name = "launch requests" };
        thread.Start();
    }
}
