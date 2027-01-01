using UnityEngine;
using UnityEngine.UI;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Minimal test HUD meter showing the active Perfect Dodge Follow-Up window
    /// (and the post-dive Front Twist Flip branch window). Plain flat bar, no flash/pulse effects.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Locomotion/Perfect Dodge Follow-Up HUD")]
    public sealed class PerfectDodgeFollowUpHud : MonoBehaviour
    {
        private static readonly Color BgColor = new(0f, 0f, 0f, 0.55f);
        private static readonly Color TrackColor = new(1f, 1f, 1f, 0.16f);
        private static readonly Color FollowUpFill = new(0.95f, 0.78f, 0.28f, 0.92f);
        private static readonly Color BranchFill = new(0.45f, 0.85f, 0.98f, 0.92f);
        private static readonly Color TextColor = new(0.94f, 0.94f, 0.96f, 0.95f);

        [SerializeField] private CharacterLocomotionController locomotion;
        [SerializeField] private bool showHud = true;

        private Canvas overlayCanvas;
        private GameObject barRoot;
        private Text labelText;
        private RectTransform fillRect;
        private Image fillImage;

        public void Bind(CharacterLocomotionController controller)
        {
            locomotion = controller;
        }

        private void Awake()
        {
            if (locomotion == null)
            {
                locomotion = GetComponent<CharacterLocomotionController>() ?? FindAnyObjectByType<CharacterLocomotionController>();
            }
            BuildHierarchy();
        }

        private void OnEnable()
        {
            if (overlayCanvas != null) overlayCanvas.enabled = showHud;
        }

        private void OnDisable()
        {
            if (overlayCanvas != null) overlayCanvas.enabled = false;
        }

        private void LateUpdate()
        {
            if (overlayCanvas == null || barRoot == null) return;
            overlayCanvas.enabled = showHud;
            if (!showHud || locomotion == null || locomotion.State == null || locomotion.Config == null)
            {
                barRoot.SetActive(false);
                return;
            }

            CharacterLocomotionState s = locomotion.State;
            if (s.CounterLandingPending && s.CounterLandingWindowOpen)
            {
                barRoot.SetActive(true);
                labelText.text = $"LAND ROLL  [{locomotion.CounterLandRollKeyLabel}]";
                // Pre-touchdown fills toward impact; post-touchdown grace drains to 0
                float fill = s.HardLanding ? s.CounterLandingWindowProgress01 : (1f - s.CounterLandingWindowProgress01);
                SetFill(Mathf.Clamp01(fill), BranchFill);
            }
            else if (s.CounterLandingPending && s.CounterLandingRollPressed)
            {
                barRoot.SetActive(true);
                labelText.text = "LAND ROLL ARMED";
                SetFill(1f, BranchFill);
            }
            else if (s.CounterAttacking && s.CounterReleaseWindowOpen)
            {
                barRoot.SetActive(true);
                labelText.text = "THROW  [LMB]";
                SetFill(1f - s.CounterReleaseWindowProgress01, FollowUpFill);
            }
            else if (s.HasPerfectDodgeFollowUp)
            {
                barRoot.SetActive(true);
                labelText.text = $"DODGE DRIVE  {s.PerfectDodgeFollowUpT:F1}s";
                SetFill(s.PerfectDodgeFollowUpNorm, FollowUpFill);
            }
            else
            {
                barRoot.SetActive(false);
            }
        }

        private void SetFill(float norm01, Color color)
        {
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(Mathf.Clamp01(norm01), 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            fillImage.color = color;
        }

        private void BuildHierarchy()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject canvasGo = new("PerfectDodgeFollowUpCanvas");
            canvasGo.transform.SetParent(transform, false);

            overlayCanvas = canvasGo.AddComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 60;
            overlayCanvas.enabled = showHud;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            barRoot = new GameObject("PerfectDodgeMeter", typeof(RectTransform));
            barRoot.transform.SetParent(canvasGo.transform, false);
            RectTransform rootRect = barRoot.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 0.14f);
            rootRect.anchorMax = new Vector2(0.5f, 0.14f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.sizeDelta = new Vector2(220f, 28f);

            Image bg = barRoot.AddComponent<Image>();
            bg.color = BgColor;
            bg.raycastTarget = false;

            GameObject labelGo = new("Label", typeof(RectTransform));
            labelGo.transform.SetParent(barRoot.transform, false);
            RectTransform labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0.42f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(6f, 0f);
            labelRect.offsetMax = new Vector2(-6f, -2f);

            labelText = labelGo.AddComponent<Text>();
            labelText.font = font;
            labelText.fontSize = 11;
            labelText.color = TextColor;
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.raycastTarget = false;

            GameObject trackGo = new("Track", typeof(RectTransform));
            trackGo.transform.SetParent(barRoot.transform, false);
            RectTransform trackRect = trackGo.GetComponent<RectTransform>();
            trackRect.anchorMin = new Vector2(0f, 0f);
            trackRect.anchorMax = new Vector2(1f, 0f);
            trackRect.pivot = new Vector2(0.5f, 0f);
            trackRect.offsetMin = new Vector2(6f, 5f);
            trackRect.offsetMax = new Vector2(-6f, 10f);

            Image trackImg = trackGo.AddComponent<Image>();
            trackImg.color = TrackColor;
            trackImg.raycastTarget = false;

            GameObject fillGo = new("Fill", typeof(RectTransform));
            fillGo.transform.SetParent(trackGo.transform, false);
            fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            fillImage = fillGo.AddComponent<Image>();
            fillImage.color = FollowUpFill;
            fillImage.raycastTarget = false;

            barRoot.SetActive(false);
        }
    }
}
