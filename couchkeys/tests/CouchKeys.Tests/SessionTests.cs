using CouchKeys.App.Windows;
using CouchKeys.Core;

namespace CouchKeys.Tests;

public sealed class SessionTests
{
    private static readonly InputDevice Red = new("red", "Red"), Blue = new("blue", "Blue"), Mouse = new("mouse", "Mouse");
    private readonly FakePads _pads = new();
    private readonly FakeStore _store = new();
    private readonly Session _session;

    public SessionTests() => _session = new Session(_pads, _store);

    private void Down(InputDevice k, int key, bool mayJoin = true) => _session.Key(k, key, true, mayJoin);
    private void Up(InputDevice k, int key) => _session.Key(k, key, false, true);

    private void Join(params InputDevice[] keyboards)
    {
        foreach (var k in keyboards) { Down(k, Keys.Space); Up(k, Keys.Space); }
    }

    [Fact]
    public void Each_keyboard_drives_only_its_own_pad()
    {
        Join(Red, Blue);
        Down(Red, Keys.W);
        Down(Blue, Keys.K);
        Assert.Equal(1f, _pads.All[0].State.LeftY);
        Assert.False(_pads.All[0].State.Has(PadControl.A));
        Assert.Equal(0f, _pads.All[1].State.LeftY);
        Assert.True(_pads.All[1].State.Has(PadControl.A));
        Up(Red, Keys.W);
        Assert.Equal(default, _pads.All[0].State);
    }

    [Fact]
    public void The_joining_key_is_not_sent_to_the_game()
    {
        Down(Red, Keys.Space);
        Assert.Equal(default, _pads.All.Single().State);
    }

    [Fact]
    public void Typing_while_the_app_is_in_the_background_does_not_join()
    {
        Down(Red, Keys.A, mayJoin: false);
        Assert.Empty(_pads.All);
    }

    [Fact]
    public void A_fifth_keyboard_is_ignored_until_a_slot_opens()
    {
        for (var i = 0; i < 5; i++) Join(new InputDevice($"k{i}", ""));
        Assert.Equal(4, _pads.All.Count);
        _session.Remove(2);
        Assert.True(_pads.All[1].Unplugged);
        Join(Red);
        Assert.Equal("red", _session.Players[1]!.Keyboard.Id);
    }

    [Fact]
    public void A_sleeping_keyboard_releases_its_keys_but_keeps_its_pad()
    {
        Join(Red, Blue);
        Down(Red, Keys.D);
        _session.KeyboardLost("red");
        Assert.Equal(default, _pads.All[0].State);
        Assert.False(_pads.All[0].Unplugged);
        Assert.False(_session.Players[0]!.Connected);
        _session.KeyboardFound("red");
        Down(Red, Keys.D);
        Assert.Equal(1f, _pads.All[0].State.LeftX);
        Assert.Equal(2, _pads.All.Count);
    }

    [Fact]
    public void Newest_opposite_direction_wins_and_the_older_one_returns()
    {
        Join(Red);
        Down(Red, Keys.A);
        Down(Red, Keys.D);
        Assert.Equal(1f, _pads.All[0].State.LeftX);
        Up(Red, Keys.D);
        Assert.Equal(-1f, _pads.All[0].State.LeftX);
        Down(Red, Keys.W);
        Assert.InRange(_pads.All[0].State.LeftY, 0.70f, 0.71f);
    }

    [Fact]
    public void Releasing_one_of_two_keys_for_a_control_keeps_it_pressed()
    {
        Join(Red);
        Down(Red, Keys.K);
        Down(Red, Keys.Space);
        Up(Red, Keys.K);
        Assert.True(_pads.All[0].State.Has(PadControl.A));
    }

    [Fact]
    public void Rebinding_takes_the_key_only_from_that_players_keyboard_and_saves_it()
    {
        Join(Red, Blue);
        _session.Capture(1, PadControl.B);
        Down(Blue, Keys.Z);
        Assert.Equal(PadControl.B, _session.Players[0]!.Capturing);
        Down(Red, Keys.W);
        Up(Red, Keys.W);
        Assert.Null(_session.Players[0]!.Capturing);
        Assert.Equal(default, _pads.All[0].State);

        Down(Red, Keys.W);
        Assert.True(_pads.All[0].State.Has(PadControl.B));
        Assert.Equal(0f, _pads.All[0].State.LeftY);
        Assert.Equal([Keys.W], _store.Saved["red"].Layout.KeysFor(PadControl.B));
        Assert.DoesNotContain("blue", _store.Saved.Keys);
    }

