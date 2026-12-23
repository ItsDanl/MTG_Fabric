using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    /// <summary>
    /// Between the menu and a game: waiting, and what went wrong. One slab in the hall with a title, a sentence and the
    /// ways on. Technical details stay folded away behind a button.
    /// </summary>
    public sealed class StatusScreen
    {
        const float Width = 960, Pad = 48;
        readonly RectTransform slab, words, buttons, detailBox, rule;
        readonly TextMeshProUGUI title, message, details;
        readonly GameObject busy, tips;
        readonly ScrollRect detailScroll;
        Button more, inDetails;

        public RectTransform Root { get; }
        public bool Visible => Root.gameObject.activeSelf;
        /// <summary>It tells of a problem, not of something being waited for.</summary>
        public bool IsProblem { get; private set; }

        public StatusScreen(Transform canvas)
        {
            Root = Stage.Layer(Ui.Stretch(Ui.Panel(canvas, "Status", Theme.Hex("#0B0C0B")).rectTransform), 84); // nothing of the table shows over it
            Root.gameObject.AddComponent<HallBehind>().Add(Root);

            slab = MenuScreen.Slab(Root, "Message");
            slab.anchorMin = slab.anchorMax = slab.pivot = new Vector2(.5f, .5f);
            slab.sizeDelta = new Vector2(Width, 400);
            words = Ui.Stretch(Ui.Rect(slab, "Words"));
            title = Flat.Title(words, "", 46, TextAlignmentOptions.MidlineLeft, "Status title");
            title.enableAutoSizing = true;
            title.fontSizeMin = 28;
            title.fontSizeMax = 46;
            Flat.Across(title, 34, 64, Pad, Pad);
            rule = Flat.Rule(words, 118, Width - 2 * Pad);
            message = Ui.Text(words, "", 25, Flat.Dim, TextAlignmentOptions.TopLeft, "Status message");
            message.richText = message.parseCtrlCharacters = false; // may hold a host's or the system's own words

            var pips = Ui.Rect(words, "Busy");
            Flat.Across(pips, 150, 64);
            pips.gameObject.AddComponent<ManaPulse>().Build(pips);
            busy = pips.gameObject;

            detailBox = Ui.Panel(slab, "Details", Flat.Side, false).rectTransform;
            var list = Ui.ScrollList(detailBox, "Log", out detailScroll);
            Ui.Stretch((RectTransform)detailScroll.transform, 16, 12, 12, 12);
            list.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(4, 24, 24, 4);
            var cut = detailScroll.GetComponent<RectMask2D>(); // a line cut by the top edge fades out
            cut.softness = new Vector2Int(0, 48);
            cut.padding = new Vector4(0, -48, 0, 0);
            details = Ui.Text(list, "", 18, Flat.Dim, TextAlignmentOptions.TopLeft, "Log text");
            details.richText = details.parseCtrlCharacters = false;

            buttons = Ui.Rect(slab, "Buttons");
            Flat.AcrossBottom(buttons, 34, 76, Pad, Pad);
            var row = Ui.HRow(buttons, 16, 0, TextAnchor.MiddleRight);
            row.childForceExpandHeight = false;

            var band = Ui.Panel(Root, "Tip band", new Color(.04f, .05f, .046f, .92f), false).rectTransform;
            Ui.Anchor(band, 0, 0, 1, 0);
            band.offsetMax = new Vector2(0, 64);
            tips = band.gameObject;
            var tip = Ui.Text(band, "", 22, Flat.Ivory, TextAlignmentOptions.Center, "Tip");
            Ui.Stretch(tip.rectTransform, 40, 0, 40, 0);
            tip.gameObject.AddComponent<TipCycler>();
            Root.gameObject.SetActive(false);
        }

        /// <summary>Something is being waited for.</summary>
        public void Wait(string what, string about = "") => Show(what, about, null, false);

        /// <summary>Something went wrong. <paramref name="log"/> is only shown to who asks for it.</summary>
        public void Problem(string what, string about, string log = null) => Show(what, about, log, true);

        void Show(string what, string about, string log, bool problem)
        {
            IsProblem = problem;
            Root.gameObject.SetActive(true);
            Root.SetAsLastSibling();
            title.text = what;
            message.text = about ?? "";
            busy.SetActive(!problem);
            tips.SetActive(!problem);
            title.alignment = problem ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
            message.alignment = problem ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Top;
            // Waiting stands low, so the painting has the screen; a problem stands in the middle.
            slab.anchorMin = slab.anchorMax = slab.pivot = new Vector2(.5f, problem ? .5f : 0);
            slab.anchoredPosition = new Vector2(0, problem ? 0 : 112);
            details.text = LastLines(log?.Trim() ?? "", 80);
            detailBox.gameObject.SetActive(false);
            Ui.Clear(buttons);
            if (more != null) UnityEngine.Object.Destroy(more.gameObject);
            if (inDetails != null) UnityEngine.Object.Destroy(inDetails.gameObject);
            more = inDetails = null;
            Arrange();
            if (details.text.Length > 0) more = Action("Details", ToggleDetails, false, 160);
            if (more == null) return;
            AtLeft(more, 0, 160);
        }

        /// <summary>Looking into it is at the left, the ways on at the right.</summary>
        void AtLeft(Button b, float x, float width)
        {
            b.transform.SetParent(slab, false);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(Pad + x, 42);
            rt.sizeDelta = new Vector2(width, 60);
        }

        /// <summary>One more thing for whoever opens the details; without details it stands there at once.</summary>
        public void InDetails(string label, Action click)
        {
            inDetails = Action(label, click, false, 160);
            AtLeft(inDetails, more != null ? 176 : 0, 150);
            inDetails.gameObject.SetActive(more == null);
        }

        /// <summary>The end of a log says what happened; "Open logs" has all of it.</summary>
        static string LastLines(string log, int count)
        {
            var lines = log.Split('\n');
            return lines.Length <= count ? log : string.Join("\n", lines, lines.Length - count, count);
        }

        void ToggleDetails()
        {
            detailBox.gameObject.SetActive(!detailBox.gameObject.activeSelf);
            Ui.SetLabel(more, detailBox.gameObject.activeSelf ? "Hide details" : "Details");
            if (inDetails != null) inDetails.gameObject.SetActive(detailBox.gameObject.activeSelf);
            Arrange();
            if (!detailBox.gameObject.activeSelf) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(detailScroll.content); // it has no height before its first layout
            detailScroll.verticalNormalizedPosition = 0; // the last lines say what happened
        }

        void Arrange()
        {
            bool ways = buttons.childCount > 0, small = busy.activeSelf && !ways && message.text.Length == 0;
            float y = busy.activeSelf ? 232 : 156;
            float say = message.text.Length == 0 ? 0 : Mathf.Ceil(message.GetPreferredValues(message.text, Width - 2 * Pad, 0).y);
            Flat.Across(message, y, say, Pad, Pad);
            y += say + (say > 0 ? 28 : 0);
            if (detailBox.gameObject.activeSelf)
            {
                Flat.Across(detailBox, y, 360, Pad, Pad);
                y += 360 + 24;
            }
            // A few words stand in a small slab, but never one too narrow for them.
            float most = title.fontSizeMax / title.fontSize * title.GetPreferredValues(title.text, 9999, 0).x;
            float wide = small ? Mathf.Clamp(Mathf.Ceil(most) + 2 * Pad + 8, 620, Width) : Width;
            float across = wide - 2 * Pad;
            rule.sizeDelta = new Vector2(across, across * .08f);
            slab.sizeDelta = new Vector2(wide, y + (ways ? 34 + 76 + 6 : 12));
        }

        /// <summary>A way on. The main one always stands at the right end.</summary>
        public Button Action(string label, Action click, bool main, float width = 0)
        {
            var b = main ? Flat.Main(buttons, label, () => click(), label) : Flat.Quiet(buttons, label, () => click(), label);
            b.GetComponentInChildren<TextMeshProUGUI>().fontSize = main ? 30 : 22;
            Ui.Size(b, width > 0 ? width : main ? 280 : 170, main ? 76 : 60, 0, 0);
            foreach (Transform other in buttons)
                if (other.gameObject.activeSelf && other.name == "Main way") { other.SetAsLastSibling(); break; }
            if (main) { b.name = "Main way"; b.transform.SetAsLastSibling(); }
            Arrange();
            return b;
        }

        /// <summary>The five colours light up one after the other for as long as it takes.</summary>
        sealed class ManaPulse : MonoBehaviour
        {
            readonly List<TextMeshProUGUI> pips = new List<TextMeshProUGUI>();

            public void Build(RectTransform row)
            {
                string[] colours = { "W", "U", "B", "R", "G" };
                for (int i = 0; i < colours.Length; i++)
                {
                    float x = (i - 2) * 72;
                    var t = Ui.Text(row, Icons.ManaCost("{" + colours[i] + "}"), 40, Color.white, TextAlignmentOptions.Center, "Mana " + colours[i]);
                    t.textWrappingMode = TextWrappingModes.NoWrap;
                    t.overflowMode = TextOverflowModes.Overflow;
                    t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(.5f, .5f);
                    t.rectTransform.sizeDelta = new Vector2(56, 56);
                    t.rectTransform.anchoredPosition = new Vector2(x, 0);
                    pips.Add(t);
                }
            }

            void Update()
            {
                for (int i = 0; i < pips.Count; i++)
                {
                    float near = Mathf.Max(0, Mathf.Cos(Anim.Now * 2.6f - i * Mathf.PI * 2 / pips.Count));
                    near *= near;
                    pips[i].alpha = .55f + .45f * near;
                    pips[i].rectTransform.localScale = Vector3.one * (Anim.Reduced ? 1 : 1 + .14f * near);
                }
            }
        }

        /// <summary>The quiet end of the hall, kept in memory only while it is on screen.</summary>
        sealed class HallBehind : MonoBehaviour
        {
            HallSurface view;
            HallAir air;

            public void Add(RectTransform root)
            {
                view = HallSurface.Create(root, "Hall", MenuHall.NearLamps, new Rect(0, 0, 1, 1));
                air = HallAir.Create(view.transform, MenuHall.NearLamps, new[] { new Rect(0, 0, .1f, .1f) });
                Ui.Stretch(Ui.Panel(root, "Veil", new Color(.03f, .04f, .036f, .30f), false).rectTransform);
                PageAir.On(root);
            }

            void OnEnable()
            {
                if (view == null || view.Picture != null) return;
                view.Show(Flat.RawTexture("Menu/gate-empty", TextureWrapMode.Clamp), Flat.RawTexture("Menu/gate-empty-form", TextureWrapMode.Clamp));
                view.enabled = air.enabled = view.Picture != null;
            }

            void LateUpdate()
            {
                if (view == null) return;
                MenuHall.LookAround(Anim.Dt);
                // It fills the screen and shows its window on the right, above the slab.
                var room = ((RectTransform)view.transform.parent).rect.size;
                float high = Mathf.Max(room.y, room.x / MenuHall.Shape), wide = high * MenuHall.Shape;
                var rt = view.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, .5f);
                rt.sizeDelta = new Vector2(wide, high);
                rt.anchoredPosition = Vector2.zero;
            }

            void OnDisable()
            {
                if (view == null || view.Picture == null) return;
                Destroy(view.Picture);
                if (view.Form != null) Destroy(view.Form);
                view.Show(null, null);
                view.enabled = air.enabled = false;
            }
        }
    }
}
