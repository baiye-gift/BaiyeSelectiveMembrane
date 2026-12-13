using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Baiye.SelectiveMembrane.Core;

namespace Baiye.SelectiveMembrane
{
    public sealed class MembraneSideScreen : SideScreenContent
    {
        public LayoutElement ButtonTemplate;
        public LocText LabelTemplate;
        public KInputTextField InputTemplate;
        MembraneBuilding target;
        readonly Dictionary<KButton, LocText> captions = new Dictionary<KButton, LocText>();
        readonly Dictionary<KButton, string> elementButtons = new Dictionary<KButton, string>();
        readonly Dictionary<KButton, GameObject> buttonRoots = new Dictionary<KButton, GameObject>();
        bool built;
        float nextRefresh;
        LocText status, current, chooserTitle;
        readonly Dictionary<KButton,Image> markers = new Dictionary<KButton,Image>();
        static readonly Color Mint = new Color(.48f, .96f, .82f, 1);
        static readonly Color Amber = new Color(1f, .75f, .37f, 1);
        KButton elements, allow, block, forward, reverse, both, pause, cancel, doorLock, gases, liquids;
        readonly Dictionary<KButton,string> shortcuts = new Dictionary<KButton,string>();
        static string T(string zh, string en) => MembraneStrings.Text(zh,en);
        GameObject popup;
        MediaChooserModal chooserModal;
        void FitChooser()
        {
            var canvas=GameScreenManager.Instance.ssOverlayCanvas.GetComponent<RectTransform>();
            float width=canvas.rect.width, height=canvas.rect.height;
            if(width<=16 || height<=16)return;
            var rect=popup.GetComponent<RectTransform>();
            float factor=Mathf.Min(1f,(width-16f)/400f,(height-16f)/412f);
            factor=Mathf.Max(.2f,factor);
            rect.localScale=new Vector3(factor,factor,1);
            rect.sizeDelta=new Vector2(Mathf.Min(480,(width-16)/factor),Mathf.Min(500,(height-16)/factor));
        }
        void CancelChooser()
        {
            if (!string.IsNullOrEmpty(Input.compositionString)) return;
            ClosePopup();
            if (target!=null && target.Ready && isActiveAndEnabled)RefreshView();
        }
        MembraneBuilding popupOwner;
        HashSet<string> popupSelection => target.State.Applied.Allowed;
        KInputTextField search;
        ScrollRect elementScroll;
        LocText selectionCount;
        GameObject elementList;
        bool liquidTab;
        string lastSearch = "";
        List<Element> visibleElements = new List<Element>();
        public override bool IsValidForTarget(GameObject go) => go != null && go.GetComponent<MembraneBuilding>()?.Ready == true;
        public override int GetSideScreenSortOrder() => 90;
        public override string GetTitle() => MembraneStrings.Text("分子筛设置", "Membrane settings");
        public override void SetTarget(GameObject go)
        {
            ClosePopup();
            target = go?.GetComponent<MembraneBuilding>();
            if (target == null || !target.Ready) { target = null; return; }
            Build(); RefreshView();
        }
        public override void ClearTarget() { ClosePopup(); target = null; }
        protected override void OnShow(bool show) { if (!show) ClosePopup(); base.OnShow(show); }
        protected override void OnCmpDisable()
        {
            // Native DetailsScreen/tab changes use SetActive, not OnShow.
            ClosePopup(); base.OnCmpDisable();
        }
        protected override void OnCleanUp()
        {
            ClosePopup(); target = null;
            markers.Clear(); shortcuts.Clear(); captions.Clear(); buttonRoots.Clear(); elementButtons.Clear();
            base.OnCleanUp();
        }
        void Update()
        {
            if (target == null || !target.Ready) { ClosePopup(); return; }
            if (!isActiveAndEnabled) return;
            if (popup != null && Time.unscaledTime >= nextRefresh) FitChooser();
            if (popup != null && popupOwner == target && Input.compositionString.Length == 0 && search.text != lastSearch) RebuildElementList();
            if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + .5f; RefreshView(); }
        }
        void Build()
        {
            if (built) return;
            var size = gameObject.AddOrGet<LayoutElement>();
            size.minWidth = size.preferredWidth = 280; size.flexibleHeight = 0;
            var layout = gameObject.AddOrGet<VerticalLayoutGroup>();
            ConfigureLayout(layout, 4); layout.padding = new RectOffset(8, 8, 6, 6);
            var readout = Group(gameObject,"Membrane status");
            var background = readout.AddOrGet<Image>();
            background.color = new Color(.18f,.20f,.26f,1);
            background.raycastTarget = false;
            var header = readout.GetComponent<VerticalLayoutGroup>();
            header.padding = new RectOffset(10,10,6,6);
            header.spacing = 1;
            status = Label(readout, 22);
            status.fontStyle = TMPro.FontStyles.Bold;
            current = Label(readout, 20);
            current.color = Color.white;
            current.fontSize = 14;
            var rules = Row(gameObject);
            allow = Button(rules, () => Change(c => c.BlockList = false));
            block = Button(rules, () => Change(c => c.BlockList = true));

            var quick = Row(gameObject);
            foreach (var id in new[] { "Oxygen", "Hydrogen", "Water" })
                shortcuts.Add(Button(quick, () => ToggleElement(id)), id);
            elements = Button(gameObject, OpenElements);
            var directions = Row(gameObject);
            reverse = Button(directions, () => Change(c => c.Direction = -1));
            both = Button(directions, () => Change(c => c.Direction = 0));
            forward = Button(directions, () => Change(c => c.Direction = 1));
            var actions = Row(gameObject);
            pause = Button(actions, () => target.Pause());
            doorLock = Button(actions, () => target.GetComponent<MembraneDoor>()?.ToggleLock());
            cancel = Button(gameObject, () => target.CancelDemolition());
            built = true;
        }
        bool CanEdit => built && target != null && target.Ready && !target.State.Demolishing;
        void Change(System.Action<MembraneSettings> edit)
        {
            if (!CanEdit || (popup != null && popupOwner != target)) return;
            var next = target.State.Applied.Clone();
            edit(next);
            target.Apply(next);
        }
        void ToggleElement(string id)
        {
            Change(c => { if (!c.Allowed.Add(id)) c.Allowed.Remove(id); });
        }
        // Place the rule indicator above the cloned button skin without
        // participating in layout, pointer events or keyboard navigation.
        void Mark(KButton button, bool selected, bool warning = false)
        {
            if (!markers.TryGetValue(button, out var bar))
            {
                if (!selected) return;
                var go = new GameObject("Selection", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                go.layer = button.gameObject.layer;
                go.transform.SetParent(button.transform, false);
                go.GetComponent<LayoutElement>().ignoreLayout = true;
                bar = go.GetComponent<Image>();
                bar.raycastTarget = false;
                var rect = bar.rectTransform;
                rect.anchorMin = new Vector2(.09f,0);
                rect.anchorMax = new Vector2(.91f,0);
                rect.offsetMin = new Vector2(0,2);
                rect.offsetMax = new Vector2(0,5);
                markers.Add(button,bar);
            }
            bar.color = warning ? Amber : Mint;
            bar.enabled = selected;
        }
        void Choice(KButton button, string text, bool selected)
        {
            Mark(button, selected, button == block);
            Caption(button, text, CanEdit && !selected);
        }
        void RefreshView()
        {
            if (!built || target == null || !target.Ready) return;
            var cfg = target.State.Applied;
            status.color = target.State.Paused || target.State.Demolishing || cfg.Allowed.Count == 0 ? Amber : Mint;
            status.SetText(target.Status());
            Choice(allow,T("允许通过","Allow"),!cfg.BlockList);
            Choice(block,T("禁止通过","Block"),cfg.BlockList);
            string names = string.Join("、",cfg.Allowed.OrderBy(x=>x).Take(3).Select(ElementName));
            if (cfg.Allowed.Count > 3) names += T($" 等 {cfg.Allowed.Count} 种",$" +{cfg.Allowed.Count-3}");
            current.SetText(cfg.Allowed.Count == 0 ? (cfg.BlockList ? T("选择要拦截的物质","Choose what to block") : T("选择要放行的物质","Choose what to allow"))
                : (cfg.BlockList ? T("拦截 ","Block ") : T("放行 ","Allow ")) + names);
            foreach (var pair in shortcuts)
            {
                Mark(pair.Key,cfg.Allowed.Contains(pair.Value),cfg.BlockList);
                Caption(pair.Key, ElementName(pair.Value), CanEdit);
            }
            Caption(elements,T("更多物质…","More elements…"),CanEdit);
            Choice(reverse,target.Vertical ? T("↓ 向下","↓ Down") : T("← 向左","← Left"),cfg.Direction == -1);
            Choice(both,target.Vertical ? T("↕ 双向","↕ Both") : T("↔ 双向","↔ Both"),cfg.Direction == 0);
            Choice(forward,target.Vertical ? T("↑ 向上","↑ Up") : T("→ 向右","→ Right"),cfg.Direction == 1);
            buttonRoots[pause].SetActive(CanEdit);
            Caption(pause,target.State.Paused ? T("恢复筛分","Resume") : T("暂停筛分","Pause"),CanEdit);
            var door = target.GetComponent<MembraneDoor>();
            buttonRoots[doorLock].SetActive(door != null && CanEdit);
            if (door != null)
                Caption(doorLock, door.ManualLock ? T("解除手动门锁","Unlock door")
                    : !door.AutomationAllows ? T("自动化锁门","Locked by automation") : T("锁门","Lock door"),
                    CanEdit && (door.ManualLock || door.AutomationAllows));
            buttonRoots[cancel].SetActive(target.State.Demolishing);
            Caption(cancel,T("取消拆除","Cancel demolition"),target.State.Demolishing);
            if (popup != null)
            {
                if (!CanEdit || popupOwner != target) ClosePopup();
                else if (displayedRevision != target.State.Revision) RefreshElementRows();
            }
        }
        int displayedRevision;
        void OpenElements()
        {
            if (!CanEdit || popup != null) return;
            popupOwner = target;
            liquidTab = false;
            var root=new GameObject("MembraneModal",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            root.SetActive(false); root.layer=gameObject.layer;
            root.transform.SetParent(GameScreenManager.Instance.ssOverlayCanvas.transform,false);
            var frame=root.GetComponent<RectTransform>();
            frame.anchorMin=Vector2.zero;frame.anchorMax=Vector2.one;frame.offsetMin=frame.offsetMax=Vector2.zero;
            var canvas=root.GetComponent<Canvas>();canvas.overrideSorting=true;canvas.sortingOrder=32000;
            chooserModal=root.AddComponent<MediaChooserModal>();
            chooserModal.Cancel=CancelChooser;
            chooserModal.Dismissed=()=>{ chooserModal=null; ClosePopup(); };
            var backdrop=new GameObject("Dismiss chooser",typeof(RectTransform),typeof(Image),typeof(UnityEngine.UI.Button));
            backdrop.layer=root.layer;backdrop.transform.SetParent(frame,false);
            var fill=backdrop.GetComponent<RectTransform>();
            fill.anchorMin=Vector2.zero;fill.anchorMax=Vector2.one;fill.offsetMin=fill.offsetMax=Vector2.zero;
            backdrop.GetComponent<Image>().color=new Color(0,0,0,.50f);
            backdrop.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(CancelChooser);
            popup = new GameObject("MembraneElementChooser", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            popup.layer = gameObject.layer; popup.transform.SetParent(frame, false);
            var r = popup.GetComponent<RectTransform>(); r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.pivot = new Vector2(.5f, .5f);
            FitChooser();
            popup.GetComponent<Image>().color = new Color(.16f, .17f, .22f, 1);
            var layout = popup.GetComponent<VerticalLayoutGroup>(); ConfigureLayout(layout, 6); layout.padding = new RectOffset(12, 12, 12, 12);
            chooserTitle = Label(popup, 26);
            chooserTitle.fontStyle = TMPro.FontStyles.Bold;
            chooserTitle.fontSize = 18;
            var tabs = Row(popup);
            gases = Button(tabs, () => { liquidTab = false; RebuildElementList(); });
            liquids = Button(tabs, () => { liquidTab = true; RebuildElementList(); });
            var searchRow = Row(popup);
            search = InputField(searchRow, _ => { }); search.SetTextWithoutNotify("");
            var clearSearch = Button(searchRow, () => { search.SetTextWithoutNotify(""); RebuildElementList(); search.Select(); search.ActivateInputField(); }); Caption(clearSearch, T("清除搜索", "Clear"), true);
            var clearSize = buttonRoots[clearSearch].GetComponent<LayoutElement>();
            clearSize.minWidth = clearSize.preferredWidth = 86;
            clearSize.flexibleWidth = 0;
            if (search.placeholder is TMPro.TMP_Text hint) hint.text = T("按名称搜索","Search by name");
            var listViewport = new GameObject("ElementListViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect), typeof(LayoutElement));
            listViewport.layer = gameObject.layer; listViewport.transform.SetParent(popup.transform, false); listViewport.GetComponent<Image>().color = Color.clear;
            var size = listViewport.GetComponent<LayoutElement>(); size.minHeight = 90; size.flexibleHeight = 1;
            elementList = Group(listViewport, "Elements"); var cr = elementList.GetComponent<RectTransform>(); cr.anchorMin = new Vector2(0, 1); cr.anchorMax = Vector2.one; cr.pivot = new Vector2(.5f, 1); cr.sizeDelta = Vector2.zero;
            elementList.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = listViewport.GetComponent<ScrollRect>(); elementScroll = scroll; scroll.viewport = listViewport.GetComponent<RectTransform>(); scroll.content = cr; scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped;
            selectionCount = Label(popup, 28);
            var footer = Row(popup);
            var clear = Button(footer, () => Change(c => c.Allowed.Clear()));
            Caption(clear,T("清空并封闭","Clear and seal"),true);
            var close = Button(footer,ClosePopup);
            Caption(close,T("关闭","Close"),true);
            root.SetActive(true);chooserModal.Activate();
            RebuildElementList(); search.Select(); search.ActivateInputField();
        }
        void RebuildElementList()
        {
            if (popup == null || popupOwner != target) return;

            Choice(gases,T("气体","Gases"),!liquidTab);
            Choice(liquids,T("液体","Liquids"),liquidTab);
            lastSearch = search.text;
            foreach (Transform child in elementList.transform)
            {
                foreach (var button in child.GetComponentsInChildren<KButton>(true)) ForgetButton(button);
                child.gameObject.SetActive(false); Destroy(child.gameObject);
            }
            visibleElements = ElementLoader.elements.Where(e => liquidTab ? e.IsLiquid : e.IsGas).Where(e => e.id != SimHashes.Vacuum)
                .Where(e => ElementName(e.id.ToString()).IndexOf(lastSearch, StringComparison.CurrentCultureIgnoreCase) >= 0 || e.id.ToString().IndexOf(lastSearch, StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(e => popupSelection.Contains(e.id.ToString())).ThenByDescending(e => DiscoveredResources.Instance?.IsDiscovered(e.tag) == true).ThenBy(e => ElementName(e.id.ToString())).ToList();
            foreach (var element in visibleElements)
            {
                string id = element.id.ToString();
                KButton b = null;
                b = Button(elementList, () => { if (popupOwner != target) return; ToggleElement(id); });
                elementButtons[b] = id;
                RefreshElementRow(b, id);
            }
            if (visibleElements.Count == 0) Label(elementList, 36).SetText(MembraneStrings.Text("当前列表没有匹配介质", "No matching media in this list"));
            RefreshElementCount();
            if (elementScroll != null) elementScroll.verticalNormalizedPosition = 1f;
        }
        void RefreshElementRows()
        {
            foreach (var pair in elementButtons.ToArray()) if (pair.Key != null) RefreshElementRow(pair.Key, pair.Value);
            RefreshElementCount();
        }
        void RefreshElementRow(KButton button, string id)
        {
            bool selected = popupSelection.Contains(id);
            Mark(button,selected,target.State.Applied.BlockList);
            Caption(button, ElementName(id) + (selected ? T("  ·  已选","  ·  Selected") : ""), true);
        }
        void RefreshElementCount()
        {
            displayedRevision = target.State.Revision;
            bool blocking = target.State.Applied.BlockList;
            chooserTitle.color = blocking ? Amber : Mint;
            chooserTitle.SetText(blocking ? T("选择要拦截的物质","Choose what to block") : T("选择要放行的物质","Choose what to allow"));
            string rule = blocking ? T("拦截","Blocked") : T("放行","Allowed");
            selectionCount.SetText(popupSelection.Count == 0 ? T("未选择 · 已封闭","Empty · sealed") : rule + " · " + popupSelection.Count + T(" 种    点选即生效","    Applied immediately"));
        }
        void ClosePopup()
        {
            if (popup == null) return;
            // Release per-popup bindings before destruction, including rows
            // that have been filtered out during the current frame.
            foreach (var b in captions.Keys.Where(b => b != null && b.transform.IsChildOf(popup.transform)).ToArray()) ForgetButton(b);
            search?.DeactivateInputField();
            var modal=chooserModal;chooserModal=null;
            popup.SetActive(false); popup = null; popupOwner = null;
            elementScroll=null;search=null;elementList=null;elementButtons.Clear();
            if(modal!=null){ modal.Cancel=null; modal.Dismissed=null; modal.Deactivate(); }
            if (elements != null && elements.gameObject.activeInHierarchy) UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(elements.gameObject);
        }
        void ForgetButton(KButton button) { markers.Remove(button); captions.Remove(button); buttonRoots.Remove(button); elementButtons.Remove(button); }
        static string ElementName(string id)
        {
            var element = ElementLoader.elements.FirstOrDefault(e => e.id.ToString() == id);
            return element == null ? id + MembraneStrings.Text("（不可用）", " (unavailable)") : global::STRINGS.UI.StripLinkFormatting(element.name);
        }
        static void ConfigureLayout(VerticalLayoutGroup layout, int spacing)
        { layout.spacing = spacing; layout.childControlWidth = true; layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false; }
        GameObject Group(GameObject parent, string name)
        { var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup)); go.layer = gameObject.layer; go.transform.SetParent(parent.transform, false); ConfigureLayout(go.GetComponent<VerticalLayoutGroup>(), 4); return go; }
        GameObject Row(GameObject parent)
        {
            var go = new GameObject("Actions", typeof(RectTransform), typeof(HorizontalLayoutGroup)); go.layer = gameObject.layer; go.transform.SetParent(parent.transform, false);
            var l = go.GetComponent<HorizontalLayoutGroup>(); l.spacing = 5; l.childControlWidth = true; l.childControlHeight = true; l.childForceExpandWidth = true; l.childForceExpandHeight = false; return go;
        }
        LocText Label(GameObject parent, float height)
        {
            var go = Util.KInstantiateUI(LabelTemplate.gameObject, parent, true); var text = go.GetComponent<LocText>(); text.key = ""; text.raycastTarget = false; text.fontSize = 15; text.textWrappingMode = TMPro.TextWrappingModes.Normal;
            text.color = popup != null && parent.transform.IsChildOf(popup.transform) ? Color.white : new Color(.18f, .20f, .25f, 1);
            var l = go.AddOrGet<LayoutElement>(); l.ignoreLayout = false; l.minHeight = height; l.preferredHeight = -1; l.minWidth = 0; l.flexibleWidth = 1; return text;
        }
        KButton Button(GameObject parent, System.Action action)
        {
            var go = Util.KInstantiateUI(ButtonTemplate.gameObject, parent, true); var button = go.GetComponentInChildren<KButton>(true);
            var l = go.AddOrGet<LayoutElement>(); l.ignoreLayout = false; l.minHeight = 34; l.preferredHeight = 34; l.minWidth = 0; l.flexibleWidth = 1; l.flexibleHeight = 0;
            captions[button] = go.GetComponentInChildren<LocText>(true); captions[button].fontSize = 15;
            buttonRoots[button] = go;
            var popupAtBind = popup; bool popupButton = popup != null && go.transform.IsChildOf(popup.transform);
            button.ClearOnClick(); button.onClick += () => { if (!built || go == null || !go.activeInHierarchy || target == null || !target.Ready || (popupButton && popup != popupAtBind) || (!popupButton && popup != null)) return; action(); RefreshView(); }; return button;
        }
        void Caption(KButton button, string text, bool enabled) { captions[button].SetText(text); button.isInteractable = enabled && (popup == null || button.transform.IsChildOf(popup.transform)); button.GetComponentInChildren<ToolTip>(true)?.SetSimpleTooltip(text); }
        KInputTextField InputField(GameObject parent, System.Action<string> change)
        {
            var go = Util.KInstantiateUI(InputTemplate.gameObject, parent, false);
            foreach (var oldOwner in go.GetComponents<KInputField>()) DestroyImmediate(oldOwner);
            var field = go.GetComponent<KInputTextField>(); field.onValueChanged.RemoveAllListeners(); field.onEndEdit.RemoveAllListeners(); field.onFocus = null;
            field.contentType = TMPro.TMP_InputField.ContentType.Standard; field.characterValidation = TMPro.TMP_InputField.CharacterValidation.None;
            field.lineType = TMPro.TMP_InputField.LineType.SingleLine; field.characterLimit = 96;
            var l = go.AddOrGet<LayoutElement>(); l.minHeight = l.preferredHeight = 34; l.minWidth = 0; l.flexibleWidth = 1; l.ignoreLayout = false;
            var owner = go.AddComponent<MembraneTextInput>(); AccessTools.Field(typeof(KInputField), "inputField").SetValue(owner, field);
            owner.activateOnSpawn = true;
            field.onValueChanged.AddListener(text => { if (built && target != null && target.Ready && Input.compositionString.Length == 0) change(text); });
            field.onEndEdit.AddListener(text => { if (built && target != null && target.Ready && Input.compositionString.Length == 0) change(text); });
            go.SetActive(true); return field;
        }
    }
    public sealed class MembraneTextInput : KInputField { }
    [HarmonyPatch(typeof(DetailsScreen), "OnPrefabInit")]
    internal static class MembraneSideScreenRegistration
    {
        internal static bool Add(List<DetailsScreen.SideScreenRef> screens, MembraneSideScreen screen)
        {
            if (screens.Any(s => s.screenPrefab is MembraneSideScreen)) return false;
            screens.Add(new DetailsScreen.SideScreenRef { name = "BaiyeMembraneSettings", screenPrefab = screen, screenInstance = screen, tab = DetailsScreen.SidescreenTabTypes.Config }); return true;
        }
        static void Postfix(DetailsScreen __instance)
        {
            var screens = (List<DetailsScreen.SideScreenRef>)AccessTools.Field(typeof(DetailsScreen), "sideScreens").GetValue(__instance);
            if (screens.Any(s => s.screenPrefab is MembraneSideScreen)) return;
            var source = screens.Select(s => s.screenPrefab).OfType<ButtonMenuSideScreen>().FirstOrDefault();
            var input = Resources.FindObjectsOfTypeAll<KInputTextField>().FirstOrDefault();
            var config = __instance.GetTabOfType(DetailsScreen.SidescreenTabTypes.Config);
            if (source == null || input == null || config?.bodyInstance == null) { Debug.LogWarning("[BaiyeSelectiveMembrane] Native UI templates unavailable; settings panel was not registered."); return; }
            var go = new GameObject("BaiyeMembraneSettings", typeof(RectTransform), typeof(LayoutElement)); go.SetActive(false); go.layer = source.gameObject.layer; go.transform.SetParent(config.bodyInstance.transform, false);
            var screen = go.AddComponent<MembraneSideScreen>(); screen.ContentContainer = go; screen.ButtonTemplate = source.buttonPrefab; screen.LabelTemplate = source.buttonPrefab.GetComponentInChildren<LocText>(true); screen.InputTemplate = input;
            Add(screens, screen);
        }
    }
}