    [Fact]
    public void Pausing_releases_everything_and_ignores_keys()
    {
        Join(Red);
        Down(Red, Keys.W);
        _session.SetPaused(true);
        Assert.Equal(default, _pads.All[0].State);
        Down(Red, Keys.D);
        Assert.Equal(default, _pads.All[0].State);
        Assert.False(_session.Playing);
    }

    [Fact]
    public void A_driver_failure_is_reported_and_joining_works_afterwards()
    {
        _pads.Failure = new InvalidOperationException("no driver");
        Join(Red);
        Assert.Equal("no driver", _session.Error);
        Assert.Null(_session.Players[0]);
        _pads.Failure = null;
        Join(Red);
        Assert.Null(_session.Error);
        Assert.NotNull(_session.Players[0]);
    }

    private void GiveMouse(int player)
    {
        _session.MouseButton(Mouse, Keys.MouseLeft, true);
        _session.AddClickedMouse(player);
        _session.MouseButton(Mouse, Keys.MouseLeft, false);
    }

    private PadState MoveFor(int milliseconds, int dx, int dy, int pad)
    {
        for (var t = 0; t < milliseconds; t += 8) { _session.MouseMove(Mouse, dx, dy); _session.Tick(0.008); }
        return _pads.All[pad].State;
    }

    [Fact]
    public void A_mouse_aims_only_for_the_player_who_added_it()
    {
        Join(Red, Blue);
        Assert.Equal(default, MoveFor(100, 5, 0, 1));
        GiveMouse(2);
        Assert.Equal(default, _pads.All[1].State); // the click that added it is not a shot

        var state = MoveFor(200, 5, -5, 1);
        Assert.InRange(state.RightX, 0.3f, 1f);
        Assert.Equal(state.RightX, state.RightY, 3); // mouse up is stick up
        Assert.Equal(default, _pads.All[0].State);
        _session.MouseButton(Mouse, Keys.MouseLeft, true);
        Assert.True(_pads.All[1].State.Has(PadControl.RT));
        _session.MouseButton(Mouse, Keys.MouseLeft, false);
        Assert.Equal(default, MoveFor(400, 0, 0, 1)); // centres when the mouse stops
    }

    [Fact]
    public void Mouse_tilt_grows_with_speed_clears_the_game_deadzone_and_stays_in_the_circle()
    {
        Join(Red);
        GiveMouse(1);
        var slow = MoveFor(200, 1, 0, 0).RightX;
        var fast = MoveFor(200, 6, 0, 0).RightX;
        Assert.InRange(slow, 0.25f, 0.45f);
        Assert.True(fast > slow + 0.2f);
        var flick = MoveFor(200, 500, 500, 0);
        Assert.Equal(1.0, Math.Sqrt(flick.RightX * flick.RightX + flick.RightY * flick.RightY), 3);
    }

    [Fact]
    public void A_mouse_moves_between_players_is_remembered_and_stops_when_paused_or_unplugged()
    {
        Join(Red, Blue);
        GiveMouse(1);
        MoveFor(100, 9, 0, 0);
        _session.MouseLost("mouse");
        Assert.Equal(default, _pads.All[0].State);
        MoveFor(100, 9, 0, 0);
        _session.SetPaused(true);
        Assert.Equal(default, MoveFor(100, 9, 0, 0));
        _session.SetPaused(false);

        GiveMouse(2);
        Assert.Null(_session.Players[0]!.Mouse);
        _session.Remove(2);
        Join(Blue);
        Assert.Equal(Mouse, _session.Players[1]!.Mouse);
    }

    [Fact]
    public void Rebinding_a_key_keeps_the_mouse_button_and_the_reverse()
    {
        Join(Red);
        GiveMouse(1);
        _session.Capture(1, PadControl.RT);
        Down(Red, Keys.Z);
        Assert.Equal([Keys.Z, Keys.MouseLeft], _session.Players[0]!.Layout.KeysFor(PadControl.RT).Order());
        _session.Capture(1, PadControl.RT);
        _session.MouseButton(Mouse, Keys.MouseLeft, true); // may be a click on Cancel or Done
        Assert.Equal(PadControl.RT, _session.Players[0]!.Capturing);
        _session.MouseButton(Mouse, Keys.MouseBack, true);
        Assert.Equal([Keys.Z, Keys.MouseBack], _session.Players[0]!.Layout.KeysFor(PadControl.RT).Order());
    }

    [Fact]
    public void The_second_player_layout_avoids_the_usual_keyboard_player_keys()
    {
        int[] usual = [Keys.W, Keys.A, Keys.S, Keys.D, Keys.Q, Keys.E, Keys.Up, Keys.Down, Keys.Left, Keys.Right,
            Keys.Space, Keys.Enter, Keys.Esc, Keys.Backspace, Keys.Tab, Keys.LeftShift];
        Assert.Empty(Layout.SecondPlayer.Bindings.Keys.Intersect(usual));
        Assert.Equal("ITF", string.Concat(new[] { PadControl.LeftUp, PadControl.RT, PadControl.A }
            .Select(c => Keys.Name(Layout.SecondPlayer.KeysFor(c).First(k => !Keys.IsMouse(k))))));
    }

