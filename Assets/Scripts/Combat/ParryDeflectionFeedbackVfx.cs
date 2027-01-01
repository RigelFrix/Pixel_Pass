using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Dedicated Sekiro-inspired blade-clash visual and synthesized metallic audio feedback.
    /// Spawns a crisp golden-white cross-star flash, expanding shock ring, and high-speed directional
    /// steel sparks directly at the confirmed weapon-contact point, paired with procedural resonant
    /// steel-clash audio (bright resonant chime for Perfect Deflect vs dull muted iron thud for Late Guard).
    /// Zero external audio/texture dependencies.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Combat/Parry Deflection Feedback VFX")]
    public sealed class ParryDeflectionFeedbackVfx : MonoBehaviour
    {
        private sealed class SparkParticle
        {
            public GameObject Go;
            public Transform Tr;
            public MeshRenderer Mr;
            public MaterialPropertyBlock Mpb;
            public Vector3 Vel;
            public float Age;
            public float Life;
            public float Length;
            public float Width;
            public Color StartColor;
        }

        private sealed class FlashElement
        {
            public GameObject Go;
            public Transform Tr;
            public MeshRenderer Mr;
            public MaterialPropertyBlock Mpb;
            public float Age;
            public float Life;
            public float StartScale;
            public float EndScale;
            public Color BaseColor;
            public bool IsRing;
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly List<SparkParticle> activeSparks = new(32);
        private readonly List<FlashElement> activeFlashes = new(8);

        private AudioSource audioSource;
        private AudioClip perfectDeflectClip;
        private AudioClip heavyDeflectClip;
        private AudioClip lateGuardClip;
        private AudioClip swordSwingClip;
        private Material sharedFlashMat;
        private Mesh quadMesh;
        private Transform fxRoot;
        private bool initialized;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (initialized) return;

            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f;
                audioSource.volume = 0.72f;
            }

            perfectDeflectClip = SynthesizeSteelClangClip("SFX_PerfectDeflect", durationSec: 0.42f, heavy: false, dull: false);
            heavyDeflectClip = SynthesizeSteelClangClip("SFX_HeavyDeflect", durationSec: 0.56f, heavy: true, dull: false);
            lateGuardClip = SynthesizeSteelClangClip("SFX_LateGuard", durationSec: 0.22f, heavy: false, dull: true);
            swordSwingClip = SynthesizeSwordWhooshClip("SFX_SwordWhoosh", durationSec: 0.20f);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (unlit != null)
            {
                sharedFlashMat = new Material(unlit);
                sharedFlashMat.SetColor(BaseColorId, Color.white);
                sharedFlashMat.SetFloat("_Surface", 1f);
                sharedFlashMat.SetFloat("_Blend", 1f); // Additive
                sharedFlashMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                sharedFlashMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                sharedFlashMat.SetInt("_ZWrite", 0);
                sharedFlashMat.renderQueue = 3200;
            }

            quadMesh = BuildCenteredQuadMesh();

            GameObject root = new("ParryDeflectionVfxPool");
            fxRoot = root.transform;
            if (Application.isPlaying) DontDestroyOnLoad(root);
            initialized = true;
        }

        public void PlaySwordSwingAudio(bool heavy)
        {
            EnsureInitialized();
            if (audioSource == null || swordSwingClip == null) return;
            audioSource.pitch = heavy ? 0.84f : Random.Range(0.96f, 1.12f);
            audioSource.PlayOneShot(swordSwingClip, heavy ? 0.46f : 0.32f);
        }

        public void PlaySwordHitImpact(Vector3 contactWorldPos, Vector3 impactDir, bool isHeavy)
        {
            EnsureInitialized();
            if (audioSource != null && lateGuardClip != null)
            {
                audioSource.pitch = isHeavy ? Random.Range(0.76f, 0.88f) : Random.Range(1.04f, 1.18f);
                audioSource.PlayOneShot(lateGuardClip, isHeavy ? 0.72f : 0.52f);
            }

            Color flashWhite = new(0.96f, 0.98f, 1.0f, 0.95f);
            Color slashSteel = isHeavy ? new Color(1.0f, 0.82f, 0.52f, 0.9f) : new Color(0.78f, 0.90f, 1.0f, 0.85f);
            SpawnCrossStarFlash(contactWorldPos, isHeavy ? 0.85f : 0.58f, flashWhite, slashSteel, isHeavy ? 0.14f : 0.10f);

            Vector3 normal = impactDir.sqrMagnitude > 1e-4f ? impactDir.normalized : Vector3.forward;
            int count = isHeavy ? 10 : 6;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (normal + Random.onUnitSphere * 0.9f).normalized;
                SpawnSpark(contactWorldPos, dir * Random.Range(4.0f, isHeavy ? 9.5f : 7.0f), Random.Range(0.10f, 0.20f), 0.28f, 0.024f, slashSteel);
            }
        }

        public void PlayPerfectDeflect(Vector3 contactWorldPos, Vector3 attackDir, bool isHeavy)
        {
            EnsureInitialized();

            if (audioSource != null)
            {
                AudioClip clip = isHeavy ? heavyDeflectClip : perfectDeflectClip;
                audioSource.pitch = isHeavy ? Random.Range(0.93f, 1.02f) : Random.Range(0.98f, 1.10f);
                if (clip != null) audioSource.PlayOneShot(clip, isHeavy ? 0.95f : 0.82f);
            }

            // 1. Crisp bright golden-white Sekiro clash cross-star at exact blade intersection!
            Color coreGold = isHeavy ? new Color(1.0f, 0.72f, 0.22f, 1.0f) : new Color(1.0f, 0.90f, 0.46f, 1.0f);
            Color hotWhite = new(1.0f, 0.99f, 0.92f, 1.0f);
            float scaleMul = isHeavy ? 1.48f : 1.08f;

            SpawnCrossStarFlash(contactWorldPos, scaleMul, hotWhite, coreGold, isHeavy ? 0.22f : 0.16f);

            // 2. High-velocity radial metallic spark shower tangential to the clash plane
            Vector3 normal = attackDir.sqrMagnitude > 1e-4f ? -attackDir.normalized : Vector3.forward;
            int sparkCount = isHeavy ? 22 : 14;
            for (int i = 0; i < sparkCount; i++)
            {
                float angle = (i / (float)sparkCount) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                Vector3 tangentA = Vector3.Cross(normal, Vector3.up);
                if (tangentA.sqrMagnitude < 1e-3f) tangentA = Vector3.right;
                tangentA.Normalize();
                Vector3 tangentB = Vector3.Cross(normal, tangentA).normalized;

                Vector3 dir = (tangentA * Mathf.Cos(angle) + tangentB * Mathf.Sin(angle)) * Random.Range(0.75f, 1.15f)
                              + normal * Random.Range(-0.25f, 0.45f)
                              + Vector3.up * Random.Range(0.15f, 0.55f);
                dir.Normalize();

                float spd = Random.Range(isHeavy ? 7.5f : 5.5f, isHeavy ? 14.5f : 11.0f);
                float life = Random.Range(0.14f, isHeavy ? 0.34f : 0.26f);
                Color c = (i % 3 == 0) ? hotWhite : coreGold;
                SpawnSpark(contactWorldPos, dir * spd, life, Random.Range(0.28f, 0.58f) * scaleMul, 0.032f, c);
            }
        }

        public void PlayLateImperfectGuard(Vector3 contactWorldPos, Vector3 attackDir)
        {
            EnsureInitialized();

            if (audioSource != null && lateGuardClip != null)
            {
                audioSource.pitch = Random.Range(0.86f, 0.96f);
                audioSource.PlayOneShot(lateGuardClip, 0.62f);
            }

            // Subdued pale sparks so player immediately distinguishes imperfect guard from golden Perfect Deflect
            Color dullSteel = new(0.76f, 0.80f, 0.88f, 0.85f);
            SpawnCrossStarFlash(contactWorldPos, 0.55f, dullSteel, new Color(0.58f, 0.64f, 0.76f, 0.7f), 0.10f);

            Vector3 normal = attackDir.sqrMagnitude > 1e-4f ? -attackDir.normalized : Vector3.forward;
            for (int i = 0; i < 6; i++)
            {
                Vector3 dir = (normal + Random.onUnitSphere * 0.85f).normalized;
                SpawnSpark(contactWorldPos, dir * Random.Range(3.2f, 6.0f), Random.Range(0.10f, 0.18f), 0.22f, 0.024f, dullSteel);
            }
        }

        private void Update()
        {
            // Advance sparks & flashes using unscaledDeltaTime so clash stars shimmer crisply even during hitstop!
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            Camera cam = Camera.main;
            Quaternion camRot = cam != null ? cam.transform.rotation : Quaternion.identity;

            for (int i = activeSparks.Count - 1; i >= 0; i--)
            {
                SparkParticle sp = activeSparks[i];
                sp.Age += dt;
                if (sp.Age >= sp.Life || sp.Go == null)
                {
                    if (sp.Go != null) Destroy(sp.Go);
                    activeSparks.RemoveAt(i);
                    continue;
                }

                float t = sp.Age / sp.Life;
                sp.Vel += Vector3.down * (14f * dt);
                sp.Vel *= Mathf.Exp(-3.4f * dt);
                sp.Tr.position += sp.Vel * dt;

                if (sp.Vel.sqrMagnitude > 1e-4f)
                {
                    Vector3 velDir = sp.Vel.normalized;
                    Vector3 toCam = cam != null ? (cam.transform.position - sp.Tr.position).normalized : Vector3.back;
                    Vector3 side = Vector3.Cross(velDir, toCam);
                    if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                    Vector3 fwd = Vector3.Cross(side.normalized, velDir).normalized;
                    sp.Tr.rotation = Quaternion.LookRotation(fwd, velDir);
                }

                float shrink = 1f - t;
                sp.Tr.localScale = new Vector3(sp.Width * Mathf.Lerp(1f, 0.35f, t), sp.Length * Mathf.Lerp(1.1f, 0.25f, t), 1f);

                Color c = sp.StartColor;
                c.a = shrink * shrink;
                sp.Mpb.SetColor(BaseColorId, c);
                sp.Mpb.SetColor(ColorId, c);
                sp.Mr.SetPropertyBlock(sp.Mpb);
            }

            for (int i = activeFlashes.Count - 1; i >= 0; i--)
            {
                FlashElement fl = activeFlashes[i];
                fl.Age += dt;
                if (fl.Age >= fl.Life || fl.Go == null)
                {
                    if (fl.Go != null) Destroy(fl.Go);
                    activeFlashes.RemoveAt(i);
                    continue;
                }

                float t = fl.Age / fl.Life;
                float ease = 1f - (1f - t) * (1f - t);
                float sc = Mathf.Lerp(fl.StartScale, fl.EndScale, ease);
                fl.Tr.rotation = camRot * Quaternion.Euler(0f, 0f, fl.IsRing ? 45f : 0f);
                fl.Tr.localScale = fl.IsRing
                    ? new Vector3(sc * 0.14f, sc * 2.4f, 1f)
                    : new Vector3(sc * 2.4f, sc * 0.14f, 1f);

                Color c = fl.BaseColor;
                c.a = (1f - t) * (1f - t);
                fl.Mpb.SetColor(BaseColorId, c);
                fl.Mpb.SetColor(ColorId, c);
                fl.Mr.SetPropertyBlock(fl.Mpb);
            }
        }

        private void OnDestroy()
        {
            if (fxRoot != null) Destroy(fxRoot.gameObject);
        }

        private void SpawnCrossStarFlash(Vector3 pos, float scaleMul, Color primary, Color secondary, float life)
        {
            if (sharedFlashMat == null || quadMesh == null) return;
            SpawnFlashQuad(pos, life, 0.32f * scaleMul, 1.35f * scaleMul, primary, isVerticalCross: false);
            SpawnFlashQuad(pos, life * 1.15f, 0.28f * scaleMul, 1.25f * scaleMul, secondary, isVerticalCross: true);
        }

        private void SpawnFlashQuad(Vector3 pos, float life, float startScale, float endScale, Color col, bool isVerticalCross)
        {
            GameObject go = new("ParryStarRay");
            go.transform.SetParent(fxRoot, false);
            go.transform.position = pos;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = quadMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedFlashMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            MaterialPropertyBlock mpb = new();
            mpb.SetColor(BaseColorId, col);
            mpb.SetColor(ColorId, col);
            mr.SetPropertyBlock(mpb);

            activeFlashes.Add(new FlashElement
            {
                Go = go,
                Tr = go.transform,
                Mr = mr,
                Mpb = mpb,
                Age = 0f,
                Life = life,
                StartScale = startScale,
                EndScale = endScale,
                BaseColor = col,
                IsRing = isVerticalCross
            });
        }

        private void SpawnSpark(Vector3 pos, Vector3 vel, float life, float len, float width, Color col)
        {
            if (sharedFlashMat == null || quadMesh == null) return;
            GameObject go = new("ParrySpark");
            go.transform.SetParent(fxRoot, false);
            go.transform.position = pos;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = quadMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedFlashMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            MaterialPropertyBlock mpb = new();
            mpb.SetColor(BaseColorId, col);
            mpb.SetColor(ColorId, col);
            mr.SetPropertyBlock(mpb);

            activeSparks.Add(new SparkParticle
            {
                Go = go,
                Tr = go.transform,
                Mr = mr,
                Mpb = mpb,
                Vel = vel,
                Age = 0f,
                Life = life,
                Length = len,
                Width = width,
                StartColor = col
            });
        }

        private static Mesh BuildCenteredQuadMesh()
        {
            Mesh m = new() { name = "ParryFxQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f)
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateNormals();
            return m;
        }

        private static AudioClip SynthesizeSteelClangClip(string clipName, float durationSec, bool heavy, bool dull)
        {
            const int sampleRate = 44100;
            int count = Mathf.Max(512, Mathf.RoundToInt(sampleRate * durationSec));
            float[] data = new float[count];
            uint seed = dull ? 0x1A2B3C4Du : (heavy ? 0x8F7E6D5Cu : 0x4C3B2A19u);

            // Inharmonic metallic modal frequencies matching resonant forged sword blades
            float[] freqs = dull
                ? new[] { 290f, 540f, 920f, 1480f }
                : (heavy
                    ? new[] { 780f, 1520f, 2680f, 4120f, 5860f }
                    : new[] { 1420f, 2380f, 3860f, 5420f, 7180f });
            float[] decays = dull
                ? new[] { 18f, 24f, 32f, 40f }
                : (heavy
                    ? new[] { 5.2f, 6.8f, 9.5f, 14f, 20f }
                    : new[] { 6.5f, 8.2f, 11.0f, 16f, 22f });

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                float noise = ((seed & 0xFFFFu) / 32767.5f) - 1f;

                // Crisp metallic strike transient (first 12 ms)
                float hitBurst = noise * Mathf.Exp(-t * (dull ? 140f : 210f)) * (dull ? 0.55f : 0.85f);

                float ring = 0f;
                for (int m = 0; m < freqs.Length; m++)
                {
                    float amp = 1f / (1f + m * 0.45f);
                    ring += Mathf.Sin(2f * Mathf.PI * freqs[m] * t) * Mathf.Exp(-t * decays[m]) * amp;
                }
                ring *= dull ? 0.22f : 0.34f;

                float sample = Mathf.Clamp((hitBurst + ring) * 0.9f, -1f, 1f);
                data[i] = sample;
            }

            AudioClip clip = AudioClip.Create(clipName, count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip SynthesizeSwordWhooshClip(string clipName, float durationSec)
        {
            const int sampleRate = 44100;
            int count = Mathf.Max(512, Mathf.RoundToInt(sampleRate * durationSec));
            float[] data = new float[count];
            uint seed = 0x99A1B2C3u;
            float lp = 0f;
            float lp2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float norm = t / durationSec;
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                float noise = ((seed & 0xFFFFu) / 32767.5f) - 1f;

                float env = Mathf.Sin(norm * Mathf.PI);
                env *= env;
                float cutoff = Mathf.Lerp(0.08f, 0.28f, env);
                lp += (noise - lp) * cutoff;
                lp2 += (lp - lp2) * (cutoff * 0.7f);
                data[i] = Mathf.Clamp((lp - lp2 * 0.65f) * env * 1.4f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(clipName, count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
