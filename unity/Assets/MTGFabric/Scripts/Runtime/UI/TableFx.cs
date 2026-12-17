using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Coin flips and dice rolls, shown over the middle of the table for every player (Forge sends them as they
    /// happen; the game waits a moment so the result is seen). Never blocks clicks; each fades away by itself.
    ///   Coin: flicked up ("coinflip" sound), spins, lands ("coinland") on a crown (heads) or a shield (tails).
    ///   Dice: each die tumbles in with its faces rolling ("dice" sound), then settles on its result; several dice
    ///   show their total.
    /// </summary>
    public sealed class TableFx : MonoBehaviour
    {
        public static void Coin(RectTransform layer, bool heads, string who)
        {
            var fx = Make(layer, "Coin Flip");
            fx.StartCoroutine(fx.CoinRoutine(heads, who));
        }

        public static void Dice(RectTransform layer, int sides, IList<int> results)
        {
            var fx = Make(layer, "Dice Roll");
            fx.StartCoroutine(fx.DiceRoutine(sides, results));
        }

        static TableFx Make(RectTransform layer, string name)
        {
            var rt = Ui.Rect(layer, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.56f);
            rt.sizeDelta = Vector2.zero;
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            rt.SetAsLastSibling();
            // Above choice dialogs (a roll's result is often followed at once by a choice), below the Esc menu.
            Stage.Layer(rt, FxLayer);
            // A new flip or roll replaces the one still showing, so a streak of flips never piles up.
            if (current != null) Destroy(current.gameObject);
            return current = rt.gameObject.AddComponent<TableFx>();
        }

        const int FxLayer = 80;
        static TableFx current;

        static readonly Color Ivory = new Color(0.96f, 0.93f, 0.86f), Ink = new Color(0.12f, 0.1f, 0.08f);

        IEnumerator CoinRoutine(bool heads, string who)
        {
            var root = (RectTransform)transform;
            const float size = 130;
            var shadow = Ui.Panel(root, "Shadow", new Color(0, 0, 0, 0.45f), false);
            shadow.sprite = Theme.Circle;
            shadow.rectTransform.sizeDelta = new Vector2(size * 0.9f, size * 0.28f);
            shadow.rectTransform.anchoredPosition = new Vector2(0, -size * 0.6f);
            var coin = Ui.Panel(root, "Coin", Theme.Gold, false);
            coin.sprite = Theme.Circle;
            var crt = coin.rectTransform;
            crt.sizeDelta = new Vector2(size, size);
            var rim = coin.gameObject.AddComponent<Outline>();
            rim.effectColor = Theme.GoldDeep;
            rim.effectDistance = new Vector2(3, -3);
            var face = Ui.Text(crt, "", 64, Theme.GoldDeep, TextAlignmentOptions.Center);
            Ui.Stretch(face.rectTransform);
            face.raycastTarget = false;
            var label = Ui.Text(root, "", 30, Color.white, TextAlignmentOptions.Center);
            label.rectTransform.sizeDelta = new Vector2(700, 50);
            label.rectTransform.anchoredPosition = new Vector2(0, -size * 0.95f);
            if (Theme.Display != null) label.font = Theme.Display;
            label.alpha = 0;

            string headsFace = Icons.Game(Icons.Crown), tailsFace = Icons.Game(Icons.Shield);
            Sfx.Play("coinflip");
            const float air = 1.0f, height = 190, turns = 6.5f;
            for (float t = 0; t < air; t += Anim.Dt)
            {
                float k = t / air;
                crt.anchoredPosition = new Vector2(0, 4 * height * k * (1 - k));
                // Spinning end over end: the coin's height is |cos| of its turn; which face shows flips each half turn.
                float angle = k * turns * Mathf.PI * 2 + (heads ? 0 : Mathf.PI);
                float c = Mathf.Cos(angle);
                crt.localScale = new Vector3(1, Mathf.Max(0.06f, Mathf.Abs(c)), 1);
                face.text = c >= 0 ? headsFace : tailsFace;
                shadow.rectTransform.localScale = Vector3.one * (1 - 0.5f * 4 * k * (1 - k));
                yield return null;
            }
            crt.anchoredPosition = Vector2.zero;
            crt.localScale = Vector3.one;
            face.text = heads ? headsFace : tailsFace;
            Sfx.Play("coinland");
            Juice.Punch(crt, 0.22f);
            label.text = (string.IsNullOrEmpty(who) ? "" : who + " flipped ") + (heads ? "<color=#E8B85A>heads</color>" : "<color=#E8B85A>tails</color>");
            if (string.IsNullOrEmpty(who)) label.text = heads ? "Heads" : "Tails";
            for (float t = 0; t < 0.25f; t += Anim.Dt) { label.alpha = t / 0.25f; yield return null; }
            label.alpha = 1;
            yield return FadeOut(1.3f);
        }

        IEnumerator DiceRoutine(int sides, IList<int> results)
        {
            var root = (RectTransform)transform;
            int shown = Mathf.Min(results.Count, 8);
            if (shown == 0) { Destroy(gameObject); yield break; }
            const float size = 96, gap = 22;
            float width = shown * size + (shown - 1) * gap;
            var dice = new List<(RectTransform rt, TextMeshProUGUI number, float spin, Vector2 from, Vector2 to)>();
            for (int i = 0; i < shown; i++)
            {
                var die = Ui.Panel(root, "Die " + (i + 1), Ivory, false);
                Ui.Round(die);
                die.pixelsPerUnitMultiplier = 0.6f; // rounder corners
                var rt = die.rectTransform;
                rt.sizeDelta = new Vector2(size, size);
                var edge = die.gameObject.AddComponent<Outline>();
                edge.effectColor = new Color(0, 0, 0, 0.55f);
                edge.effectDistance = new Vector2(3, -4);
                var number = Ui.Text(rt, "?", 50, Ink, TextAlignmentOptions.Center);
                Ui.Stretch(number.rectTransform, 0, 8, 0, 0);
                number.fontStyle = FontStyles.Bold;
                number.raycastTarget = false;
                var tag = Ui.Text(rt, "d" + sides, 14, new Color(Ink.r, Ink.g, Ink.b, 0.6f), TextAlignmentOptions.Bottom);
                Ui.Stretch(tag.rectTransform, 0, 4, 0, 0);
                tag.raycastTarget = false;
                var to = new Vector2(-width / 2 + size / 2 + i * (size + gap), 0);
                var from = new Vector2(to.x * 0.4f - 260 + Random.Range(-60, 60), -320 + Random.Range(-40, 40));
                dice.Add((rt, number, Random.Range(540f, 900f) * (Random.value < 0.5f ? -1 : 1), from, to));
            }
            var total = Ui.Text(root, "", 26, Color.white, TextAlignmentOptions.Center);
            total.rectTransform.sizeDelta = new Vector2(600, 44);
            total.rectTransform.anchoredPosition = new Vector2(0, -size * 0.95f);
            if (Theme.Display != null) total.font = Theme.Display;
            total.alpha = 0;

            Sfx.Play("dice");
            const float roll = 0.95f;
            float nextFace = 0;
            for (float t = 0; t < roll; t += Anim.Dt)
            {
                float k = t / roll, ease = 1 - (1 - k) * (1 - k) * (1 - k);
                bool change = t >= nextFace;
                if (change) nextFace = t + Mathf.Lerp(0.04f, 0.16f, k); // the faces slow down as the dice settle
                foreach (var d in dice)
                {
                    // Tumbling in on a low bounce: across the felt, a hop, then still.
                    var p = Vector2.Lerp(d.from, d.to, ease);
                    p.y += Mathf.Abs(Mathf.Sin(k * Mathf.PI * 2.5f)) * 70 * (1 - k);
                    d.rt.anchoredPosition = p;
                    d.rt.localRotation = Quaternion.Euler(0, 0, d.spin * (1 - ease));
                    if (change) d.number.text = Random.Range(1, Mathf.Max(2, sides) + 1).ToString();
                }
                yield return null;
            }
            int sum = 0;
            for (int i = 0; i < dice.Count; i++)
            {
                var d = dice[i];
                d.rt.anchoredPosition = d.to;
                d.rt.localRotation = Quaternion.identity;
                d.number.text = results[i].ToString();
                d.number.color = results[i] == sides ? Theme.GoldDeep : Ink; // a top roll in gold
                Juice.Punch(d.rt, 0.18f);
                var glow = Ui.Glow(d.rt, Theme.Gold, 18);
                glow.color = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, results[i] == sides ? 0.7f : 0.3f);
            }
            foreach (int r in results) sum += r;
            if (results.Count > 1)
            {
                total.text = "Total <color=#E8B85A>" + sum + "</color>" + (results.Count > shown ? "  <size=70%>(" + results.Count + " dice)</size>" : "");
                for (float t = 0; t < 0.25f; t += Anim.Dt) { total.alpha = t / 0.25f; yield return null; }
                total.alpha = 1;
            }
            yield return FadeOut(1.4f);
        }

        IEnumerator FadeOut(float hold)
        {
            yield return Anim.Wait(hold);
            var group = GetComponent<CanvasGroup>();
            for (float t = 0; t < 0.4f; t += Anim.Dt) { group.alpha = 1 - t / 0.4f; yield return null; }
            Destroy(gameObject);
        }
    }
}

