using UnityEngine;

namespace Niko.Locomotion
{
    /// <summary>
    /// Snapshot of an incoming enemy strike that can be cleanly duck-dodged in lock-on mode.
    /// </summary>
    public struct DodgeThreatInfo
    {
        public int AttackId;
        public Vector3 ThreatWorldPos;
        public bool PreferMirrorDodge;
        public float WindowProgress01;
    }

    /// <summary>
    /// Decoupled contract implemented by enemies (e.g., ColossusBossController) whose active
    /// swings expose a precision Perfect Dodge window when the player is locked on.
    /// </summary>
    public interface IDodgeableThreat
    {
        bool TryQueryPerfectDodgeWindow(Vector3 playerPos, float maxThreatRange, out DodgeThreatInfo threat);
        void NotifyAttackDodged(int attackId);
    }
}
