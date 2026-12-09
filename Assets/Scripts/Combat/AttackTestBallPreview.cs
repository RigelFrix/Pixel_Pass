using UnityEngine;

namespace Niko.Combat
{
    /// <summary>
    /// Lightweight self-cleaning Play Mode test ball visualizer for validating
    /// <see cref="NikoAttackController"/> ball-return timing and kick-trajectory alignment.
    /// Completely separate from animation and locomotion — responds purely to gameplay events
    /// (attack start -> incoming arc to predicted contact point; OnAttackImpact -> high-speed return launch).
    /// </summary>
    public sealed class AttackTestBallPreview : MonoBehaviour
    {
        private Vector3 startPos;
        private Vector3 impactPos;
        private float incomingDuration;
        private float elapsed;
        private bool struck;
        private Vector3 velocity;
        private Vector3 strikeDir = Vector3.forward;
        private float postImpactAge;
        private float hitstopTimer;
        private Material runtimeMat;

        private const float BallRadius = 0.16f;
        private const float Gravity = 18.0f;
        private const float PostImpactLifetime = 2.4f;
        private const float ImpactHitstopSec = 0.045f;

        public static AttackTestBallPreview SpawnIncoming(
            Vector3 nikoStartPos,
            Vector3 kickDir,
            float timeToImpact,
            Vector3 predictedImpactPos)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "FlipKick_TestBall";
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            go.transform.localScale = Vector3.one * (BallRadius * 2f);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (shader != null)
                {
                    Material mat = new(shader);
                    Color orange = new(1.0f, 0.45f, 0.10f, 1.0f);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", orange);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", orange);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", orange * 0.65f);
                    }
                    mr.sharedMaterial = mat;
                }
            }

            AttackTestBallPreview ball = go.AddComponent<AttackTestBallPreview>();
            if (mr != null) ball.runtimeMat = mr.sharedMaterial;
            ball.impactPos = predictedImpactPos + kickDir * 0.14f;
            ball.startPos = ball.impactPos + kickDir * 4.6f + Vector3.up * 0.95f;
            ball.incomingDuration = Mathf.Max(0.12f, timeToImpact);
            ball.elapsed = 0f;
            ball.struck = false;
            go.transform.position = ball.startPos;
            return ball;
        }

        private void OnDestroy()
        {
            if (runtimeMat != null) Destroy(runtimeMat);
        }

        public void LaunchReturn(Vector3 worldImpactPos, Vector3 kickDir)
        {
            if (struck) return;
            struck = true;
            postImpactAge = 0f;
            hitstopTimer = ImpactHitstopSec;
            Vector3 flatDir = new Vector3(kickDir.x, 0f, kickDir.z);
            flatDir = flatDir.sqrMagnitude > 1e-4f ? flatDir.normalized : Vector3.forward;
            strikeDir = flatDir;
            transform.position = worldImpactPos + flatDir * 0.14f;
            transform.rotation = Quaternion.LookRotation(flatDir, Vector3.up);
            // Anime impact pancake-squash during the 65ms hitstop freeze!
            float d = BallRadius * 2f;
            transform.localScale = new Vector3(d * 1.42f, d * 1.42f, d * 0.48f);
            // Blistering anime ball-return rocket velocity forward + crisp upward lift
            velocity = flatDir * 25.5f + Vector3.up * 6.4f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (!struck)
            {
                elapsed += dt;
                float u = Mathf.Clamp01(elapsed / incomingDuration);
                Vector3 pos = Vector3.Lerp(startPos, impactPos, u);
                // Smooth parabolic incoming lob peaking mid-flight
                pos.y += Mathf.Sin(u * Mathf.PI) * 0.70f;
                transform.position = pos;
                transform.Rotate(Vector3.right, 360f * dt, Space.Self);

                // Safety cleanup if attack was cancelled before impact
                if (elapsed > incomingDuration + 0.65f)
                {
                    Destroy(gameObject);
                }
                return;
            }

            if (hitstopTimer > 0f)
            {
                hitstopTimer = Mathf.Max(0f, hitstopTimer - dt);
                return;
            }

            postImpactAge += dt;
            velocity.y -= Gravity * dt;
            Vector3 next = transform.position + velocity * dt;
            if (next.y < BallRadius)
            {
                next.y = BallRadius;
                velocity.y = Mathf.Abs(velocity.y) * 0.58f;
                velocity.x *= 0.84f;
                velocity.z *= 0.84f;
            }
            transform.position = next;

            // Anime rocket stretch along velocity decaying cleanly back to a sphere
            float d = BallRadius * 2f;
            float stretch = Mathf.Lerp(1.52f, 1.0f, Mathf.Clamp01(postImpactAge / 0.28f));
            float perp = 1f / Mathf.Sqrt(stretch);
            if (velocity.sqrMagnitude > 0.25f)
            {
                transform.rotation = Quaternion.LookRotation(velocity.normalized, Vector3.up);
            }
            transform.localScale = new Vector3(d * perp, d * perp, d * stretch);

            if (postImpactAge >= PostImpactLifetime)
            {
                Destroy(gameObject);
            }
        }
    }
}