namespace MTGFabric.UI
{
    /// <summary>
    /// A milled card: it peels off the top of the library face down, flips over in flight and lands on the graveyard.
    /// Drawn over the table, never blocks clicks; several mills in a row fly one after another.
    /// </summary>
    public sealed class MillFlight : MonoBehaviour
    {
        System.Func<bool> commanderOwnerAlive;
        bool visualSuppressed;
        bool cuePlayed;

        internal static bool SkipVisual(bool previous, bool commander, bool reduced) =>
            previous || (commander && reduced);
        internal static bool CueDue(bool ownerAlive, bool alreadyPlayed) => ownerAlive && !alreadyPlayed;

        bool OwnerAlive => commanderOwnerAlive?.Invoke() ?? true;
        void ObserveMotion()
        {
            if (commanderOwnerAlive != null) visualSuppressed = SkipVisual(visualSuppressed, true, Anim.Reduced);
        }

        void PlayCue()
        {
            if (!CueDue(OwnerAlive, cuePlayed)) return;
            cuePlayed = true;
            Sfx.Play("draw");
        }

        public static void Spawn(RectTransform layer, MTGFabric.Protocol.CardState card, RectTransform from, RectTransform to,
            float delay, System.Func<bool> commanderOwnerAlive = null)
        {
            if (layer == null || from == null || to == null || card == null || commanderOwnerAlive?.Invoke() == false) return;
            var rt = Ui.Rect(layer, "Mill " + card.id);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0;
            var f = rt.gameObject.AddComponent<MillFlight>();
            f.commanderOwnerAlive = commanderOwnerAlive;
            f.StartCoroutine(f.Fly(card, from, to, delay));
        }

