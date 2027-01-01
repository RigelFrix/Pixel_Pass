using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace EtherealStar.DevGym
{
    /// <summary>
    /// Standalone MovementGym preview trigger for <c>VFX_AnimePunch_Impact.prefab</c>.
    /// Binds collision-free preview keys (<c>[2]</c> / <c>[G]</c> for Standard Dash Punch,
    /// <c>[Shift+2]</c> / <c>[Shift+G]</c> for Heavy Finisher) plus a compact collapsible
    /// bottom-right preview pill positioned cleanly above <see cref="WindMove1GymTrigger"/>.
    /// Does not modify any player locomotion, combat, or existing hit-impact controllers.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Anime Punch Impact Gym Trigger")]
    public sealed class AnimePunchImpactGymTrigger : MonoBehaviour
    {
        private static readonly Color PanelBg = new(18f / 255f, 20f / 255f, 28f / 255f, 0.88f);
        private static readonly Color PanelBorder = new(0.58f, 0.86f, 1.0f, 0.34f);
        private static readonly Color AccentCyan = new(0.56f, 0.88f, 1.0f, 1.0f);
        private static readonly Color ButtonBg = new(1f, 1f, 1f, 0.10f);
        private static readonly Color ButtonHover = new(0.56f, 0.88f, 1.0f, 0.24f);
        private static readonly Color ButtonPress = new(0.56f, 0.88f, 1.0f, 0.38f);
        private static readonly Color TextLight = new(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color TextMuted = new(0.70f, 0.72f, 0.78f, 1f);

        [SerializeField] private AnimePunchImpactRunner runner;
        [SerializeField] private CharacterLocomotionController locomotion;
        [SerializeField] private Key primaryPreviewKey = Key.Digit2;
        [SerializeField] private Key secondaryPreviewKey = Key.G;
        [SerializeField] private bool showCompactHud = true;
        [SerializeField] private bool triggerImpactFrameOnHeavy = false;
        [SerializeField, Min(0.05f)] private float retriggerCooldownSec = 0.14f;

        private Canvas uiCanvas;
        private GameObject bodyContainer;
        private Text collapseLabel;
        private Text impactToggleLabel;
        private Text statusLabel;
        private Font uiFont;
        private bool collapsed;
        private float lastTriggerTime = -10f;

        public Key PrimaryPreviewKey => primaryPreviewKey;
        public Key SecondaryPreviewKey => secondaryPreviewKey;
        public AnimePunchImpactRunner Runner => runner;

        public void Configure(AnimePunchImpactRunner impactRunner, CharacterLocomotionController loco = null)
        {
            if (impactRunner != null) runner = impactRunner;
            if (loco != null) locomotion = loco;
        }

        private void Awake()
        {
            if (runner == null)
            {
                runner = GetComponent<AnimePunchImpactRunner>() ?? FindAnyObjectByType<AnimePunchImpactRunner>();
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
            if (kb != null)
            {
                bool primaryHit = primaryPreviewKey != Key.None && kb[primaryPreviewKey].wasPressedThisFrame;
                bool secondaryHit = secondaryPreviewKey != Key.None && kb[secondaryPreviewKey].wasPressedThisFrame;
                if (primaryHit || secondaryHit)
                {
                    bool shiftHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                    FireFromNiko(heavyFinisher: shiftHeld);
                }
            }

            if (statusLabel != null && runner != null)
            {
                statusLabel.text = $"Active: {runner.ActiveCount}/{runner.PooledCount}  |  Type A Warp + Type B Swirl + Cel Rings";
            }
        }

        public bool FireFromNiko(bool heavyFinisher)
        {
            if (runner == null)
            {
                runner = GetComponent<AnimePunchImpactRunner>() ?? FindAnyObjectByType<AnimePunchImpactRunner>();
            }
            if (runner == null) return false;
            if (Time.unscaledTime - lastTriggerTime < retriggerCooldownSec) return false;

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

            bool played = runner.PlayFromFeet(
                feetPos,
                forward,
                ignoreRoot,
                heavyFinisher: heavyFinisher,
                triggerImpactFrame: heavyFinisher && triggerImpactFrameOnHeavy,
                scaleMultiplier: 1f);
            if (played)
            {
                lastTriggerTime = Time.unscaledTime;
            }
            return played;
        }

        private void BuildCompactHud()
        {
            if (uiCanvas != null) return;

            GameObject canvasGo = new("AnimePunchImpact_HudCanvas");
            canvasGo.transform.SetParent(transform, false);
            uiCanvas = canvasGo.AddComponent<Canvas>();
            uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            uiCanvas.sortingOrder = 46;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            GameObject card = new("AnimePunchImpact_Card");
            card.transform.SetParent(canvasGo.transform, false);
            RectTransform cardRect = card.AddComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(1f, 0f);
            cardRect.anchorMax = new Vector2(1f, 0f);
            cardRect.pivot = new Vector2(1f, 0f);
            // Stacked cleanly above WindMove1GymTrigger's bottom-right card (-18, 18)
            cardRect.anchoredPosition = new Vector2(-18f, 126f);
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

            GameObject headerRow = new("HeaderRow");
            headerRow.transform.SetParent(card.transform, false);
            HorizontalLayoutGroup hlg = headerRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            LayoutElement headerLe = headerRow.AddComponent<LayoutElement>();
            headerLe.preferredHeight = 22f;

            CreateText(headerRow.transform, "Title", "ANIME PUNCH VFX · DISTORTION & RINGS", 11, FontStyle.Bold, AccentCyan, TextAnchor.MiddleLeft, flexibleWidth: 1f);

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

            Button stdBtn = CreateButton(bodyContainer.transform, "StdPunchBtn", "[2 / G]  Standard Dash Punch Impact", 306f, 26f, out _);
            stdBtn.onClick.AddListener(() =>
            {
                FireFromNiko(heavyFinisher: false);
                ClearUiSelection();
            });

            GameObject heavyRow = new("HeavyRow");
            heavyRow.transform.SetParent(bodyContainer.transform, false);
            HorizontalLayoutGroup heavyHlg = heavyRow.AddComponent<HorizontalLayoutGroup>();
            heavyHlg.spacing = 5f;
            heavyHlg.childControlWidth = true;
            heavyHlg.childControlHeight = true;
            heavyHlg.childForceExpandWidth = false;
            heavyHlg.childForceExpandHeight = false;

            Button heavyBtn = CreateButton(heavyRow.transform, "HeavyPunchBtn", "[Shift+2]  Heavy Finisher", 196f, 26f, out _);
            heavyBtn.onClick.AddListener(() =>
            {
                FireFromNiko(heavyFinisher: true);
                ClearUiSelection();
            });

            Button flashBtn = CreateButton(heavyRow.transform, "FlashToggleBtn", "Flash: OFF", 105f, 26f, out impactToggleLabel);
            flashBtn.onClick.AddListener(() =>
            {
                triggerImpactFrameOnHeavy = !triggerImpactFrameOnHeavy;
                if (impactToggleLabel != null) impactToggleLabel.text = triggerImpactFrameOnHeavy ? "Flash: ON" : "Flash: OFF";
                ClearUiSelection();
            });

            statusLabel = CreateText(
                bodyContainer.transform,
                "Status",
                "Active: 0/0  |  Type A Warp + Type B Swirl + Cel Rings",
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
            GameObject go = new(name);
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
            GameObject go = new(name);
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
