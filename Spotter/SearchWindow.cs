using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using World = Lumina.Excel.Sheets.World;

namespace Spotter;

/// <summary>What the window needs from Spotter.</summary>
/// <param name="Refresh">Reads who is around again when it is time to.</param>
/// <param name="Here">Who of the names is around you right now.</param>
/// <param name="LastSeen">When and where one of the names was near you last, or null. With true in few words.</param>
/// <param name="Checks">Asks the game who is online.</param>
/// <param name="Changed">Called after a name was added, changed or removed.</param>
/// <param name="Closed">Called after the window was closed.</param>
public sealed record SearchWindowSource(SpotPointer Pointer, Action Refresh, Func<IReadOnlyDictionary<WatchedPlayer, SpotEntry>> Here,
    Func<WatchedPlayer, bool, string?> LastSeen, PlayerChecks Checks, Action Changed, Action Closed);

/// <summary>
/// The names you look for: Spotter plays a sound and colors their name when one of them comes near, and can ask the game
/// whether they are online on your world.
/// </summary>
public sealed class SearchWindow : Window
{
    private const string AnyWorld = "Any world";
    private const string BadName = "Type a first and a last name.\nEach has 2 to 15 letters.";
    private const string HowToChange = "\nRight-click for more, like its sound\nCtrl-click to select more than one\nDrag to move it, also into a folder";

    /// <summary>At the edge of the list, in lines per second.</summary>
    private const float ScrollSpeed = 8f;

    private static readonly Vector4 OnlineColor = new(0.5f, 0.92f, 0.55f, 1f);
    private static readonly string CheckIcon = FontAwesomeIcon.Search.ToIconString();
    private static readonly string CloseIcon = FontAwesomeIcon.Times.ToIconString();
    private static readonly string EyeIcon = FontAwesomeIcon.Eye.ToIconString();
    private static readonly string AddIcon = FontAwesomeIcon.Plus.ToIconString();
    private static readonly string TargetIcon = FontAwesomeIcon.Crosshairs.ToIconString();
    private static readonly string RemoveIcon = FontAwesomeIcon.TrashAlt.ToIconString();
    private static readonly string NewFolderIcon = FontAwesomeIcon.FolderPlus.ToIconString();
    private static readonly string OpenFolderIcon = FontAwesomeIcon.FolderOpen.ToIconString();
    private static readonly string ClosedFolderIcon = FontAwesomeIcon.Folder.ToIconString();
    private static readonly string SilentIcon = FontAwesomeIcon.VolumeMute.ToIconString();
    private static readonly string SoundIcon = FontAwesomeIcon.Music.ToIconString();

    private readonly SpotterHost _host;
    private readonly SearchWindowSource _source;
    private readonly SpotLook _look;
    private readonly SoundWindow _sounds;

    private string _name = string.Empty;
    private string _world = string.Empty;
    private string _worldSearch = string.Empty;
    private List<string>? _worlds;
    private string _edited = string.Empty;

    /// <summary>Who was looked up without being in the list, as long as their name is still in the field.</summary>
    private WatchedPlayer? _lookup;

    /// <summary>Where the lines are in this frame, for dragging a name over them.</summary>
    private readonly List<(SearchLine Line, float Top, float Bottom)> _places = [];
    private WatchedPlayer? _held;

    /// <summary>The names that were picked with Ctrl, for the menu of a right-click.</summary>
    private readonly HashSet<WatchedPlayer> _selected = [];

    /// <summary>Those that are to be removed once all lines are drawn.</summary>
    private readonly List<WatchedPlayer> _removed = [];

    /// <summary>The closed folder that takes the name that is held, once that is let go.</summary>
    private (WatchedPlayer Player, WatchedFolder Folder)? _dropIn;

    /// <summary>
    /// While a name is dragged: the order as it is shown, which is not the saved one while somebody is near, and the folder
    /// the name came from.
    /// </summary>
    private (WatchedPlayer Player, List<WatchedPlayer> Shown, int From)? _drag;

    private readonly NearFirst _near = new();

    /// <summary>Scrolling only goes by whole pixels, and at many frames per second it is less than one each.</summary>
    private float _scrollRest;

    /// <summary>The folder that was just made, until the menu for its name opens.</summary>
    private WatchedFolder? _newFolder;

    /// <summary>The name that is held was moved, so letting go of it is not a click.</summary>
    private bool _moved;

    /// <summary>The mouse was moved while it held a name, so it is more than a click.</summary>
    private bool _moving;

    public WindowFinder Finder { get; }

