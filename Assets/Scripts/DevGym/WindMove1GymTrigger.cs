using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace EtherealStar.DevGym
{
    /// <summary>
    /// Standalone Movement Gym preview trigger for unified Move 1 (Forward Piercing Wind Thrust).
    /// Binds [1] and [Z] + a compact collapsible bottom-right HUD pill without touching any of
    /// Niko's locomotion, combat, or dodge controllers.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Wind Move 1 Gym Trigger")]
    public sealed class WindMove1GymTrigger : MonoBehaviour
    {
        private static readonly Color PanelBg = new Color(18f / 255f, 20f / 255f, 28f / 255f, 0.88f);
        private static readonly Color PanelBorder = new Color(1f, 0.87f, 0.55f, 0.28f);
        private static readonly Color AccentGold = new Color(1f, 0.87f, 0.54f, 1f);
        private static readonly Color ButtonBg = new Color(1f, 1f, 1f, 0.10f);
        private static readonly Color ButtonHover = new Color(1f, 0.87f, 0.54f, 0.24f);
        private static readonly Color ButtonPress = new Color(1f, 0.87f, 0.54f, 0.36f);
        private static readonly Color TextLight = new Color(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color TextMuted = new Color(0.70f, 0.72f, 0.78f, 1f);

        [SerializeField] private WindMove1Runner runner;
        [SerializeField] private CharacterLocomotionController locomotion;
        [SerializeField] private bool showCompactHud = true;
        [SerializeField, Min(0.05f)] private float retriggerCooldownSec = 0.20f;

        private Canvas uiCanvas;
        private GameObject bodyContainer;
        private Text collapseLabel;
        private Text statusLabel;
        private Font uiFont;
        private bool collapsed;
        private float lastTriggerTime = -10f;

        private void Awake()
        {
            if (runner == null)
            {
                runner = GetComponent<WindMove1Runner>();
                if (runner == null) runner = FindAnyObjectByType<WindMove1Runner>();
            }
            if (locomotion == null)
            {
                locomotion = FindAnyObjectByType<CharacterLocomotionController>();
            }
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void Start()
        {
            if (showCompactHud)
            {
                BuildCompactHud();
            }
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.digit1Key.wasPressedThisFrame || kb.zKey.wasPressedThisFrame))
            {
                FireMove1FromNiko();
            }

            if (statusLabel != null && runner != null)
            {
                statusLabel.text = $"Active: {runner.ActiveInstanceCount}/{runner.PooledInstanceCount}  |  Palette: Tools > Ethereal Star > VFX";
            }
        }

        public void FireMove1FromNiko()
        {
            if (runner == null)
            {
                runner = GetComponent<WindMove1Runner>() ?? FindAnyObjectByType<WindMove1Runner>();
            }
            if (runner == null)
            {
                return;
            }
            if (Time.unscaledTime - lastTriggerTime < retriggerCooldownSec)
            {
                return;
            }

            if (locomotion == null)
            {
                locomotion = FindAnyObjectByType<CharacterLocomotionController>();
            }

            Vector3 feetPos;
            Vector3 forward;
            Transform ignoreRoot = null;

            if (locomotion != null)
            {
                feetPos = locomotion.transform.position;
                forward = locomotion.State != null
                    ? new Vector3(Mathf.Sin(locomotion.State.YawRad), 0f, Mathf.Cos(locomotion.State.YawRad))
                    : locomotion.transform.forward;
                ignoreRoot = locomotion.transform;
            }
            else
            {
                feetPos = transform.position;
                forward = transform.forward;
            }

            if (runner.TriggerMove1(feetPos, forward, ignoreRoot, 1f))
            {
                lastTriggerTime = Time.unscaledTime;
            }
        }

        private void BuildCompactHud()
        {
            if (uiCanvas != null)
            {
                return;
            }

            GameObject canvasGo = new GameObject("WindMove1_HudCanvas");
            canvasGo.transform.SetParent(transform, false);
            uiCanvas = canvasGo.AddComponent<Canvas>();
            uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            uiCanvas.sortingOrder = 45;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            GameObject card = new GameObject("WindMove1_Card");
            card.transform.SetParent(canvasGo.transform, false);
            RectTransform cardRect = card.AddComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(1f, 0f);
            cardRect.anchorMax = new Vector2(1f, 0f);
            cardRect.pivot = new Vector2(1f, 0f);
            cardRect.anchoredPosition = new Vector2(-18f, 18f);
            cardRect.sizeDelta = new Vector2(326f, 0f);

            Image cardBg = card.AddComponent<Image>();
            cardBg.color = PanelBg;
            Outline outline = card.AddComponent<Outline>();
            outline.effectColor = PanelBorder;
            outline.effectDistance = new Vector2(1f, -1f);

            VerticalLayoutGroup vlg = card.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 8, 8);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = card.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject headerRow = new GameObject("HeaderRow");
            headerRow.transform.SetParent(card.transform, false);
            HorizontalLayoutGroup hlg = headerRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            LayoutElement headerLe = headerRow.AddComponent<LayoutElement>();
            headerLe.preferredHeight = 22f;

            CreateText(headerRow.transform, "Title", "WIND MOVE 1 · PIERCING THRUST", 12, FontStyle.Bold, AccentGold, TextAnchor.MiddleLeft, flexibleWidth: 1f);

            Button collapseBtn = CreateButton(headerRow.transform, "CollapseBtn", "-", 26f, 22f, out collapseLabel);
            collapseBtn.onClick.AddListener(() =>
            {
                collapsed = !collapsed;
                if (bodyContainer != null) bodyContainer.SetActive(!collapsed);
                if (collapseLabel != null) collapseLabel.text = collapsed ? "+" : "-";
                ClearUiSelection();
            });

            bodyContainer = new GameObject("Body");
            bodyContainer.transform.SetParent(card.transform, false);
            VerticalLayoutGroup bodyVlg = bodyContainer.AddComponent<VerticalLayoutGroup>();
            bodyVlg.spacing = 5f;
            bodyVlg.childControlWidth = true;
            bodyVlg.childControlHeight = true;
            bodyVlg.childForceExpandWidth = true;
            bodyVlg.childForceExpandHeight = false;

            Button fireBtn = CreateButton(bodyContainer.transform, "Move1Btn", "[1 / Z]  Move 1 · Piercing Wind Thrust", 306f, 28f, out _);
            fireBtn.onClick.AddListener(() =>
            {
                FireMove1FromNiko();
                ClearUiSelection();
            });

            statusLabel = CreateText(
                bodyContainer.transform,
                "Status",
                "Active: 0/0  |  Palette: Tools > Ethereal Star > VFX",
                10,
                FontStyle.Normal,
                TextMuted,
                TextAnchor.MiddleLeft,
                flexibleWidth: 1f);
        }

        private Text CreateText(
            Transform parent,
            string name,
            string content,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor align,
            float flexibleWidth = 0f)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Text txt = go.AddComponent<Text>();
            txt.font = uiFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = align;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            if (flexibleWidth > 0f)
            {
                LayoutElement le = go.AddComponent<LayoutElement>();
                le.flexibleWidth = flexibleWidth;
            }
            return txt;
        }

        private Button CreateButton(Transform parent, string name, string label, float width, float height, out Text labelText)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;

            Image img = go.AddComponent<Image>();
            img.color = ButtonBg;

            Button btn = go.AddComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = ButtonHover;
            cb.pressedColor = ButtonPress;
            cb.selectedColor = Color.white;
            cb.colorMultiplier = 1f;
            btn.colors = cb;

            labelText = CreateText(go.transform, "Label", label, 11, FontStyle.Bold, TextLight, TextAnchor.MiddleCenter);
            RectTransform rt = labelText.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(6f, 0f);
            rt.offsetMax = new Vector2(-6f, 0f);
            return btn;
        }

        private static void ClearUiSelection()
        {
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }
    }
}