    [Fact]
    public void Usb_reports_become_the_same_keys_as_windows_gives()
    {
        var usb = new BootKeyboard();
        Assert.Equal([(Keys.W, true)], usb.Read([0, 0, 0x1A, 0, 0, 0, 0, 0]));
        Assert.Equal([(Keys.LeftShift, true), (Keys.Up, true)], usb.Read([2, 0, 0x1A, 0x52, 0, 0, 0, 0]));
        Assert.Empty(usb.Read([2, 0, 1, 1, 1, 1, 1, 1])); // too many keys: keep what is held
        Assert.Empty(usb.Read([2, 0, 0x52, 0x1A, 0, 0, 0, 0])); // order means nothing
        Assert.Equal([(Keys.W, false)], usb.Read([2, 0, 0x52, 0, 0, 0, 0, 0]));
        Assert.Equal(2, usb.Read(new byte[8]).Count);
        Assert.Empty(usb.Read([0, 0, 0xFF, 0, 0, 0, 0, 0]));
        Assert.Empty(usb.Read([1]));
    }

    [Fact]
    public void Every_named_key_exists_on_usb_keyboards()
    {
        var sent = Enumerable.Range(4, 0x62).SelectMany(u => new BootKeyboard().Read([0, 0, (byte)u, 0, 0, 0, 0, 0]))
            .Concat(new BootKeyboard().Read([0xFF, 0, 0, 0, 0, 0, 0, 0])).Select(k => k.Key).ToHashSet();
        var named = Enumerable.Range(1, 0x1FF).Where(k => !Keys.Name(k).StartsWith("Key "));
        Assert.Empty(named.Except(sent));
        // Letters and digits, checked by name against the USB standard's order.
        string Of(int first, int count) => string.Concat(Enumerable.Range(first, count)
            .Select(u => Keys.Name(new BootKeyboard().Read([0, 0, (byte)u, 0, 0, 0, 0, 0])[0].Key)));
        Assert.Equal("ABCDEFGHIJKLMNOPQRSTUVWXYZ1234567890", Of(4, 36));
        Assert.Equal("F1F2F3F4F5F6F7F8F9F10F11F12", Of(0x3A, 12));
        Assert.Equal("→←↓↑", Of(0x4F, 4));
        Assert.Equal("Num 1Num 2Num 3Num 4Num 5Num 6Num 7Num 8Num 9Num 0Num .", Of(0x59, 11));
    }

    [Fact]
    public void Presets_cover_every_control()
    {
        // Racing gives its triggers to W and S, so it is included here too.
        foreach (var preset in Layout.Presets)
            Assert.Empty(Enum.GetValues<PadControl>().Except(preset.Bindings.Values));
    }

    [Fact]
    public void Layouts_survive_a_restart_and_a_damaged_file_does_not_crash()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "new", "keyboards.json");
            var store = new ProfileStore(path);
            store.Save("red", new Profile(Layout.Standard.Rebind(PadControl.Y, Keys.Z), Mouse, 8));
            store.Save("blue", new Profile(Layout.Racing));

            var reopened = new ProfileStore(path);
            Assert.Equal([Keys.Z], reopened.Load("red")!.Layout.KeysFor(PadControl.Y));
            Assert.Equal(Mouse, reopened.Load("red")!.Mouse);
            Assert.Equal(8, reopened.Load("red")!.MouseSpeed);
            Assert.Equal("Racing", reopened.Load("blue")!.Layout.Name);
            Assert.Null(reopened.Load("green"));

            File.WriteAllText(path, "{ nope");
            Assert.Null(new ProfileStore(path).Load("red"));
            Assert.True(File.Exists(path + ".broken"));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(0x11, 0, 'W', Keys.W)]
    [InlineData(0x11, 1, 'W', Keys.W)]
    [InlineData(0x48, 2, 0x26, Keys.Up)]
    [InlineData(0x2A, 0, 0x10, Keys.LeftShift)]
    [InlineData(0x36, 0, 0x10, 0x36)]
    [InlineData(0x2A, 2, 0x10, null)] // fake shift around arrow keys
    [InlineData(0x1D, 4, 0x13, null)] // Pause prefix
    [InlineData(0xFF, 0, 0xFF, null)] // too many keys held
    public void Scan_codes_decode(int make, int flags, int vk, int? expected) =>
        Assert.Equal(expected, ScanCodes.Decode((ushort)make, (ushort)flags, (ushort)vk));
}
