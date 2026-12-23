using System;
using System.Linq;
using MTGFabric.Protocol;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// The game's end: a sculpted eclipse (whole for a victory, broken for a defeat), the word, how every seat ended,
    /// and what to do next. The pictures are the slots Resources/Menu/victory and defeat.
    /// </summary>
    public static class ResultScreen
    {
        const float Width = 840, Pad = 48;

        /// <param name="line">One line under the word (who won, after how many turns); may be empty.</param>
        /// <param name="portrait">The card whose art stands for a seat (its commander), or null.</param>
        /// <returns>The row to put the buttons in.</returns>
        public static RectTransform Build(RectTransform root, GameOverMessage over, bool won, string line, string myName,
            Func<string, string> shortName, Func<string, string> portrait)
        {
            bool draw = over.draw;
            var seats = over.seats.Take(8).ToList();
            float rowHeight = seats.Count <= 4 ? 84 : 58, list = seats.Count * rowHeight;
            float height = 236 + list + 40 + 76 + Pad;

            var group = Ui.Rect(root, "Result");
            group.sizeDelta = new Vector2(1500, height);
            group.gameObject.AddComponent<FitWidth>().Wanted = 1580;

            var slab = MenuScreen.Slab(group, "Result slab");
            slab.anchorMin = slab.anchorMax = slab.pivot = new Vector2(1, .5f);
            slab.sizeDelta = new Vector2(Width, height);

            var emblem = Ui.Panel(group, "Emblem", won || !draw ? Color.white : new Color(.62f, .64f, .63f), false);
            emblem.sprite = Craft.Picture(won || draw ? "Menu/victory" : "Menu/defeat");
            emblem.enabled = emblem.sprite != null;
            emblem.preserveAspect = true;
            var e = emblem.rectTransform;
            e.anchorMin = e.anchorMax = new Vector2(0, .5f);
            e.anchoredPosition = new Vector2(330, 0);
            e.sizeDelta = new Vector2(640, 640);
            var rise = emblem.gameObject.AddComponent<Rise>();
            rise.Turn = won;
            if (won)
            {
                var shine = Ui.Rect(group, "Corona");
                shine.SetSiblingIndex(e.GetSiblingIndex());
                shine.anchorMin = shine.anchorMax = e.anchorMin;
                shine.anchoredPosition = e.anchoredPosition;
                shine.sizeDelta = e.sizeDelta;
                shine.gameObject.AddComponent<Corona>().raycastTarget = false;
                var dust = Ui.Rect(group, "Motes");
                Ui.Anchor(dust, 0, 0, .46f, 1);
                var motes = dust.gameObject.AddComponent<Motes>();
                motes.Count = 26;
                motes.Tint = new Color(1f, .9f, .7f, .55f);
            }

            var title = Flat.Title(slab, draw ? "Draw" : won ? "Victory" : "Defeat", 84, TextAlignmentOptions.MidlineLeft, "Verdict");
            title.overflowMode = TextOverflowModes.Overflow;
            Flat.Across(title, 34, 104, Pad, Pad);
            if (!string.IsNullOrEmpty(line))
                Flat.Across(Flat.Line(slab, line, 24, Flat.Dim, TextAlignmentOptions.MidlineLeft, "Result line"), 138, 34, Pad, Pad);
            Flat.Rule(slab, 204, Width - 2 * Pad);

            var standings = Ui.Rect(slab, "Result Standings");
            Flat.Across(standings.gameObject.AddComponent<CanvasGroup>(), 236, list, Pad, Pad);
            for (int i = 0; i < seats.Count; i++)
            {
                var s = seats[i];
                bool alive = !draw && !s.lost;
                var row = Ui.Rect(standings, "Standing");
                Flat.Across(row.gameObject.AddComponent<CanvasGroup>(), i * rowHeight, rowHeight);
                if (s.lost) row.GetComponent<CanvasGroup>().alpha = .8f;
                float face = rowHeight - 26;
                var holder = Ui.Rect(row, "Face");
                holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0, .5f);
                holder.sizeDelta = new Vector2(rowHeight, rowHeight);
                PlayerBanner.Portrait(holder, portrait(s.name), alive ? "ivory" : ProfileLook.Steel, face, new Vector2(0, -rowHeight / 2));
                var name = Flat.Line(row, s.name == myName ? "You" : shortName(s.name), 28, Flat.Ivory, TextAlignmentOptions.MidlineLeft, "Name");
                name.overflowMode = TextOverflowModes.Ellipsis;
                Ui.Stretch(name.rectTransform, rowHeight + 20, 0, 330, 0);
                var state = Flat.Line(row, alive ? "Won" : s.lost ? "Out" : "Draw", 24, alive ? Flat.Jade : Flat.Dim, TextAlignmentOptions.MidlineRight, "State");
                Ui.Stretch(state.rectTransform, 0, 0, 160, 0);
                var life = Flat.Line(row, s.life + " life", 24, Flat.Dim, TextAlignmentOptions.MidlineRight, "Life");
                Ui.Stretch(life.rectTransform);
                if (i == seats.Count - 1) continue;
                var under = Ui.Panel(row, "Line", Flat.Raised, false).rectTransform;
                Ui.Anchor(under, 0, 0, 1, 0);
                under.offsetMax = new Vector2(0, 1);
            }

            var buttons = Ui.Rect(slab, "Buttons");
            Ui.Anchor(buttons, 0, 0, 1, 0);
            buttons.offsetMin = new Vector2(Pad, Pad);
            buttons.offsetMax = new Vector2(-Pad, Pad + 76);
            Ui.HRow(buttons, 20, 0, TextAnchor.MiddleRight);
            return buttons;
        }

        public static void Answer(RectTransform row, string label, Action click, string name, bool main)
        {
            var b = main ? Flat.Main(row, label, () => click(), name) : Flat.Quiet(row, label, () => click(), name);
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = main ? 32 : 26;
            Ui.Size(b, main ? 300 : 180, 76, 0);
        }

        /// <summary>Shrinks the whole result on a squarer screen, so its emblem is never cut off.</summary>
        sealed class FitWidth : MonoBehaviour
        {
            public float Wanted;
            void LateUpdate()
            {
                float room = ((RectTransform)transform.parent).rect.width;
                transform.localScale = Vector3.one * Mathf.Min(1, room / Wanted);
            }
        }

        /// <summary>The light behind a victory's sun: it flares up as the emblem lands, and then its tongues lick and wander.</summary>
        [RequireComponent(typeof(CanvasRenderer))]
        sealed class Corona : MaskableGraphic
        {
            const int Around = 120, Rings = 10;
            const float Inner = .24f, Outer = .60f; // in widths of the emblem: from under its ring to past its rays
            float age;

            void Update()
            {
                if (Anim.Reduced && age > 1) return;
                age += Anim.Reduced ? 2 : Anim.Dt;
                SetVerticesDirty();
            }

            protected override void OnPopulateMesh(VertexHelper mesh)
            {
                mesh.Clear();
                float time = Anim.Reduced ? 0 : age, size = rectTransform.rect.width;
                float up = Mathf.Clamp01((age - .15f) / .5f), flare = up * (1 + .5f * Mathf.Exp(-3 * Mathf.Max(0, age - .65f)));
                for (int i = 0; i < Around; i++)
                {
                    float a = i * 2 * Mathf.PI / Around, x = Mathf.Cos(a), y = Mathf.Sin(a);
                    float broad = Mathf.PerlinNoise(20 + x * 1.6f + time * .10f, 20 + y * 1.6f - time * .07f);
                    float fine = Mathf.PerlinNoise(50 + x * 6 - time * .22f, 50 + y * 6 + time * .16f);
                    float tongue = Mathf.Clamp01(broad * .7f + fine * .6f - .2f), reach = Mathf.Lerp(.40f, Outer, tongue);
                    for (int k = 0; k <= Rings; k++)
                    {
                        float s = k / (float)Rings, r = Mathf.Lerp(Inner, reach, s) * size;
                        var v = UIVertex.simpleVert;
                        v.position = new Vector3(x * r, y * r);
                        v.color = new Color(1, Mathf.Lerp(.80f, .46f, s), Mathf.Lerp(.46f, .14f, s), Mathf.Clamp01((.45f + .4f * tongue) * flare * (1 - s) * (1 - s)));
                        mesh.AddVert(v);
                        if (k == 0) continue;
                        int n = i * (Rings + 1) + k, next = (i + 1) % Around * (Rings + 1) + k;
                        mesh.AddTriangle(n - 1, n, next);
                        mesh.AddTriangle(n - 1, next, next - 1);
                    }
                }
            }
        }

        /// <summary>The emblem comes forward and settles; a victory's rays keep turning very slowly.</summary>
        sealed class Rise : MonoBehaviour
        {
            public bool Turn;
            float age;
            void LateUpdate()
            {
                age += Anim.Dt;
                float t = Anim.Reduced ? 1 : Mathf.Clamp01(age / .7f), e = 1 - Mathf.Pow(1 - t, 4);
                transform.localScale = Vector3.one * Mathf.Lerp(Turn ? .7f : 1.12f, 1, e);
                var img = GetComponent<Image>();
                var c = img.color;
                c.a = Mathf.Clamp01(t * 2.5f);
                img.color = c;
            }
        }
    }
}
