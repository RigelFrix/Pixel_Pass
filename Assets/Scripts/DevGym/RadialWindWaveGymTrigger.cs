using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace EtherealStar.DevGym
{
    /// <summary>
    /// Standalone Movement Gym preview trigger for <c>VFX_AnimeRadialWindWave.prefab</c>
    /// (2D-Strip-to-3D Anime Radial Wind Wave).
    /// Binds <c>[3 / O]</c> (Takeoff Full Scale) and <c>[Shift+3 / Shift+O]</c> (Landing Brake Collar)
    /// plus a compact collapsible bottom-right HUD card stacked cleanly above
    /// <see cref="AnimePunchImpactGymTrigger"/> with zero collision against existing DevGym hotkeys.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Radial Wind Wave Gym Trigger")]
    public sealed class RadialWindWaveGymTrigger : MonoBehaviour
    {
        private static readonly Color PanelBg = new(18f / 255f, 20f / 255f, 28f / 255f, 0.88f);
        private static readonly Color PanelBorder = new(0.76f, 0.88f, 1.00f, 0.34f);
        private static readonly Color AccentIce = new(0.82f, 0.93f, 1.00f, 1.00f);
        private static readonly Color ButtonBg = new(1f, 1f, 1f, 0.10f);
        private static readonly Color ButtonHover = new(0.78f, 0.91f, 1.00f, 0.24f);
        private static readonly Color ButtonPress = new(0.78f, 0.91f, 1.00f, 0.36f);
        private static readonly Color TextLight = new(0.95f, 0.96f, 0.98f, 1f);
        private static readonly Color TextMuted = new(0.70f, 0.74f, 0.80f, 1f);

        [Header("References")]
        [SerializeField] private RadialWindWaveRunner runner;
        [SerializeField] private CharacterLocomotionController locomotion;

        [Header("Preview Hotkeys (Collision-Free)")]
        [SerializeField] private Key primaryPreviewKey = Key.Digit3;
        [SerializeField] private Key secondaryPreviewKey = Key.O;
        [SerializeField] private bool showCompactHud = true;
        [SerializeField, Min(0.05f)] private float retriggerCooldownSec = 0.16f;

        [Header("Preview Scales")]
        [SerializeField, Range(0.4f, 2.0f)] private float takeoffBlastXzScale = 1.12f;
        [SerializeField, Range(0.4f, 2.0f)] private float landingBrakeXzScale = 0.66f;
        [SerializeField, Range(0.3f, 1.5f)] private float landingBrakeYScale = 0.68f;

        private Canvas uiCanvas;
        private GameObject bodyContainer;
        private Text collapseLabel;
        private Text statusLabel;
        private Font uiFont;
        private bool collapsed;
        private float lastTriggerTime = -10f;

        public Key PrimaryPreviewKey => primaryPreviewKey;
        public Key SecondaryPreviewKey => secondaryPreviewKey;

        public void Configure(RadialWindWaveRunner waveRunner, CharacterLocomotionController playerLocomotion = null)
        {
            if (waveRunner != null) runner = waveRunner;
            if (playerLocomotion != null) locomotion = playerLocomotion;
        }

        private void Awake()
        {
            if (runner == null) runner = GetComponent<RadialWindWaveRunner>() ?? FindAnyObjectByType<RadialWindWaveRunner>();
            if (locomotion == null) locomotion = FindAnyObjectByType<CharacterLocomotionController>();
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
                bool pressed =
                    (primaryPreviewKey != Key.None && kb[primaryPreviewKey].wasPressedThisFrame) ||
                    (secondaryPreviewKey != Key.None && kb[secondaryPreviewKey].wasPressedThisFrame);

                if (pressed)
                {
                    bool shiftHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                    FireFromActor(landingBrakeVariant: shiftHeld);
                }
            }

            if (statusLabel != null && runner != null)
            {
                statusLabel.text = $"Active: {runner.ActiveInstanceCount}/{runner.PooledInstanceCount}  |  Shift+[3/O] Landing Collar";
            }
        }

        public bool FireFromActor(bool landingBrakeVariant)
        {
            if (runner == null) runner = GetComponent<RadialWindWaveRunner>() ?? FindAnyObjectByType<RadialWindWaveRunner>();
            if (runner == null) return false;
            if (Time.unscaledTime - lastTriggerTime < retriggerCooldownSec) return false;

            if (locomotion == null) locomotion = FindAnyObjectByType<CharacterLocomotionController>();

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

            float xz = landingBrakeVariant ? landingBrakeXzScale : takeoffBlastXzScale;
            float y = landingBrakeVariant ? landingBrakeYScale : 1f;
            // Both Takeoff [3 / O] and Landing Brake Shift+[3 / O] align +Z along +forward: narrow cutting lip leads forward, wide flared skirt trails backward!
            bool ok = runner.TriggerWave(feetPos, forward, xz, y, ignoreRoot, flareBackward: false, forwardOffsetOverride: landingBrakeVariant ? 0.95f : 0.65f);
            if (ok) lastTriggerTime = Time.unscaledTime;
            return ok;
        }

        /// <summary>
        /// Triggers a combined standalone preview burst (explosive takeoff radial wind wave + brief spiky directional blur)
        /// on the scene's CombatDummy (or player fallback) so both v7 effects can be verified together in isolation.
        /// </summary>
        public bool FireCombinedBlitzPreview()
        {
            if (runner == null) runner = GetComponent<RadialWindWaveRunner>() ?? FindAnyObjectByType<RadialWindWaveRunner>();
            if (runner == null) return false;
            if (Time.unscaledTime - lastTriggerTime < retriggerCooldownSec) return false;

            SpeedBlitzSmearDriver smearDriver = FindAnyObjectByType<SpeedBlitzSmearDriver>();
            if (smearDriver != null)
            {
                Vector3 pos = smearDriver.transform.position;
                Vector3 fwd = smearDriver.transform.forward;
                smearDriver.TriggerStandalonePreviewBurst(fwd, 0.16f);
                bool ok = runner.TriggerWave(pos, fwd, takeoffBlastXzScale, 1f, smearDriver.transform, flareBackward: false, forwardOffsetOverride: 0.55f);
                if (ok) lastTriggerTime = Time.unscaledTime;
                return ok;
            }

            return FireFromActor(landingBrakeVariant: false);
        }

        private void BuildCompactHud()
        {
            if (uiCanvas != null) return;

            GameObject canvasGo = new("RadialWindWave_HudCanvas");
            canvasGo.transform.SetParent(transform, false);
            uiCanvas = canvasGo.AddComponent<Canvas>();
            uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            uiCanvas.sortingOrder = 47;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            GameObject card = new("RadialWindWave_Card");
            card.transform.SetParent(canvasGo.transform, false);
            RectTransform cardRect = card.AddComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(1f, 0f);
            cardRect.anchorMax = new Vector2(1f, 0f);
            cardRect.pivot = new Vector2(1f, 0f);
            // Stacked cleanly above AnimePunchImpactGymTrigger (-18, 126) & WindMove1GymTrigger (-18, 18)
            cardRect.anchoredPosition = new Vector2(-18f, 266f);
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

            CreateText(headerRow.transform, "Title", "RADIAL WIND WAVE · VERTICAL 3D", 11, FontStyle.Bold, AccentIce, TextAnchor.MiddleLeft, flexibleWidth: 1f);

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

            GameObject btnRow = new("ButtonRow");
            btnRow.transform.SetParent(bodyContainer.transform, false);
            HorizontalLayoutGroup btnHlg = btnRow.AddComponent<HorizontalLayoutGroup>();
            btnHlg.spacing = 5f;
            btnHlg.childControlWidth = true;
            btnHlg.childControlHeight = true;
            btnHlg.childForceExpandWidth = false;
            btnHlg.childForceExpandHeight = false;

            Button fullBtn = CreateButton(btnRow.transform, "FullWaveBtn", "[3 / O]  Takeoff Wave", 162f, 26f, out _);
            fullBtn.onClick.AddListener(() =>
            {
                FireFromActor(landingBrakeVariant: false);
                ClearUiSelection();
            });

            Button brakeBtn = CreateButton(btnRow.transform, "BrakeWaveBtn", "Shift · Landing", 139f, 26f, out _);
            brakeBtn.onClick.AddListener(() =>
            {
                FireFromActor(landingBrakeVariant: true);
                ClearUiSelection();
            });

            Button blitzPreviewBtn = CreateButton(bodyContainer.transform, "BlitzSmearPreviewBtn", "Preview Explosive Wave + Dummy Smear", 306f, 24f, out _);
            blitzPreviewBtn.onClick.AddListener(() =>
            {
                FireCombinedBlitzPreview();
                ClearUiSelection();
            });

            statusLabel = CreateText(
                bodyContainer.transform,
                "Status",
                "Active: 0/0  |  Shift+[3/O] Landing Collar",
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
