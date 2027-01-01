using System.Collections.Generic;
using EtherealStar.Locomotion;
using EtherealStar.Boss;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using EtherealStar.CameraRig;
using EtherealStar.Combat;

namespace EtherealStar.DevGym
{
    /// <summary>
    /// Native Unity uGUI replica of RigelFrix.github.io's Movement Gym HUD
    /// (loco/procedural-pose.js createDevHud + styles.css .dev-gym-badge):
    /// - Top-left translucent dark rounded card (rgba(18,20,28,0.85), 1px border, soft shadow)
    /// - Blue #0070f3 DEV ARENA pill + 180m x 180m · MOVEMENT GYM subtitle + Minimize/Expand button
    /// - Gold SPEED header + live speed readout + gradient pill track (#2f86d6 -> #5eb0ff / #ffc93c)
    ///   with glowing #ffc93c 180-turn threshold marker
    /// - Live 180-arm status (#a8a8b4 / #ffc93c ready / #f23a2e stagger) & gait/evolve/altitude line
    /// - 9 one-click station teleport buttons + gold-highlighted control shortcuts
    /// Clears EventSystem focus after button clicks so Spacebar jumps never re-trigger UI buttons.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Dev Gym/Movement Gym HUD")]
    public sealed class MovementGymHud : MonoBehaviour
    {
        private readonly struct GymStation
        {
            public readonly string Label;
            public readonly Vector3 Position;
            public readonly float YawDeg;

            public GymStation(string label, Vector3 pos, float yawDeg)
            {
                Label = label;
                Position = pos;
                YawDeg = yawDeg;
            }
        }

        // Exact RigelFrix world-dev-map.js stations mapped to Unity LH via (x_u, y_u, z_u) = (z_t, y_t, x_t)
        private static readonly GymStation[] Stations =
        {
            new("Hub",           new Vector3(5.0f,   0.0f,   0.0f), -135f),
            new("Sparring Bot",  new Vector3(7.0f,   0.0f,   1.5f),   66f),
            new("Boss Ring",     new Vector3(-21.5f, 0.0f,   0.0f),  -90f),
            new("Gunner Bot",    new Vector3(62.0f,  0.0f, -20.0f), -135f),
            new("Dodge Drone",   new Vector3(53.5f,  0.0f,  45.5f), -135f),
            new("8.5m Drop",     new Vector3(-32.0f, 8.5f, -39.0f),  -90f),
            new("5.4m Cliff",    new Vector3(-27.0f, 5.4f, -34.0f),  180f),
            new("Gap Course",    new Vector3(-18.0f, 0.0f,  37.0f),  -90f),
            new("Wave & Stairs", new Vector3(9.0f,   0.0f,  44.0f),  -90f),
            new("Slalom",        new Vector3(14.0f,  0.0f,  16.0f),    0f),
            new("Runway",        new Vector3(25.0f,  0.0f,   0.0f),   90f),
            new("Small Pads",    new Vector3(14.5f,  0.0f, -28.0f),   90f),
            new("Step Blocks",   new Vector3(-13.0f, 0.0f,  -4.5f),  180f),
        };

        // Exact styles.css palette
        private static readonly Color PanelBg = new(18f / 255f, 20f / 255f, 28f / 255f, 0.86f);
        private static readonly Color PanelBorder = new(1f, 1f, 1f, 0.16f);
        private static readonly Color TagBlue = new(0f, 112f / 255f, 243f / 255f, 1f);
        private static readonly Color SizeGray = new(208f / 255f, 208f / 255f, 216f / 255f, 1f);
        private static readonly Color TextLight = new(240f / 255f, 240f / 255f, 245f / 255f, 1f);
        private static readonly Color TextMuted = new(168f / 255f, 168f / 255f, 180f / 255f, 1f);
        private static readonly Color TextPhase = new(200f / 255f, 200f / 255f, 212f / 255f, 1f);
        private static readonly Color GoldAccent = new(1f, 201f / 255f, 60f / 255f, 1f);
        private static readonly Color TurningRed = new(242f / 255f, 58f / 255f, 46f / 255f, 1f);
        private static readonly Color TrackBg = new(1f, 1f, 1f, 0.10f);
        private static readonly Color ButtonBg = new(1f, 1f, 1f, 0.08f);
        private static readonly Color ButtonHover = new(1f, 1f, 1f, 0.18f);
        private static readonly Color ButtonPress = new(1f, 1f, 1f, 0.28f);
        private static readonly Color ButtonBorder = new(1f, 1f, 1f, 0.22f);
        private static readonly Color BarBlueStart = new(47f / 255f, 134f / 255f, 214f / 255f, 1f);
        private static readonly Color BarBlueEnd = new(94f / 255f, 176f / 255f, 1f, 1f);

        [SerializeField] private CharacterLocomotionController locomotion;
        [SerializeField] private bool showHud = true;
        [SerializeField] private Font customFont;

        private readonly List<Object> ownedRuntimeAssets = new();