        System.Collections.IEnumerator Fly(MTGFabric.Protocol.CardState card, RectTransform from, RectTransform to, float delay)
        {
            ObserveMotion();
            if (delay > 0)
            {
                if (commanderOwnerAlive == null) yield return Anim.Wait(delay);
                else
                {
                    var wait = Anim.Wait(delay);
                    while (OwnerAlive && wait.MoveNext())
                    {
                        ObserveMotion();
                        yield return wait.Current;
                    }
                }
            }
            if (!OwnerAlive || from == null || to == null) { Destroy(gameObject); yield break; }
            ObserveMotion();
            if (visualSuppressed)
            {
                PlayCue();
                Destroy(gameObject);
                yield break;
            }
            var rt = (RectTransform)transform;
            // As big as the library pile it leaves (a pile on the table, or a small zone button).
            float height = Mathf.Max(from.rect.height, 90);
            float scale = height / CardWidget.BaseHeight;
            var back = Ui.Panel(rt, "Back", Color.white, false);
            back.sprite = TableArt.CardBack;
            back.rectTransform.sizeDelta = new Vector2(CardWidget.BaseWidth * scale, CardWidget.BaseHeight * scale);
            var face = CardWidget.Create(rt, card, MTGFabric.Game.CardHighlight.None, scale, _ => { }, _ => { });
            var frt = (RectTransform)face.transform;
            frt.anchorMin = frt.anchorMax = new Vector2(0.5f, 0.5f);
            frt.anchoredPosition = Vector2.zero;
            face.gameObject.SetActive(false);
            PlayCue();

            var group = GetComponent<CanvasGroup>();
            Vector3 a = from.TransformPoint(from.rect.center), b = to.TransformPoint(to.rect.center);
            const float time = 0.5f;
            for (float t = 0; t < time; t += Anim.Dt)
            {
                ObserveMotion();
                if (visualSuppressed || !OwnerAlive || to == null) break;
                b = to.TransformPoint(to.rect.center);
                float k = t / time, ease = 1 - (1 - k) * (1 - k);
                var p = Vector3.Lerp(a, b, ease);
                p.y += Mathf.Sin(k * Mathf.PI) * height * 0.35f * rt.lossyScale.y; // a small hop over the table
                rt.position = p;
                // Turns over halfway: the back narrows to nothing, the face widens out of it.
                float turn = Mathf.Abs(Mathf.Cos(k * Mathf.PI));
                bool showFace = k >= 0.5f;
                back.gameObject.SetActive(!showFace);
                face.gameObject.SetActive(showFace);
                rt.localScale = new Vector3(Mathf.Max(0.04f, turn), 1, 1) * Mathf.Lerp(1, 0.9f, k);
                rt.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(k * Mathf.PI) * -8);
                group.alpha = Mathf.Min(1, k * 6) * (k > 0.85f ? (1 - k) / 0.15f : 1);
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
