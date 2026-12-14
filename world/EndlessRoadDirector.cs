using Godot;

/// <summary>
/// Owns the Endless Road's world pieces (streamer + score/rival systems).
/// Sits on the root so it survives TaxiMode resets.
/// </summary>
public partial class EndlessRoadDirector : Node
{
    public static EndlessRoadDirector Instance { get; private set; }

    private EndlessRoadStreamer _streamer;
    private EndlessRoadScoreSystem _score;
    private EndlessRoadRivalDirector _rivals;

    public static void EnsureInTree(Node owner)
    {
        if (Instance != null && GodotObject.IsInstanceValid(Instance)) return;
        var d = new EndlessRoadDirector { Name = "EndlessRoadDirector" };
        // Add to the scene root so it doesn't get swept on UI resets.
        Node root = owner.GetTree().CurrentScene ?? owner;
        root.AddChild(d);
    }

    public override void _Ready()
    {
        if (Instance != null && Instance != this) { QueueFree(); return; }
        Instance = this;
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public void Activate(Kart kart, int seed)
    {
        var mode = EndlessRoadMode.Instance;
        mode.StartRun(kart, seed);
        if (_streamer == null || !IsInstanceValid(_streamer))
        {
            _streamer = new EndlessRoadStreamer();
            AddChild(_streamer);
        }
        if (_score == null || !IsInstanceValid(_score))
        {
            _score = new EndlessRoadScoreSystem();
            AddChild(_score);
        }
        if (_rivals == null || !IsInstanceValid(_rivals))
        {
            _rivals = new EndlessRoadRivalDirector();
            AddChild(_rivals);
        }
        _score.BindKart(kart);
        _rivals.BindKart(kart);
        _rivals.Clear();
        _streamer.Settings = mode.Settings;
        _streamer.Initialize(seed);
        // Reclaim temporary scene wrappers during the countdown, never while driving.
        System.GC.Collect(System.GC.MaxGeneration, System.GCCollectionMode.Optimized,
            blocking: false, compacting: false);
    }

    public void Deactivate()
    {
        _rivals?.Clear();
        _score?.QueueFree(); _score = null;
        _rivals?.QueueFree(); _rivals = null;
        _streamer?.Clear(); _streamer?.QueueFree(); _streamer = null;
        EndlessRoadMode.Instance?.ResetRun();
    }
}