        private Canvas hudCanvas;
        private GameObject detailsContainer;
        private GameObject sizeLabelGo;
        private Text toggleButtonText;
        private Text speedReadText;
        private RectTransform speedFillRect;
        private RawImage speedFillImage;
        private RectTransform speedMarkRect;
        private Text armText;
        private Text phaseText;
        private CharacterCombatStanceController stanceController;
        private ColossusBossController boss;
        private GameObject drillPanel;
        private Text drillLabel;
        private Text strikeLabel;
        private Image windupFill;

        private Texture2D blueGradientTex;
        private Texture2D readyGradientTex;
        private Sprite panelSprite;
        private Sprite pillSprite;
        private Sprite buttonFillSprite;
        private Sprite buttonBorderSprite;
        private Sprite trackSprite;

        private Font uiFont;
        private bool minimized;

        private void Awake()
        {
            if (locomotion == null)
            {
                locomotion = FindAnyObjectByType<CharacterLocomotionController>();
            }
            if (locomotion != null)
            {
                stanceController = locomotion.GetComponent<CharacterCombatStanceController>();
            }

            uiFont = customFont != null
                ? customFont
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            EnsureEventSystem();
            CreateProceduralUiTextures();
            BuildCanvasHierarchy();
        }

        private void OnEnable()
        {
            if (hudCanvas != null) hudCanvas.enabled = showHud;
        }

        private void OnDisable()
        {
            if (hudCanvas != null) hudCanvas.enabled = false;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < ownedRuntimeAssets.Count; i++)
            {
                if (ownedRuntimeAssets[i] != null)
                {
                    Destroy(ownedRuntimeAssets[i]);
                }
            }
            ownedRuntimeAssets.Clear();
        }

