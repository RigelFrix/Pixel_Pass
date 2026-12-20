using UnityEngine;

namespace EtherealStar.Boss
{
    /// <summary>One committed beat. Pose, smear, threat and contact share this clock.</summary>
    public readonly struct RegentStrike
    {
        public readonly RegentAttack Kind;
        public readonly bool Chaining, FollowUp;
        public readonly float Windup, Swing, Recovery, Height, Radius, DodgeLead, EruptionDelay;
        public bool Left => Kind == RegentAttack.ReturnSweep;
        public bool Rake => Kind == RegentAttack.DiagonalRake;
        public bool Stomp => Kind == RegentAttack.RiftStomp;
        public bool Slam => Kind == RegentAttack.OverheadSlam;
        public float ReleaseEnd => Windup + Swing;
        public float Impact => Stomp ? ReleaseEnd + EruptionDelay : Windup + Swing * (Slam ? 0.92f : 0.5f);
        public float End => Stomp ? Impact + 0.12f : ReleaseEnd;
        public float Duration => End + Recovery;
        public float DodgeStart => Mathf.Max(0f, Impact - DodgeLead);
        public float Commit => Mathf.Min(Windup - 0.09f, DodgeStart);
        public float ActiveStart => Stomp ? Impact : Windup + Swing * (Slam ? 0.72f : 0.08f);
        public float ActiveEnd => Slam || Stomp ? End : End - Swing * 0.08f;

        public RegentStrike(RegentAttack kind, ColossusBossConfig cfg, bool chaining, bool followUp = false)
        {
            Kind = kind;
            Chaining = chaining;
            FollowUp = followUp;
            bool slam = kind == RegentAttack.OverheadSlam;
            bool stomp = kind == RegentAttack.RiftStomp;
            bool rake = kind == RegentAttack.DiagonalRake;
            float load = slam ? cfg.slamWindup : stomp ? cfg.stompWindup : cfg.highWindup + (rake ? 0.09f : 0f);
            Windup = Mathf.Max(0.35f, followUp ? load * cfg.followUpWindupScale : load);
            Swing = stomp ? 0.15f : (slam ? 0.24f : rake ? 0.20f : 0.17f) / Mathf.Max(0.8f, cfg.swingSpeedMultiplier);
            Recovery = chaining ? 0.20f : stomp || slam ? 0.88f : 0.58f;
            Height = stomp ? cfg.spikeHeight : slam ? 0.52f : rake ? 1.32f : cfg.highHeight;
            Radius = stomp ? cfg.eruptionRadius : slam ? cfg.clawRadius * 1.55f : cfg.clawRadius;
            EruptionDelay = Mathf.Max(0.28f, cfg.eruptionDelay);
            DodgeLead = stomp ? Mathf.Min(cfg.dodgeLead, EruptionDelay) : cfg.dodgeLead;
        }

        public float SwingProgress(float t) => Mathf.InverseLerp(Windup, ReleaseEnd, t);
        public float SweepAngle(float t) => (Left ? -1f : 1f) *
            Mathf.SmoothStep(76f, -76f, SwingProgress(t));
        public float Weight(float t)
        {
            float load = FollowUp ? 1f : Mathf.SmoothStep(0f, 1f, t / (Windup * 0.83f));
            float settle = Mathf.InverseLerp(End + Recovery * 0.14f, Duration, t);
            return load * Mathf.SmoothStep(1f, Chaining ? 0.78f : 0f, settle);
        }

        // Hold full lag through contact and bleed it off during the overshoot.
        public float Smear(float t)
        {
            if (Stomp) return 0f;
            float u = SwingProgress(t);
            return Mathf.SmoothStep(0f, 1f, u / (Slam ? 0.55f : 0.22f)) *
                (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Impact + 0.018f, End + 0.055f, t)));
        }

        public const int PatternCount = 5;
        public static RegentAttack Select(RegentDrill drill, int sequence, bool second)
        {
            if (drill == RegentDrill.HighOnly) return RegentAttack.HighSweep;
            if (drill == RegentDrill.ReturnOnly) return RegentAttack.ReturnSweep;
            if (drill == RegentDrill.RakeOnly) return RegentAttack.DiagonalRake;
            if (drill == RegentDrill.StompOnly) return RegentAttack.RiftStomp;
            if (drill == RegentDrill.SlamOnly) return RegentAttack.OverheadSlam;
            int pattern = drill == RegentDrill.DoubleSweep ? 0 : sequence % PatternCount;
            return pattern switch
            {
                1 => second ? RegentAttack.ReturnSweep : RegentAttack.DiagonalRake,
                2 => RegentAttack.RiftStomp,
                3 => second ? RegentAttack.HighSweep : RegentAttack.ReturnSweep,
                4 => second ? RegentAttack.OverheadSlam : RegentAttack.HighSweep,
                _ => second ? RegentAttack.ReturnSweep : RegentAttack.HighSweep,
            };
        }

        public bool Threatens(float t, Vector3 localMetres, float reach)
        {
            if (Stomp || t < DodgeStart || t > ActiveEnd || localMetres.z <= 0f) return false;
            if (Slam) return Mathf.Abs(localMetres.x) <= Radius + 0.68f &&
                             Mathf.Abs(localMetres.z - reach) <= Radius + 0.52f;
            float angle = Mathf.Atan2(localMetres.x, localMetres.z) * Mathf.Rad2Deg;
            float radius = new Vector2(localMetres.x, localMetres.z).magnitude;
            return Mathf.Abs(radius - reach) <= Radius + 0.55f && Mathf.Abs(angle) <= 56f &&
                   (angle - SweepAngle(t)) * (Left ? -1f : 1f) <= 12f;
        }

        public float SpikeRise(float t)
        {
            float remaining = 1f - Mathf.InverseLerp(Impact, Impact + 0.09f, t);
            return 1f - remaining * remaining * remaining;
        }

        public bool InsideRift(Vector3 offset) => Stomp && offset.y >= -0.45f && offset.y <= Height &&
            offset.x * offset.x + offset.z * offset.z <= Radius * Radius;
    }
}
