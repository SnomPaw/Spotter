using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Spotter;

/// <summary>A word, or a few in a row, to notice in the chat.</summary>
public sealed class ChatWord
{
    public string Text { get; set; } = string.Empty;

    public Vector3 Color { get; set; } = DefaultColor;

    /// <summary>1 to 16, as in the chat (se.1 to se.16), 0 for none, or the number of an <see cref="OwnSound"/>.</summary>
    public int Sound { get; set; } = DefaultSound;

    /// <summary>Of that sound, 1 for as loud as it is. Up to <see cref="Loudest"/>.</summary>
    public float Volume { get; set; } = 1f;

    /// <summary>One of the game cannot be louder than it is.</summary>
    public static float Loudest(int sound) => OwnSounds.IsOwn(sound) ? 2f : 1f;

    public static Vector3 DefaultColor => new(1f, 0.85f, 0.2f);

    public const int DefaultSound = 6;
}

/// <summary>Where a word is in a text.</summary>
public readonly record struct FoundWord(int Start, int Length, ChatWord Word);

/// <summary>Finds those words. Capital letters never matter.</summary>
public static class ChatWords
{
    public const int LongestText = 50;

    /// <summary>What was typed without spaces that are too many, or null when nothing is left.</summary>
    public static string? Clean(string typed)
    {
        var text = string.Join(' ', typed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length == 0 ? null : text;
    }

    /// <summary>Adds a word at the end, or returns null when it is in the list already.</summary>
    public static ChatWord? Add(List<ChatWord> words, string typed)
    {
        if (Clean(typed) is not { } text || words.Exists(w => w.Text.Equals(text, StringComparison.OrdinalIgnoreCase)))
            return null;

        // Like the one before, since most will want the same for all of them.
        var word = new ChatWord { Text = text };
        if (words.Count > 0)
            (word.Color, word.Sound) = (words[^1].Color, words[^1].Sound);
        words.Add(word);
        return word;
    }

    /// <summary>All words in a text from left to right. Where two of them would do, it is the longer one.</summary>
    /// <param name="whole">Not in the middle of another word.</param>
    public static List<FoundWord> Find(string text, IReadOnlyList<ChatWord> words, bool whole)
    {
        var found = new List<FoundWord>();
        var from = 0;
        while (from < text.Length)
        {
            FoundWord? next = null;
            foreach (var word in words)
            {
                var start = Next(text, word.Text, from, whole);
                if (start >= 0 && (next is not { } best || start < best.Start || start == best.Start && word.Text.Length > best.Length))
                    next = new FoundWord(start, word.Text.Length, word);
            }

            if (next is not { } nearest)
                break;

            found.Add(nearest);
            from = nearest.Start + nearest.Length;
        }

        return found;
    }

    private static int Next(string text, string word, int from, bool whole)
    {
        if (word.Length == 0)
            return -1;

        for (var at = from; at < text.Length; at++)
        {
            at = text.IndexOf(word, at, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
                return -1;

            var end = at + word.Length;
            if (!whole || !(at > 0 && Joined(text[at - 1], word[0])) && !(end < text.Length && Joined(word[^1], text[end])))
                return at;
        }

        return -1;
    }

    /// <summary>Both belong to one word. Chinese and Japanese are written without spaces, so there nobody can tell.</summary>
    private static bool Joined(char left, char right) => InWord(left) && InWord(right);

    private static bool InWord(char letter) => char.IsLetterOrDigit(letter) && letter is not (>= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF');
}
