using CouchKeys.Core;

namespace CouchKeys.Tests;

internal sealed class FakePads : IPadFactory
{
    public List<FakePad> All { get; } = [];
    public Exception? Failure { get; set; }

    public IVirtualPad Connect()
    {
        if (Failure is not null) throw Failure;
        var pad = new FakePad();
        All.Add(pad);
        return pad;
    }
}

internal sealed class FakePad : IVirtualPad
{
    public PadState State { get; private set; }
    public bool Unplugged { get; private set; }
    public void Submit(PadState state) => State = state;
    public void Dispose() => Unplugged = true;
}

internal sealed class FakeStore : IProfileStore
{
    public SavedData Data { get; private set; } = SavedData.New;
    public SavedData Load() => Data;
    public void Save(SavedData data) => Data = data;
}
