using Stylized.Lighting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stylized.Vfx
{
    /// <summary>
    /// Modular Perfect Dash directional smoke-and-wind shockwave (<see cref="IPerfectDodgeVfxModule"/>).
    /// Fires strictly once at the Perfect Dash origin — NEVER a continuous character-following trail
    /// and NEVER a heavy 360-degree round cloud explosion.
    ///
    /// Composed of two tightly coordinated, short-lived layers:
    /// 1. A sculpted 3D curved crescent shockwave barrier mesh that erupts at the dash origin and
    ///    surges rapidly outward along Niko's dash direction before tearing apart into wind-sheared wisps.
    /// 2. A small, controlled set of forward-arc smoke billows and crisp leading flecks stretched along
    ///    the dash trajectory and dispersed cleanly by <see cref="StylizedWindRibbons"/> airflow.
    /// Zero per-frame heap allocations; all barrier meshes, puffs, and MaterialPropertyBlocks are pooled upfront.
    /// </summary>
    public sealed class PerfectDodgeSmokeBurstModule : IPerfectDodgeVfxModule
    {
        private const int MaxBillowsPerBurst = 10;
        private const int MaxFlecksPerBurst = 8;
        private const int MaxPuffsPerBurst = MaxBillowsPerBurst + MaxFlecksPerBurst;

        private const int BarrierSegsU = 20;
        private const int BarrierSegsV = 5;
        private const int BarrierVertCount = (BarrierSegsU + 1) * (BarrierSegsV + 1);
        private const int BarrierIndexCount = BarrierSegsU * BarrierSegsV * 6;
        private const float CrescentHalfAngleRad = 66f * Mathf.Deg2Rad;

        private static readonly Color DaySmokeHi = new(0.99f, 0.995f, 1.0f, 1.0f);
        private static readonly Color DaySmokeLo = new(0.56f, 0.62f, 0.72f, 1.0f);
        private static readonly Color NightSmokeHi = new(0.84f, 0.89f, 0.98f, 1.0f);
        private static readonly Color NightSmokeLo = new(0.42f, 0.50f, 0.65f, 1.0f);

        private static readonly int HiColorId = Shader.PropertyToID("_HiColor");
        private static readonly int LoColorId = Shader.PropertyToID("_LoColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int AgeId = Shader.PropertyToID("_Age");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int EffectTimeId = Shader.PropertyToID("_EffectTime");
        private static readonly int StyleId = Shader.PropertyToID("_Style");
        private static readonly int DepthFadeId = Shader.PropertyToID("_DepthFade");
        private static readonly int CharacterCenterId = Shader.PropertyToID("_CharacterCenterWS");

        private sealed class PuffSlot
        {
            public bool Alive;
            public bool IsFleck;
            public Vector3 Position;
            public Vector3 BlastVelocity;
            public Vector3 WindVelocity;
            public Vector3 StretchDir;
            public float Age;
            public float Life;
            public float Delay;
            public float Size0;
            public float Size1;
            public float StretchX;
            public float FlattenY;
            public float BaseAlpha;
            public float Seed;
            public float FloorY;
            public MaterialPropertyBlock Mpb;
        }

        private sealed class SmokeBurst
        {
            public bool Alive;
            public float Age;
            public float MaxLife;
            public Vector3 OriginPosition;
            public Vector3 DodgeDirection;
            public Vector3 FrameRight;
            public Vector3 FrameUp;
            public bool IsDirectional;
            public Transform CharacterRoot;

            public bool BarrierActive;
            public float BarrierLife;
            public float BarrierSeed;
            public Vector3 BarrierWindDrift;
            public Vector3 BarrierLeadingCenter;
            public Mesh BarrierMesh;
            public Vector3[] BarrierVerts;
            public MaterialPropertyBlock BarrierMpb;

            public int PuffCount;
            public readonly PuffSlot[] Puffs = new PuffSlot[MaxPuffsPerBurst];

            public SmokeBurst(int poolIndex)
            {
                for (int i = 0; i < MaxPuffsPerBurst; i++)
                {
                    Puffs[i] = new PuffSlot { Mpb = new MaterialPropertyBlock() };
                }
                BarrierVerts = new Vector3[BarrierVertCount];
                BarrierMesh = BuildBarrierMesh(poolIndex, BarrierVerts);
                BarrierMpb = new MaterialPropertyBlock();
            }
        }

        private readonly PerfectDodgeVfxConfig.SmokeBurstSettings settings;
        private readonly SmokeBurst[] burstPool;

        private Mesh unitQuad;
        private Material material;
        private Material ownedMaterial;
        private float effectClock;
        private int totalBurstsSpawned;
        private bool disposed;

        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < burstPool.Length; i++)
                {
                    if (burstPool[i].Alive) count++;
                }
                return count;
            }
        }

        public int ActiveBarrierCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < burstPool.Length; i++)
                {
                    SmokeBurst b = burstPool[i];
                    if (b.Alive && b.BarrierActive && b.Age < b.BarrierLife) count++;
                }
                return count;
            }
        }

        public int ActivePuffCount
        {
            get
            {
                int count = 0;
                for (int b = 0; b < burstPool.Length; b++)
                {
                    SmokeBurst burst = burstPool[b];
                    if (!burst.Alive) continue;
                    for (int i = 0; i < burst.PuffCount; i++)
                    {
                        if (burst.Puffs[i].Alive) count++;
                    }
                }
                return count;
            }
        }

        public int TotalBurstsSpawned => totalBurstsSpawned;

        public PerfectDodgeSmokeBurstModule(PerfectDodgeVfxConfig.SmokeBurstSettings smokeSettings)
        {
            settings = smokeSettings ?? new PerfectDodgeVfxConfig.SmokeBurstSettings();
            int poolCount = Mathf.Clamp(settings.burstPoolSize, 2, 6);
            burstPool = new SmokeBurst[poolCount];
            for (int i = 0; i < poolCount; i++)
            {
                burstPool[i] = new SmokeBurst(i);
            }

            unitQuad = BuildUnitQuad();
            EnsureMaterial();
        }

        /// <summary>
        /// Computes the directional smoke shockwave velocity for a forward-arc wave element positioned
        /// at <paramref name="arcAngleRad"/> relative to <paramref name="dodgeDir"/>.
        /// Guarantees forward-dominated shockwave expansion along the dash direction with clean lateral spread.
        /// </summary>
        public static Vector3 ComputeDirectionalShockwaveVelocity(
            Vector3 dodgeDir,
            Vector3 frameRight,
            Vector3 frameUp,
            float arcAngleRad,
            float forwardSurgeSpeed,
            float lateralSpreadSpeed,
            float liftSpeed)
        {
            Vector3 fwd = dodgeDir.sqrMagnitude > 1e-4f ? dodgeDir.normalized : Vector3.forward;
            Vector3 right = frameRight.sqrMagnitude > 1e-4f ? frameRight.normalized : Vector3.right;
            Vector3 up = frameUp.sqrMagnitude > 1e-4f ? frameUp.normalized : Vector3.up;

            float cosA = Mathf.Cos(arcAngleRad);
            float sinA = Mathf.Sin(arcAngleRad);
            // Center of the shockwave surges strongest forward; flanks fan outward while still driving forward
            float fwdScale = Mathf.Lerp(0.68f, 1.08f, Mathf.Clamp01(cosA));
            return fwd * (Mathf.Max(0f, forwardSurgeSpeed) * fwdScale)
                 + right * (sinA * Mathf.Max(0f, lateralSpreadSpeed))
                 + up * liftSpeed;
        }

        /// <summary>
        /// Evaluates subtle curl swirl that breaks apart dispersing wisps without swirling them back onto Niko.
        /// </summary>
        public static Vector3 SampleDispersionCurl(Vector3 worldPos, float time, float strength)
        {
            if (strength <= 1e-4f) return Vector3.zero;
            float x = worldPos.x * 0.95f + time * 0.65f;
            float y = worldPos.y * 1.10f - time * 0.35f;
            float z = worldPos.z * 0.95f + time * 0.55f;

            float cx = Mathf.Sin(z) * Mathf.Cos(y) + Mathf.Cos(z * 1.85f - time * 0.8f) * 0.38f;
            float cy = Mathf.Sin(x + z) * 0.22f;
            float cz = -Mathf.Cos(x) * Mathf.Sin(y) - Mathf.Sin(x * 1.85f + time * 0.7f) * 0.38f;
            return new Vector3(cx * 0.65f, cy * 0.24f, cz * 0.65f) * strength;
        }

        /// <summary>
        /// Returns the current world-space leading center of the first active directional shockwave barrier
        /// and the average displacement of its puffs relative to origin (used for directional verification tests).
        /// </summary>
        public bool TryGetActiveShockwaveCentroid(out Vector3 origin, out Vector3 barrierCenter, out Vector3 avgPuffPos)
        {
            origin = Vector3.zero;
            barrierCenter = Vector3.zero;
            avgPuffPos = Vector3.zero;

            for (int b = 0; b < burstPool.Length; b++)
            {
                SmokeBurst burst = burstPool[b];
                if (!burst.Alive) continue;

                origin = burst.OriginPosition;
                barrierCenter = burst.BarrierLeadingCenter;

                Vector3 sum = Vector3.zero;
                int liveCount = 0;
                for (int i = 0; i < burst.PuffCount; i++)
                {
                    if (!burst.Puffs[i].Alive) continue;
                    sum += burst.Puffs[i].Position;
                    liveCount++;
                }
                avgPuffPos = liveCount > 0 ? sum / liveCount : origin;
                return true;
            }
            return false;
        }

        public void Trigger(in PerfectDodgeEvent evt)
        {
            if (disposed || !settings.enabled) return;

            EnsureMaterial();
            SmokeBurst burst = AcquireBurst();
            burst.Alive = true;
            burst.Age = 0f;
            burst.OriginPosition = evt.OriginPosition;
            burst.IsDirectional = evt.IsDirectional && evt.DodgeDirection.sqrMagnitude > 1e-4f;
            burst.DodgeDirection = burst.IsDirectional ? evt.DodgeDirection.normalized : Vector3.forward;
            burst.CharacterRoot = evt.CharacterRoot;

            BuildShockwaveBasis(burst.DodgeDirection, out burst.FrameRight, out burst.FrameUp);

            totalBurstsSpawned++;
            int seedBase = totalBurstsSpawned * 97 + Mathf.Abs(evt.AttackId) * 23;

            // 1. Directional Curved 3D Shockwave Barrier (directional Perfect Dashes only)
            burst.BarrierActive = burst.IsDirectional && settings.enableShockwaveBarrier;
            burst.BarrierLife = Mathf.Clamp(settings.barrierLifetime, 0.16f, 0.65f);
            burst.BarrierSeed = 1.0f + Hash01(seedBase + 3) * 80f;
            burst.BarrierWindDrift = Vector3.zero;
            burst.BarrierLeadingCenter = burst.OriginPosition + burst.DodgeDirection * 0.25f;

            float maxLife = burst.BarrierActive ? burst.BarrierLife : 0f;

            // 2. Controlled Forward-Arc Billows & Leading Flecks
            int billowCount = Mathf.Clamp(settings.billowCount, 0, MaxBillowsPerBurst);
            int fleckCount = Mathf.Clamp(settings.fleckCount, 0, MaxFlecksPerBurst);
            if (!burst.IsDirectional)
            {
                // Directionless dodge (Duck/Limbo): ultra-compact subtle micro-shock, never a heavy round cloud
                billowCount = Mathf.Min(billowCount, 4);
                fleckCount = Mathf.Min(fleckCount, 2);
            }

            int total = billowCount + fleckCount;
            burst.PuffCount = total;

            float floorY = evt.OriginPosition.y;
            float baseSpin = Hash01(seedBase) * Mathf.PI * 2f;

            for (int i = 0; i < billowCount; i++)
            {
                PuffSlot p = burst.Puffs[i];
                int k = seedBase + i * 17;
                float h0 = Hash01(k + 1);
                float h1 = Hash01(k + 2);
                float h2 = Hash01(k + 3);
                float h3 = Hash01(k + 4);

                Vector3 spawnPos;
                Vector3 blastVel;
                float stretchX;
                float flattenY;
                float szScale;
                float lifeScale;

                if (burst.IsDirectional)
                {
                    // Place strictly across the forward crescent arc (-58 deg .. +58 deg) facing the dash direction
                    float u = billowCount > 1 ? (i / (float)(billowCount - 1)) : 0.5f;
                    float arcAngle = Mathf.Lerp(-58f, 58f, u) * Mathf.Deg2Rad + (h0 - 0.5f) * 0.16f;
                    float cosA = Mathf.Cos(arcAngle);
                    float sinA = Mathf.Sin(arcAngle);
                    float crown = 1f - Mathf.Abs(u * 2f - 1f);

                    float initRadius = Mathf.Lerp(0.28f, 0.52f, h1) * settings.globalScale;
                    float initHeight = Mathf.Lerp(0.22f, 0.72f, 0.35f + crown * 0.45f + (h2 - 0.5f) * 0.25f) * settings.globalScale;
                    spawnPos = evt.OriginPosition
                        + burst.DodgeDirection * (0.18f + cosA * initRadius * 0.75f)
                        + burst.FrameRight * (sinA * initRadius)
                        + burst.FrameUp * initHeight;

                    float lateralSpd = Mathf.Lerp(settings.minBlastSpeed, settings.maxBlastSpeed, h3);
                    float liftSpd = Mathf.Lerp(0.18f, 0.68f, crown * 0.6f + h2 * 0.4f);
                    blastVel = ComputeDirectionalShockwaveVelocity(
                        burst.DodgeDirection,
                        burst.FrameRight,
                        burst.FrameUp,
                        arcAngle,
                        settings.directionalPushSpeed * Mathf.Lerp(0.86f, 1.14f, h1),
                        lateralSpd,
                        liftSpd);

                    stretchX = Mathf.Lerp(1.55f, 2.05f, h3);
                    flattenY = Mathf.Lerp(0.64f, 0.78f, h2);
                    szScale = Mathf.Lerp(0.84f, 1.14f, 0.3f + crown * 0.5f + h0 * 0.2f) * settings.globalScale;
                    lifeScale = 1.0f;
                }
                else
                {
                    float ang = baseSpin + (i / (float)Mathf.Max(1, billowCount)) * Mathf.PI * 2f + (h0 - 0.5f) * 0.30f;
                    Vector3 radial = new(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    spawnPos = evt.OriginPosition + radial * (0.28f * settings.globalScale) + Vector3.up * Mathf.Lerp(0.16f, 0.42f, h2);
                    blastVel = radial * Mathf.Lerp(settings.minBlastSpeed * 0.75f, settings.maxBlastSpeed * 0.85f, h3) + Vector3.up * 0.28f;
                    stretchX = 1.25f;
                    flattenY = 0.76f;
                    szScale = 0.68f * settings.globalScale;
                    lifeScale = 0.75f;
                }

                p.Alive = true;
                p.IsFleck = false;
                p.Position = spawnPos;
                p.BlastVelocity = blastVel;
                p.WindVelocity = Vector3.zero;
                p.StretchDir = blastVel.sqrMagnitude > 1e-4f ? blastVel.normalized : burst.DodgeDirection;
                p.Age = 0f;
                p.Delay = (i % 2) * 0.006f;
                p.Life = Mathf.Lerp(settings.minLifetime, settings.maxLifetime, h1) * lifeScale;
                p.Size0 = settings.startSize * szScale;
                p.Size1 = settings.endSize * szScale;
                p.StretchX = stretchX;
                p.FlattenY = flattenY;
                p.BaseAlpha = settings.peakOpacity * Mathf.Lerp(0.82f, 1.04f, h3);
                p.Seed = 1.0f + Hash01(k + 5) * 90f;
                p.FloorY = floorY;

                maxLife = Mathf.Max(maxLife, p.Delay + p.Life);
            }

            // 3. Crisp Leading Wind-Shear Flecks snapping off the shockwave front
            for (int j = 0; j < fleckCount; j++)
            {
                PuffSlot p = burst.Puffs[billowCount + j];
                int k = seedBase + (billowCount + j) * 29;
                float h0 = Hash01(k + 1);
                float h1 = Hash01(k + 2);
                float h2 = Hash01(k + 3);
                float h3 = Hash01(k + 4);

                Vector3 spawnPos;
                Vector3 blastVel;

                if (burst.IsDirectional)
                {
                    float u = fleckCount > 1 ? (j / (float)(fleckCount - 1)) : 0.5f;
                    float arcAngle = Mathf.Lerp(-64f, 64f, u) * Mathf.Deg2Rad + (h0 - 0.5f) * 0.18f;
                    float cosA = Mathf.Cos(arcAngle);
                    float sinA = Mathf.Sin(arcAngle);

                    float initRadius = Mathf.Lerp(0.40f, 0.65f, h1) * settings.globalScale;
                    float initHeight = Mathf.Lerp(0.32f, 0.96f, h2) * settings.globalScale;
                    spawnPos = evt.OriginPosition
                        + burst.DodgeDirection * (0.34f + cosA * initRadius * 0.85f)
                        + burst.FrameRight * (sinA * initRadius)
                        + burst.FrameUp * initHeight;

                    blastVel = ComputeDirectionalShockwaveVelocity(
                        burst.DodgeDirection,
                        burst.FrameRight,
                        burst.FrameUp,
                        arcAngle,
                        settings.directionalPushSpeed * Mathf.Lerp(1.12f, 1.38f, h3),
                        settings.maxBlastSpeed * 1.15f,
                        Mathf.Lerp(0.20f, 0.85f, h2));
                }
                else
                {
                    float ang = baseSpin + ((j + 0.5f) / Mathf.Max(1, fleckCount)) * Mathf.PI * 2f;
                    Vector3 radial = new(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    spawnPos = evt.OriginPosition + radial * 0.36f + Vector3.up * 0.40f;
                    blastVel = radial * (settings.maxBlastSpeed * 0.95f) + Vector3.up * 0.45f;
                }

                p.Alive = true;
                p.IsFleck = true;
                p.Position = spawnPos;
                p.BlastVelocity = blastVel;
                p.WindVelocity = Vector3.zero;
                p.StretchDir = blastVel.sqrMagnitude > 1e-4f ? blastVel.normalized : burst.DodgeDirection;
                p.Age = 0f;
                p.Delay = 0f;
                p.Life = Mathf.Lerp(settings.fleckMinLifetime, settings.fleckMaxLifetime, h1);
                float sz = Mathf.Lerp(settings.fleckMinSize, settings.fleckMaxSize, h0) * settings.globalScale;
                p.Size0 = sz * 0.92f;
                p.Size1 = sz * 1.28f;
                p.StretchX = 1.95f;
                p.FlattenY = 0.58f;
                p.BaseAlpha = settings.fleckOpacity * Mathf.Lerp(0.84f, 1.0f, h3);
                p.Seed = 1.0f + Hash01(k + 5) * 90f;
                p.FloorY = floorY;

                maxLife = Mathf.Max(maxLife, p.Delay + p.Life);
            }

            burst.MaxLife = maxLife;

            if (burst.BarrierActive)
            {
                UpdateBarrierGeometry(burst, 0f);
            }
        }

        public void TickAndRender(float dt, Camera activeCamera, int renderLayer)
        {
            if (disposed || !settings.enabled || unitQuad == null) return;

            float safeDt = Mathf.Max(0f, dt);
            effectClock += safeDt;

            bool canDraw = material != null && activeCamera != null;
            Quaternion camRot = canDraw ? activeCamera.transform.rotation : Quaternion.identity;
            Vector3 camRight = canDraw ? activeCamera.transform.right : Vector3.right;
            Vector3 camUp = canDraw ? activeCamera.transform.up : Vector3.up;

            float envLight = 1f;
            float envNight = 0f;
            StylizedSceneLighting lighting = StylizedSceneLighting.Active;
            if (lighting != null)
            {
                StylizedLightingSample s = lighting.CurrentSample;
                envLight = Mathf.Clamp01(0.28f + s.Day * 0.72f);
                envNight = Mathf.Clamp01(s.Night);
            }

            float gain = 0.80f + envLight * 0.20f;
            Color hiCol = Color.Lerp(DaySmokeHi, NightSmokeHi, envNight * 0.85f) * gain;
            Color loCol = Color.Lerp(DaySmokeLo, NightSmokeLo, envNight * 0.85f) * gain;
            hiCol.a = 1f;
            loCol.a = 1f;

            StylizedWindRibbons windSystem = StylizedWindRibbons.Active;
            float blastDrag = Mathf.Exp(-Mathf.Max(1.0f, settings.blastDrag) * safeDt);
            float windLerp = 1f - Mathf.Exp(-4.5f * safeDt);

            for (int b = 0; b < burstPool.Length; b++)
            {
                SmokeBurst burst = burstPool[b];
                if (!burst.Alive) continue;

                burst.Age += safeDt;
                if (burst.Age >= burst.MaxLife + 0.02f)
                {
                    burst.Alive = false;
                    burst.BarrierActive = false;
                    continue;
                }

                Vector3 charCenter = burst.CharacterRoot != null
                    ? burst.CharacterRoot.position + Vector3.up * 1.0f
                    : burst.OriginPosition + Vector3.up * 1.0f;
                Vector4 charClear = new(charCenter.x, charCenter.y, charCenter.z, Mathf.Max(0.15f, settings.silhouetteClearanceRadius));

                bool anyAlive = false;

                // 1. Update & render the curved 3D directional smoke-and-wind shockwave barrier
                if (burst.BarrierActive && burst.Age < burst.BarrierLife)
                {
                    anyAlive = true;
                    float barrierT = Mathf.Clamp01(burst.Age / Mathf.Max(0.05f, burst.BarrierLife));

                    if (windSystem != null && settings.windInfluence > 1e-4f)
                    {
                        Vector3 envFlow = windSystem.SampleAirflowVelocity(burst.BarrierLeadingCenter) * (settings.windInfluence * 0.30f);
                        envFlow.y = Mathf.Clamp(envFlow.y, -0.35f, 0.45f);
                        burst.BarrierWindDrift += envFlow * safeDt;
                    }

                    UpdateBarrierGeometry(burst, barrierT);

                    if (canDraw)
                    {
                        float fadeIn = Mathf.Clamp01(barrierT / 0.08f);
                        float fadeOut = 1f - Smoothstep(0.50f, 1.0f, barrierT);
                        float alpha = settings.barrierOpacity * fadeIn * fadeOut * (0.86f + envLight * 0.14f);

                        if (alpha > 0.01f)
                        {
                            burst.BarrierMpb.SetColor(HiColorId, hiCol);
                            burst.BarrierMpb.SetColor(LoColorId, loCol);
                            burst.BarrierMpb.SetFloat(AlphaId, alpha);
                            burst.BarrierMpb.SetFloat(AgeId, barrierT);
                            burst.BarrierMpb.SetFloat(SeedId, burst.BarrierSeed);
                            burst.BarrierMpb.SetFloat(EffectTimeId, effectClock);
                            burst.BarrierMpb.SetFloat(StyleId, 2.0f);
                            burst.BarrierMpb.SetFloat(DepthFadeId, settings.depthFade);
                            burst.BarrierMpb.SetVector(CharacterCenterId, charClear);

                            Graphics.DrawMesh(
                                burst.BarrierMesh,
                                Matrix4x4.identity,
                                material,
                                renderLayer,
                                activeCamera,
                                0,
                                burst.BarrierMpb,
                                ShadowCastingMode.Off,
                                receiveShadows: false,
                                probeAnchor: null,
                                lightProbeUsage: LightProbeUsage.Off);
                        }
                    }
                }
                else
                {
                    burst.BarrierActive = false;
                }

                // 2. Step & render the controlled forward-arc billows + leading wind flecks
                for (int i = 0; i < burst.PuffCount; i++)
                {
                    PuffSlot p = burst.Puffs[i];
                    if (!p.Alive) continue;

                    float localTime = burst.Age - p.Delay;
                    if (localTime < 0f)
                    {
                        anyAlive = true;
                        continue;
                    }

                    p.Age = localTime;
                    float age01 = Mathf.Clamp01(p.Age / Mathf.Max(0.05f, p.Life));
                    if (age01 >= 1f)
                    {
                        p.Alive = false;
                        continue;
                    }

                    anyAlive = true;

                    p.BlastVelocity *= blastDrag;

                    Vector3 targetWind = Vector3.zero;
                    if (windSystem != null && settings.windInfluence > 1e-4f)
                    {
                        targetWind = windSystem.SampleAirflowVelocity(p.Position) * settings.windInfluence;
                    }
                    p.WindVelocity = Vector3.Lerp(p.WindVelocity, targetWind, windLerp);

                    Vector3 curl = SampleDispersionCurl(
                        p.Position,
                        effectClock + p.Seed * 0.13f,
                        settings.curlStrength * (p.IsFleck ? 0.45f : 0.85f) * Mathf.Lerp(0.25f, 1.0f, age01));

                    float lift = p.IsFleck ? 0f : settings.buoyancy * Mathf.Lerp(0.15f, 0.85f, age01);
                    Vector3 totalVel = p.BlastVelocity + p.WindVelocity * (p.IsFleck ? 0.50f : 0.72f) + curl + Vector3.up * lift;
                    p.Position += totalVel * safeDt;

                    if (totalVel.sqrMagnitude > 0.25f)
                    {
                        p.StretchDir = Vector3.Slerp(p.StretchDir, totalVel.normalized, 1f - Mathf.Exp(-10f * safeDt));
                    }

                    float minY = p.FloorY + (p.IsFleck ? 0.08f : 0.14f);
                    if (p.Position.y < minY)
                    {
                        p.Position.y = minY;
                        if (p.BlastVelocity.y < 0f) p.BlastVelocity.y *= -0.15f;
                    }

                    if (!canDraw) continue;

                    float fadeIn = Mathf.Clamp01(age01 / 0.08f);
                    float fadeOut = 1f - Smoothstep(0.48f, 1.0f, age01);
                    float alpha = p.BaseAlpha * fadeIn * fadeOut * (0.85f + envLight * 0.15f);
                    if (alpha <= 0.01f) continue;

                    float expand01 = 1f - (1f - age01) * (1f - age01);
                    float size = Mathf.Lerp(p.Size0, p.Size1, expand01);

                    float stretchRelax = Smoothstep(0.0f, 0.65f, age01);
                    float scaleX = Mathf.Lerp(p.StretchX, p.IsFleck ? p.StretchX * 0.85f : 1.24f, stretchRelax);
                    float scaleY = Mathf.Lerp(p.FlattenY, p.IsFleck ? p.FlattenY * 1.08f : 0.86f, stretchRelax);

                    Quaternion rot = camRot;
                    float sx = Vector3.Dot(p.StretchDir, camRight);
                    float sy = Vector3.Dot(p.StretchDir, camUp);
                    if (sx * sx + sy * sy > 1e-6f)
                    {
                        float deg = Mathf.Atan2(sy, sx) * Mathf.Rad2Deg;
                        rot = camRot * Quaternion.AngleAxis(deg, Vector3.forward);
                    }

                    Matrix4x4 mtx = Matrix4x4.TRS(p.Position, rot, new Vector3(size * scaleX, size * scaleY, size));
                    p.Mpb.SetColor(HiColorId, hiCol);
                    p.Mpb.SetColor(LoColorId, loCol);
                    p.Mpb.SetFloat(AlphaId, alpha);
                    p.Mpb.SetFloat(AgeId, age01);
                    p.Mpb.SetFloat(SeedId, p.Seed);
                    p.Mpb.SetFloat(EffectTimeId, effectClock);
                    p.Mpb.SetFloat(StyleId, p.IsFleck ? 1.0f : 0.0f);
                    p.Mpb.SetFloat(DepthFadeId, settings.depthFade);
                    p.Mpb.SetVector(CharacterCenterId, charClear);

                    Graphics.DrawMesh(
                        unitQuad,
                        mtx,
                        material,
                        renderLayer,
                        activeCamera,
                        0,
                        p.Mpb,
                        ShadowCastingMode.Off,
                        receiveShadows: false,
                        probeAnchor: null,
                        lightProbeUsage: LightProbeUsage.Off);
                }

                if (!anyAlive)
                {
                    burst.Alive = false;
                }
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < burstPool.Length; i++)
            {
                burstPool[i].Alive = false;
                burstPool[i].BarrierActive = false;
                for (int p = 0; p < burstPool[i].Puffs.Length; p++)
                {
                    burstPool[i].Puffs[p].Alive = false;
                }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
            for (int i = 0; i < burstPool.Length; i++)
            {
                if (burstPool[i]?.BarrierMesh != null) SafeDestroy(burstPool[i].BarrierMesh);
            }
            if (unitQuad != null) SafeDestroy(unitQuad);
            if (ownedMaterial != null) SafeDestroy(ownedMaterial);
            unitQuad = null;
            ownedMaterial = null;
            material = null;
        }

        private void UpdateBarrierGeometry(SmokeBurst burst, float t)
        {
            float scale = settings.globalScale;
            float surge01 = EaseOutQuart(t);
            float expand01 = EaseOutCubic(t);

            float surgeDist = settings.barrierSurgeDistance * scale * surge01;
            float arcRadius = Mathf.Lerp(0.38f, settings.barrierWidth, expand01) * scale;
            float wallHeight = Mathf.Lerp(settings.barrierHeight * 0.62f, settings.barrierHeight * 1.12f, expand01) * scale;
            float wallDepth = Mathf.Lerp(0.42f, 1.05f, expand01) * scale;

            Vector3 fwd = burst.DodgeDirection;
            Vector3 right = burst.FrameRight;
            Vector3 up = burst.FrameUp;
            Vector3 baseOrigin = burst.OriginPosition + burst.BarrierWindDrift;
            float floorMinY = burst.OriginPosition.y + 0.04f;
            bool clampToGround = Mathf.Abs(fwd.y) < 0.25f;

            Vector3[] verts = burst.BarrierVerts;
            int idx = 0;

            for (int iv = 0; iv <= BarrierSegsV; iv++)
            {
                float v = iv / (float)BarrierSegsV; // 0 = trailing base, 1 = leading upper shock crest
                float radialFlare = Mathf.Lerp(0.76f, 1.12f, v);

                for (int iu = 0; iu <= BarrierSegsU; iu++)
                {
                    float u = iu / (float)BarrierSegsU;
                    float angle = Mathf.Lerp(-CrescentHalfAngleRad, CrescentHalfAngleRad, u);
                    float sinA = Mathf.Sin(angle);
                    float cosA = Mathf.Cos(angle);

                    // Central bow crest rises taller and juts farther forward than the swept-back wingtips
                    float centerNorm = Mathf.Abs(u * 2f - 1f);
                    float crown = 1f - Mathf.Pow(centerNorm, 1.75f);

                    float fwdOffset = 0.16f + surgeDist
                        + (cosA - 0.38f) * arcRadius * radialFlare * 0.88f
                        + v * wallDepth * (0.42f + 0.58f * crown);
                    float latOffset = sinA * arcRadius * radialFlare;
                    float upOffset = 0.06f + v * wallHeight * (0.32f + 0.68f * crown) + Mathf.Sin(v * Mathf.PI) * 0.12f * scale;

                    Vector3 worldPos = baseOrigin + fwd * fwdOffset + right * latOffset + up * upOffset;
                    if (clampToGround && worldPos.y < floorMinY)
                    {
                        worldPos.y = floorMinY;
                    }

                    verts[idx++] = worldPos;
                }
            }

            // Track the leading apex center for wind sampling and tests
            int apexIdx = BarrierSegsV * (BarrierSegsU + 1) + (BarrierSegsU / 2);
            burst.BarrierLeadingCenter = verts[apexIdx];

            burst.BarrierMesh.vertices = verts;
            burst.BarrierMesh.bounds = new Bounds(burst.BarrierLeadingCenter, Vector3.one * 18f);
        }

        private static void BuildShockwaveBasis(Vector3 forward, out Vector3 right, out Vector3 up)
        {
            Vector3 refUp = Mathf.Abs(forward.y) > 0.88f ? Vector3.right : Vector3.up;
            right = Vector3.Cross(refUp, forward);
            if (right.sqrMagnitude < 1e-5f) right = Vector3.right;
            else right.Normalize();

            up = Vector3.Cross(forward, right);
            if (up.sqrMagnitude < 1e-5f) up = Vector3.up;
            else up.Normalize();
        }

        private SmokeBurst AcquireBurst()
        {
            SmokeBurst oldest = burstPool[0];
            for (int i = 0; i < burstPool.Length; i++)
            {
                if (!burstPool[i].Alive) return burstPool[i];
                if (burstPool[i].Age > oldest.Age) oldest = burstPool[i];
            }
            return oldest;
        }

        private void EnsureMaterial()
        {
            if (settings.materialOverride != null)
            {
                material = settings.materialOverride;
                return;
            }
            if (ownedMaterial != null)
            {
                material = ownedMaterial;
                return;
            }

            Shader sh = Shader.Find("Stylized/Perfect Dodge Smoke");
            if (sh != null)
            {
                ownedMaterial = new Material(sh) { name = "Runtime_StylizedPerfectDodgeShockwave" };
                material = ownedMaterial;
            }
        }

        private static Mesh BuildBarrierMesh(int index, Vector3[] verts)
        {
            Vector2[] uvs = new Vector2[BarrierVertCount];
            int[] tris = new int[BarrierIndexCount];

            int vIdx = 0;
            for (int iv = 0; iv <= BarrierSegsV; iv++)
            {
                float v = iv / (float)BarrierSegsV;
                for (int iu = 0; iu <= BarrierSegsU; iu++)
                {
                    float u = iu / (float)BarrierSegsU;
                    uvs[vIdx++] = new Vector2(u, v);
                }
            }

            int stride = BarrierSegsU + 1;
            int tIdx = 0;
            for (int iv = 0; iv < BarrierSegsV; iv++)
            {
                for (int iu = 0; iu < BarrierSegsU; iu++)
                {
                    int bl = iv * stride + iu;
                    int br = bl + 1;
                    int tl = bl + stride;
                    int tr = tl + 1;

                    tris[tIdx++] = bl;
                    tris[tIdx++] = tl;
                    tris[tIdx++] = br;
                    tris[tIdx++] = br;
                    tris[tIdx++] = tl;
                    tris[tIdx++] = tr;
                }
            }

            Mesh m = new() { name = $"PerfectDodgeShockwaveBarrier_{index}" };
            m.MarkDynamic();
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 18f);
            return m;
        }

        private static Mesh BuildUnitQuad()
        {
            Mesh m = new() { name = "PerfectDodgeShockwaveQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
            };
            m.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - inv * inv * inv;
        }

        private static float EaseOutQuart(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            float inv2 = inv * inv;
            return 1f - inv2 * inv2;
        }

        private static float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return t * t * (3f - 2f * t);
        }

        private static float Hash01(int seed)
        {
            uint x = (uint)(seed * 747796405 + 2891336453);
            x = ((x >> ((int)((x >> 28) + 4))) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return (x & 0x00FFFFFFu) / 16777215f;
        }
    }
}
