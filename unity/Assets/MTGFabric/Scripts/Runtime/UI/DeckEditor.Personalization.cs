using System;
using System.Collections.Generic;
using MTGFabric.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MTGFabric.UI
{
    public sealed partial class DeckEditor
    {
        Button personalEntry, editorBack, deckScope, profileScope;
        GameObject[] personalHidden;
        RectTransform personalPage, personalDeck, personalProfile;
        ScrollRect deckScrollLook, profileScrollLook;
        bool showingProfile;
        readonly Image[] deckMatSamples = new Image[3];
        TextMeshProUGUI inheritedSleeveName, inheritedMatName;
        int personalInputFrame;
        bool directionHeld;
        internal bool PersonalPageOpen => IsVisible(personalPage);
        internal bool EditorModalOpen => IsVisible(leavePopup) || IsVisible(artPopup) || IsVisible(transferPopup);
        static bool IsVisible(Component surface) => surface != null && surface.gameObject.activeInHierarchy;
        bool PersonalInputBlocked() => EditorModalOpen || IsVisible(busy) || EscapeMenu.HasKeyboard ||
            PrintingPicker.IsOpen || CardDetails.IsOpen;


        void RestorePersonalScopeFocus()
        {
            personalInputFrame=Time.frameCount;
            if (EventSystem.current != null) (showingProfile ? profileScope : deckScope).Select();
        }

        void TogglePersonalPage()
        {
            if (deck == null || PersonalInputBlocked()) return;
            if (PersonalPageOpen) { ClosePersonalPage(true); return; }
            if (personalPage == null) BuildPersonalPage();
            // Mark the page open before disabling panes: hover-exit can call ShowPreview.
            personalPage.gameObject.SetActive(true);
            foreach (var item in personalHidden) item.SetActive(false);
            personalPage.SetAsLastSibling();
            Ui.SetLabel(personalEntry, "Back to cards");
            Ui.SetLabel(editorBack, "Leave editor");
            ChangeScope(false);
            RefreshSleeve();
            RefreshDeckPlaymat();
            PaintAppearanceSamples();
        }

        void ClosePersonalPage(bool restore)
        {
            if (personalPage == null || !personalPage.gameObject.activeSelf) return;
            personalPage.gameObject.SetActive(false);
            if (personalHidden != null)
                foreach (var item in personalHidden)
                    if (inspectorPane == null || item != inspectorPane.gameObject) item.SetActive(true);
            if (deck != null)
                SyncWorkspace(deck.Commanders.Count == 0 && deck.Main.Count == 0, preview != null && preview.enabled);
            Ui.SetLabel(personalEntry, "Personalize");
            Ui.SetLabel(editorBack, "Back");
            personalInputFrame=Time.frameCount;
            if (restore && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(personalEntry.gameObject);
        }

        const string SharedHelp = "In multiplayer Commander, compatible players can see your seat accent, badge and face-down sleeve unless they hide cosmetics in Display.";
        void BuildPersonalPage()
        {
            personalPage = Ui.Panel(root, "Deck personalization", Theme.Background).rectTransform;
            Ui.Stretch(personalPage, 0,0,0,70);
            var sheet = PopupSurface.Style(Ui.Panel(personalPage, "Appearance workbench", Theme.Panel)).rectTransform;
            Ui.Anchor(sheet,.06f,.025f,.94f,.975f);
            var title = Ui.Text(sheet,"Personalize your deck",38,Theme.Text,TextAlignmentOptions.MidlineLeft,"Title");
            if (Theme.Display != null) title.font = Theme.Display;
            var head = Ui.Anchor(title.rectTransform,0,1,1,1);
            head.offsetMin = new Vector2(32,-66); head.offsetMax = new Vector2(-32,-10);
            var visibility = Ui.Text(sheet,SharedHelp,22,Theme.TextDim,TextAlignmentOptions.MidlineLeft,"Shared appearance");
            var callout = Ui.Anchor(visibility.rectTransform,0,1,1,1);
            callout.offsetMin = new Vector2(32,-116); callout.offsetMax = new Vector2(-32,-66);

            var tabs = Ui.Anchor(Ui.Rect(sheet,"Appearance scope"),0,1,1,1);
            tabs.offsetMin=new Vector2(32,-180); tabs.offsetMax=new Vector2(-32,-122);
            Ui.HRow(tabs,10,0);
            deckScope=Ui.Button(tabs,"This deck",()=>ChangeScope(false),20,"This deck");
            profileScope=Ui.Button(tabs,"Profile defaults",()=>ChangeScope(true),20,"Profile defaults");
            Ui.Size(deckScope,225,52); Ui.Size(profileScope,290,52);

            RectTransform Area(string name, out RectTransform body, out ScrollRect scroll)
            {
                var list=Ui.ScrollList(sheet,name,out scroll);
                body=scroll.viewport;
                Ui.Stretch(body,26,18,26,188);
                var col=list.GetComponent<VerticalLayoutGroup>(); col.spacing=12; col.childForceExpandHeight=false;
                col.padding=new RectOffset(7,7,5,15);
                return list;
            }
            void Copy(RectTransform parent,string s)
            {
                var t=Ui.Text(parent,s,22,Theme.Text,TextAlignmentOptions.MidlineLeft);
                Ui.Size(t,-1,48);
            }
            var d=Area("Deck looks",out personalDeck,out deckScrollLook);
            Copy(d,"Follow your profile defaults, or choose a design just for this deck.");
            BuildDeckSleeve(d);
            DressDeckSleeves();
            BuildDeckPlaymat(d);
            DressDeckMats();
            // Deck-name changes refresh sleeve availability before this listener.
            nameInput.onValueChanged.AddListener(_ => { if (PersonalPageOpen) PaintAppearanceSamples(); });
            var saveRow=Ui.Rect(d,"Save deck appearance controls");
            Ui.Size(saveRow,-1,68); Ui.HRow(saveRow,20,0);
            var saveHere=Ui.Primary(Ui.Button(saveRow,"Save deck",()=>
            {
                if (PersonalPageOpen && !showingProfile && !PersonalInputBlocked())
                {
                    Save();
                    PaintAppearanceSamples();
                }
            },19));
            Ui.Size(saveHere,218,55);
            var saveEffect=Ui.Text(saveRow,"Applies your deck look and saves unsaved cards or name changes.",
                21,Theme.TextDim,TextAlignmentOptions.MidlineLeft,"Save behavior");
            Ui.Size(saveEffect,-1,58,1);
            var p=Area("Default looks",out personalProfile,out profileScrollLook);
            Copy(p,"Changes here save immediately. Decks using profile defaults update with them. Your badge applies to every deck.");
            RectTransform Row(string name,float height)
            {
                var rt=Ui.Round(Ui.Panel(p,name,Theme.PanelLight)).rectTransform;
                Ui.Size(rt,-1,height);
                CommanderUiMaterial.Apply(rt.GetComponent<Image>());
                return rt;
            }
            void UpdateMat() { RefreshDeckPlaymat(); PaintAppearanceSamples(); }
            void UpdateSleeve() { RefreshSleeve(); PaintAppearanceSamples(); }
            var sleeves = Row("Your library sleeve",214);
            CommanderSleeveRow.Bind(sleeves,Preferences.SleeveProfile,UpdateSleeve);
            PolishProfileRow(sleeves);
            var mat=Row("Commander tabletop",196);
            mat.gameObject.AddComponent<CommanderBackdropRow>().Bind(Preferences.BackdropProfile,null,null,UpdateMat);
            PolishProfileRow(mat);
            var badge=Row("Hero badge icon",156);
            CommanderHeroIconRow.Bind(badge,Preferences.HeroIconProfile,null);
            PolishProfileRow(badge);
            // Show the identical seat plate in both tiles; only the real equipped pin differs.
            foreach (var b in badge.GetComponentsInChildren<Button>(true))
            {
                var seat=b.transform.Find("Preview") as RectTransform;
                if (seat!=null) seat.localScale=new Vector3(1.85f,1.85f,1);
            }
            foreach (var b in mat.GetComponentsInChildren<Button>(true))
            {
                var art=b.transform.Find("Preview")?.GetComponent<Image>();
                if (art!=null) CropMat(art);
            }
        }

        // Crop only the pictured material; the choice, label and hit target stay outside the mask.
        static void CropMat(Image art)
        {
            var crop=Ui.Rect(art.transform.parent,"Material window");
            Ui.Stretch(crop,9,40,9,8);
            crop.gameObject.AddComponent<RectMask2D>();
            art.rectTransform.SetParent(crop,false);
            Ui.Stretch(art.rectTransform);
            var fit=art.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode=AspectRatioFitter.AspectMode.EnvelopeParent;
            FitMat(art);
        }

        static void FitMat(Image art)
        {
            if (art.sprite==null) return;
            var r=art.sprite.rect;
            if (r.height>0) art.GetComponent<AspectRatioFitter>().aspectRatio=r.width/r.height;
        }

        static TextMeshProUGUI ProfileLegend(Button button, TextMeshProUGUI label)
        {
            Ui.Size(button,0,96,1);
            label.rectTransform.offsetMin=new Vector2(4,48);
            label.rectTransform.offsetMax=new Vector2(-4,86);
            var t=Ui.Text(button.transform,"",20,Theme.Text,TextAlignmentOptions.Midline,"Inherited source");
            t.raycastTarget=false;
            t.enableAutoSizing=true;
            t.fontSizeMin=16; t.fontSizeMax=20;
            var rt=Ui.Anchor(t.rectTransform,0,0,1,0);
            rt.offsetMin=new Vector2(4,19); rt.offsetMax=new Vector2(-4,49);
            return t;
        }

        static void PaintProfileDefault(Button button, TextMeshProUGUI legend, string current)
        {
            var label=button.GetComponentInChildren<TextMeshProUGUI>();
            bool active=button.IsInteractable() && label.fontStyle==FontStyles.Bold;
            label.text=active ? "Using profile default" : "Use profile default";
            legend.text=current==null ? "Preview unavailable" : "Currently "+current;
            legend.color=button.IsInteractable() ? Theme.Text : Theme.TextDim;
        }

        void DressDeckSleeves()
        {
            var choices = sleeveButtons[0].transform.parent as RectTransform;
            var card = choices.parent.parent as RectTransform;
            Ui.Size(card,-1,220);
            CommanderUiMaterial.Apply(card.GetComponent<Image>());
            Ui.Size(sleeveHint,-1,38);
            sleeveHint.fontSize=22;
            Ui.Size(choices,-1,159);
            choices.GetComponent<HorizontalLayoutGroup>().childForceExpandHeight=false;
            for (int i=0;i<sleeveButtons.Length;i++)
            {
                var button=sleeveButtons[i];
                Ui.Size(button,0,155,1);
                var label=button.GetComponentInChildren<TextMeshProUGUI>();
                label.enableAutoSizing=true; label.fontSizeMin=15; label.fontSizeMax=21;
                Ui.Anchor(label.rectTransform,0,0,1,0);
                label.rectTransform.offsetMin=new Vector2(6,4);
                label.rectTransform.offsetMax=new Vector2(-6,42);
                if (i==0) inheritedSleeveName=ProfileLegend(button,label);
                else
                {
                    var sample=button.transform.Find("Sleeve swatch").GetComponent<Image>();
                    sample.preserveAspect=true;
                    Ui.Stretch(sample.rectTransform,12,46,12,9);
                }
                button.onClick.AddListener(PaintAppearanceSamples);
            }
        }

        void DressDeckMats()
        {
            var choices=playmatButtons[0].transform.parent as RectTransform;
            var card=choices.parent.parent as RectTransform;
            Ui.Size(card,-1,262);
            CommanderUiMaterial.Apply(card.GetComponent<Image>());
            var heading=choices.parent.GetChild(0).GetComponent<TextMeshProUGUI>();
            heading.text="Tabletop";
            heading.characterSpacing=0;
            heading.fontStyle=FontStyles.Bold;
            heading.fontSize=23;
            Ui.Size(heading,-1,29);
            playmatHint.fontSize=21;
            Ui.Size(playmatHint,-1,54);
            Ui.Size(choices,-1,154);
            choices.GetComponent<HorizontalLayoutGroup>().childForceExpandHeight=false;
            for (int i=0;i<playmatButtons.Length;i++)
            {
                var button=playmatButtons[i];
                Ui.Size(button,0,150,1);
                var label=button.GetComponentInChildren<TextMeshProUGUI>();
                label.enableAutoSizing=true; label.fontSizeMin=16; label.fontSizeMax=21;
                Ui.Anchor(label.rectTransform,0,0,1,0);
                label.rectTransform.offsetMin=new Vector2(6,4);
                label.rectTransform.offsetMax=new Vector2(-6,37);
                if (i==0) inheritedMatName=ProfileLegend(button,label);
                else
                {
                    var sample=deckMatSamples[i]=Ui.Panel(button.transform,"Tabletop preview",Color.white,false);
                    sample.preserveAspect=true;
                    CropMat(sample);
                }
                button.onClick.AddListener(PaintAppearanceSamples);
            }
        }

        static void PolishProfileRow(RectTransform row)
        {
            var buttons=row.GetComponentsInChildren<Button>(true);
            foreach (var t in row.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (t.transform.parent!=row) continue;
                var rt=t.rectTransform;
                rt.anchorMax=new Vector2(.34f,rt.anchorMax.y);
                if (t.name=="Scope") t.fontSize=21;
            }
            int column=0;
            foreach (var b in buttons)
            {
                var frame=(RectTransform)b.transform;
                float span=.66f/buttons.Length;
                frame.anchorMin=new Vector2(.34f+column*span,0);
                frame.anchorMax=new Vector2(.34f+(++column)*span,1);
                var label=b.transform.Find("Label")?.GetComponent<TextMeshProUGUI>();
                if (label==null) continue;
                label.enableAutoSizing=true;
                label.fontSizeMin=16;
                label.fontSizeMax=21;
                label.fontSize=21;
            }
        }

        // Preview only built-in cosmetics; the profile action is a relationship, not a copy.
        void PaintAppearanceSamples()
        {
            if (inheritedSleeveName!=null)
            {
                var sleeve=Preferences.SleeveProfile.Selected;
                PaintProfileDefault(sleeveButtons[0],inheritedSleeveName,CommanderSleeveChoice.Label(sleeve));
            }
            if (inheritedMatName==null) return;
            var stone=CommanderTableSurface.Stone;
            var astral=CommanderTableSurface.Astral;
            var id=CommanderBackdropChoice.Effective(Preferences.BackdropProfile.Selected,stone!=null,astral!=null);
            PaintProfileDefault(playmatButtons[0],inheritedMatName,id==CommanderBackdropChoice.Astral ? "Astral"
                : id==CommanderBackdropChoice.Stone ? "Stone" : null);
            deckMatSamples[1].sprite=stone;
            deckMatSamples[2].sprite=stone!=null ? astral : null;
            for (int i=1;i<deckMatSamples.Length;i++)
            {
                var sample=deckMatSamples[i];
                sample.enabled=sample.sprite!=null;
                FitMat(sample);
            }
        }

        void ChangeScope(bool profile)
        {
            if (!PersonalPageOpen || PersonalInputBlocked()) return;
            showingProfile=profile;
            personalDeck.gameObject.SetActive(!profile);
            personalProfile.gameObject.SetActive(profile);
            void Tab(Button tab, string caption, bool active)
            {
                PopupSurface.Action(tab,false);
                tab.GetComponent<Image>().color=active ? Theme.Hex("#304958") : Theme.Hex("#192831");
                var label=tab.GetComponentInChildren<TextMeshProUGUI>();
                label.color=active ? Theme.Hex("#E6C992") : Theme.TextDim;
                Ui.SetLabel(tab,active ? "✓  "+caption : caption);
            }
            Tab(deckScope,"This deck",!profile);
            Tab(profileScope,"Profile defaults",profile);
            PaintAppearanceSamples();
            RestorePersonalScopeFocus();
        }

        // The app disables uGUI navigation globally. Route only focused editor actions here;
        // never intercept text fields, input behind another overlay, or unrelated menu controls.
        bool ReadPersonalNavigation(out bool backwards, out bool submit)
        {
            bool tab=Input.GetKeyDown(KeyCode.Tab);
            float x=Input.GetAxisRaw("Horizontal"), y=Input.GetAxisRaw("Vertical");
            bool axis=Mathf.Max(Mathf.Abs(x),Mathf.Abs(y))>.65f;
            bool moving=tab || (axis && !directionHeld);
            directionHeld=axis;
            backwards=tab ? Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)
                : Mathf.Abs(x)>=Mathf.Abs(y) ? x<0 : y>0;
            submit=!moving && Input.GetButtonDown("Submit");
            return moving;
        }

        bool CanRoutePersonalNavigation() => Application.isFocused && !PersonalInputBlocked() &&
            !Ui.Typing() && string.IsNullOrEmpty(Input.compositionString) &&
            EventSystem.current != null && !EventSystem.current.sendNavigationEvents;

        bool TickPersonalEntry()
        {
            if (deck == null || !CanRoutePersonalNavigation()) return false;
            bool move=ReadPersonalNavigation(out _,out bool submit);
            if (Time.frameCount == personalInputFrame) return move || submit;
            var es=EventSystem.current;
            var current=es.currentSelectedGameObject;
            if (move && personalEntry.IsInteractable() && current != personalEntry.gameObject)
            {
                personalEntry.Select();
                return true;
            }
            if (!move && submit && current == personalEntry.gameObject && personalEntry.IsInteractable())
            {
                TogglePersonalPage();
                return true;
            }
            return false;
        }

        void TickPersonalPage()
        {
            if (!CanRoutePersonalNavigation()) return;
            if (Input.GetButtonDown("Cancel")) { ClosePersonalPage(true); return; }
            bool move=ReadPersonalNavigation(out bool reverse,out bool submit);
            if (Time.frameCount == personalInputFrame || (!move && !submit)) return;
            var es=EventSystem.current;
            var current=es.currentSelectedGameObject;
            var button=current != null ? current.GetComponent<Button>() : null;
            var valid=new List<Button> { editorBack, personalEntry };
            foreach (var b in personalPage.GetComponentsInChildren<Button>(false))
                if (b.isActiveAndEnabled && b.IsInteractable()) valid.Add(b);
            int index=valid.IndexOf(button);
            if (index<0)
            {
                (showingProfile ? profileScope : deckScope).Select();
                return; // restoring focus never submits a choice
            }
            if (!move) { ExecuteEvents.Execute(current,new BaseEventData(es),ExecuteEvents.submitHandler); return; }
            var next=valid[(index+(reverse ? -1 : 1)+valid.Count)%valid.Count];
            next.Select();
            var scroll=showingProfile ? profileScrollLook : deckScrollLook;
            if (!next.transform.IsChildOf(scroll.content)) return;
            var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport,next.transform);
            float max=scroll.content.rect.height-scroll.viewport.rect.height;
            if (max<=0) return;
            float delta=bounds.max.y>scroll.viewport.rect.yMax ? bounds.max.y-scroll.viewport.rect.yMax
                : bounds.min.y<scroll.viewport.rect.yMin ? bounds.min.y-scroll.viewport.rect.yMin : 0;
            if (Mathf.Abs(delta)>.1f) { scroll.StopMovement(); scroll.verticalNormalizedPosition=Mathf.Clamp01(scroll.verticalNormalizedPosition+delta/max); }
        }
    }
}
