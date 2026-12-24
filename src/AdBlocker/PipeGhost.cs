using AdBlocker.Core;

namespace AdBlocker;

/// <summary>The ghost as seen from the card: every wish goes to the part in the background.</summary>
public sealed class PipeGhost(string pipe) : IGhost
{
    private static readonly State Nobody = new(false, 0, [], [], new long[7]);
    private State _state = Nobody;

    /// <summary>False if the background part does not answer.</summary>
    public bool Reachable { get; private set; }
    public bool On => _state.On;
    public long EatenToday => _state.EatenToday;
    public IReadOnlyList<long> Week => _state.Week is { Length: 7 } week ? week : Nobody.Week;
    /// <summary>The large window shows all names, the card only a few.</summary>
    public bool WantsAll { get; set; }
    public IReadOnlyList<Eaten> Recent => _state.Recent;
    public IReadOnlyList<Choice> Choices => _state.Choices;

    public bool AdultBlocked => _state.Adult;
    public void BlockAdult(bool on) => Send(new(on ? "adult-on" : "adult-off"));
    public void Turn(bool on) => Send(new(on ? "on" : "off"));
    public void Allow(string name) => Send(new("allow", name));
    public void Block(string name) => Send(new("block", name));
    public void Undo(string name) => Send(new("undo", name));

    /// <summary>Asks how things are. True if something is different from before.</summary>
    public async Task<bool> Look()
    {
        var old = (Reachable, _state);
        Take(await Pipe.Ask(new(WantsAll ? "all" : "look"), pipe));
        return old.Reachable != Reachable || old._state.On != _state.On || old._state.Adult != _state.Adult || old._state.EatenToday != _state.EatenToday
            || !old._state.Recent.SequenceEqual(_state.Recent) || !old._state.Choices.SequenceEqual(_state.Choices);
    }

    private void Send(Request request) => Take(Task.Run(() => Pipe.Ask(request, pipe)).GetAwaiter().GetResult());

    private void Take(State? state)
    {
        Reachable = state is not null;
        _state = state ?? Nobody;
    }
}