        private void LateUpdate()
        {
            if (hudCanvas == null) return;
            hudCanvas.enabled = showHud;
            if (showHud && drillPanel != null) UpdateDrill();
            if (!showHud || minimized || locomotion == null || locomotion.State == null || locomotion.Config == null)
            {
                return;
            }

            CharacterLocomotionState s = locomotion.State;
            CharacterLocomotionConfig cfg = locomotion.Config;
            if (stanceController == null && locomotion != null)
            {
                stanceController = locomotion.GetComponent<CharacterCombatStanceController>();
            }
            bool isArmed = stanceController != null && stanceController.IsArmed;
            CombatStanceCapabilities caps = s.ActiveCapabilities;

            float freeMaxSpeed = caps.canEvolvedSprint
                ? cfg.sprintSpeed
                : (caps.canRun ? cfg.runSpeed * caps.runSpeedMultiplier : cfg.jogSpeed * caps.walkSpeedMultiplier);
            float maxSpeed = Mathf.Max(0.01f, s.LockTargetActive ? cfg.lockRunSpeed * caps.lockMoveSpeedMultiplier : freeMaxSpeed);
            float pct = Mathf.Clamp01(s.SpeedMeter / maxSpeed);
            float markPct = Mathf.Clamp01(cfg.turn180SpeedMin / maxSpeed);

            bool speedReady = !s.LockTargetActive && caps.canEvolvedSprint && (s.SpeedMeter >= cfg.turn180SpeedMin || s.Turn180RecoveryT > 0f);
            bool animReady = s.Walk > 0.45f && (s.GaitEvolved || s.GaitLevel >= 0.45f || (s.SprintIntentActive && s.SpeedMeter >= cfg.turn180SpeedMin));
            bool ready180 = speedReady && (animReady || (s.Turn180RecoveryT > 0f && s.SprintIntentActive));

            speedReadText.text = $"{s.SpeedMeter:F1} / {maxSpeed:F1} m/s";

            speedFillRect.anchorMin = new Vector2(0f, 0f);
            speedFillRect.anchorMax = new Vector2(pct, 1f);
            speedFillRect.offsetMin = Vector2.zero;
            speedFillRect.offsetMax = Vector2.zero;
            speedFillImage.texture = ready180 ? readyGradientTex : blueGradientTex;

            speedMarkRect.anchorMin = new Vector2(markPct, 0f);
            speedMarkRect.anchorMax = new Vector2(markPct, 1f);
            speedMarkRect.anchoredPosition = Vector2.zero;

            if (s.CounterLandingPending && s.CounterLandingWindowOpen)
            {
                armText.text = $"LANDING ROLL — PRESS [{locomotion.CounterLandRollKeyLabel}] NOW!";
                armText.color = GoldAccent;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.CounterLandingPending && s.CounterLandingRollPressed)
            {
                armText.text = "LANDING ROLL ARMED!";
                armText.color = GoldAccent;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.CounterAttacking)
            {
                if (s.CounterSlipped)
                {
                    armText.text = $"GRIP SLIPPED! — TIME [{locomotion.CounterLandRollKeyLabel}] ON LAND";
                    armText.color = TurningRed;
                }
                else if (s.CounterReleased)
                {
                    armText.text = $"PERFECT COUNTER THROW! — TIME [{locomotion.CounterLandRollKeyLabel}] ON LAND";
                    armText.color = GoldAccent;
                }
                else if (s.CounterReleaseWindowOpen)
                {
                    armText.text = s.LockTargetActive
                        ? "RELEASE WINDOW — CLICK [LMB] TO THROW AT TARGET!"
                        : "RELEASE WINDOW — CLICK [LMB] TO THROW AT CURSOR!";
                    armText.color = GoldAccent;
                }
                else if (s.CounterCaught)
                {
                    armText.text = "PERFECT COUNTER — SPIN ACCELERATING...";
                    armText.color = TextMuted;
                }
                else
                {
                    armText.text = "PERFECT COUNTER — FLANK CATCH!";
                    armText.color = GoldAccent;
                }
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.CounterSlipFlashT > 0f)
            {
                armText.text = "GRIP SLIPPED!";
                armText.color = TurningRed;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.HasPerfectDodgeFollowUp && s.LockTargetActive)
            {
                armText.text = $"DODGE DRIVE ({s.PerfectDodgeFollowUpT:F1}s) — [SPACE] JUMP / FLIP!";
                armText.color = GoldAccent;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.HasPerfectDodgeFollowUp && s.Dodging)
            {
                armText.text = $"DODGE DRIVE ({s.PerfectDodgeFollowUpT:F1}s) — 2x[Shift] EVOLVED SPRINT!";
                armText.color = GoldAccent;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.HasPerfectDodgeFollowUp)
            {
                armText.text = $"DODGE DRIVE ({s.PerfectDodgeFollowUpT:F1}s) — [Shift] SKID / DIVE!";
                armText.color = GoldAccent;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.IsPerfectDodging || s.DodgeFlashTimer > 0f)
            {
                armText.text = "DODGE DRIVE!";
                armText.color = GoldAccent;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.Dodging && s.DodgeMode == DodgeMode.PerfectMacaco)
            {
                armText.text = "HANDSTAND DIVE (DODGE DRIVE)";
                armText.color = GoldAccent;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.Dodging && s.DodgeMode == DodgeMode.CenterBlock)
            {
                armText.text = "CENTER BLOCK";
                armText.color = TextMuted;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (locomotion.HasIncomingDodgeWindow)
            {
                bool canAerialCounter = EtherealStar.Combat.ProjectileCounterController.IsEligibleAerialState(s);
                armText.text = canAerialCounter
                    ? "INCOMING — [A/D + LMB] SIDE COUNTER / [Shift] EVADE!"
                    : "INCOMING — [Shift] DODGE DRIVE!";
                armText.color = TurningRed;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.Turning180)
            {
                armText.text = "180 STAGGER";
                armText.color = TurningRed;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (ready180)
            {
                armText.text = "180 READY (direct reverse)";
                armText.color = GoldAccent;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (isArmed && !s.LockTargetActive)
            {
                armText.text = "ARMED DEFENSE — [LMB] Sword · [RMB/C] Parry · [Tab] Unarmed";
                armText.color = GoldAccent;
                armText.fontStyle = FontStyle.Bold;
            }
            else if (s.LockTargetActive)
            {
                armText.text = isArmed
                    ? "ARMED LOCKED — [LMB] Sword · [RMB/C] Parry · [Shift] Evade"
                    : "LOCKED ON — [Shift] Block/Dodge · Dir+[Shift] Step";
                armText.color = TextMuted;
                armText.fontStyle = FontStyle.Normal;
            }
            else
            {
                armText.text = $"180 at {cfg.turn180SpeedMin:F1} m/s + run/sprint · [Tab] Armed";
                armText.color = TextMuted;
                armText.fontStyle = FontStyle.Normal;
            }

            string tag = s.GaitTier.ToString().ToUpperInvariant();
            if (s.LedgeHanging)
            {
                tag = s.LedgeHangStage switch
                {
                    LedgeHangStage.Grab => "LEDGE (GRAB)",
                    LedgeHangStage.PushOff => "LEDGE (PUSH-OFF 180)",
                    LedgeHangStage.PullUp => "LEDGE (PULL-UP)",
                    _ => s.LedgeHangShimmyBlend > 0.35f ? "LEDGE (SHIMMY)" : "LEDGE (HANG)",
                };
            }
            else if (s.Vaulting)
            {
                tag = "VAULT";
            }
            else if (s.Climbing)
            {
                tag = s.ClimbMode switch
                {
                    ClimbMode.WallGrab => "CLIMB (WALL CATCH)",
                    ClimbMode.ClimbUp => "CLIMB (CLIMB-UP)",
                    ClimbMode.Wall => s.ClimbMoveBlend > 0.35f ? "CLIMB (WALL)" : "CLIMB (WALL IDLE)",
                    _ => "CLIMB",
                };
            }
            else if (s.CounterAttacking) tag = s.CounterSlipped ? "PERFECT COUNTER (GRIP SLIP)" : (s.CounterReleased ? "PERFECT COUNTER (THROW RECOIL)" : (s.CounterReleaseWindowOpen ? "PERFECT COUNTER (CLICK LMB!)" : (s.CounterCaught ? "PERFECT COUNTER (SPIN)" : "PERFECT COUNTER (CATCH)")));
            else if (s.HardLanding) tag = s.HardLandIsRoll ? "ROLL LAND" : "HARD LAND";
            else if (s.MediumLanding) tag = "MED LAND";
            else if (s.Falling || (s.Jumping && s.JumpFalling)) tag = s.FallFastMix > 0.5f ? "FALL-RUN" : "FALL-IDLE";
            else if (s.Jumping) tag = $"JUMP ({s.JumpVariant.ToString().ToUpperInvariant()})";
            else if (s.Dodging)
            {
                tag = s.DodgeMode switch
                {
                    DodgeMode.CenterBlock => "CENTER BLOCK",
                    DodgeMode.DirectionalStep => s.DodgeStepKind switch
                    {
                        DodgeStepDirection.Forward => "STEP FWD",
                        DodgeStepDirection.Back => "STEP BACK",
                        DodgeStepDirection.Left => "STEP LEFT",
                        DodgeStepDirection.Right => "STEP RIGHT",
                        _ => "STEP DODGE",
                    },
                    DodgeMode.DodgeRoll => s.DodgeIsPerfect ? "PERFECT DODGE ROLL" : "DODGE ROLL",
                    DodgeMode.PerfectSkid => s.DodgeMirror ? "PERFECT SKID (R)" : "PERFECT SKID (L)",
                    DodgeMode.PerfectMacaco => "HANDSTAND DIVE",
                    DodgeMode.PerfectLimbo => s.DodgeMirror ? "DODGE BACK (R)" : "DODGE BACK (L)",
                    DodgeMode.PerfectSkidFwd => s.DodgeMirror ? "DODGE LEAN-BACK (R)" : "DODGE LEAN-BACK (L)",
                    DodgeMode.PerfectDuckAlt => s.DodgeMirror ? "DODGE FRONT-HAND (R)" : "DODGE FRONT-HAND (L)",
                    _ => s.DodgeMirror ? "DODGE FRONT (R)" : "DODGE FRONT (L)",
                };
            }
            else if (s.Rolling)
            {
                tag = s.RollAirEvade
                    ? "DODGE DRIVE (AIR EVADE)"
                    : (s.RollAirCorkscrew
                        ? "DODGE DRIVE (CORKSCREW)"
                        : (s.RollPerfectJump
                            ? "DODGE DRIVE (JUMP)"
                            : (s.RollBranchedFlip
                                ? "DODGE DRIVE (FLIP)"
                                : (s.RollIsPerfectFollowUp ? "DODGE DRIVE (DIVE)" : (s.RollFromLock ? "LOCK-ROLL" : "ROLL")))));
            }
            else if (s.Stopping) tag = "STOP";
            else if (s.LockTargetActive) tag = s.GaitTier == LocomotionGaitTier.Run ? "LOCK-RUN" : "LOCK-JOG";

            float evolve = s.GaitEvolved ? cfg.sprintEvolveTime : s.RunEvolveT;
            float posY = locomotion.transform.position.y;
            string camTag = string.Empty;
            GameCameraController camRig = GameCameraController.Active;
            if (camRig != null && camRig.ContextDirector != null)
            {
                string modeLabel = camRig.ActiveFocusMode switch
                {
                    CameraFocusMode.ManualLockOn => "LOCK",
                    CameraFocusMode.SoftFocus => "SOFT",
                    _ => "AWARE",
                };
                camTag = $" · cam={camRig.ActiveContextState} [{modeLabel}]";
            }
            string stanceTag = isArmed ? "[ARMED]" : "[UNARMED]";
            phaseText.text = isArmed
                ? $"{stanceTag} {tag} · y={posY:F2}m{camTag}"
                : (s.LockTargetActive
                    ? $"{stanceTag} {tag} · targeted (no evolve) · y={posY:F2}m{camTag}"
                    : $"{stanceTag} {tag} · evolve {evolve:F1} / {cfg.sprintEvolveTime:F1} s · y={posY:F2}m{camTag}");
        }

        private void ToggleMinimized()
        {
            minimized = !minimized;
            if (detailsContainer != null) detailsContainer.SetActive(!minimized);
            if (sizeLabelGo != null) sizeLabelGo.SetActive(!minimized);
            if (toggleButtonText != null) toggleButtonText.text = minimized ? "Expand" : "Minimize";
            ClearUiSelection();
        }

        private void WarpToStation(int index)
        {
            if (locomotion == null || index < 0 || index >= Stations.Length) return;
            GymStation st = Stations[index];
            locomotion.TeleportTo(st.Position, st.YawDeg);
            ClearUiSelection();
        }

        private static void ClearUiSelection()
        {
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            GameObject esGo = new("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
        }

        private void CreateProceduralUiTextures()
        {
            panelSprite = CreateRoundedBoxSprite("DevHud_Panel", 32, 8, 1, PanelBg, PanelBorder);
            pillSprite = CreateRoundedBoxSprite("DevHud_Tag", 20, 4, 0, Color.white, Color.clear);
            buttonFillSprite = CreateRoundedBoxSprite("DevHud_ButtonFill", 24, 4, 0, Color.white, Color.clear);
            buttonBorderSprite = CreateRoundedBoxSprite("DevHud_ButtonBorder", 24, 4, 1, Color.clear, ButtonBorder);
            trackSprite = CreateRoundedBoxSprite("DevHud_Track", 16, 4, 0, Color.white, Color.clear);

            blueGradientTex = CreateHorizontalGradient("DevHud_GradBlue", BarBlueStart, BarBlueEnd);
            readyGradientTex = CreateHorizontalGradient("DevHud_GradReady", BarBlueStart, GoldAccent);
        }

        private Sprite CreateRoundedBoxSprite(string name, int size, int radius, int borderPx, Color fill, Color border)
        {
            Texture2D tex = new(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            Color[] px = new Color[size * size];
            float r = Mathf.Max(1f, radius);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(r - 0.5f - x, x - (size - r - 0.5f)));
                    float dy = Mathf.Max(0f, Mathf.Max(r - 0.5f - y, y - (size - r - 0.5f)));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float edgeDist = r - dist;

                    if (edgeDist <= 0f)
                    {
                        px[y * size + x] = Color.clear;
                        continue;
                    }

                    float aa = Mathf.Clamp01(edgeDist);
                    Color c = fill;
                    if (borderPx > 0 && edgeDist <= borderPx + 0.5f)
                    {
                        float bMix = Mathf.Clamp01(borderPx + 0.5f - edgeDist);
                        c = Color.Lerp(fill, border, bMix * border.a + (1f - fill.a) * bMix);
                        c.a = Mathf.Max(fill.a, border.a) * aa;
                    }
                    else
                    {
                        c.a = fill.a * aa;
                    }

                    px[y * size + x] = c;
                }
            }

            tex.SetPixels(px);
            tex.Apply();

            float b = radius + 2;
            Sprite sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            sp.name = name;
            ownedRuntimeAssets.Add(tex);
            ownedRuntimeAssets.Add(sp);
            return sp;
        }

        private Texture2D CreateHorizontalGradient(string name, Color left, Color right)
        {
            const int w = 64;
            Texture2D tex = new(w, 2, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Color[] px = new Color[w * 2];
            for (int x = 0; x < w; x++)
            {
                Color c = Color.Lerp(left, right, x / (float)(w - 1));
                px[x] = c;
                px[w + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            ownedRuntimeAssets.Add(tex);
            return tex;
        }

        private void BuildCanvasHierarchy()
        {
            GameObject canvasGo = new("DevGymHUD_Canvas");
            canvasGo.transform.SetParent(transform, false);

            hudCanvas = canvasGo.AddComponent<Canvas>();
            hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            hudCanvas.sortingOrder = 30;
            hudCanvas.pixelPerfect = false;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            boss = FindAnyObjectByType<ColossusBossController>();
            if (boss != null) BuildDrill(canvasGo.transform);

            // Root top-left card (.dev-gym-badge)
            GameObject card = CreateUiObject("DevGymBadge", canvasGo.transform);
            RectTransform cardRt = card.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0f, 1f);
            cardRt.anchorMax = new Vector2(0f, 1f);
            cardRt.pivot = new Vector2(0f, 1f);
            cardRt.anchoredPosition = new Vector2(20f, -20f);
            cardRt.sizeDelta = new Vector2(400f, 0f);

            Image cardImg = card.AddComponent<Image>();
            cardImg.sprite = panelSprite;
            cardImg.type = Image.Type.Sliced;
            cardImg.color = Color.white;
            cardImg.raycastTarget = false; // pointer-events: none (only buttons intercept!)

            Shadow cardShadow = card.AddComponent<Shadow>();
            cardShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
            cardShadow.effectDistance = new Vector2(0f, -4f);

            VerticalLayoutGroup cardVlg = card.AddComponent<VerticalLayoutGroup>();
            cardVlg.padding = new RectOffset(16, 16, 10, 12);
            cardVlg.spacing = 6f;
            cardVlg.childAlignment = TextAnchor.UpperLeft;
            cardVlg.childControlWidth = true;
            cardVlg.childControlHeight = true;
            cardVlg.childForceExpandWidth = true;
            cardVlg.childForceExpandHeight = false;

            ContentSizeFitter cardCsf = card.AddComponent<ContentSizeFitter>();
            cardCsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            cardCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 1. Header Row (.dev-gym-header)
            GameObject header = CreateUiObject("Header", card.transform);
            HorizontalLayoutGroup headerHlg = header.AddComponent<HorizontalLayoutGroup>();
            headerHlg.spacing = 10f;
            headerHlg.childAlignment = TextAnchor.MiddleLeft;
            headerHlg.childControlWidth = true;
            headerHlg.childControlHeight = true;
            headerHlg.childForceExpandWidth = false;
            headerHlg.childForceExpandHeight = false;

            // Blue DEV ARENA pill (.dev-tag)
            GameObject tagGo = CreateUiObject("DevTag", header.transform);
            Image tagImg = tagGo.AddComponent<Image>();
            tagImg.sprite = pillSprite;
            tagImg.type = Image.Type.Sliced;
            tagImg.color = TagBlue;
            tagImg.raycastTarget = false;
            HorizontalLayoutGroup tagHlg = tagGo.AddComponent<HorizontalLayoutGroup>();
            tagHlg.padding = new RectOffset(8, 8, 3, 3);
            tagHlg.childAlignment = TextAnchor.MiddleCenter;
            CreateText("Text", tagGo.transform, "DEV ARENA", 11, FontStyle.Bold, Color.white);

            // Subtitle (.dev-size)
            Text sizeTxt = CreateText("DevSize", header.transform, "180m × 180m · MOVEMENT GYM", 12, FontStyle.Bold, SizeGray);
            sizeLabelGo = sizeTxt.gameObject;
            LayoutElement sizeLe = sizeLabelGo.AddComponent<LayoutElement>();
            sizeLe.flexibleWidth = 1f;

            // Spacer when minimized so toggle stays right-aligned
            GameObject spacer = CreateUiObject("Spacer", header.transform);
            spacer.AddComponent<LayoutElement>().flexibleWidth = 0.01f;

            // Minimize/Expand button (.dev-gym-toggle)
            Button toggleBtn = CreateStyledButton("ToggleBtn", header.transform, "Minimize", 11, 26f, 10, 4, out toggleButtonText);
            toggleBtn.onClick.AddListener(ToggleMinimized);

            // 2. Collapsible Details (.dev-gym-details)
            detailsContainer = CreateUiObject("Details", card.transform);
            VerticalLayoutGroup detVlg = detailsContainer.AddComponent<VerticalLayoutGroup>();
            detVlg.spacing = 6f;
            detVlg.childAlignment = TextAnchor.UpperLeft;
            detVlg.childControlWidth = true;
            detVlg.childControlHeight = true;
            detVlg.childForceExpandWidth = true;
            detVlg.childForceExpandHeight = false;

            // 2A. Speed Meter (.dev-speed)
            GameObject speedBlock = CreateUiObject("SpeedBlock", detailsContainer.transform);
            VerticalLayoutGroup spdVlg = speedBlock.AddComponent<VerticalLayoutGroup>();
            spdVlg.spacing = 4f;
            spdVlg.childControlWidth = true;
            spdVlg.childControlHeight = true;
            spdVlg.childForceExpandWidth = true;
            spdVlg.childForceExpandHeight = false;

            GameObject spdTop = CreateUiObject("SpeedTop", speedBlock.transform);
            HorizontalLayoutGroup spdTopHlg = spdTop.AddComponent<HorizontalLayoutGroup>();
            spdTopHlg.childControlWidth = true;
            spdTopHlg.childControlHeight = true;
            spdTopHlg.childForceExpandWidth = false;

            Text spdLabel = CreateText("SpeedLabel", spdTop.transform, "SPEED", 13, FontStyle.Bold, GoldAccent);
            spdLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            speedReadText = CreateText("SpeedRead", spdTop.transform, "0.0 / 10.5 m/s", 12, FontStyle.Normal, TextLight);
            speedReadText.alignment = TextAnchor.MiddleRight;

            // Speed Track (.dev-speed-track)
            GameObject track = CreateUiObject("SpeedTrack", speedBlock.transform);
            LayoutElement trackLe = track.AddComponent<LayoutElement>();
            trackLe.minHeight = 9f;
            trackLe.preferredHeight = 9f;
            Image trackImg = track.AddComponent<Image>();
            trackImg.sprite = trackSprite;
            trackImg.type = Image.Type.Sliced;
            trackImg.color = TrackBg;
            trackImg.raycastTarget = false;

            GameObject fillGo = CreateUiObject("Fill", track.transform);
            speedFillRect = fillGo.GetComponent<RectTransform>();
            speedFillRect.anchorMin = Vector2.zero;
            speedFillRect.anchorMax = new Vector2(0f, 1f);
            speedFillRect.offsetMin = Vector2.zero;
            speedFillRect.offsetMax = Vector2.zero;
            speedFillImage = fillGo.AddComponent<RawImage>();
            speedFillImage.texture = blueGradientTex;
            speedFillImage.raycastTarget = false;

            // 180-turn golden threshold tick (.dev-speed-mark)
            GameObject markGo = CreateUiObject("Turn180Mark", track.transform);
            speedMarkRect = markGo.GetComponent<RectTransform>();
            speedMarkRect.anchorMin = new Vector2(0.57f, 0f);
            speedMarkRect.anchorMax = new Vector2(0.57f, 1f);
            speedMarkRect.sizeDelta = new Vector2(2f, 4f);
            speedMarkRect.anchoredPosition = Vector2.zero;
            Image markImg = markGo.AddComponent<Image>();
            markImg.color = GoldAccent;
            markImg.raycastTarget = false;
            Outline markGlow = markGo.AddComponent<Outline>();
            markGlow.effectColor = new Color(1f, 201f / 255f, 60f / 255f, 0.55f);
            markGlow.effectDistance = new Vector2(1.5f, 0f);

            // Arm & Phase Readouts
            armText = CreateText("SpeedArm", speedBlock.transform, "180 at 6.0 m/s + run/sprint", 11, FontStyle.Normal, TextMuted);
            phaseText = CreateText("SpeedPhase", speedBlock.transform, "JOG · evolve 0.0 / 0.65 s · y=0.00m", 11, FontStyle.Normal, TextPhase);

            // 2B. Station Warps (2 clean rows: 5 buttons + 4 buttons, matching RigelFrix flex wrap)
            GameObject warpsRoot = CreateUiObject("StationWarps", detailsContainer.transform);
            VerticalLayoutGroup warpsVlg = warpsRoot.AddComponent<VerticalLayoutGroup>();
            warpsVlg.spacing = 4f;
            warpsVlg.padding = new RectOffset(0, 0, 2, 2);
            warpsVlg.childControlWidth = true;
            warpsVlg.childControlHeight = true;
            warpsVlg.childForceExpandWidth = true;
            warpsVlg.childForceExpandHeight = false;

            int[] rowCounts = { 4, 4, 3 };
            int stationIdx = 0;
            for (int r = 0; r < rowCounts.Length; r++)
            {
                GameObject row = CreateUiObject($"WarpRow_{r}", warpsRoot.transform);
                HorizontalLayoutGroup rowHlg = row.AddComponent<HorizontalLayoutGroup>();
                rowHlg.spacing = 4f;
                rowHlg.childControlWidth = true;
                rowHlg.childControlHeight = true;
                rowHlg.childForceExpandWidth = false;
                rowHlg.childForceExpandHeight = false;

                for (int c = 0; c < rowCounts[r] && stationIdx < Stations.Length; c++)
                {
                    int captured = stationIdx;
                    Button btn = CreateStyledButton($"Warp_{Stations[captured].Label}", row.transform, Stations[captured].Label, 10, 22f, 7, 2, out _);
                    btn.onClick.AddListener(() => WarpToStation(captured));
                    stationIdx++;
                }
            }

            // 2C. Shortcuts Legend (.dev-gym-shortcuts with #ffd873 gold keys)
            string shortcuts =
                "<color=#ffd873><b>[Tab]</b></color> Armed / Unarmed · <color=#ffd873><b>[WASD]</b></color> Move / Shimmy · <color=#ffd873><b>[Shift]</b></color> Sprint / Dodge\n" +
                "<color=#ffd873><b>[Space]</b></color> Jump / Push-Off · <color=#ffd873><b>[R/X]</b></color> Roll / Drop · <color=#ffd873><b>[K]</b></color> 3-Hit Kick (Unarmed)\n" +
                "<color=#ffd873><b>[RMB/C]</b></color> Armed Parry · <color=#ffd873><b>[Alt+RMB]</b></color> Armed Orbit · <color=#ffd873><b>[T]</b></color> Lock-On\n" +
                "<color=#ffd873><b>[Y]</b></color> Backflip · <color=#ffd873><b>[B]</b></color> Dummy Spin · <color=#ffd873><b>[F8]</b></color> Drone · <color=#ffd873><b>[Scroll]</b></color> Zoom";
            Text shortcutTxt = CreateText("Shortcuts", detailsContainer.transform, shortcuts, 11, FontStyle.Normal, TextMuted);
            shortcutTxt.supportRichText = true;
            shortcutTxt.lineSpacing = 1.18f;
        }

        private void BuildDrill(Transform canvas)
        {
            drillPanel = CreateUiObject("Ashen Regent", canvas);
            var panel = (RectTransform)drillPanel.transform;
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 1f);
            panel.anchoredPosition = new Vector2(0f, -20f);
            panel.sizeDelta = new Vector2(374f, 75f);
            Image bg = drillPanel.AddComponent<Image>();
            bg.sprite = panelSprite;
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = false;

            var button = CreateStyledButton("CycleDrill", panel, "", 12, 28f, 6, 3, out drillLabel);
            button.targetGraphic.color = Color.white;
            var rt = (RectTransform)button.transform;
            rt.sizeDelta = new Vector2(354f, 26f);
            rt.anchoredPosition = new Vector2(0, 17f);
            button.onClick.AddListener(() =>
            {
                if (boss != null) boss.CycleDrill();
                ClearUiSelection();
            });
            strikeLabel = CreateText("Attack", panel, "", 14, FontStyle.Bold, GoldAccent);
            strikeLabel.alignment = TextAnchor.MiddleCenter;
            strikeLabel.rectTransform.sizeDelta = new Vector2(360f, 24f);
            strikeLabel.rectTransform.anchoredPosition = new Vector2(0, -10f);
            windupFill = CreateUiObject("Commitment", panel).AddComponent<Image>();
            windupFill.sprite = pillSprite;
            windupFill.type = Image.Type.Filled;
            windupFill.fillMethod = Image.FillMethod.Horizontal;
            windupFill.raycastTarget = false;
            windupFill.rectTransform.sizeDelta = new Vector2(352f, 4f);
            windupFill.rectTransform.anchoredPosition = new Vector2(0, -29f);
            drillPanel.SetActive(false);
        }

        private void UpdateDrill()
        {
            bool visible = boss != null && boss.isActiveAndEnabled && locomotion != null && !minimized &&
                           (boss.transform.position - locomotion.transform.position).sqrMagnitude < 144f;
            drillPanel.SetActive(visible);
            if (!visible) return;
            drillLabel.text = boss.Drill switch
            {
                RegentDrill.HighOnly => "ASHEN REGENT    /    DRILL   HIGH ONLY   >",
                RegentDrill.StompOnly => "ASHEN REGENT    /    DRILL   RIFT STOMP   >",
                RegentDrill.ReturnOnly => "ASHEN REGENT    /    DRILL   LEFT SWEEP   >",
                RegentDrill.RakeOnly => "ASHEN REGENT    /    DRILL   DIAGONAL   >",
                RegentDrill.SlamOnly => "ASHEN REGENT    /    DRILL   SLAM ONLY   >",
                RegentDrill.DoubleSweep => "ASHEN REGENT    /    DRILL   DOUBLE SWEEP   >",
                _ => "ASHEN REGENT    /    DRILL   MIXED   >"
            };
            bool locked = boss.IsPlayerTarget && locomotion.State != null && locomotion.State.LockTargetActive;
            bool now = locked && locomotion.HasIncomingDodgeWindow;
            string result = boss.Outcome;
            strikeLabel.color = result == "HIT" ? TurningRed : result == "PERFECT DODGE" || now
                ? new Color(0.42f, 1f, 0.78f) : GoldAccent;
            windupFill.color = strikeLabel.color;
            windupFill.fillAmount = boss.IsAttacking ? boss.WindupProgress : 0f;
            strikeLabel.text = !locked ? "MMB / T   Lock on to practice" :
                !boss.IsAttacking ? "Watch the hands" :
                result != null ? result : boss.CurrentAttack switch
                {
                    RegentAttack.HighSweep => now ? "HIGH   /   RMB now" : "HIGH SWEEP   /   Duck",
                    RegentAttack.ReturnSweep => now ? "LEFT   /   RMB now" : "LEFT SWEEP   /   Duck",
                    RegentAttack.DiagonalRake => now ? "RAKE   /   Move + RMB now" : "DIAGONAL RAKE   /   Sidestep",
                    RegentAttack.RiftStomp => now ? "SPIKES   /   Move + RMB now" : "RIFT STOMP   /   Leave the ring",
                    _ => now ? "SLAM   /   Move + RMB now" : "OVERHEAD SLAM   /   Sidestep"
                };
        }

        private Button CreateStyledButton(string name, Transform parent, string label, int fontSize, float minHeight, int padH, int padV, out Text labelText)
        {
            GameObject go = CreateUiObject(name, parent);
            Image img = go.AddComponent<Image>();
            img.sprite = buttonFillSprite;
            img.type = Image.Type.Sliced;
            img.color = ButtonBg;
            img.raycastTarget = true;

            GameObject borderGo = CreateUiObject("Border", go.transform);
            RectTransform brt = borderGo.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            LayoutElement ble = borderGo.AddComponent<LayoutElement>();
            ble.ignoreLayout = true;
            Image bImg = borderGo.AddComponent<Image>();
            bImg.sprite = buttonBorderSprite;
            bImg.type = Image.Type.Sliced;
            bImg.color = Color.white;
            bImg.raycastTarget = false;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock cb = btn.colors;
            cb.normalColor = ButtonBg;
            cb.highlightedColor = ButtonHover;
            cb.pressedColor = ButtonPress;
            cb.selectedColor = ButtonBg;
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.06f;
            btn.colors = cb;

            Navigation nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;

            HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(padH, padH, padV, padV);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;

            LayoutElement le = go.AddComponent<LayoutElement>();
            le.minHeight = minHeight;

            labelText = CreateText("Label", go.transform, label, fontSize, FontStyle.Bold, new Color(243f / 255f, 244f / 255f, 246f / 255f, 1f));
            labelText.alignment = TextAnchor.MiddleCenter;
            return btn;
        }

        private Text CreateText(string name, Transform parent, string content, int fontSize, FontStyle style, Color color)
        {
            GameObject go = CreateUiObject(name, parent);
            Text txt = go.AddComponent<Text>();
            txt.font = uiFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        private static GameObject CreateUiObject(string name, Transform parent)
        {
            GameObject go = new(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }
    }
}
