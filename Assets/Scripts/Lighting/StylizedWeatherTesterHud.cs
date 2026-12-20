using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace EtherealStar.Lighting
{
    /// <summary>
    /// Collapsible native uGUI Weather & Time-of-Day Tester HUD migrated from RigelFrix.github.io
    /// (world-climate.js tester panel).
    ///
    /// Anchored top-right, starts collapsed as a compact "[F6] WEATHER" chip and toggles via F6
    /// or clicking the expand button. Exposes all 9 weather presets, 1-5 fractional wheel,
    /// Hour / Wind / Rain / Clouds / Sun Rays sliders, Auto Day / Auto Weather / Instant toggles,
    /// a Lightning bolt trigger, and live climate telemetry.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Lighting/Weather Tester HUD (F6)")]
    public sealed class StylizedWeatherTesterHud : MonoBehaviour
    {
        private static readonly StylizedWeatherKind[] PresetOrder =
        {
            StylizedWeatherKind.Fair,
            StylizedWeatherKind.Cloudy,
            StylizedWeatherKind.Overcast,
            StylizedWeatherKind.Rain,
            StylizedWeatherKind.Storm,
            StylizedWeatherKind.Windy,
            StylizedWeatherKind.Gale,
            StylizedWeatherKind.Warm,
            StylizedWeatherKind.Heatwave,
        };

        private static readonly Color PanelBg = new(18f / 255f, 20f / 255f, 28f / 255f, 0.88f);
        private static readonly Color HeaderTagColor = new(0f, 112f / 255f, 243f / 255f, 1f);
        private static readonly Color ActiveBtnColor = new(0f, 112f / 255f, 243f / 255f, 0.92f);
        private static readonly Color IdleBtnColor = new(1f, 1f, 1f, 0.09f);
        private static readonly Color BoltBtnColor = new(1f, 201f / 255f, 60f / 255f, 0.24f);
        private static readonly Color SliderTrackColor = new(1f, 1f, 1f, 0.14f);
        private static readonly Color SliderFillColor = new(94f / 255f, 176f / 255f, 1f, 0.90f);
        private static readonly Color TextPrimary = new(240f / 255f, 242f / 255f, 248f / 255f, 1f);
        private static readonly Color TextMuted = new(174f / 255f, 178f / 255f, 192f / 255f, 1f);
        private static readonly Color GoldAccent = new(1f, 201f / 255f, 60f / 255f, 1f);

        [SerializeField] private StylizedSceneLighting sceneLighting;
        [SerializeField] private bool showHud = true;
        [SerializeField] private bool startExpanded = false;
        [SerializeField] private Font customFont = null;

        private readonly List<Object> ownedRuntimeAssets = new();
        private readonly Dictionary<StylizedWeatherKind, Image> presetButtonImages = new();

        private Canvas hudCanvas;
        private GameObject bodyContainer;
        private Text headerSummaryText;
        private Text toggleIconText;
        private Text readoutText;

        private Slider hourSlider;
        private Text hourValueText;
        private Slider wheelSlider;
        private Text wheelValueText;
        private Slider windSlider;
        private Text windValueText;
        private Slider rainSlider;
        private Text rainValueText;
        private Slider cloudsSlider;
        private Text cloudsValueText;
        private Slider raysSlider;
        private Text raysValueText;

        private Image autoDayBtnImage;
        private Image autoWeatherBtnImage;
        private Image instantBtnImage;

        private bool expanded;
        private bool instantChanges = true;
        private bool suppressingSliderCallbacks;
        private Font uiFont;

        // Dirty-check & throttle caches so uGUI Canvas does zero work & zero GC when idle
        private StylizedWeatherKind lastHeaderWeather = (StylizedWeatherKind)(-1);
        private int lastHeaderMinute = -1;
        private float nextExpandedSyncTime;
        private bool forceFullSync = true;

        private void Awake()
        {
            if (!Application.isPlaying) return;
            ResolveSceneLighting();
            expanded = startExpanded;
        }

        private void Start()
        {
            if (!Application.isPlaying || !showHud) return;
            ResolveSceneLighting();
            if (sceneLighting == null) return;

            EnsureEventSystem();
            BuildUi();
            ApplyExpandedState();
            SyncUiFromLighting();
        }

        private void ResolveSceneLighting()
        {
            if (sceneLighting == null) sceneLighting = StylizedSceneLighting.Active;
            if (sceneLighting == null) sceneLighting = GetComponent<StylizedSceneLighting>();
            if (sceneLighting == null) sceneLighting = FindAnyObjectByType<StylizedSceneLighting>();
        }

        private void OnDestroy()
        {
            if (hudCanvas != null) Destroy(hudCanvas.gameObject);
            for (int i = 0; i < ownedRuntimeAssets.Count; i++)
            {
                if (ownedRuntimeAssets[i] != null) Destroy(ownedRuntimeAssets[i]);
            }
            ownedRuntimeAssets.Clear();
        }

        private void Update()
        {
            if (!Application.isPlaying || !showHud || hudCanvas == null) return;

            if (Keyboard.current != null && Keyboard.current.f6Key.wasPressedThisFrame)
            {
                expanded = !expanded;
                forceFullSync = true;
                ApplyExpandedState();
                ClearUiSelection();
            }

            if (sceneLighting == null)
            {
                sceneLighting = GetComponent<StylizedSceneLighting>() ?? FindAnyObjectByType<StylizedSceneLighting>();
                if (sceneLighting == null) return;
            }

            SyncUiFromLighting();
        }

        private void ApplyExpandedState()
        {
            if (bodyContainer != null) bodyContainer.SetActive(expanded);
            if (toggleIconText != null) toggleIconText.text = expanded ? "-" : "+";
        }

        private void SyncUiFromLighting()
        {
            float hour = sceneLighting.TimeOfDay;
            int totalMinutes = Mathf.FloorToInt(hour * 60f) % (24 * 60);
            int hh = totalMinutes / 60;
            int mm = totalMinutes % 60;
            StylizedWeatherKind curWeather = sceneLighting.Weather;

            if (headerSummaryText != null && (forceFullSync || curWeather != lastHeaderWeather || totalMinutes != lastHeaderMinute))
            {
                lastHeaderWeather = curWeather;
                lastHeaderMinute = totalMinutes;
                headerSummaryText.text = $"{curWeather} · {hh:00}:{mm:00}";
            }

            if (!expanded)
            {
                forceFullSync = false;
                return;
            }

            // Throttle expanded panel refresh to ~6 Hz (immediate when user clicks or opens panel)
            if (!forceFullSync && Time.unscaledTime < nextExpandedSyncTime)
            {
                return;
            }
            forceFullSync = false;
            nextExpandedSyncTime = Time.unscaledTime + 0.16f;

            StylizedLightingSample s = sceneLighting.CurrentSample;

            foreach (KeyValuePair<StylizedWeatherKind, Image> kv in presetButtonImages)
            {
                if (kv.Value != null)
                {
                    Color target = kv.Key == curWeather ? ActiveBtnColor : IdleBtnColor;
                    if (kv.Value.color != target) kv.Value.color = target;
                }
            }

            SetImageColorIfChanged(autoDayBtnImage, sceneLighting.AutoAdvanceDay ? ActiveBtnColor : IdleBtnColor);
            SetImageColorIfChanged(autoWeatherBtnImage, sceneLighting.AutoAdvanceWeather ? ActiveBtnColor : IdleBtnColor);
            SetImageColorIfChanged(instantBtnImage, instantChanges ? ActiveBtnColor : IdleBtnColor);

            suppressingSliderCallbacks = true;
            try
            {
                if (hourSlider != null) hourSlider.SetValueWithoutNotify(hour);
                if (hourValueText != null) hourValueText.text = $"{hh:00}:{mm:00}";

                float wheel = sceneLighting.WeatherWheel;
                if (wheelSlider != null) wheelSlider.SetValueWithoutNotify(wheel);
                if (wheelValueText != null) wheelValueText.text = $"{wheel:0.00}";

                if (windSlider != null) windSlider.SetValueWithoutNotify(s.Wind);
                if (windValueText != null) windValueText.text = $"{s.Wind:0.0}x";

                if (rainSlider != null) rainSlider.SetValueWithoutNotify(s.Rain);
                if (rainValueText != null) rainValueText.text = $"{Mathf.RoundToInt(s.Rain * 100f)}%";

                if (cloudsSlider != null) cloudsSlider.SetValueWithoutNotify(s.CloudCover);
                if (cloudsValueText != null) cloudsValueText.text = $"{Mathf.RoundToInt(s.CloudCover * 100f)}%";

                if (raysSlider != null) raysSlider.SetValueWithoutNotify(s.Rays);
                if (raysValueText != null) raysValueText.text = $"{Mathf.RoundToInt(s.Rays * 100f)}%";
            }
            finally
            {
                suppressingSliderCallbacks = false;
            }

            if (readoutText != null)
            {
                string stage = string.IsNullOrEmpty(s.StageName) ? "Day" : s.StageName;
                readoutText.text =
                    $"{stage} · Wet {Mathf.RoundToInt(s.WeatherWet * 100f)}% · Fog {Mathf.RoundToInt(s.WeatherFog * 100f)}%\n" +
                    $"Wind {s.Wind:0.0}x (+{s.Gust:0.0} gust) · Flash {Mathf.RoundToInt(s.Lightning * 100f)}%";
            }
        }

        private static void SetImageColorIfChanged(Image img, Color target)
        {
            if (img != null && img.color != target) img.color = target;
        }

        private void BuildUi()
        {
            uiFont = customFont != null ? customFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject canvasGo = new GameObject("StylizedWeatherTesterCanvas");
            hudCanvas = canvasGo.AddComponent<Canvas>();
            hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            hudCanvas.sortingOrder = 55;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Root panel anchored top-right
            GameObject panelGo = CreatePanel("WeatherPanel", canvasGo.transform, PanelBg);
            RectTransform panelRt = panelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(1f, 1f);
            panelRt.anchorMax = new Vector2(1f, 1f);
            panelRt.pivot = new Vector2(1f, 1f);
            panelRt.anchoredPosition = new Vector2(-14f, -14f);
            panelRt.sizeDelta = new Vector2(274f, 0f);

            VerticalLayoutGroup rootLayout = panelGo.AddComponent<VerticalLayoutGroup>();
            rootLayout.padding = new RectOffset(10, 10, 8, 8);
            rootLayout.spacing = 6f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            ContentSizeFitter panelFitter = panelGo.AddComponent<ContentSizeFitter>();
            panelFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Header bar (always visible)
            GameObject headerGo = new GameObject("Header", typeof(RectTransform));
            headerGo.transform.SetParent(panelGo.transform, false);
            HorizontalLayoutGroup headerLayout = headerGo.AddComponent<HorizontalLayoutGroup>();
            headerLayout.spacing = 6f;
            headerLayout.childAlignment = TextAnchor.MiddleLeft;
            headerLayout.childControlWidth = true;
            headerLayout.childControlHeight = true;
            headerLayout.childForceExpandWidth = false;
            headerLayout.childForceExpandHeight = false;

            // Blue [F6] WEATHER badge
            GameObject tagGo = CreatePanel("F6Badge", headerGo.transform, HeaderTagColor);
            LayoutElement tagLe = tagGo.AddComponent<LayoutElement>();
            tagLe.preferredWidth = 86f;
            tagLe.preferredHeight = 20f;
            CreateText("TagText", tagGo.transform, "F6 WEATHER", 10, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);

            // Live summary
            GameObject sumGo = new GameObject("Summary", typeof(RectTransform));
            sumGo.transform.SetParent(headerGo.transform, false);
            LayoutElement sumLe = sumGo.AddComponent<LayoutElement>();
            sumLe.flexibleWidth = 1f;
            sumLe.preferredHeight = 20f;
            headerSummaryText = CreateText("SummaryText", sumGo.transform, "Fair · 09:30", 11, FontStyle.Bold, TextPrimary, TextAnchor.MiddleLeft);

            // Expand/Collapse toggle button
            Button toggleBtn = CreateButton("ToggleBtn", headerGo.transform, "+", 22f, 20f, IdleBtnColor, () =>
            {
                expanded = !expanded;
                forceFullSync = true;
                ApplyExpandedState();
                ClearUiSelection();
            });
            toggleIconText = toggleBtn.GetComponentInChildren<Text>();

            // Collapsible Body
            bodyContainer = new GameObject("Body", typeof(RectTransform));
            bodyContainer.transform.SetParent(panelGo.transform, false);
            VerticalLayoutGroup bodyLayout = bodyContainer.AddComponent<VerticalLayoutGroup>();
            bodyLayout.spacing = 6f;
            bodyLayout.childControlWidth = true;
            bodyLayout.childControlHeight = true;
            bodyLayout.childForceExpandWidth = true;
            bodyLayout.childForceExpandHeight = false;

            // 3x3 Weather Presets Grid
            GameObject gridGo = new GameObject("PresetGrid", typeof(RectTransform));
            gridGo.transform.SetParent(bodyContainer.transform, false);
            GridLayoutGroup grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            grid.cellSize = new Vector2(80f, 22f);
            grid.spacing = new Vector2(5f, 4f);
            LayoutElement gridLe = gridGo.AddComponent<LayoutElement>();
            gridLe.preferredHeight = 74f;

            for (int i = 0; i < PresetOrder.Length; i++)
            {
                StylizedWeatherKind kind = PresetOrder[i];
                Button btn = CreateButton("Preset_" + kind, gridGo.transform, kind.ToString(), 80f, 22f, IdleBtnColor, () =>
                {
                    if (sceneLighting != null) sceneLighting.SetWeather(kind, instant: instantChanges);
                    forceFullSync = true;
                    ClearUiSelection();
                });
                presetButtonImages[kind] = btn.GetComponent<Image>();
            }

            // Sliders
            (hourSlider, hourValueText) = CreateSliderRow(bodyContainer.transform, "Hour", 0f, 24f, 9.5f, v =>
            {
                if (!suppressingSliderCallbacks && sceneLighting != null) sceneLighting.SetHour(v);
            });
            (wheelSlider, wheelValueText) = CreateSliderRow(bodyContainer.transform, "Wheel", 1f, 5f, 2f, v =>
            {
                if (!suppressingSliderCallbacks && sceneLighting != null) sceneLighting.SetWeatherWheel(v, instant: instantChanges);
            });
            (windSlider, windValueText) = CreateSliderRow(bodyContainer.transform, "Wind", 0f, 3.5f, 1f, v =>
            {
                if (!suppressingSliderCallbacks && sceneLighting != null) sceneLighting.SetWindOverride(v, instant: instantChanges);
            });
            (rainSlider, rainValueText) = CreateSliderRow(bodyContainer.transform, "Rain", 0f, 1f, 0f, v =>
            {
                if (!suppressingSliderCallbacks && sceneLighting != null) sceneLighting.SetRainOverride(v, instant: instantChanges);
            });
            (cloudsSlider, cloudsValueText) = CreateSliderRow(bodyContainer.transform, "Clouds", 0f, 1f, 0.25f, v =>
            {
                if (!suppressingSliderCallbacks && sceneLighting != null) sceneLighting.SetCloudsOverride(v, instant: instantChanges);
            });
            (raysSlider, raysValueText) = CreateSliderRow(bodyContainer.transform, "Rays", 0f, 1f, 0.55f, v =>
            {
                if (!suppressingSliderCallbacks && sceneLighting != null) sceneLighting.SetRaysOverride(v, instant: instantChanges);
            });

            // Action Toggles Row
            GameObject togglesGo = new GameObject("ToggleRow", typeof(RectTransform));
            togglesGo.transform.SetParent(bodyContainer.transform, false);
            HorizontalLayoutGroup togglesLayout = togglesGo.AddComponent<HorizontalLayoutGroup>();
            togglesLayout.spacing = 4f;
            togglesLayout.childControlWidth = true;
            togglesLayout.childControlHeight = true;
            togglesLayout.childForceExpandWidth = true;
            togglesLayout.childForceExpandHeight = false;
            LayoutElement togglesLe = togglesGo.AddComponent<LayoutElement>();
            togglesLe.preferredHeight = 22f;

            autoDayBtnImage = CreateButton("AutoDayBtn", togglesGo.transform, "Auto Day", 58f, 22f, IdleBtnColor, () =>
            {
                if (sceneLighting != null) sceneLighting.AutoAdvanceDay = !sceneLighting.AutoAdvanceDay;
                forceFullSync = true;
                ClearUiSelection();
            }).GetComponent<Image>();

            autoWeatherBtnImage = CreateButton("AutoWxBtn", togglesGo.transform, "Auto Wx", 58f, 22f, IdleBtnColor, () =>
            {
                if (sceneLighting != null) sceneLighting.AutoAdvanceWeather = !sceneLighting.AutoAdvanceWeather;
                forceFullSync = true;
                ClearUiSelection();
            }).GetComponent<Image>();

            instantBtnImage = CreateButton("InstantBtn", togglesGo.transform, "Instant", 52f, 22f, ActiveBtnColor, () =>
            {
                instantChanges = !instantChanges;
                forceFullSync = true;
                ClearUiSelection();
            }).GetComponent<Image>();

            Button boltBtn = CreateButton("LightningBtn", togglesGo.transform, "Bolt", 48f, 22f, BoltBtnColor, () =>
            {
                if (sceneLighting != null) sceneLighting.TriggerLightning();
                forceFullSync = true;
                ClearUiSelection();
            });
            Text boltTxt = boltBtn.GetComponentInChildren<Text>();
            if (boltTxt != null) boltTxt.color = GoldAccent;

            // Telemetry Readout
            GameObject readGo = new GameObject("Readout", typeof(RectTransform));
            readGo.transform.SetParent(bodyContainer.transform, false);
            LayoutElement readLe = readGo.AddComponent<LayoutElement>();
            readLe.preferredHeight = 28f;
            readoutText = CreateText("ReadoutText", readGo.transform, "Day · Wet 0% · Fog 0%", 10, FontStyle.Normal, TextMuted, TextAnchor.MiddleLeft);
        }

        private (Slider slider, Text valueText) CreateSliderRow(
            Transform parent,
            string label,
            float min,
            float max,
            float initial,
            UnityEngine.Events.UnityAction<float> onChanged)
        {
            GameObject row = new GameObject("Row_" + label, typeof(RectTransform));
            row.transform.SetParent(parent, false);
            HorizontalLayoutGroup hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 6f;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            LayoutElement rowLe = row.AddComponent<LayoutElement>();
            rowLe.preferredHeight = 18f;

            GameObject lblGo = new GameObject("Label", typeof(RectTransform));
            lblGo.transform.SetParent(row.transform, false);
            LayoutElement lblLe = lblGo.AddComponent<LayoutElement>();
            lblLe.preferredWidth = 44f;
            lblLe.preferredHeight = 18f;
            CreateText("LblText", lblGo.transform, label, 10, FontStyle.Bold, TextMuted, TextAnchor.MiddleLeft);

            // Slider container
            GameObject sliderGo = new GameObject("Slider_" + label, typeof(RectTransform));
            sliderGo.transform.SetParent(row.transform, false);
            LayoutElement sLe = sliderGo.AddComponent<LayoutElement>();
            sLe.flexibleWidth = 1f;
            sLe.preferredHeight = 16f;

            Slider slider = sliderGo.AddComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = initial;
            slider.direction = Slider.Direction.LeftToRight;

            // Track background
            GameObject bgGo = CreatePanel("Background", sliderGo.transform, SliderTrackColor);
            RectTransform bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.32f);
            bgRt.anchorMax = new Vector2(1f, 0.68f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            // Fill area
            GameObject fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(sliderGo.transform, false);
            RectTransform faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.32f);
            faRt.anchorMax = new Vector2(1f, 0.68f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            GameObject fillGo = CreatePanel("Fill", fillArea.transform, SliderFillColor);
            RectTransform fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            slider.fillRect = fillRt;

            // Handle area
            GameObject handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(sliderGo.transform, false);
            RectTransform haRt = handleArea.GetComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(4f, 0f);
            haRt.offsetMax = new Vector2(-4f, 0f);

            GameObject handleGo = CreatePanel("Handle", handleArea.transform, Color.white);
            RectTransform hRt = handleGo.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(10f, 14f);
            slider.targetGraphic = handleGo.GetComponent<Image>();
            slider.handleRect = hRt;
            slider.onValueChanged.AddListener(onChanged);

            // Value readout
            GameObject valGo = new GameObject("Value", typeof(RectTransform));
            valGo.transform.SetParent(row.transform, false);
            LayoutElement valLe = valGo.AddComponent<LayoutElement>();
            valLe.preferredWidth = 38f;
            valLe.preferredHeight = 18f;
            Text valTxt = CreateText("ValText", valGo.transform, "0", 10, FontStyle.Normal, TextPrimary, TextAnchor.MiddleRight);

            return (slider, valTxt);
        }

        private GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private Button CreateButton(
            string name,
            Transform parent,
            string label,
            float width,
            float height,
            Color bgColor,
            UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = CreatePanel(name, parent, bgColor);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;

            Button btn = go.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);

            CreateText("Label", go.transform, label, 10, FontStyle.Bold, TextPrimary, TextAnchor.MiddleCenter);
            return btn;
        }

        private Text CreateText(
            string name,
            Transform parent,
            string content,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Text t = go.AddComponent<Text>();
            t.font = uiFont;
            t.text = content;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            GameObject esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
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
