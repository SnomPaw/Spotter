using System;
using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace Spotter;

/// <summary>The sounds from files: the list of them, and where the part to play is cut out of a file.</summary>
public sealed class SoundWindow : Window, IDisposable
{
    private static readonly string PlayIcon = FontAwesomeIcon.Play.ToIconString();
    private static readonly string StopIcon = FontAwesomeIcon.Stop.ToIconString();
    private static readonly string EditIcon = FontAwesomeIcon.PencilAlt.ToIconString();
    private static readonly string RemoveIcon = FontAwesomeIcon.TrashAlt.ToIconString();

    /// <summary>A file while a part of it is being cut out.</summary>
    private sealed class Cutting
    {
        /// <summary>The sound that is changed, or null for a new one.</summary>
        public OwnSound? Old { get; init; }
        public required string File { get; init; }
        public required string Name { get; set; }
        public required float Volume { get; set; }

        /// <summary>What the sound is for, and what happens when it is saved.</summary>
        public string For { get; init; } = string.Empty;
        public Action<int>? Set { get; init; }

        /// <summary>The file is gone, so there is only the part that was saved.</summary>
        public bool OnlyPart { get; init; }
        public required Task<Pcm> Reading { get; init; }
        public required CancellationTokenSource Stop { get; init; }
        public Pcm? Sound { get; set; }
        public ClipView? View { get; set; }
        public string? Problem { get; set; }

        /// <summary>How loud it is at each pixel, and for which part of it that was worked out.</summary>
        public float[] Peaks { get; set; } = [];
        public (double Left, double Right) PeaksOf { get; set; }
    }

    private readonly SpotterHost _host;
    private readonly SpotLook _look;
    private readonly FileDialogManager _files = new();
    private Cutting? _cutting;
    private PlayingSound? _preview;

    /// <summary>Where in the file the preview began.</summary>
    private double _previewFrom;

    public WindowFinder Finder { get; }

    public SoundWindow(SpotterHost host) : base("My sounds###SpotterSounds")
    {
        _host = host;
        _look = new SpotLook(host.Settings);
        Finder = new WindowFinder(this, "My sounds", host.Login, host.Log);
        Size = new Vector2(460, 300);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(380, 280),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
        // The mouse wheel zooms.
        Flags = ImGuiWindowFlags.NoScrollWithMouse;
    }

    private static Vector2 ButtonSize => new(ImGui.GetFrameHeight() * 1.3f, ImGui.GetFrameHeight());

    /// <summary>Opens the window and asks for a file.</summary>
    /// <param name="forWhat">Of what the new sound is for, to be seen in the window.</param>
    /// <param name="set">Gets the new sound once it is saved.</param>
    public void Import(string forWhat, Action<int>? set)
    {
        Finder.Show();
        // In the folder of the last one.
        var last = _host.Settings.OwnSounds.Count > 0 ? Path.GetDirectoryName(_host.Settings.OwnSounds[^1].Source) : null;
        var start = Directory.Exists(last) ? last : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        _files.OpenFileDialog("Pick a sound", $"Sounds{{{AudioFile.Kinds}}}", (ok, files) =>
        {
            if (ok && files.Count > 0)
                Cut(files[0], null, forWhat, set);
            else if (set != null && _cutting == null)
                IsOpen = false;
        }, 1, Directory.Exists(start) ? start : null);
    }

    /// <summary>Opens the window to cut a sound again.</summary>
    public void Edit(OwnSound sound)
    {
        Finder.Show();
        Cut(sound.Source, sound, string.Empty, null);
    }

    public override void PreOpenCheck() => Finder.Check();

    public override bool DrawConditions() => Finder.Shows;

    public override void PreDraw()
    {
        Finder.BeforeDraw();
        _look.Begin(this, _host.Settings.Background, 1f, true);
    }

    public override void PostDraw() => _look.End();

    public override void OnClose()
    {
        SpotterSettingsUi.SaveNow(_host.Save);
        _files.Reset();
        EndCutting();
    }

    public void Dispose() => EndCutting();

