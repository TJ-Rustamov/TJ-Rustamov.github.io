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

    private Layout LayoutOf(string profile) => _session.Profiles.Single(p => p.Name == profile).Layout;

    [Fact]
    public void Changing_a_key_changes_the_profile_for_everyone_using_it_and_saves_it()
    {
        Join(Red, Blue);
        _session.Capture("Standard", PadControl.B);
        Down(Blue, Keys.W); // any keyboard may choose
        Up(Blue, Keys.W);
        Assert.Null(_session.Capturing);
        Assert.Equal(default, _pads.All[1].State);

        Down(Red, Keys.W);
        Assert.True(_pads.All[0].State.Has(PadControl.B));
        Assert.Equal(0f, _pads.All[0].State.LeftY);
        Assert.Equal([Keys.W], _store.Data.Profiles[0].Layout.KeysFor(PadControl.B));
        Assert.True(LayoutOf("WRC").SameAs(LayoutOf("F1"))); // others are untouched
        Assert.DoesNotContain(Keys.W, LayoutOf("WRC").KeysFor(PadControl.B));
    }

    [Fact]
    public void Choosing_a_key_never_adds_a_player_and_ignores_typing_elsewhere()
    {
        _session.Capture("Blur", PadControl.Y);
        Down(Red, Keys.Z, mayJoin: false);
        Assert.NotNull(_session.Capturing);
        Down(Red, Keys.Z);
        Assert.Equal([Keys.Z], LayoutOf("Blur").KeysFor(PadControl.Y));
        Assert.Empty(_pads.All);
    }

    [Fact]
    public void One_choice_switches_everyone_and_whoever_joins_later()
    {
        Join(Red);
        _session.UseForEveryone("Blur");
        Join(Blue);
        Down(Red, Keys.Up);
        Down(Blue, Keys.Up);
        Assert.All(_pads.All, p => Assert.True(p.State.Has(PadControl.RT)));
        _session.UseForEveryone("Standard"); // while keys are held
        Assert.All(_pads.All, p => Assert.Equal(default, p.State));
        Assert.Equal("Standard", new Session(_pads, _store).CurrentProfile);
    }

    [Fact]
    public void A_player_can_differ_until_everyone_is_switched()
    {
        Join(Red, Blue);
        _session.UseFor(2, "F1");
        Assert.Equal(["Standard", "F1"], _session.Players.Take(2).Select(p => p!.Profile));
        _session.Remove(2);
        Join(Blue);
        Assert.Equal("F1", _session.Players[1]!.Profile); // remembered
        _session.UseForEveryone("WRC");
        _session.Remove(2);
        Join(Blue);
        Assert.Equal("WRC", _session.Players[1]!.Profile);
    }

    [Fact]
    public void Profiles_can_be_added_renamed_and_deleted()
    {
        Join(Red, Blue);
        var added = _session.AddProfile("Blur");
        Assert.Equal("New profile 2", _session.AddProfile("Blur"));
        _session.UseFor(2, added);
        Assert.Null(_session.RenameProfile(added, "  Dirt Rally "));
        Assert.Equal("Dirt Rally", _session.Players[1]!.Profile);
        Assert.Equal("Dirt Rally", _store.Data.Keyboards["blue"].Profile);
        Assert.True(LayoutOf("Dirt Rally").SameAs(Layout.Driving));

        Assert.NotNull(_session.RenameProfile("Dirt Rally", "blur"));
        Assert.NotNull(_session.RenameProfile("Dirt Rally", " "));
        Assert.NotNull(_session.RenameProfile("Dirt Rally", new string('x', 31)));
        Assert.Null(_session.RenameProfile("Blur", "BLUR")); // only the capitals change

        _session.DeleteProfile("Dirt Rally");
        Assert.Equal("Standard", _session.Players[1]!.Profile);
        foreach (var profile in _session.Profiles) _session.DeleteProfile(profile.Name);
        var last = Assert.Single(_session.Profiles).Name;
        Assert.Equal(last, _session.CurrentProfile);
        Assert.All(_session.Players.Take(2), p => Assert.Equal(last, p!.Profile));
    }

    [Fact]
    public void Typing_a_name_neither_moves_nor_adds_players()
    {
        Join(Red);
        Down(Red, Keys.W);
        _session.SetTyping(true);
        Assert.Equal(default, _pads.All[0].State);
        Down(Red, Keys.D);
        Join(Blue);
        Assert.Equal(default, _pads.All.Single().State);
        _session.SetTyping(false);
        Up(Red, Keys.D);
        Down(Red, Keys.D);
        Assert.Equal(1f, _pads.All[0].State.LeftX);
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

    [Fact]
    public void Arrow_keys_move_menus_only_from_keyboards_the_game_cannot_see()
    {
        Join(Red, Blue);
        _session.UseForEveryone("Blur");
        Down(Red, Keys.Left);
        _session.Key(Blue, Keys.Left, true, true, taken: true);
        Assert.False(_pads.All[0].State.Has(PadControl.DpadLeft)); // the game gets this arrow key itself
        Assert.True(_pads.All[1].State.Has(PadControl.DpadLeft));
        Assert.All(_pads.All, p => Assert.Equal(-1f, p.State.LeftX)); // and both still steer
        _session.Key(Blue, Keys.Left, false, true, taken: true);
        Assert.Equal(default, _pads.All[1].State);

        _session.SetKeysHidden(true);
        Down(Red, Keys.Up);
        Assert.True(_pads.All[0].State.Has(PadControl.DpadUp) && _pads.All[0].State.Has(PadControl.RT));
        _session.SetKeysHidden(false);

        _session.SetMenuKeys("Blur", false);
        _session.Key(Blue, Keys.Up, true, true, taken: true);
        Assert.False(_pads.All[1].State.Has(PadControl.DpadUp));
        Assert.True(_pads.All[1].State.Has(PadControl.RT));
    }

    [Fact]
    public void Menu_arrows_are_saved_and_added_to_profiles_from_version_5() => InFolder(folder =>
    {
        var path = Path.Combine(folder, "profiles.json");
        var store = new ProfileStore(path);
        store.Save(SavedData.New);
        var text = File.ReadAllText(path);
        Assert.Equal([false, true, true, false], store.Load().Profiles.Select(p => p.MenuKeys));
        File.WriteAllText(path, System.Text.RegularExpressions.Regex.Replace(text, @",\s*""MenuArrows"": \w+", "").Replace("WRC", "Dirt"));
        Assert.DoesNotContain("MenuArrows", File.ReadAllText(path));
        Assert.Equal([false, true, true, false], store.Load().Profiles.Select(p => p.MenuKeys));
        store.Save(store.Load() with { Profiles = [GameProfile.Starters[1] with { MenuKeys = false }] });
        Assert.False(store.Load().Profiles[0].MenuKeys);
    });

    [Fact]
    public void A_custom_driving_profile_from_version_5_gets_arrow_keys_in_menus() => InFolder(folder =>
    {
        // A real player's keys: the arrows drive, and the D-pad is on T S F H.
        var path = Path.Combine(folder, "profiles.json");
        var keys = new Dictionary<int, string>
        {
            [Keys.Left] = "LeftLeft", [Keys.Right] = "LeftRight", [Keys.Up] = "RT", [Keys.Down] = "LT",
            [Keys.T] = "DpadUp", [Keys.S] = "DpadDown", [Keys.F] = "DpadLeft", [Keys.H] = "DpadRight",
            [Keys.W] = "A", [Keys.D] = "B", [Keys.A] = "X", [Keys.Space] = "Y",
        };
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new
        {
            Current = "My keys 2",
            Profiles = new[] { new { Name = "My keys 2", Keys = keys, MouseSpeed = 5 } },
            Keyboards = new { },
        }));
        var session = new Session(_pads, new ProfileStore(path));
        session.Key(Red, Keys.W, true, true);
        session.Key(Red, Keys.W, false, true);
        foreach (var keyboard in new[] { Blue, new InputDevice("green", "Third") })
        {
            session.Key(keyboard, Keys.W, true, true, taken: true);
            session.Key(keyboard, Keys.W, false, true, taken: true);
            var pad = _pads.All[^1];
            foreach (var (key, dpad) in new[] { (Keys.Up, PadControl.DpadUp), (Keys.Down, PadControl.DpadDown),
                                                (Keys.Left, PadControl.DpadLeft), (Keys.Right, PadControl.DpadRight) })
            {
                session.Key(keyboard, key, true, true, taken: true);
                Assert.True(pad.State.Has(dpad));
                session.Key(keyboard, key, false, true, taken: true);
                Assert.Equal(default, pad.State);
            }
            Assert.Equal(default, _pads.All[0].State); // player 1 never moves
        }
    });

    [Fact]
    public void Enter_selects_and_esc_goes_back_only_from_keyboards_the_game_cannot_see()
    {
        Join(Red);
        _session.Key(Blue, Keys.Space, true, true, taken: true);
        _session.Key(Blue, Keys.Space, false, true, taken: true);
        _session.UseForEveryone("Blur");
        void Taken(int key, bool down) => _session.Key(Blue, key, down, true, taken: true);
        PadControl[] Pressed(int pad) => [.. Enum.GetValues<PadControl>().Where(c => _pads.All[pad].State.Has(c))];

        Down(Red, Keys.Enter);
        Assert.Equal([PadControl.Start], Pressed(0)); // unchanged

        Taken(Keys.Enter, true);
        Assert.Equal([PadControl.A], Pressed(1));
        _session.Tick(0.3);
        Assert.Equal([PadControl.A], Pressed(1));
        _session.Tick(0.4); // held
        Assert.Equal([PadControl.Start], Pressed(1));
        Taken(Keys.Enter, false);
        Assert.Empty(Pressed(1));
        Taken(Keys.Enter, true); // the next tap starts again
        Assert.Equal([PadControl.A], Pressed(1));
        Taken(Keys.Enter, false);

        foreach (var key in new[] { Keys.Esc, Keys.Backspace })
        {
            Taken(key, true);
            _session.Tick(1);
            Assert.Equal([PadControl.B], Pressed(1));
            Taken(key, false);
        }

        // A key given to something else keeps doing that, and nothing more.
        _session.Capture("Blur", PadControl.RB);
        Taken(Keys.Enter, true);
        Taken(Keys.Enter, false);
        Taken(Keys.Enter, true);
        Assert.Equal([PadControl.RB], Pressed(1));
        Taken(Keys.Enter, false);

        _session.SetMenuKeys("Blur", false);
        Taken(Keys.Esc, true);
        Assert.Empty(Pressed(1));
    }

    [Fact]
    public void Arrow_keys_that_drive_leave_the_dpad_to_other_keys()
    {
        _session.Capture("Blur", PadControl.DpadDown);
        _session.Key(Blue, Keys.S, true, true, taken: true);
        _session.Key(Blue, Keys.S, false, true, taken: true);
        _session.Key(Blue, Keys.S, true, true, taken: true); // joins
        _session.Key(Blue, Keys.S, false, true, taken: true);
        _session.UseForEveryone("Blur");
        void Taken(int key, bool down) => _session.Key(Blue, key, down, true, taken: true);
        PadControl[] Pressed() => [.. Enum.GetValues<PadControl>().Where(c => _pads.All[0].State.Has(c)).Order()];
        PadControl[] Set(params PadControl[] controls) => [.. controls.Order()];

        Taken(Keys.Up, true);
        Assert.Equal(Set(PadControl.RT, PadControl.DpadUp), Pressed());
        Taken(Keys.Left, true);
        Taken(Keys.S, true); // shoot backwards while accelerating and steering
        Taken(Keys.Space, true);
        Assert.Equal(Set(PadControl.RT, PadControl.LeftLeft, PadControl.DpadDown, PadControl.A), Pressed());
        Taken(Keys.S, false);
        Taken(Keys.Space, false);
        Assert.Equal(Set(PadControl.RT, PadControl.LeftLeft), Pressed()); // no new D-pad press in the middle of a race
        Taken(Keys.Up, false);
        Taken(Keys.Left, false);

        Taken(Keys.Space, true);
        Taken(Keys.Down, true); // the other way round: shooting, then braking
        Assert.Equal(Set(PadControl.A, PadControl.LT), Pressed());
        Taken(Keys.Space, false);
        Taken(Keys.Down, false);
        Taken(Keys.Down, true); // menus work again
        Assert.Contains(PadControl.DpadDown, Pressed());
    }

    [Fact]
    public void A_players_own_copy_is_remembered_and_its_name_fits()
    {
        Join(Red, Blue);
        _session.RenameProfile("Standard", new string('n', GameProfile.MaxNameLength));
        var name = _session.SplitProfile(2);
        Assert.True(name.Length <= GameProfile.MaxNameLength);
        Assert.NotEqual(name, _session.SplitProfile(2));
        _session.UseFor(2, name);
        _session.Remove(2);
        Join(Blue);
        Assert.Equal(name, _session.Players[1]!.Profile);
    }

    [Fact]
    public void Four_keyboards_play_at_once_without_touching_each_other()
    {
        InputDevice[] others = [Blue, new("green", "Third"), new("yellow", "Fourth")];
        Join(Red);
        _session.UseForEveryone("Blur");
        void All(int key, bool down)
        {
            foreach (var other in others.Prepend(Red)) _session.Key(other, key, down, true, taken: true);
        }
        All(Keys.Space, true);
        All(Keys.Space, false);
        Assert.Equal(4, _pads.All.Count);

        // Everyone accelerates; each then does something different.
        All(Keys.Up, true);
        int[] keys = [Keys.Left, Keys.Right, Keys.Space];
        PadControl[] expected = [PadControl.LeftLeft, PadControl.LeftRight, PadControl.A];
        for (var i = 0; i < 3; i++) _session.Key(others[i], keys[i], true, true, taken: true);
        for (var i = 0; i < 3; i++)
            for (var c = 0; c < 3; c++)
                Assert.Equal(i == c, _pads.All[i + 1].State.Has(expected[c]));
        Assert.All(_pads.All, p => Assert.True(p.State.Has(PadControl.RT)));
        Assert.True(_pads.All[0].State.Has(PadControl.DpadUp)); // player 1 is no different from the rest

        _session.KeyboardLost("green"); // one receiver drops out: only that player lets go, and comes back in place
        Assert.Equal(default, _pads.All[2].State);
        Assert.True(_pads.All[1].State.Has(PadControl.RT) && _pads.All[3].State.Has(PadControl.RT));
        _session.KeyboardFound("green");
        _session.Key(others[1], Keys.Up, true, true, taken: true);
        Assert.True(_pads.All[2].State.Has(PadControl.RT));
        Assert.Equal(4, _pads.All.Count);
    }

    [Fact]
    public void Everyone_but_the_first_to_join_becomes_a_controller()
    {
        InputDevice green = new("green", "Third");
        HashSet<string> taken = [], bluetooth = [];
        string? Next() => Roles.NextToTake(_session.Players, taken.Contains, id => !bluetooth.Contains(id));
        InputDevice? Typist() => Roles.Typist(_session.Players, taken.Contains);
        Join(Blue);
        Assert.Null(Next());
        Assert.Equal(Blue, Typist());
        Join(Red, green);
        Assert.Null(Typist());
        Assert.Equal("red", Next());
        taken.Add("red");
        Assert.Equal("green", Next());
        taken.Add("green");
        Assert.Null(Next());
        Assert.Equal(Blue, Typist());
        _session.KeyboardLost("blue"); // asleep: never take the last one, and there is nobody to catch keys for
        Assert.Null(Next());
        Assert.Null(Typist());
        _session.KeyboardFound("blue");

        taken.Clear();
        bluetooth.Add("green"); // can't be taken, so the others are
        Assert.Equal("blue", Next());
        taken.UnionWith(["blue", "red"]);
        Assert.Equal(green, Typist());
        Assert.Null(Next());
    }

    [Fact]
    public void In_a_new_game_the_others_wait_until_the_leader_is_in_the_menu()
    {
        Join(Red, Blue);
        bool BlueWorks()
        {
            Down(Blue, Keys.K);
            var works = _pads.All[1].State.Has(PadControl.A);
            Up(Blue, Keys.K);
            return works;
        }
        Assert.True(BlueWorks());
        Down(Blue, Keys.K);
        _session.LetLeaderInFirst("red", 7);
        Assert.Equal(default, _pads.All[1].State); // let go, not stuck
        Up(Blue, Keys.K);
        Assert.False(BlueWorks());
        Down(Red, Keys.W); // moving before the game has started means nothing
        Up(Red, Keys.W);
        Down(Red, Keys.Enter);
        Up(Red, Keys.Enter);
        Assert.False(BlueWorks());
        Down(Red, Keys.W);
        Up(Red, Keys.W);
        Assert.True(BlueWorks());
        _session.LetLeaderInFirst(null, 0);
        _session.LetLeaderInFirst("red", 7); // back from Alt+Tab
        Assert.True(BlueWorks());
        _session.LetLeaderInFirst("red", 8); // another game
        Assert.False(BlueWorks());
        _session.LetLeaderInFirst(null, 0); // left it, or the leader's keyboard is gone
        Assert.True(BlueWorks());
    }

    [Fact]
    public void The_leader_gets_in_with_normal_menu_keys_too()
    {
        _session.UseForEveryone("Blur");
        Join(Red, Blue);
        _session.LetLeaderInFirst("red", 7);
        foreach (var key in new[] { Keys.Enter, Keys.Down })
        {
            _session.Key(Red, key, true, false, taken: true);
            _session.Key(Red, key, false, false, taken: true);
            for (var i = 0; i < 40; i++) _session.Tick(0.01);
        }
        _session.Key(Blue, Keys.Up, true, false, taken: true);
        Assert.True(_pads.All[1].State.Has(PadControl.RT));
    }

    [Fact]
    public void Esc_stays_a_normal_key_unless_the_profile_uses_it()
    {
        Join(Red);
        Assert.True(_session.StaysNormal("red", Keys.Esc));
        Assert.True(_session.StaysNormal("red", Keys.F11));
        Assert.False(_session.StaysNormal("red", Keys.A));
        Assert.False(_session.StaysNormal("red", Keys.Enter));
        _session.Capture("Standard", PadControl.Back);
        _session.AssignCaptured(Keys.Esc);
        Assert.False(_session.StaysNormal("red", Keys.Esc));
    }

    [Fact]
    public void A_caught_key_ends_the_way_it_began_and_alt_always_works()
    {
        var keys = new KeyCatcher();
        Assert.False(keys.Catch(Keys.Up, true, catching: false, alt: false)); // pressed before the game came up
        Assert.False(keys.Catch(Keys.Up, true, catching: true, alt: false)); // still held
        Assert.False(keys.Catch(Keys.Up, false, catching: true, alt: false));
        Assert.True(keys.Catch(Keys.Up, true, catching: true, alt: false));
        Assert.False(keys.Catch(Keys.LeftAlt, true, catching: true, alt: true));
        Assert.False(keys.Catch(Keys.Tab, true, catching: true, alt: true));
        Assert.True(keys.Catch(Keys.Up, true, catching: false, alt: false)); // held while leaving the game
        Assert.True(keys.Catch(Keys.Up, false, catching: false, alt: false));
        Assert.False(keys.Catch(Keys.Tab, false, catching: false, alt: true));
        Assert.False(keys.Catch(Keys.Up, true, catching: false, alt: false));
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
        _session.Capture("Standard", PadControl.RT);
        Down(Red, Keys.Z);
        Assert.Equal([Keys.Z, Keys.MouseLeft], LayoutOf("Standard").KeysFor(PadControl.RT).Order());
        _session.Capture("Standard", PadControl.RT);
        _session.MouseButton(Mouse, Keys.MouseLeft, true); // may be a click on Cancel or Done
        Assert.Equal(PadControl.RT, _session.Capturing?.Control);
        _session.MouseButton(Mouse, Keys.MouseBack, true);
        Assert.Equal([Keys.Z, Keys.MouseBack], LayoutOf("Standard").KeysFor(PadControl.RT).Order());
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
    public void Starter_profiles_cover_every_control()
    {
        foreach (var profile in GameProfile.Starters)
            Assert.Empty(Enum.GetValues<PadControl>().Except(profile.Layout.Bindings.Values));
    }

    private static void InFolder(Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory();
        try { test(folder.FullName); }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Profiles_survive_a_restart_and_a_damaged_file_does_not_crash() => InFolder(folder =>
    {
        var path = Path.Combine(folder, "new", "profiles.json");
        var session = new Session(_pads, new ProfileStore(path));
        session.Key(Red, Keys.Space, true, true);
        session.MouseButton(Mouse, Keys.MouseLeft, true);
        session.AddClickedMouse(1);
        session.RenameProfile("F1", "Formula 1");
        session.UseForEveryone("WRC");
        session.UseFor(1, "Formula 1");
        session.SetMouseSpeed("Formula 1", 8);
        session.Capture("Formula 1", PadControl.Y);
        session.Key(Red, Keys.P, true, true);

        var again = new ProfileStore(path).Load();
        Assert.Equal("WRC", again.Current);
        Assert.Equal(["Standard", "Blur", "WRC", "Formula 1"], again.Profiles.Select(p => p.Name));
        Assert.Equal([Keys.P], again.Profiles[3].Layout.KeysFor(PadControl.Y));
        Assert.Equal(8, again.Profiles[3].MouseSpeed);
        Assert.Equal(new KeyboardSettings("Formula 1", Mouse), again.Keyboards["red"]);

        File.WriteAllText(path, """{"Current":"gone","Profiles":[{"Name":"Only","Keys":{},"MouseSpeed":99}],"Keyboards":{"red":{"Profile":"gone"}}}""");
        var odd = new ProfileStore(path).Load();
        Assert.Equal("Only", odd.Current);
        Assert.Equal(MouseStick.DefaultSpeed, odd.Profiles[0].MouseSpeed);
        Assert.Null(odd.Keyboards["red"].Profile);

        File.WriteAllText(path, "{ nope");
        Assert.Equal(4, new ProfileStore(path).Load().Profiles.Count);
        Assert.True(File.Exists(path + ".broken"));
    });

    [Fact]
    public void Keys_from_before_profiles_are_carried_over() => InFolder(folder =>
    {
        // Exactly what version 4 wrote.
        var old = Path.Combine(folder, "keyboards.json");
        File.WriteAllText(old, """
            {
              "red": { "Layout": "Custom", "Bindings": { "17": "B", "512": "RT" },
                       "Mouse": { "Id": "mouse", "Name": "Mouse" }, "MouseSpeed": 7 },
              "blue": { "Layout": "Arrow keys", "Bindings": null, "Mouse": null, "MouseSpeed": 5 }
            }
            """);
        var data = new ProfileStore(Path.Combine(folder, "profiles.json"), old).Load();
        Assert.Equal(["Standard", "Blur", "WRC", "F1", "My keys", "Arrow keys"], data.Profiles.Select(p => p.Name));
        Assert.Equal([Keys.W], data.Profiles[4].Layout.KeysFor(PadControl.B));
        Assert.Equal(7, data.Profiles[4].MouseSpeed);
        Assert.Equal(new KeyboardSettings("My keys", Mouse), data.Keyboards["red"]);
        Assert.Contains(Keys.Up, data.Profiles[5].Layout.KeysFor(PadControl.LeftUp));

        // Both on the same layout: it simply becomes the current profile.
        File.WriteAllText(old, """{"red":{"Layout":"Racing","Bindings":null,"Mouse":null,"MouseSpeed":5},"blue":{"Layout":"Racing","Bindings":null,"Mouse":null,"MouseSpeed":5}}""");
        var shared = new ProfileStore(Path.Combine(folder, "profiles.json"), old).Load();
        Assert.Equal("Racing", shared.Current);
        Assert.All(shared.Keyboards.Values, k => Assert.Null(k.Profile));
    });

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
