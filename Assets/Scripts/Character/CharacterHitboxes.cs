using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace EtherealStar.Character
{
    public enum CharacterHitboxFamily
    {
        Head,
        Torso,
        Arm,
        Leg,
    }

    /// <summary>
    /// Unified Niko hitbox system migrated 1:1 from RigelFrix.github.io (world-niko-hitboxes.js):
    /// - Move cylinder (horizontal radius + live soles-to-crown height)
    /// - 15 Dark Souls-style oriented bone boxes (OBBs) locked to Mixamo bones
    /// - Active combat attack volume (sphere + AABB)
    /// - Shared TrySamplePoint / TryGetSegmentCenter / TestSphereOverlap API for VFX & combat
    /// - Live Play Mode wireframe overlay (toggled with F7) + Scene View Gizmos
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(205)]
    [AddComponentMenu("Ethereal Star/Character/Character Hitboxes (15-Segment OBB + F7 Debug)")]
    public sealed class CharacterHitboxes : MonoBehaviour
    {
        private const float CrownAboveHead = 0.47f;
        private const float FallbackHeight = 2.17f;
        private const int CylinderSegments = 20;

        // Exact world-niko-hitboxes.js debug wireframe colors
        private static readonly Color MoveColor = new(0.27f, 0.80f, 1.00f, 0.78f);     // #44ccff
        private static readonly Color HeadColor = new(1.00f, 0.53f, 0.40f, 0.90f);     // #ff8866
        private static readonly Color TorsoColor = new(0.40f, 0.67f, 1.00f, 0.90f);    // #66aaff
        private static readonly Color ArmColor = new(1.00f, 0.33f, 0.33f, 0.90f);      // #ff5555
        private static readonly Color LegColor = new(1.00f, 0.80f, 0.27f, 0.90f);      // #ffcc44
        private static readonly Color PunchSphereColor = new(1.00f, 0.27f, 0.67f, 0.95f); // #ff44aa
        private static readonly Color PunchBoxColor = new(1.00f, 0.93f, 0.27f, 0.90f); // #ffee44

        private static readonly string[] FootBoneNames = { "LeftToeBase", "RightToeBase", "LeftFoot", "RightFoot" };

        private readonly struct SegmentDef
        {
            public readonly string Name;
            public readonly bool IsSpan;
            public readonly string BoneA;
            public readonly string BoneB;
            public readonly Vector3 Size;
            public readonly Vector3 Offset;
            public readonly Vector2 Thick;
            public readonly float Pad;
            public readonly CharacterHitboxFamily Family;

            public SegmentDef(string name, string bone, Vector3 size, Vector3 offset, CharacterHitboxFamily family)
            {
                Name = name;
                IsSpan = false;
                BoneA = bone;
                BoneB = null;
                Size = size;
                Offset = offset;
                Thick = Vector2.zero;
                Pad = 0f;
                Family = family;
            }

            public SegmentDef(string name, string from, string to, float thickX, float thickZ, float pad, CharacterHitboxFamily family)
            {
                Name = name;
                IsSpan = true;
                BoneA = from;
                BoneB = to;
                Size = Vector3.zero;
                Offset = Vector3.zero;
                Thick = new Vector2(thickX, thickZ);
                Pad = pad;
                Family = family;
            }
        }

        // Exact 15-segment table from RigelFrix world-niko-hitboxes.js lines 40-56
        private static readonly SegmentDef[] SegmentDefs =
        {
            new("head",      "Head",        new Vector3(0.30f, 0.34f, 0.32f), new Vector3(0f, 0.14f, 0.02f), CharacterHitboxFamily.Head),
            new("chest",     "Spine1",      "Neck",         0.36f, 0.26f, 0.08f, CharacterHitboxFamily.Torso),
            new("hips",      "Hips",        new Vector3(0.38f, 0.22f, 0.28f), new Vector3(0f, 0.02f, 0f),    CharacterHitboxFamily.Torso),
            new("upperArmL", "LeftArm",     "LeftForeArm",  0.12f, 0.12f, 0.03f, CharacterHitboxFamily.Arm),
            new("lowerArmL", "LeftForeArm", "LeftHand",     0.11f, 0.11f, 0.03f, CharacterHitboxFamily.Arm),
            new("handL",     "LeftHand",    new Vector3(0.12f, 0.08f, 0.16f), new Vector3(0.06f, 0f, 0f),    CharacterHitboxFamily.Arm),
            new("upperArmR", "RightArm",    "RightForeArm", 0.12f, 0.12f, 0.03f, CharacterHitboxFamily.Arm),
            new("lowerArmR", "RightForeArm","RightHand",    0.11f, 0.11f, 0.03f, CharacterHitboxFamily.Arm),
            new("handR",     "RightHand",   new Vector3(0.12f, 0.08f, 0.16f), new Vector3(0.06f, 0f, 0f),    CharacterHitboxFamily.Arm),
            new("thighL",    "LeftUpLeg",   "LeftLeg",      0.16f, 0.16f, 0.04f, CharacterHitboxFamily.Leg),
            new("calfL",     "LeftLeg",     "LeftFoot",     0.13f, 0.13f, 0.03f, CharacterHitboxFamily.Leg),
            new("footL",     "LeftFoot",    "LeftToeBase",  0.14f, 0.10f, 0.04f, CharacterHitboxFamily.Leg),
            new("thighR",    "RightUpLeg",  "RightLeg",     0.16f, 0.16f, 0.04f, CharacterHitboxFamily.Leg),
            new("calfR",     "RightLeg",    "RightFoot",    0.13f, 0.13f, 0.03f, CharacterHitboxFamily.Leg),
            new("footR",     "RightFoot",   "RightToeBase", 0.14f, 0.10f, 0.04f, CharacterHitboxFamily.Leg),
        };

        public struct SegmentState
        {
            public string Name;
            public CharacterHitboxFamily Family;
            public Vector3 Center;
            public Vector3 Size;
            public Quaternion Rotation;
            public bool Ready;
        }

        [Header("Move Cylinder & Debug")]
        [SerializeField] private float moveRadius = 0.36f;
        [SerializeField] private bool showDebugOverlay = false;
        [SerializeField] private Key toggleDebugKey = Key.F7;

        private readonly Dictionary<string, Transform> bones = new(24);
        private readonly Dictionary<string, int> segmentIndexByName = new(16);
        private readonly List<int> readyIndices = new(16);
        private SegmentState[] segments;
        private Transform headBone;
        private readonly Transform[] footBones = new Transform[4];
        private bool bonesResolved;

        // Live move cylinder span
        private float moveMidY;
        private float moveHeight = FallbackHeight;

        // Active attack volume (populated by combat controllers)
        private bool punchActive;
        private Vector3 punchSphereCenter;
        private float punchSphereRadius;
        private bool hasPunchBox;
        private Bounds punchBounds;

        // Zero-GC debug line mesh (only populated when showDebugOverlay == true)
        private Mesh debugLineMesh;
        private Material debugLineMaterial;
        private readonly List<Vector3> lineVerts = new(1024);
        private readonly List<Color> lineColors = new(1024);
        private readonly List<int> lineIndices = new(1024);

        public float MoveRadius
        {
            get => moveRadius;
            set => moveRadius = Mathf.Max(0.10f, value);
        }

        public bool ShowDebugOverlay
        {
            get => showDebugOverlay;
            set => showDebugOverlay = value;
        }

        public SegmentState[] Segments => segments;
        public bool HasReadySegments => readyIndices.Count > 0;
        public float MoveMidY => moveMidY;
        public float MoveHeight => moveHeight;

        private void Awake()
        {
            segments = new SegmentState[SegmentDefs.Length];
            for (int i = 0; i < SegmentDefs.Length; i++)
            {
                segments[i] = new SegmentState
                {
                    Name = SegmentDefs[i].Name,
                    Family = SegmentDefs[i].Family,
                    Size = new Vector3(0.2f, 0.2f, 0.2f),
                    Rotation = Quaternion.identity,
                    Ready = false,
                };
                segmentIndexByName[SegmentDefs[i].Name] = i;
            }
        }

        private void OnDestroy()
        {
            if (debugLineMesh != null) Destroy(debugLineMesh);
            if (debugLineMaterial != null) Destroy(debugLineMaterial);
        }

        public void SetPunchVolume(bool active, Vector3 sphereCenter, float sphereRadius, Bounds? box = null)
        {
            punchActive = active;
            punchSphereCenter = sphereCenter;
            punchSphereRadius = Mathf.Max(0.05f, sphereRadius);
            hasPunchBox = box.HasValue;
            if (box.HasValue) punchBounds = box.Value;
        }

        public void ClearPunchVolume()
        {
            punchActive = false;
            hasPunchBox = false;
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;

            if (toggleDebugKey != Key.None && Keyboard.current != null && Keyboard.current[toggleDebugKey].wasPressedThisFrame)
            {
                showDebugOverlay = !showDebugOverlay;
            }

            if (!bonesResolved)
            {
                ResolveBones();
            }

            UpdateSegmentsAndMoveCylinder();

            if (showDebugOverlay)
            {
                DrawDebugWireframe();
            }
        }

        public void RefreshNow()
        {
            if (!bonesResolved) ResolveBones();
            UpdateSegmentsAndMoveCylinder();
        }

        /// <summary>
        /// Samples a uniform random world point inside a ready bone segment (or a named segment),
        /// matching world-niko-hitboxes.js sample(). Zero GC.
        /// </summary>
        public bool TrySamplePoint(out Vector3 worldPoint, string segmentName = null)
        {
            worldPoint = transform.position + Vector3.up * 1.1f;
            if (segments == null) return false;

            int idx = -1;
            if (!string.IsNullOrEmpty(segmentName) &&
                segmentIndexByName.TryGetValue(segmentName, out int namedIdx) &&
                segments[namedIdx].Ready)
            {
                idx = namedIdx;
            }
            else if (readyIndices.Count > 0)
            {
                idx = readyIndices[Random.Range(0, readyIndices.Count)];
            }

            if (idx < 0) return false;

            ref SegmentState seg = ref segments[idx];
            Vector3 local = new Vector3(
                (Random.value - 0.5f) * seg.Size.x,
                (Random.value - 0.5f) * seg.Size.y,
                (Random.value - 0.5f) * seg.Size.z);
            worldPoint = seg.Center + (seg.Rotation * local);
            return true;
        }

        public bool TryGetSegmentCenter(string segmentName, out Vector3 center)
        {
            center = Vector3.zero;
            if (segments == null || string.IsNullOrEmpty(segmentName)) return false;
            if (!segmentIndexByName.TryGetValue(segmentName, out int idx)) return false;
            if (!segments[idx].Ready) return false;
            center = segments[idx].Center;
            return true;
        }

        /// <summary>
        /// Exact oriented-box vs sphere overlap test against all 15 ready body segments
        /// (ready for incoming combat / boss hurtbox detection).
        /// </summary>
        public bool TestSphereOverlap(Vector3 sphereCenter, float sphereRadius, out string hitSegment)
        {
            hitSegment = null;
            if (segments == null) return false;
            float r2 = sphereRadius * sphereRadius;

            for (int i = 0; i < segments.Length; i++)
            {
                ref SegmentState seg = ref segments[i];
                if (!seg.Ready) continue;

                Vector3 local = Quaternion.Inverse(seg.Rotation) * (sphereCenter - seg.Center);
                Vector3 half = seg.Size * 0.5f;
                Vector3 clamped = new Vector3(
                    Mathf.Clamp(local.x, -half.x, half.x),
                    Mathf.Clamp(local.y, -half.y, half.y),
                    Mathf.Clamp(local.z, -half.z, half.z));
                if ((local - clamped).sqrMagnitude <= r2)
                {
                    hitSegment = seg.Name;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Exact narrow-phase blade segment vs 15-bone oriented bounding box (OBB) intersection.
        /// Returns the actual hurtbox surface contact point and outward surface normal (never the raw
        /// weapon sample center), plus closest near-miss clearance for optional collision debug views.
        /// </summary>
        public bool TryTestSegmentOverlap(
            Vector3 segA,
            Vector3 segB,
            float bladeRadius,
            out Vector3 surfaceContactPoint,
            out Vector3 surfaceNormal,
            out string hitSegment,
            out float bladeFraction01,
            out float minNearMissGap,
            out Vector3 closestBladePoint,
            out Vector3 closestSurfacePoint)
        {
            surfaceContactPoint = Vector3.zero;
            surfaceNormal = Vector3.up;
            hitSegment = null;
            bladeFraction01 = 0f;
            minNearMissGap = float.MaxValue;
            closestBladePoint = segB;
            closestSurfacePoint = segB;

            if (segments == null || readyIndices.Count == 0) return false;

            bool anyHit = false;
            float bestHitBladeU = float.MaxValue;

            for (int r = 0; r < readyIndices.Count; r++)
            {
                ref readonly SegmentState seg = ref segments[readyIndices[r]];
                if (!seg.Ready) continue;

                bool hit = EtherealStar.Combat.SweptBladeCollisionUtility.TestSegmentVsObb(
                    seg.Center,
                    seg.Size,
                    seg.Rotation,
                    segA,
                    segB,
                    bladeRadius,
                    out Vector3 surfPt,
                    out Vector3 surfNorm,
                    out float u,
                    out float gap,
                    out Vector3 bladePt,
                    out Vector3 surfClose);

                if (hit)
                {
                    if (!anyHit || u < bestHitBladeU)
                    {
                        anyHit = true;
                        bestHitBladeU = u;
                        surfaceContactPoint = surfPt;
                        surfaceNormal = surfNorm;
                        hitSegment = seg.Name;
                        bladeFraction01 = u;
                        closestBladePoint = bladePt;
                        closestSurfacePoint = surfClose;
                        minNearMissGap = 0f;
                    }
                }
                else if (!anyHit && gap < minNearMissGap)
                {
                    minNearMissGap = gap;
                    closestBladePoint = bladePt;
                    closestSurfacePoint = surfClose;
                }
            }

            return anyHit;
        }

        /// <summary>
        /// Draws ready hurtbox OBB wireframes via <see cref="Debug.DrawLine"/> for temporary collision debugging.
        /// </summary>
        public void DrawHurtboxesDebugLines(Color color)
        {
            if (segments == null || readyIndices.Count == 0) return;
            for (int r = 0; r < readyIndices.Count; r++)
            {
                ref readonly SegmentState seg = ref segments[readyIndices[r]];
                if (!seg.Ready) continue;
                Vector3 h = seg.Size * 0.5f;
                Vector3 c = seg.Center;
                Quaternion q = seg.Rotation;
                Vector3 c000 = c + q * new Vector3(-h.x, -h.y, -h.z);
                Vector3 c100 = c + q * new Vector3( h.x, -h.y, -h.z);
                Vector3 c110 = c + q * new Vector3( h.x,  h.y, -h.z);
                Vector3 c010 = c + q * new Vector3(-h.x,  h.y, -h.z);
                Vector3 c001 = c + q * new Vector3(-h.x, -h.y,  h.z);
                Vector3 c101 = c + q * new Vector3( h.x, -h.y,  h.z);
                Vector3 c111 = c + q * new Vector3( h.x,  h.y,  h.z);
                Vector3 c011 = c + q * new Vector3(-h.x,  h.y,  h.z);

                Debug.DrawLine(c000, c100, color, 0f, true); Debug.DrawLine(c100, c110, color, 0f, true);
                Debug.DrawLine(c110, c010, color, 0f, true); Debug.DrawLine(c010, c000, color, 0f, true);
                Debug.DrawLine(c001, c101, color, 0f, true); Debug.DrawLine(c101, c111, color, 0f, true);
                Debug.DrawLine(c111, c011, color, 0f, true); Debug.DrawLine(c011, c001, color, 0f, true);
                Debug.DrawLine(c000, c001, color, 0f, true); Debug.DrawLine(c100, c101, color, 0f, true);
                Debug.DrawLine(c110, c111, color, 0f, true); Debug.DrawLine(c010, c011, color, 0f, true);
            }
        }

        private void ResolveBones()
        {
            bones.Clear();
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                string n = StripMixamoPrefix(t.name);
                if (!bones.ContainsKey(n))
                {
                    bones[n] = t;
                }
            }

            bones.TryGetValue("Head", out headBone);
            for (int i = 0; i < FootBoneNames.Length; i++)
            {
                bones.TryGetValue(FootBoneNames[i], out footBones[i]);
            }

            bonesResolved = bones.Count > 4;
        }

        private static string StripMixamoPrefix(string name)
        {
            const string prefix = "mixamorig:";
            return name.StartsWith(prefix) ? name.Substring(prefix.Length) : name;
        }

        private void UpdateSegmentsAndMoveCylinder()
        {
            readyIndices.Clear();

            for (int i = 0; i < SegmentDefs.Length; i++)
            {
                SegmentDef def = SegmentDefs[i];
                ref SegmentState seg = ref segments[i];

                if (!def.IsSpan)
                {
                    if (!bones.TryGetValue(def.BoneA, out Transform b) || b == null)
                    {
                        seg.Ready = false;
                        continue;
                    }

                    Quaternion rot = b.rotation;
                    seg.Center = b.position + rot * def.Offset;
                    seg.Size = def.Size;
                    seg.Rotation = rot;
                    seg.Ready = true;
                    readyIndices.Add(i);
                }
                else
                {
                    if (!bones.TryGetValue(def.BoneA, out Transform a) || a == null ||
                        !bones.TryGetValue(def.BoneB, out Transform b) || b == null)
                    {
                        seg.Ready = false;
                        continue;
                    }

                    Vector3 pa = a.position;
                    Vector3 pb = b.position;
                    Vector3 dir = pb - pa;
                    float len = dir.magnitude;
                    if (len < 1e-4f)
                    {
                        seg.Ready = false;
                        continue;
                    }

                    Vector3 unit = dir / len;
                    float paddedLen = len + def.Pad * 2f;
                    seg.Center = pa + unit * (paddedLen * 0.5f - def.Pad);
                    seg.Size = new Vector3(def.Thick.x, paddedLen, def.Thick.y);
                    seg.Rotation = Quaternion.FromToRotation(Vector3.up, unit);
                    seg.Ready = true;
                    readyIndices.Add(i);
                }
            }

            // Live soles-to-crown height measurement (world-niko-hitboxes.js measureMove)
            float minY = transform.position.y;
            float maxY = transform.position.y + FallbackHeight;
            bool gotFoot = false;
            for (int i = 0; i < footBones.Length; i++)
            {
                if (footBones[i] == null) continue;
                float fy = footBones[i].position.y;
                minY = gotFoot ? Mathf.Min(minY, fy) : fy;
                gotFoot = true;
            }
            if (headBone != null)
            {
                maxY = headBone.position.y + CrownAboveHead;
            }
            maxY = Mathf.Max(minY + 0.5f, maxY);
            moveMidY = (minY + maxY) * 0.5f;
            moveHeight = maxY - minY;
        }

        private void DrawDebugWireframe()
        {
            EnsureDebugResources();
            if (debugLineMaterial == null || debugLineMesh == null) return;

            lineVerts.Clear();
            lineColors.Clear();
            lineIndices.Clear();

            // 1. Move cylinder (cyan)
            AppendWireCylinder(new Vector3(transform.position.x, moveMidY, transform.position.z), moveRadius, moveHeight, MoveColor);

            // 2. 15 oriented bone boxes
            for (int i = 0; i < segments.Length; i++)
            {
                ref SegmentState seg = ref segments[i];
                if (!seg.Ready) continue;
                AppendWireObb(seg.Center, seg.Size, seg.Rotation, ColorForFamily(seg.Family));
            }

            // 3. Active punch/weapon attack volume
            if (punchActive)
            {
                AppendWireSphere(punchSphereCenter, punchSphereRadius, PunchSphereColor);
                if (hasPunchBox)
                {
                    AppendWireObb(punchBounds.center, punchBounds.size, Quaternion.identity, PunchBoxColor);
                }
            }

            debugLineMesh.Clear();
            debugLineMesh.SetVertices(lineVerts);
            debugLineMesh.SetColors(lineColors);
            debugLineMesh.SetIndices(lineIndices, MeshTopology.Lines, 0, calculateBounds: true);

            Graphics.DrawMesh(
                debugLineMesh,
                Matrix4x4.identity,
                debugLineMaterial,
                gameObject.layer,
                camera: null,
                submeshIndex: 0,
                properties: null,
                castShadows: ShadowCastingMode.Off,
                receiveShadows: false,
                probeAnchor: null,
                useLightProbes: false);
        }

        private void EnsureDebugResources()
        {
            if (debugLineMesh == null)
            {
                debugLineMesh = new Mesh { name = "CharacterHitboxes_Wireframe" };
                debugLineMesh.MarkDynamic();
            }
            if (debugLineMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Debug Wireframe") ?? Shader.Find("Hidden/Internal-Colored");
                if (sh != null)
                {
                    debugLineMaterial = new Material(sh) { name = "Runtime_CharacterHitboxWireframe" };
                }
            }
        }

        private void AddLine(Vector3 a, Vector3 b, Color c)
        {
            int idx = lineVerts.Count;
            lineVerts.Add(a);
            lineVerts.Add(b);
            lineColors.Add(c);
            lineColors.Add(c);
            lineIndices.Add(idx);
            lineIndices.Add(idx + 1);
        }

        private void AppendWireObb(Vector3 center, Vector3 size, Quaternion rot, Color c)
        {
            Vector3 h = size * 0.5f;
            Vector3 c000 = center + rot * new Vector3(-h.x, -h.y, -h.z);
            Vector3 c100 = center + rot * new Vector3( h.x, -h.y, -h.z);
            Vector3 c110 = center + rot * new Vector3( h.x,  h.y, -h.z);
            Vector3 c010 = center + rot * new Vector3(-h.x,  h.y, -h.z);
            Vector3 c001 = center + rot * new Vector3(-h.x, -h.y,  h.z);
            Vector3 c101 = center + rot * new Vector3( h.x, -h.y,  h.z);
            Vector3 c111 = center + rot * new Vector3( h.x,  h.y,  h.z);
            Vector3 c011 = center + rot * new Vector3(-h.x,  h.y,  h.z);

            AddLine(c000, c100, c); AddLine(c100, c110, c); AddLine(c110, c010, c); AddLine(c010, c000, c);
            AddLine(c001, c101, c); AddLine(c101, c111, c); AddLine(c111, c011, c); AddLine(c011, c001, c);
            AddLine(c000, c001, c); AddLine(c100, c101, c); AddLine(c110, c111, c); AddLine(c010, c011, c);
        }

        private void AppendWireCylinder(Vector3 center, float r, float h, Color c)
        {
            float yBot = center.y - h * 0.5f;
            float yTop = center.y + h * 0.5f;
            float step = Mathf.PI * 2f / CylinderSegments;

            Vector3 prevBot = new Vector3(center.x + r, yBot, center.z);
            Vector3 prevTop = new Vector3(center.x + r, yTop, center.z);
            for (int i = 1; i <= CylinderSegments; i++)
            {
                float a = i * step;
                float x = center.x + Mathf.Cos(a) * r;
                float z = center.z + Mathf.Sin(a) * r;
                Vector3 curBot = new Vector3(x, yBot, z);
                Vector3 curTop = new Vector3(x, yTop, z);
                AddLine(prevBot, curBot, c);
                AddLine(prevTop, curTop, c);
                if (i % 5 == 0) AddLine(curBot, curTop, c);
                prevBot = curBot;
                prevTop = curTop;
            }
        }

        private void AppendWireSphere(Vector3 center, float r, Color c)
        {
            const int segs = 16;
            float step = Mathf.PI * 2f / segs;
            for (int i = 0; i < segs; i++)
            {
                float a0 = i * step;
                float a1 = (i + 1) * step;
                float c0 = Mathf.Cos(a0) * r, s0 = Mathf.Sin(a0) * r;
                float c1 = Mathf.Cos(a1) * r, s1 = Mathf.Sin(a1) * r;
                AddLine(center + new Vector3(c0, 0f, s0), center + new Vector3(c1, 0f, s1), c);
                AddLine(center + new Vector3(c0, s0, 0f), center + new Vector3(c1, s1, 0f), c);
                AddLine(center + new Vector3(0f, c0, s0), center + new Vector3(0f, c1, s1), c);
            }
        }

        private static Color ColorForFamily(CharacterHitboxFamily family)
        {
            switch (family)
            {
                case CharacterHitboxFamily.Head: return HeadColor;
                case CharacterHitboxFamily.Torso: return TorsoColor;
                case CharacterHitboxFamily.Arm: return ArmColor;
                default: return LegColor;
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (segments == null) return;
            Gizmos.color = MoveColor;
            Gizmos.DrawWireCube(new Vector3(transform.position.x, moveMidY, transform.position.z), new Vector3(moveRadius * 2f, moveHeight, moveRadius * 2f));
            for (int i = 0; i < segments.Length; i++)
            {
                if (!segments[i].Ready) continue;
                Gizmos.color = ColorForFamily(segments[i].Family);
                Matrix4x4 prev = Gizmos.matrix;
                Gizmos.matrix = Matrix4x4.TRS(segments[i].Center, segments[i].Rotation, Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, segments[i].Size);
                Gizmos.matrix = prev;
            }
        }
    }
}
