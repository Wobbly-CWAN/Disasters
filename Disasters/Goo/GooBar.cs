using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>The small clean-up bar at the top of each player's view, with its popup (plan-goo-23 2.5). Without it,
    /// the same in the toolkit's notices.</summary>
    internal static class GooBar
    {
        private static readonly Color Green = new Color(0.2f, 0.95f, 0.15f), PopGreen = new Color(0.35f, 1f, 0.25f);

        private sealed class Bar
        {
            internal ModPlayer Player;
            internal GameObject Root;
            internal RectTransform Fill;
            internal Image Paint;
            internal Component Text;
            /// <summary>Its view's canvas, and the size it was last laid out for: split screen changes it.</summary>
            internal RectTransform On;
            internal Vector2 Size;
            internal float Width, Shown, PopFrom = float.NegativeInfinity, Told;
            internal int Popped;
            // What the text shows, so it is only set when that changes.
            internal int Percent = -1;
            internal bool Popping, Settled;
        }

        private static readonly Dictionary<uint, Bar> Bars = new Dictionary<uint, Bar>();
        private static bool _barBroken, _textBroken;

        // For the self-test.
        internal static int Count => Bars.Count;
        internal static RectTransform Rect(uint player) =>
            Bars.TryGetValue(player, out var bar) && bar.Root ? bar.Root.GetComponent<RectTransform>() : null;

        /// <summary>A bar for every local player who has none.</summary>
        internal static void Show()
        {
            foreach (var player in Net.LocalPlayers)
            {
                if (Bars.TryGetValue(player.NetworkId, out var old) && (old.Root || _barBroken)) continue;
                var bar = new Bar { Player = player };
                if (!_barBroken)
                    try { Build(bar); }
                    catch (Exception e)
                    {
                        _barBroken = true;
                        if (bar.Root) Object.Destroy(bar.Root);
                        Plugin.Write.LogWarning("no goo clean-up bar, notices instead: " + e);
                    }
                // Its canvas may not be there yet: the next step tries again.
                if (_barBroken || bar.Root) Bars[player.NetworkId] = bar;
            }
        }

        private static RectTransform Part(string name, Transform parent, Vector2 anchor)
        {
            var o = new GameObject("Disasters goo " + name);
            var rect = o.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            return rect;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Build(Bar bar)
        {
            var controller = ModInterop.As<PlayerController>(bar.Player.GameController);
            var ui = controller != null ? controller.GetPlayerBasedUI() : null;
            var gameplay = ui ? ui.GetUIGameplayCanvas() : null;
            var canvas = gameplay ? gameplay.GetExternalCanvas() : null;
            var on = canvas ? canvas.GetComponent<RectTransform>() : null;
            if (!on) return;
            bar.On = on;
            var back = Part("bar", on, new Vector2(0.5f, 1f));
            bar.Root = back.gameObject;
            var dark = bar.Root.AddComponent<Image>();
            dark.color = new Color(0.08f, 0.08f, 0.08f, 0.85f);
            dark.raycastTarget = false;
            var fill = Part("fill", back, new Vector2(0f, 0.5f));
            bar.Fill = fill;
            bar.Paint = fill.gameObject.AddComponent<Image>();
            bar.Paint.color = Green;
            bar.Paint.raycastTarget = false;
            if (!_textBroken)
                try { Words(bar, on, back); }
                catch (Exception e)
                {
                    _textBroken = true;
                    Plugin.Write.LogWarning("no text on the goo clean-up bar, notices instead: " + e);
                }
            Layout(bar);
        }

        // Every size from the canvas as it is now. The height counts too: half a screen is narrow, not small.
        private static void Layout(Bar bar)
        {
            float wide = bar.On.rect.width, high = bar.On.rect.height;
            bar.Size = new Vector2(wide, high);
            var back = bar.Root.GetComponent<RectTransform>();
            float thick = Mathf.Max(6f, Mathf.Max(0.008f * wide, 0.0107f * high));
            back.anchoredPosition = new Vector2(0f, -0.045f * high);
            back.sizeDelta = new Vector2(0.15f * wide, thick);
            float edge = 0.2f * thick;
            bar.Width = back.sizeDelta.x - 2f * edge;
            bar.Fill.anchoredPosition = new Vector2(edge, 0f);
            bar.Fill.sizeDelta = new Vector2(bar.Width * bar.Shown, thick - 2f * edge);
            if (bar.Text)
                try { Letters(bar, wide, high); }
                catch (Exception e)
                {
                    _textBroken = true;
                    bar.Text = null;
                    Plugin.Write.LogWarning("no text on the goo clean-up bar, notices instead: " + e);
                }
            Plugin.Write.LogInfo($"goo bar for player {bar.Player.NetworkId}: its view is {wide:F0} by {high:F0} units");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Letters(Bar bar, float wide, float high)
        {
            var text = (TextMeshProUGUI)bar.Text;
            float size = Mathf.Max(0.011f * wide, 0.022f * high);
            text.fontSize = size;
            // Room for the words on a narrow view too.
            text.rectTransform.sizeDelta = new Vector2(Mathf.Max(wide * 0.4f, size * 16f), size * 1.4f);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Words(Bar bar, RectTransform canvas, RectTransform back)
        {
            // Not GetComponentInParent: that skips a canvas the game has hidden.
            var own = canvas.GetComponent<Canvas>();
            var root = own ? own.rootCanvas : null;
            var from = root ? root.transform : canvas.root;
            var found = from.GetComponentInChildren<TextMeshProUGUI>(true);
            var rect = Part("text", back, new Vector2(0.5f, 0f));
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, 2f);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (found)
            {
                text.font = found.font;
                text.fontSharedMaterial = found.fontSharedMaterial;
            }
            text.alignment = TextAlignmentOptions.Bottom;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            text.color = Color.white;
            bar.Text = text;
        }

        internal static void Pop(ModPlayer player, int percent)
        {
            if (!Bars.TryGetValue(player.NetworkId, out var bar)) return;
            bar.Popped = percent;
            bar.PopFrom = Time.time;
            if (_barBroken || _textBroken)
                ModNotify.Show(Plugin.Instance, player, ModNotifyPlace.UpperCenter, GooTexts.Pop(percent),
                               new ModNotifyOptions { Seconds = (float)GooPlan.PopupGap, Color = PopGreen });
        }

        internal static void Frame(float seconds)
        {
            if (Bars.Count == 0) return;
            foreach (var bar in Bars.Values)
            {
                float since = Time.time - bar.PopFrom;
                if (bar.Root)
                {
                    if (bar.On && bar.On.rect.size != bar.Size) Layout(bar);
                    bar.Shown = Mathf.MoveTowards(bar.Shown, (float)GooClean.Ledger.Progress, seconds / 0.3f);
                    bar.Fill.sizeDelta = new Vector2(bar.Width * bar.Shown, bar.Fill.sizeDelta.y);
                    bar.Paint.color = since < 0.3f ? Color.Lerp(Color.white, Green, since / 0.3f) : Green;
                }
                if (bar.Text)
                    try { Write(bar, since); }
                    catch (Exception e)
                    {
                        _textBroken = true;
                        bar.Text = null;
                        Plugin.Write.LogWarning("no text on the goo clean-up bar, notices instead: " + e);
                    }
                if ((_barBroken || _textBroken) && since >= GooPlan.PopupGap && Time.time >= bar.Told)
                {
                    bar.Told = Time.time + 2f;
                    int percent = GooClean.Ledger.Percent, full = percent / 10;
                    ModNotify.Show(Plugin.Instance, bar.Player, ModNotifyPlace.UpperCenter,
                                   $"{GooTexts.Bar} [{new string('#', full)}{new string('-', 10 - full)}] {percent}%",
                                   new ModNotifyOptions { Seconds = 2.5f });
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Write(Bar bar, float since)
        {
            // Hidden with the game's UI: nothing is marked, so it is written once the UI is back.
            if (!bar.Text.gameObject.activeInHierarchy) return;
            bool popped = since < GooPlan.PopupGap, growing = since < 0.3f;
            int percent = GooClean.Ledger.Percent;
            // One more write after the pop's 0.3 s leaves it at its own size.
            if (!growing && bar.Settled && popped == bar.Popping && percent == bar.Percent) return;
            var text = (TextMeshProUGUI)bar.Text;
            text.text = popped ? GooTexts.Pop(bar.Popped) : $"{GooTexts.Bar} {percent}%";
            text.color = popped ? PopGreen : Color.white;
            text.outlineColor = new Color32(0, 0, 0, 255);
            text.outlineWidth = 0.22f;
            float scale = popped ? Mathf.Lerp(1.4f, 1f, since / 0.3f) : 1f;
            text.rectTransform.localScale = new Vector3(scale, scale, 1f);
            bar.Percent = percent;
            bar.Popping = popped;
            bar.Settled = !growing;
        }

        /// <summary>The bars go, without a word.</summary>
        internal static void Drop()
        {
            foreach (var bar in Bars.Values)
                if (bar.Root) Object.Destroy(bar.Root);
            Bars.Clear();
        }

        /// <summary>The world is going, and its canvases with it.</summary>
        internal static void Forget() => Bars.Clear();
    }
}