    public SearchWindow(SpotterHost host, SoundWindow sounds, SearchWindowSource source) : base("Player search###SpotterSearch")
    {
        _host = host;
        _look = new SpotLook(host.Settings);
        _source = source;
        _sounds = sounds;
        Finder = new WindowFinder(this, "Player search", host.Login, host.Log);
        Size = new Vector2(390, 300);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            // The line at the bottom needs that.
            MinimumSize = new Vector2(375, 200),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public override void PreOpenCheck() => Finder.Check();

    public override bool DrawConditions() => Finder.Shows;

    public override void PreDraw()
    {
        Finder.BeforeDraw();
        _source.Pointer.Frame(ImGui.GetFrameCount());
        var settings = _host.Settings;
        _look.Begin(this, settings.Background, settings.Opacity, false,
            fade: new SpotFading(settings.FadeOut, settings.FadedOpacity, SpotterSettingsUi.PreviewFade));
    }

    public override void PostDraw() => _look.End();

    public override void OnClose()
    {
        SpotterSettingsUi.SaveNow(_host.Save);
        _source.Checks.Stop();
        ForgetLookup();
        _held = null;
        _dropIn = null;
        _newFolder = null;
        _selected.Clear();
        EndDrag();
        _near.Forget();
        _source.Closed();
    }

    public override void Draw()
    {
        _look.MouseOver = SpotDraw.MouseOverWindow();
        _source.Refresh();
        SpotterSettingsUi.SaveWhenDone(_host.Save);
        DrawAdd();
        DrawLookup();

        var options = (ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y) * 2f;
        using (var pane = ImRaii.Child("names", new Vector2(0, Math.Max(1f, ImGui.GetContentRegionAvail().Y - options)), false))
        {
            if (pane)
                DrawNames();
        }

        DrawCheckAll();
        SpotterSettingsUi.DrawWatched(_host.Settings, _host.Save, ButtonSize.X + ImGui.GetStyle().ItemSpacing.X);
        DrawNewFolder();
    }

    /// <summary>It sends as many searches as there are names, so it takes Shift.</summary>
    private void DrawCheckAll()
    {
        var checks = _source.Checks;
        if (checks.GoingThroughAll)
        {
            if (ImGui.Button("Stop##checkAll"))
                checks.Stop();
            DrawMapsTick();
            return;
        }

        var possible = checks.Ready(Environment.TickCount64) && _host.Settings.Watched.Exists(PlayerChecks.Possible);
        const string label = "Check everyone";
        var at = ImGui.GetCursorScreenPos();
        var size = ImGui.CalcTextSize(label) + ImGui.GetStyle().FramePadding * 2f;
        // While you type, Shift is for a capital letter, unless the mouse is on the button.
        var shift = ImGui.GetIO().KeyShift && (ImGui.IsMouseHoveringRect(at, at + size) || !Typing.Now);
        using (ImRaii.Disabled(!possible || !shift))
        {
            // Whoever is near is online anyway.
            if (ImGui.Button($"{label}##checkAll"))
                checks.CheckAll(_host.Settings.Watched.Where(w => !_source.Here().ContainsKey(w)));
        }

        Tip("Hold Shift to press this.\nAsks the game about everyone in the list, once, one after the other.\nWhoever is near you is skipped: they are online for sure.");
        DrawMapsTick();
    }

    /// <summary>In the bottom right corner.</summary>
    private void DrawNewFolder()
    {
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0f, ImGui.GetContentRegionAvail().X - ButtonSize.X));
        if (IconButton("newFolder", NewFolderIcon))
        {
            _newFolder = SearchFolders.Add(_host.Settings.WatchedFolders);
            _host.Save();
        }