    public override void Draw()
    {
        SpotterSettingsUi.SaveWhenDone(_host.Save);
        if (SpotSounds.GameVolume <= 0f)
            using (ImRaii.PushColor(ImGuiCol.Text, SpotDraw.Warning))
                ImGui.TextWrapped("The Master or System Sounds volume of the game is off, so you will not hear any of these.");

        if (_cutting is { } cutting)
            DrawCutting(cutting);
        else
            DrawList();
        _files.Draw();
    }

    private void DrawList()
    {
        var sounds = _host.Settings.OwnSounds;
        if (ImGui.Button("New sound from a file..."))
            Import(string.Empty, null);
        ImGui.Spacing();
        if (sounds.Count == 0)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, SpotDraw.StyleColor(ImGuiCol.TextDisabled)))
                ImGui.TextWrapped("Pick an mp3 and cut out the part you like. After that it is in every menu where a sound can be picked.");
            return;
        }

        OwnSound? removed = null;
        using (var pane = ImRaii.Child("sounds", Vector2.Zero, false))
        {
            if (pane)
                foreach (var sound in sounds)
                    if (DrawSound(sound))
                        removed = sound;
        }

        if (removed == null)
            return;

        OwnSounds.Remove(_host.Settings, removed);
        SpotSounds.Delete(removed);
        _host.Save();
    }

    /// <summary>True when it is to be deleted.</summary>
    private bool DrawSound(OwnSound sound)
    {
        using var id = ImRaii.PushId(sound.Id);
        if (IconButton("play", PlayIcon))
            SpotSounds.Play(sound.Id);
        Tip("Hear this sound");

        ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Max(1f, ImGui.GetContentRegionAvail().X - (ButtonSize.X + ImGui.GetStyle().ItemSpacing.X) * 2f));
        var name = sound.Name;
        if (ImGui.InputTextWithHint("##name", "Name", ref name, OwnSounds.LongestName))
            sound.Name = Clean(name);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            if (sound.Name.Trim().Length == 0)
                sound.Name = "My sound";
            _host.Save();
        }

        ImGui.SameLine();
        if (IconButton("edit", EditIcon))
            Cut(sound.Source, sound, string.Empty, null);
        Tip("Cut it again, or change how loud it is");

        ImGui.SameLine();
        var remove = IconButton("remove", RemoveIcon);
        var uses = OwnSounds.Uses(_host.Settings, sound);
        Tip(uses == 0 ? "Delete this sound\nThe file it is from stays." : $"Delete this sound\nThe file it is from stays.\nIt is picked for {uses} {(uses == 1 ? "thing" : "things")}, which will have the usual sound again.");
        return remove;
    }

    private void Cut(string file, OwnSound? old, string forWhat, Action<int>? set)
    {
        EndCutting();
        var onlyPart = old != null && !File.Exists(file);
        var stop = new CancellationTokenSource();
        var token = stop.Token;
        _cutting = new Cutting
        {
            Old = old, File = file, For = forWhat, Set = set, OnlyPart = onlyPart,
            Name = old?.Name ?? Clean(Path.GetFileNameWithoutExtension(file)),
            Volume = old?.Volume ?? OwnSound.DefaultVolume,
            Reading = Task.Run(() => onlyPart ? SpotSounds.Load(old!) : AudioFile.Read(file, token), token),
            Stop = stop
        };
    }

    private void EndCutting()
    {
        _preview?.Stop();
        _preview = null;
        _cutting?.Stop.Cancel();
        _cutting = null;
    }

    private void DrawCutting(Cutting cut)
    {
        if (cut.For.Length > 0)
            ImGui.TextWrapped($"A sound for {cut.For}");
        if (cut.Sound == null && cut.Problem == null && cut.Reading.IsCompleted)
            TakeRead(cut);

        if (cut.Problem != null || cut.Sound is not { } sound || cut.View is not { } view)
        {
            ImGui.TextWrapped(cut.Problem ?? "Reading the file...");
            if (cut.Problem != null && ImGui.Button("Another file..."))
                Import(cut.For, cut.Set);
            if (cut.Problem != null)
                ImGui.SameLine();
            if (ImGui.Button("Cancel"))
                Finish(cut);
            return;
        }

        DrawWave(cut, sound, view);
        using (ImRaii.PushColor(ImGuiCol.Text, SpotDraw.StyleColor(ImGuiCol.TextDisabled)))
            ImGui.TextWrapped(cut.OnlyPart ? "The file is not there anymore, so only the part you saved can be cut."
                : $"Drag the ends of the part to play, or all of it. The mouse wheel zooms.{(sound.Seconds >= AudioFile.LongestSeconds - 1 ? " Only the first 10 minutes are here." : string.Empty)}");

        var third = (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X * 2f) / 3f;
        var from = (float)view.From;
        ImGui.SetNextItemWidth(third);
        if (ImGui.DragFloat("##from", ref from, 0.01f, 0f, (float)view.Length, "Start %.2f s"))
            view.SetFrom(from);
        Tip("Drag, or double-click to type it");
        ImGui.SameLine();
        var to = (float)view.To;
        ImGui.SetNextItemWidth(third);
        if (ImGui.DragFloat("##to", ref to, 0.01f, 0f, (float)view.Length, "End %.2f s"))
            view.SetTo(to);
        Tip("Drag, or double-click to type it");
        ImGui.SameLine();
        var percent = (int)MathF.Round(cut.Volume * 100f);
        ImGui.SetNextItemWidth(third);
        if (ImGui.SliderInt("##volume", ref percent, 0, 100, "Volume %d%%"))
            cut.Volume = Math.Clamp(percent, 0, 100) / 100f;
        Tip("The Master and System Sounds volume of the game come on top.");

        var playing = _preview is { Over: false };
        if (IconButton("preview", playing ? StopIcon : PlayIcon))
        {
            _preview?.Stop();
            _previewFrom = view.From;
            _preview = playing ? null : SpotSounds.Preview(sound.Cut(view.From, view.To), cut.Volume);
        }

        Tip(playing ? "Stop" : "Hear the part you picked");
        ImGui.SameLine();
        ImGui.TextUnformatted(FormattableString.Invariant($"{view.Picked:0.00} s"));
        Tip($"A sound can have up to {ClipView.Longest:0} seconds.");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1f);
        var name = cut.Name;
        if (ImGui.InputTextWithHint("##newName", "Name of the sound", ref name, OwnSounds.LongestName))
            cut.Name = Clean(name);

        ImGui.Spacing();
        using (ImRaii.Disabled(cut.Name.Trim().Length == 0))
            if (ImGui.Button("Save"))
                Save(cut, sound, view);
        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
            Finish(cut);
        if (cut.Old != null)
            return;

        ImGui.SameLine();
        if (ImGui.Button("Another file..."))
            Import(cut.For, cut.Set);
    }

    private void TakeRead(Cutting cut)
    {
        if (cut.Reading.IsCompletedSuccessfully)
        {
            cut.Sound = cut.Reading.Result;
            // Of what was saved there is only the part.
            cut.View = cut.Old is { } old && !cut.OnlyPart ? new ClipView(cut.Sound.Seconds, old.From, old.To)
                : cut.OnlyPart ? new ClipView(cut.Sound.Seconds, 0, cut.Sound.Seconds)
                : new ClipView(cut.Sound.Seconds);
            return;
        }

        cut.Problem = "Windows cannot read this file. An mp3 or wav should work.";
        // Not what it says, since that can have the path in it.
        var why = cut.Reading.Exception?.GetBaseException();
        _host.Log($"A sound file ({Path.GetExtension(cut.File)}) could not be read: {why?.GetType().Name} 0x{why?.HResult ?? 0:X8}.");
    }

    private void DrawWave(Cutting cut, Pcm sound, ClipView view)
    {
        var size = new Vector2(MathF.Floor(Math.Max(1f, ImGui.GetContentRegionAvail().X)), MathF.Floor(90f * ImGuiHelpers.GlobalScale));
        var min = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("wave", size);
        var perPixel = (view.Right - view.Left) / size.X;
        var mouse = view.Left + (ImGui.GetMousePos().X - min.X) * perPixel;
        var close = 7f * ImGuiHelpers.GlobalScale * perPixel;
        if (ImGui.IsItemActivated())
            view.Press(mouse, close);
        else if (ImGui.IsItemActive())
            view.Drag(mouse);
        else
            view.LetGo();
        if (ImGui.IsItemHovered())
        {
            if (ImGui.GetIO().MouseWheel is not 0f and var wheel)
                view.Zoom(mouse, wheel);
            if (Math.Min(Math.Abs(mouse - view.From), Math.Abs(mouse - view.To)) <= close)
                ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            if (!ImGui.IsItemActive())
                ImGui.SetTooltip(ClipView.Time(Math.Clamp(mouse, 0, view.Length)));
        }

        if (cut.Peaks.Length != (int)size.X || cut.PeaksOf != (view.Left, view.Right))
        {
            cut.Peaks = sound.Peaks(view.Left, view.Right, (int)size.X);
            cut.PeaksOf = (view.Left, view.Right);
        }

        var draw = ImGui.GetWindowDrawList();
        var text = SpotDraw.StyleColor(ImGuiCol.Text);
        var picked = ImGui.GetColorU32(_host.Settings.WatchedColor with { W = 1f });
        var other = ImGui.GetColorU32(text with { W = 0.3f });
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(text with { W = 0.06f }), ImGui.GetStyle().FrameRounding);
        ImGui.PushClipRect(min, min + size, true);
        float X(double seconds) => min.X + (float)((seconds - view.Left) / perPixel);
        draw.AddRectFilled(new Vector2(X(view.From), min.Y), new Vector2(X(view.To), min.Y + size.Y), ImGui.GetColorU32(_host.Settings.WatchedColor with { W = 0.14f }));
        var middle = min.Y + size.Y / 2f;
        for (var i = 0; i < cut.Peaks.Length; i++)
        {
            var at = view.Left + (i + 0.5) * perPixel;
            var high = Math.Max(0.5f, cut.Peaks[i] * (size.Y / 2f - 3f));
            draw.AddRectFilled(new Vector2(min.X + i, middle - high), new Vector2(min.X + i + 1f, middle + high), at >= view.From && at < view.To ? picked : other);
        }

        var thick = MathF.Max(1f, MathF.Round(2f * ImGuiHelpers.GlobalScale));
        foreach (var end in new[] { X(view.From), X(view.To) })
            draw.AddRectFilled(new Vector2(end - thick / 2f, min.Y), new Vector2(end + thick / 2f, min.Y + size.Y), picked);
        if (_preview is { Over: false } preview)
            draw.AddRectFilled(new Vector2(X(_previewFrom + preview.At), min.Y), new Vector2(X(_previewFrom + preview.At) + thick / 2f, min.Y + size.Y), ImGui.GetColorU32(text));
        ImGui.PopClipRect();
    }

    private void Save(Cutting cut, Pcm sound, ClipView view)
    {
        var isNew = cut.Old == null;
        var saved = cut.Old ?? OwnSounds.Add(_host.Settings, string.Empty);
        try
        {
            SpotSounds.Save(saved, sound.Cut(view.From, view.To));
        }
        catch (Exception ex)
        {
            if (isNew)
                _host.Settings.OwnSounds.Remove(saved);
            _host.Log($"A sound of your own could not be saved: {ex.GetType().Name} 0x{ex.HResult:X8}.");
            cut.Problem = "The sound could not be saved. There is a line about it in the log.";
            return;
        }

        saved.Name = cut.Name.Trim();
        saved.Volume = cut.Volume;
        if (!cut.OnlyPart)
            (saved.Source, saved.From, saved.To) = (cut.File, view.From, view.To);
        _host.Save();
        cut.Set?.Invoke(saved.Id);
        Finish(cut);
    }

    /// <summary>Back to the list, or to where the window was opened from.</summary>
    private void Finish(Cutting cut)
    {
        EndCutting();
        if (cut.Set != null)
            IsOpen = false;
    }

    /// <summary>ImGui leaves out what comes after that sign.</summary>
    private static string Clean(string name)
    {
        name = name.Replace('#', ' ').TrimStart();
        return name.Length > OwnSounds.LongestName ? name[..OwnSounds.LongestName] : name;
    }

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
