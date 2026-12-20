using NUnit.Framework;
using UnityEngine;
using EtherealStar.CameraRig;

namespace EtherealStar.World.Island.Tests
{
    public sealed class IslandMapTests
    {
        [Test]
        public void UVToUnityPos_AlignsWithRigelFrixScreenAxesAtYaw225()
        {
            // Camera default yaw 225 deg: screenRight = (-0.707, 0, +0.707), screenToward = (+0.707, 0, +0.707)
            CameraOrbitMath.ComputeGroundAxes(225f, out Vector3 screenAway, out Vector3 screenRight);
            Vector3 screenToward = -screenAway;

            Vector3 plusU = IslandMapMath.UVToUnityPos(1f, 0f, 0f);
            Vector3 plusV = IslandMapMath.UVToUnityPos(0f, 1f, 0f);

            Assert.AreEqual(1f, Vector3.Dot(plusU, screenRight), 1e-4f, "+u must point exact screen-right.");
            Assert.AreEqual(1f, Vector3.Dot(plusV, screenToward), 1e-4f, "+v must point exact screen-down (toward camera).");
        }

        [Test]
        public void IslandTerracesAndNamedSpots_MatchRigelFrixElevations()
        {
            Vector3 landing = IslandMapMath.SpotUnityPos(IslandMapMath.SpotLandingUV);
            Vector3 cove = IslandMapMath.SpotUnityPos(IslandMapMath.SpotCoveUV);
            Vector3 camp = IslandMapMath.SpotUnityPos(IslandMapMath.SpotCampUV);
            Vector3 shrine = IslandMapMath.SpotUnityPos(IslandMapMath.SpotShrineUV);

            Assert.AreEqual(IslandMapMath.LevelBeach, landing.y, 0.15f, "Landing court sits on lower ground (0.5m).");
            Assert.AreEqual(IslandMapMath.LevelBeach, cove.y, 0.15f, "Northern Cove boss spot sits on lower ground (0.5m).");
            Assert.AreEqual(IslandMapMath.LevelMid, camp.y, 0.25f, "Plateau camp sits on mid terrace (5.6m).");
            Assert.AreEqual(IslandMapMath.DaisHeight, shrine.y, 0.05f, "Star Shrine center sits on elevated dais (8.52m).");
        }

        [Test]
        public void BridgePlatform_OverridesStreamBedHeight()
        {
            Vector2 midBridgeUV = (IslandMapMath.Bridge.A + IslandMapMath.Bridge.B) * 0.5f;
            Assert.IsTrue(IslandMapMath.HasPlatformAtUV(midBridgeUV.x, midBridgeUV.y, out float bridgeH));
            Assert.AreEqual(IslandMapMath.Bridge.Height, bridgeH, 1e-4f);
        }
    }
}