        Tip("New folder\nIt appears at the top of the list.\nDrag names onto it to put them together.");
    }

    private void DrawMapsTick()
    {
        ImGui.SameLine();
        var on = _host.Settings.WatchedMaps;
        if (ImGui.Checkbox("Show map", ref on))
        {
            _host.Settings.WatchedMaps = on;
            _host.Save();
        }

        Tip("Shows which map they are in, when the game finds them.\nA long name is cut off: mouse over the line to see all of it.");
    }

    /// <summary>All that is known, for the tooltip and for who was looked up.</summary>
    private string Told(CheckAnswer answer)
    {
        var where = answer.Where(_host.Settings.WatchedMaps);
        return $"Online{(where.Length > 0 ? $": {where}" : string.Empty)} ({answer.When:HH:mm})";
    }

    private static string NotFound(CheckAnswer answer) => $"Not found ({answer.When:HH:mm})";

    /// <summary>What is known about somebody, in the second line.</summary>
    private (string Text, Vector4 Color) State(WatchedPlayer watched, SpotEntry? person)
    {
        var grey = SpotDraw.StyleColor(ImGuiCol.TextDisabled);
        var checks = _source.Checks;
        if (checks.Asking(watched))
            return ("Searching...", grey);
        if (checks.Waiting(watched))
            return ("Waiting...", grey);
        if (person != null)
            return ($"Near you, {person.Distance:0} yalms away", OnlineColor);
        if (checks.Answer(watched) is not { } answer)
            return (_source.LastSeen(watched, true) ?? "Not near you", grey);

        return answer.State switch
        {
            // The map alone, since the color says already that they are online.
            CheckState.Found when _host.Settings.WatchedMaps && answer.Where(true) is { Length: > 0 } where => (where, OnlineColor),
            CheckState.Found => ($"Online ({answer.When:HH:mm})", OnlineColor),
            // That they are not online says less than where they were, but without it the search would seem to do nothing.
            CheckState.NotFound => (_source.LastSeen(watched, true) is { } last ? $"Not found. {last}" : NotFound(answer), grey),
            CheckState.TooMany => ("Too many results, check again", SpotDraw.Warning),
            _ => ("The game gave no answer", SpotDraw.Warning)
        };
    }

    /// <summary>Room for the name and what is known.</summary>
    private static float LineHeight => MathF.Ceiling(ImGui.GetTextLineHeight() * 2f + 4f * ImGuiHelpers.GlobalScale);

    private static float WorldWidth => 110f * ImGuiHelpers.GlobalScale;

    private static Vector2 ButtonSize => new(ImGui.GetFrameHeight() * 1.3f, ImGui.GetFrameHeight());

    private void DrawAdd()
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(Math.Max(1f, ImGui.GetContentRegionAvail().X - WorldWidth - (ButtonSize.X + spacing) * 2f - spacing));
        var entered = ImGui.InputTextWithHint("##name", "First and last name", ref _name, 32, ImGuiInputTextFlags.EnterReturnsTrue);
        // Ready for the next name, or for fixing this one. Enter in the empty field lets go of it.
        if (entered && !string.IsNullOrWhiteSpace(_name))
            ImGui.SetKeyboardFocusHere(-1);

        ImGui.SameLine();
        if (PickWorld("##world", _world) is { } world)
            _world = world;

        ImGui.SameLine();
        var name = WatchedPlayer.Clean(_name);
        using (ImRaii.Disabled(name == null))
            entered |= IconButton("add", AddIcon);
        Tip(name == null ? BadName : "Look for this name");
        if (entered && name != null)
        {
            Add(name, _world);
            _name = string.Empty;
        }

        ImGui.SameLine();
        // The same place for both: while you type a name it is not your target that you are after.
        if (string.IsNullOrWhiteSpace(_name))
            DrawAddTarget();
        else
            DrawLookupButton(name);
    }

    private void DrawAddTarget()
    {
        var target = _host.Targets.Target as IPlayerCharacter;
        using (ImRaii.Disabled(target == null))
        {
            if (IconButton("target", TargetIcon) && target != null)
                Add(target.Name.TextValue, target.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty);
        }

        Tip(target == null ? "Target a player to add them with one click." : "Look for the player you target, with their world");
    }

    private void DrawLookupButton(string? name)
    {
        // Once there is an answer, the results of the game are what is left to be closed.
        if (_lookup is { } lookup && lookup.Name == name && lookup.World == _world && _source.Checks.Answer(lookup) != null && _source.Checks.WindowOpen)
        {
            if (IconButton("closeLookup", CloseIcon))
                _source.Checks.CloseWindow();
            Tip("Close the game's search window");
            return;
        }

        var wanted = new WatchedPlayer { Name = name ?? string.Empty, World = _world };
        var possible = name != null && PlayerChecks.Possible(wanted);
        using (ImRaii.Disabled(!possible || !_source.Checks.Ready(Environment.TickCount64)))
        {
            if (IconButton("lookup", CheckIcon) && possible)
            {
                ForgetLookup();
                _lookup = wanted;
                _source.Checks.Check(wanted, true);
            }
        }

        Tip(possible ? "Are they online?\nSearches for this name on the world you are on, without adding it to the list.\nThe game's window with the results stays open." : BadName);
    }

    /// <summary>The answer for who was looked up, under the field. It goes when the name in there is changed.</summary>
    private void DrawLookup()
    {
        if (_lookup is not { } lookup)
            return;

        if (WatchedPlayer.Clean(_name) != lookup.Name || _world != lookup.World)
        {
            ForgetLookup();
            return;
        }

        var checks = _source.Checks;
        var answer = checks.Answer(lookup);
        if (answer == null && !checks.Asking(lookup) && !checks.Waiting(lookup))
            return;

        var (state, color) = State(lookup, null);
        using (ImRaii.PushColor(ImGuiCol.Text, color))
            ImGui.TextWrapped($"{lookup.Name}: {(answer is { State: CheckState.Found } ? Told(answer) : state)}");
    }

    private void ForgetLookup()
    {
        if (_lookup != null)
            _source.Checks.Drop(_lookup);
        _lookup = null;
    }

    private void Add(string name, string world)
    {
        if (!WatchedPlayer.Add(_host.Settings.Watched, name, world))
            return;

        if (_lookup is { } lookup && lookup.Name == name && lookup.World == world)
        {
            _source.Checks.Keep(lookup, _host.Settings.Watched[^1]);
            _lookup = null;
        }

        Changed();
    }

    private void Changed()
    {
        _host.Save();
        _source.Changed();
    }

    private void DrawNames()
    {
        var watched = _host.Settings.Watched;
        var folders = _host.Settings.WatchedFolders;
        if (watched.Count == 0 && folders.Count == 0)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, SpotDraw.StyleColor(ImGuiCol.TextDisabled)))
                ImGui.TextWrapped("Add a name, and Spotter tells you when they come near you, also while its windows are closed.");
            return;
        }

        var here = _source.Here();
        _near.Update(Environment.TickCount64, here, _held != null || ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) ||
                                                    ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopup));
        var shown = _drag?.Shown ?? _near.Order(watched, folders);
        var lines = SearchFolders.Lines(shown, folders);
        // The one below the last, while there is no other place to drag somebody out of a folder.
        var wayOut = _held is { Folder: not 0 } && _moving && !watched.Exists(w => w.Folder == 0);
        var held = _held == null ? -1 : lines.FindIndex(l => l.Player == _held);
        // Nobody may be removed whom you do not see.
        _selected.RemoveWhere(w => !lines.Exists(l => l.Player == w));
        WatchedFolder? removedFolder = null;
        _places.Clear();
        _held = null;
        if (_newFolder != null)
            ImGui.SetScrollY(0f);
        SpotDraw.Lines(lines.Count + (wayOut ? 1 : 0), LineHeight, i =>
        {
            if (i == lines.Count)
                DrawWayOut();
            else if (lines[i].Folder is { } folder)
                removedFolder = DrawFolder(folder) ? folder : removedFolder;
            else if (lines[i].Player is { } player && DrawName(player, here.GetValueOrDefault(player)))
                _removed.Add(player);
        }, _newFolder != null ? 0 : held);
        MoveHeld(shown, folders, lines);

        if (removedFolder != null)
        {
            SearchFolders.Remove(watched, folders, removedFolder);
            _host.Save();
        }

        if (_removed.Count == 0)
            return;

        foreach (var removed in _removed)
        {
            watched.Remove(removed);
            _selected.Remove(removed);
            _source.Checks.Drop(removed);
        }

        _removed.Clear();
        Changed();
    }

    /// <summary>
    /// The name that is held goes where the mouse is, as soon as that is over another line, and the list scrolls while the
    /// mouse is at its top or bottom.
    /// </summary>
    private void MoveHeld(List<WatchedPlayer> shown, List<WatchedFolder> folders, List<SearchLine> lines)
    {
        if (_held is { } held)
        {
            _dropIn = null;
            _moving |= ImGui.IsMouseDragging(ImGuiMouseButton.Left);
            if (_moving)
            {
                _drag ??= (held, shown, held.Folder);
                Drag(held, shown, folders, lines);
            }
        }

        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
            return;

        _moving = false;
        _scrollRest = 0f;
        if (_dropIn is { } drop && _drag is { } drag && folders.Contains(drop.Folder))
            SearchFolders.PutIn(drag.Shown, folders, drop.Player, drop.Folder);
        _dropIn = null;
        EndDrag();
        if (!_moved)
            return;

        _moved = false;
        _host.Save();
    }

    private void EndDrag()
    {
        if (_drag is { } drag)
            SearchFolders.Settle(_host.Settings.Watched, _host.Settings.WatchedFolders, drag.Shown, drag.Player, drag.From, _near.Has);
        _drag = null;
    }

    private void Drag(WatchedPlayer held, List<WatchedPlayer> shown, List<WatchedFolder> folders, List<SearchLine> lines)
    {
        var top = ImGui.GetWindowPos().Y;
        var bottom = top + ImGui.GetWindowHeight();
        var mouse = ImGui.GetMousePos().Y;
        _scrollRest += SearchFolders.Scroll(mouse, top, bottom, LineHeight) * ScrollSpeed * LineHeight * ImGui.GetIO().DeltaTime;
        var pixels = MathF.Truncate(_scrollRest);
        _scrollRest -= pixels;
        var scroll = Math.Clamp(ImGui.GetScrollY() + pixels, 0f, ImGui.GetScrollMaxY());
        if (scroll != ImGui.GetScrollY())
        {
            ImGui.SetScrollY(scroll);
            _moved = true;
        }

        // Beyond the edge it counts as at the edge, so the name comes along.
        mouse = Math.Clamp(mouse, top + 1f, Math.Max(top + 1f, bottom - 1f));
        var place = _places.FindIndex(p => mouse >= p.Top && mouse < p.Bottom);
        SearchLine? over = place >= 0 ? _places[place].Line : null;
        if (over is { Folder: { Closed: true } folder })
        {
            if (folder.Id == held.Folder)
                return;

            _dropIn = (held, folder);
            _moved = true;
            return;
        }

        // Between two lines nothing happens.
        var end = _places.FindIndex(p => p.Line == lines[^1]);
        if (over == null && (end < 0 || mouse < _places[end].Bottom))
            return;

        _moved |= SearchFolders.Drag(shown, folders, held, over, place >= 0 && mouse < (_places[place].Top + _places[place].Bottom) / 2f);
    }

    /// <summary>Whoever is let go here is in no folder anymore.</summary>
    private static void DrawWayOut()
    {
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(Math.Max(1f, ImGui.GetContentRegionAvail().X), LineHeight);
        ImGui.Dummy(size);
        var grey = SpotDraw.StyleColor(ImGuiCol.TextDisabled);
        ImGui.GetWindowDrawList().AddRect(min, min + size, ImGui.GetColorU32(grey with { W = 0.5f }), ImGui.GetStyle().FrameRounding);
        const string text = "Out of the folder";
        ImGui.GetWindowDrawList().AddText(min + (size - ImGui.CalcTextSize(text)) / 2f, ImGui.GetColorU32(grey), text);
    }

    /// <summary>True when this folder is to be removed.</summary>
    private bool DrawFolder(WatchedFolder folder)
    {
        using var id = ImRaii.PushId($"folder{folder.Id}");
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var height = LineHeight;
        var min = ImGui.GetCursorScreenPos();
        var left = ImGui.GetCursorPosX();
        var down = ImGui.GetCursorPosY() + (height - ImGui.GetFrameHeight()) / 2f;
        var width = MathF.Floor(Math.Max(1f, ImGui.GetContentRegionAvail().X - ButtonSize.X - spacing));
        var size = new Vector2(width, height);
        if (ImGui.InvisibleButton("folder", size))
        {
            folder.Closed = !folder.Closed;
            _host.Save();
        }

        var hovered = ImGui.IsItemHovered() && !_moved;
        _places.Add((new SearchLine(folder, null), min.Y, min.Y + height));
        if (_newFolder == folder)
        {
            _newFolder = null;
            _edited = folder.Name;
            ImGui.OpenPopup("editFolder");
            // The list is scrolled to its top, where the new one is.
            ImGui.SetNextWindowPos(ImGui.GetWindowPos() + new Vector2(0f, height));
        }
        else if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            ImGui.OpenPopup("folderMenu");
        }

        var names = _host.Settings.Watched.Where(w => w.Folder == folder.Id).ToList();
        var picked = DrawFolderMenu(folder, names);
        // Not from inside the menu, or it would close with that.
        if (picked == FolderPick.Rename)
        {
            _edited = folder.Name;
            ImGui.OpenPopup("editFolder");
        }

        DrawEditFolder(folder);
        var near = names.Count(_source.Here().ContainsKey);
        var takes = _dropIn?.Folder == folder;
        var text = SpotDraw.StyleColor(ImGuiCol.Text);
        ImGui.GetWindowDrawList().AddRectFilled(min, min + size, ImGui.GetColorU32(text with { W = takes ? 0.3f : hovered ? 0.14f : 0.07f }), ImGui.GetStyle().FrameRounding);

        ImGui.PushClipRect(min, min + size, true);
        var icon = folder.Closed ? ClosedFolderIcon : OpenFolderIcon;
        var iconRoom = ImGui.GetFrameHeight() * 1.2f;
        SpotDraw.Icon(min, new Vector2(iconRoom, height), text, icon);

        var at = min + new Vector2(iconRoom + spacing / 2f, 2f * ImGuiHelpers.GlobalScale);
        var room = width - iconRoom - spacing / 2f - DrawSoundMark(min, size, folder.Silent, folder.Sound);
        SpotDraw.EdgedText(at, text, SpotDraw.Fit(folder.Name, room));
        var count = names.Count == 0 ? "Empty: drag names in here" : $"{names.Count} {(names.Count == 1 ? "name" : "names")}{(near > 0 ? $", {near} near you" : string.Empty)}";
        SpotDraw.EdgedText(at + new Vector2(0f, ImGui.GetTextLineHeight()), near > 0 ? OnlineColor : SpotDraw.StyleColor(ImGuiCol.TextDisabled), SpotDraw.Fit(count, room));
        ImGui.PopClipRect();
        if (hovered)
            ImGui.SetTooltip($"{(folder.Silent ? "Silenced: nobody in it makes a sound\n" : folder.Sound is { } own ? $"Sound: {OwnSounds.Label(_host.Settings, own)}\n" : string.Empty)}Click to {(folder.Closed ? "open" : "close")} it\nRight-click for more, like its sound");

        ImGui.SameLine(left + width, spacing);
        ImGui.SetCursorPosY(down);
        var remove = IconButton("removeFolder", RemoveIcon);
        Tip("Delete the folder\nThe names in it stay in the list.");
        return remove || picked == FolderPick.Delete;
    }

    /// <summary>What was picked in the menu of a folder and is not done in there.</summary>
    private enum FolderPick
    {
        Nothing,
        Rename,
        Delete
    }

    /// <summary>The menu of a right-click on a folder.</summary>
    private FolderPick DrawFolderMenu(WatchedFolder folder, List<WatchedPlayer> names)
    {
        using var popup = ImRaii.Popup("folderMenu");
        if (!popup)
            return FolderPick.Nothing;

        var checks = _source.Checks;
        // Whoever is near is online anyway.
        var asked = names.Where(w => PlayerChecks.Possible(w) && !_source.Here().ContainsKey(w)).ToList();
        using (ImRaii.Disabled(asked.Count == 0 || !checks.Ready(Environment.TickCount64)))
        {
            if (ImGui.Selectable("Search folder"))
            {
                checks.CheckAll(asked);
                // The answers are next to the names.
                if (folder.Closed)
                {
                    folder.Closed = false;
                    _host.Save();
                }
            }
        }

        Tip("Asks the game about everyone in this folder, once, one after the other.\nWhoever is near you is skipped: they are online for sure.");
        ImGui.Separator();
        using (var sound = ImRaii.Menu("Sound"))
        {
            if (sound)
                SoundMenu.Draw(_sounds, folder.Sound, "Like everybody", $"the folder \"{folder.Name}\"", to =>
                {
                    folder.Sound = to;
                    _host.Save();
                });
        }

        if (ImGui.Selectable(folder.Silent ? "Unsilence folder" : "Silence folder"))
        {
            folder.Silent = !folder.Silent;
            _host.Save();
        }

        Tip("No sound for anybody in it, until you turn this off again.\nTheir names still have their color.");
        ImGui.Separator();
        var picked = ImGui.Selectable("Rename folder") ? FolderPick.Rename : FolderPick.Nothing;
        DrawShift(folder, "Move up", -1);
        DrawShift(folder, "Move down", 1);
        ImGui.Separator();
        if (ImGui.Selectable("Delete folder"))
            picked = FolderPick.Delete;
        Tip("The names in it stay in the list.");
        return picked;
    }

    /// <summary>The menu stays open, to move it more than one place.</summary>
    private void DrawShift(WatchedFolder folder, string label, int by)
    {
        var folders = _host.Settings.WatchedFolders;
        using (ImRaii.Disabled(folders[by < 0 ? 0 : ^1] == folder))
            if (ImGui.Selectable(label, false, ImGuiSelectableFlags.DontClosePopups) && SearchFolders.Shift(_host.Settings.Watched, folders, folder, by))
                _host.Save();
    }

    /// <summary>Where the name of a folder is typed.</summary>
    private void DrawEditFolder(WatchedFolder folder)
    {
        using var popup = ImRaii.Popup("editFolder");
        if (!popup)
            return;

        if (ImGui.IsWindowAppearing())
            ImGui.SetKeyboardFocusHere();
        ImGui.SetNextItemWidth(170f * ImGuiHelpers.GlobalScale);
        var done = ImGui.InputTextWithHint("##editedFolder", "Name of the folder", ref _edited, SearchFolders.LongestName,
            ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        var name = _edited.Trim();
        ImGui.SameLine();
        using (ImRaii.Disabled(name.Length == 0))
            done |= ImGui.Button("Save");
        Tip("Or press Enter");
        if (!done || name.Length == 0)
            return;

        folder.Name = name;
        _host.Save();
        ImGui.CloseCurrentPopup();
    }

    private void Change(WatchedPlayer watched, string name, string world)
    {
        if (!WatchedPlayer.Change(_host.Settings.Watched, watched, name, world))
            return;

        _source.Checks.Drop(watched);
        Changed();
    }

    /// <summary>True when this name is to be removed.</summary>
    private bool DrawName(WatchedPlayer watched, SpotEntry? person)
    {
        // Its own number and not the one of the line, so it stays held while it moves.
        using var id = ImRaii.PushId(RuntimeHelpers.GetHashCode(watched));
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var height = LineHeight;
        if (watched.Folder != 0)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 14f * ImGuiHelpers.GlobalScale);
        var min = ImGui.GetCursorScreenPos();
        var left = ImGui.GetCursorPosX();
        // The buttons are in the middle of the two lines of text.
        var down = ImGui.GetCursorPosY() + (height - ImGui.GetFrameHeight()) / 2f;
        var width = MathF.Floor(Math.Max(1f, ImGui.GetContentRegionAvail().X - WorldWidth - (ButtonSize.X + spacing) * 2f - spacing));
        var pressed = ImGui.InvisibleButton("person", new Vector2(width, height));
        var hovered = ImGui.IsItemHovered() && !_moved;
        _places.Add((new SearchLine(null, watched), min.Y, min.Y + height));
        if (ImGui.IsItemActive())
            _held = watched;
        var rightClicked = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        var color = person != null ? _host.Settings.WatchedColor : SpotDraw.StyleColor(ImGuiCol.TextDisabled);
        var locked = person != null && _source.Pointer.IsLocked(person);
        var selected = _selected.Contains(watched);
        if (selected)
        {
            var mark = SpotDraw.StyleColor(ImGuiCol.Text);
            ImGui.GetWindowDrawList().AddRectFilled(min, min + new Vector2(width, height), ImGui.GetColorU32(mark with { W = 0.16f }), ImGui.GetStyle().FrameRounding);
            ImGui.GetWindowDrawList().AddRect(min, min + new Vector2(width, height), ImGui.GetColorU32(mark with { W = 0.5f }), ImGui.GetStyle().FrameRounding);
        }

        if (_held == watched && _moved || person != null && hovered)
            ImGui.GetWindowDrawList().AddRectFilled(min, min + new Vector2(width, height), ImGui.GetColorU32(color with { W = 0.18f }), ImGui.GetStyle().FrameRounding);

        ImGui.PushClipRect(min, min + new Vector2(width, height), true);
        var eye = ImGui.GetFrameHeight() * 1.2f;
        // Only the eye lights up, like in the list of Spotter.
        if (locked)
        {
            var eyeAt = min + new Vector2(0f, MathF.Floor((height - ImGui.GetFrameHeight()) / 2f));
            ImGui.GetWindowDrawList().AddRectFilled(eyeAt, eyeAt + new Vector2(eye, ImGui.GetFrameHeight()), ImGui.GetColorU32(color with { W = 0.4f }), ImGui.GetStyle().FrameRounding);
        }

        SpotDraw.Icon(min, new Vector2(eye, height), color, EyeIcon);

        var text = min + new Vector2(eye + spacing / 2f, 2f * ImGuiHelpers.GlobalScale);
        var (state, stateColor) = State(watched, person);
        var markRoom = DrawSoundMark(min, new Vector2(width, height), watched.Sound == 0, watched.Sound);
        SpotDraw.EdgedText(text, person != null ? color : SpotDraw.StyleColor(ImGuiCol.Text), SpotDraw.Fit(watched.Name, width - eye - spacing / 2f - markRoom));
        SpotDraw.EdgedText(text + new Vector2(0f, ImGui.GetTextLineHeight()), stateColor, SpotDraw.Fit(state, width - eye - spacing / 2f - markRoom));
        ImGui.PopClipRect();

        if (hovered && person != null)
        {
            _source.Pointer.Hover(person.Id);
            ImGui.SetTooltip($"{person.Label}\nHere, {person.Distance:0} yalms away{SoundLine(watched)}\n\n{SpotClicks.Help(_host.Settings, locked, menu: true)}".TrimEnd() + HowToChange);
        }
        else if (hovered)
        {
            // Both, since a search does not say anything about when they were near you.
            var seen = _source.LastSeen(watched, false) is { } last ? $"\n{last}" : string.Empty;
            var told = _source.Checks.Answer(watched) is { } answer
                ? answer.State switch { CheckState.Found => Told(answer), CheckState.NotFound => NotFound(answer), _ => state }
                : "Not near you";
            ImGui.SetTooltip($"{watched.Name}\n{told}{seen}{SoundLine(watched)}\n{HowToChange}");
        }

        var shift = ImGui.GetIO().KeyShift;
        if (rightClicked && !(shift && person != null && _host.Settings.ShiftRightClick != SpotAction.Nothing))
        {
            // On one that is not selected it is about that one alone.
            if (!selected)
                _selected.Clear();
            ImGui.OpenPopup("nameMenu");
            rightClicked = false;
        }

        if (pressed && !_moved && ImGui.GetIO().KeyCtrl)
        {
            if (!_selected.Remove(watched))
                _selected.Add(watched);
        }
        else if (!_moved)
        {
            if (pressed)
                _selected.Clear();
            if (person != null)
                PersonClick.Do(_host, _source.Pointer, person.Id, pressed, rightClicked);
        }

        DrawNameMenu(watched, person);

        ImGui.SameLine(left + width, spacing);
        ImGui.SetCursorPosY(down);
        if (PickWorld("##world", watched.World) is { } world)
            Change(watched, watched.Name, world);

        ImGui.SameLine();
        ImGui.SetCursorPosY(down);
        var possible = PlayerChecks.Possible(watched);
        using (ImRaii.Disabled(!possible || !_source.Checks.Ready(Environment.TickCount64)))
        {
            if (IconButton("check", CheckIcon))
                _source.Checks.Check(watched);
        }

        Tip(possible ? "Are they online?\nSearches for them on the world you are on, with the game's own player search.\nIts window opens for a moment." : "The game cannot search for this name.");

        ImGui.SameLine();
        ImGui.SetCursorPosY(down);
        var remove = IconButton("remove", RemoveIcon);
        Tip("Do not look for them anymore");
        return remove;
    }

    /// <summary>The menu of a right-click on a name, for all that are selected when it is one of them.</summary>
    private void DrawNameMenu(WatchedPlayer watched, SpotEntry? person)
    {
        using var popup = ImRaii.Popup("nameMenu");
        if (!popup)
            return;

        var all = _selected.Contains(watched) ? _host.Settings.Watched.Where(_selected.Contains).ToList() : [watched];
        var one = all.Count == 1;
        var names = one ? all[0].Name : $"{all.Count} names";
        ImGui.TextDisabled(names);
        ImGui.Separator();
        if (one && person != null)
        {
            foreach (var action in SpotClicks.Actions)
                if (action != SpotAction.Nothing && ImGui.Selectable(action == SpotAction.Arrow && _source.Pointer.IsLocked(person) ? "Let go of the arrow" : SpotClicks.Label(action)))
                    PersonClick.Do(_host, _source.Pointer, person.Id, action);
            ImGui.Separator();
        }

        using (var sound = ImRaii.Menu("Sound"))
        {
            if (sound)
                SoundMenu.Draw(_sounds, all[0].Sound, all.TrueForAll(w => w.Folder != 0) ? "Like the folder" : "Like everybody", names, to =>
                {
                    foreach (var player in all)
                        player.Sound = to;
                    _host.Save();
                }, all.Exists(w => w.Sound != all[0].Sound));
        }

        DrawMoveTo(all);
        ImGui.Separator();
        if (one)
        {
            if (ImGui.Selectable("Delete name"))
                _removed.AddRange(all);
            return;
        }

        // There is no way back, so many at once take a second click.
        using var delete = ImRaii.Menu($"Delete {names}");
        if (delete)
            if (ImGui.Selectable("Yes, delete them"))
                _removed.AddRange(all);
    }

    private void DrawMoveTo(List<WatchedPlayer> names)
    {
        var folders = _host.Settings.WatchedFolders;
        using var menu = ImRaii.Menu("Move to", folders.Count > 0);
        if (!menu)
            return;

        WatchedFolder? to = null;
        var picked = false;
        foreach (var folder in folders)
        {
            if (!ImGui.Selectable($"{folder.Name}##to{folder.Id}", names.TrueForAll(w => w.Folder == folder.Id)))
                continue;

            to = folder;
            picked = true;
        }

        ImGui.Separator();
        picked |= ImGui.Selectable("No folder", names.TrueForAll(w => w.Folder == 0));
        if (!picked)
            return;

        foreach (var name in names.Where(w => w.Folder != (to?.Id ?? 0)))
            SearchFolders.PutIn(_host.Settings.Watched, folders, name, to);
        _host.Save();
    }

    /// <summary>A small icon at the right end of a line that has a sound of its own, or none. Gives how much room it takes.</summary>
    private static float DrawSoundMark(Vector2 min, Vector2 size, bool silent, int? sound)
    {
        if (!silent && sound == null)
            return 0f;

        var width = ImGui.GetFrameHeight();
        SpotDraw.Icon(min + new Vector2(size.X - width, 0f), new Vector2(width, size.Y), SpotDraw.Dim, silent || sound == 0 ? SilentIcon : SoundIcon);
        return width;
    }

    /// <summary>For the tooltip of a name, when it does not have the sound of everybody.</summary>
    private string SoundLine(WatchedPlayer watched)
    {
        var folder = _host.Settings.WatchedFolders.Find(f => f.Id == watched.Folder);
        return folder?.Silent == true ? "\nThe folder is silenced"
            : watched.Sound is { } own ? $"\nSound: {OwnSounds.Label(_host.Settings, own)}"
            : folder?.Sound is { } shared ? $"\nSound: {OwnSounds.Label(_host.Settings, shared)}, like the folder"
            : string.Empty;
    }

    /// <summary>The menu for the home world. What was picked, empty for any, or null when nothing was.</summary>
    private string? PickWorld(string label, string world)
    {
        ImGui.SetNextItemWidth(WorldWidth);
        string? picked = null;
        using (var combo = ImRaii.Combo(label, world.Length > 0 ? world : AnyWorld))
        {
            if (combo)
                picked = DrawWorlds(world);
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(world.Length > 0 ? "Only somebody whose home world this is" : "Anybody with this name.\nPick their home world if you only want one of them.");
        return picked;
    }

    private string? DrawWorlds(string now)
    {
        if (ImGui.IsWindowAppearing())
        {
            _worldSearch = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##worldSearch", "Search...", ref _worldSearch, 32);

        string? picked = null;
        if (_worldSearch.Length == 0 && ImGui.Selectable(AnyWorld, now.Length == 0))
            picked = string.Empty;
        foreach (var world in Worlds())
            if (world.Contains(_worldSearch.Trim(), StringComparison.OrdinalIgnoreCase) && ImGui.Selectable(world, world == now))
                picked = world;
        return picked;
    }

    /// <summary>What players can be from, by the alphabet.</summary>
    private List<string> Worlds()
        => _worlds ??= _host.Data.GetExcelSheet<World>().Where(w => w.IsPublic).Select(w => w.Name.ExtractText())
            .Where(n => n.Length > 0).Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();

    private static bool IconButton(string id, string icon)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        return ImGui.Button($"{icon}##{id}", ButtonSize);
    }

    private static void Tip(string text)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(text);
    }
}
