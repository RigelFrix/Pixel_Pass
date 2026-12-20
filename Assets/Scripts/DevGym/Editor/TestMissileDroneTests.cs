using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using EtherealStar.Locomotion;

namespace EtherealStar.DevGym.Tests
{
    public sealed class TestMissileDroneTests
    {
        private readonly List<Object> created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null)
                {
                    Object.DestroyImmediate(created[i]);
                }
            }
            created.Clear();
        }

        private GameObject Track(GameObject go)
        {
            created.Add(go);
            return go;
        }

        [Test]
        public void Drone_TracksWindsUpAndHurlsHugeCubeClusterDirectlyAtPlayer()
        {
            GameObject playerGo = Track(new GameObject("TestPlayer"));
            playerGo.transform.position = new Vector3(0f, 0f, 18f);

            GameObject droneGo = Track(new GameObject("TestDrone"));
            droneGo.transform.position = new Vector3(0f, 4.6f, 0f);
            TestMissileDrone drone = droneGo.AddComponent<TestMissileDrone>();
            drone.ConfigureTarget(playerGo.transform);

            TestCubeMissile launched = null;
            bool playerHit = false;
            drone.OnMissileLaunched += m =>
            {
                launched = m;
                if (m != null) Track(m.gameObject);
            };
            drone.OnMissileHitPlayer += (_, __, ___) => playerHit = true;

            // Step through Tracking -> Windup -> Launch (~1.4s total with default 0.55s wait + 0.78s windup)
            for (int i = 0; i < 110 && launched == null; i++)
            {
                drone.Step(0.02f);
            }

            Assert.IsNotNull(launched, "Colossal drone should hurl a huge cube cluster when player is within engageRange.");
            Assert.AreEqual(1, drone.MissilesLaunched);

            // Simulate the ballistic Titan-throw arc in flight -> must land dead-on the stationary player!
            for (int i = 0; i < 60 && launched.IsActive; i++)
            {
                launched.Step(0.02f);
            }

            Assert.IsTrue(playerHit, "Ballistic Titan-throw cube cluster should impact a stationary player directly.");
            Assert.AreEqual(1, drone.PlayerHits);
        }

        [Test]
        public void Drone_RespectsEngageRangeAndFiringToggle()
        {
            GameObject playerGo = Track(new GameObject("TestPlayer"));
            playerGo.transform.position = new Vector3(0f, 0f, 70f); // Well outside default 32m engageRange

            GameObject droneGo = Track(new GameObject("TestDrone"));
            droneGo.transform.position = new Vector3(0f, 4.6f, 0f);
            TestMissileDrone drone = droneGo.AddComponent<TestMissileDrone>();
            drone.ConfigureTarget(playerGo.transform);

            for (int i = 0; i < 120; i++)
            {
                drone.Step(0.02f);
            }
            Assert.AreEqual(0, drone.MissilesLaunched, "Drone must not fire when player is outside engageRange.");
            Assert.AreEqual(TestDroneState.Standby, drone.CurrentState);

            // Bring player into range, but disable firing
            playerGo.transform.position = new Vector3(0f, 0f, 14f);
            drone.FiringEnabled = false;
            for (int i = 0; i < 120; i++)
            {
                drone.Step(0.02f);
            }
            Assert.AreEqual(0, drone.MissilesLaunched, "Drone must not fire when FiringEnabled is false.");
            Assert.AreEqual(TestDroneState.Standby, drone.CurrentState);
        }

        [Test]
        public void CubeMissile_SweptStepHitsStationaryPlayerWithoutTunneling()
        {
            GameObject playerGo = Track(new GameObject("TestPlayer"));
            playerGo.transform.position = new Vector3(0f, 0f, 10f);

            GameObject missileGo = Track(new GameObject("TestMissile"));
            TestCubeMissile missile = missileGo.AddComponent<TestCubeMissile>();

            bool hitFired = false;
            missile.OnHitPlayer += (_, __, ___) => hitFired = true;

            // Launch blazing-fast 32 m/s boulder with a large 0.5s delta that jumps 16m across player at z=10m
            missile.Launch(
                owner: null,
                targetPlayer: playerGo.transform,
                targetHitboxes: null,
                impulse: null,
                launchOrigin: new Vector3(0f, 1.08f, 0f),
                launchDirection: Vector3.forward,
                launchSpeed: 32f,
                launchHomingDegPerSec: 0f,
                launchHitRadius: 1.05f,
                launchNearMissRadius: 2.65f,
                launchMaxLifetime: 4f,
                launchWorldLayers: 0,
                visualScale: 2.15f);

            missile.Step(0.5f);
            Assert.IsTrue(hitFired, "Swept hit detection should detect player impact without tunneling.");
            Assert.IsFalse(missile.IsActive, "Missile should deactivate immediately on player impact.");
        }

        [Test]
        public void CubeMissile_SideDodgedBoulderEmitsNearMissInsteadOfHit()
        {
            GameObject playerGo = Track(new GameObject("TestPlayer"));
            // Dodged 1.95m sideways: outside 1.47m hit (1.05 + 0.42), inside 2.65m near-miss window!
            playerGo.transform.position = new Vector3(1.95f, 0f, 12f);

            GameObject missileGo = Track(new GameObject("TestMissile"));
            TestCubeMissile missile = missileGo.AddComponent<TestCubeMissile>();

            bool hitFired = false;
            bool nearMissFired = false;
            float recordedDist = float.PositiveInfinity;
            missile.OnHitPlayer += (_, __, ___) => hitFired = true;
            missile.OnNearMiss += (_, __, dist) =>
            {
                nearMissFired = true;
                recordedDist = dist;
            };

            missile.Launch(
                owner: null,
                targetPlayer: playerGo.transform,
                targetHitboxes: null,
                impulse: null,
                launchOrigin: new Vector3(0f, 1.08f, 0f),
                launchDirection: Vector3.forward,
                launchSpeed: 26f,
                launchHomingDegPerSec: 0f,
                launchHitRadius: 1.05f,
                launchNearMissRadius: 2.65f,
                launchMaxLifetime: 4f,
                launchWorldLayers: 0,
                visualScale: 2.15f);

            for (int i = 0; i < 40; i++)
            {
                missile.Step(0.02f);
            }

            Assert.IsFalse(hitFired, "Dodged player should not be hit.");
            Assert.IsTrue(nearMissFired, "Passing within nearMissRadius should trigger OnNearMiss for dodge timing.");
            Assert.LessOrEqual(recordedDist, 2.05f);
        }

        [Test]
        public void CubeMissile_InvulnerabilityPredicatePreventsHitForFutureDodgeIFrames()
        {
            GameObject playerGo = Track(new GameObject("TestPlayer"));
            playerGo.transform.position = new Vector3(0f, 0f, 8f);

            GameObject missileGo = Track(new GameObject("TestMissile"));
            TestCubeMissile missile = missileGo.AddComponent<TestCubeMissile>();
            missile.CanHitPlayerPredicate = _ => false; // Simulated dodge i-frames

            bool hitFired = false;
            bool nearMissFired = false;
            missile.OnHitPlayer += (_, __, ___) => hitFired = true;
            missile.OnNearMiss += (_, __, ___) => nearMissFired = true;

            missile.Launch(
                owner: null,
                targetPlayer: playerGo.transform,
                targetHitboxes: null,
                impulse: null,
                launchOrigin: new Vector3(0f, 1.08f, 0f),
                launchDirection: Vector3.forward,
                launchSpeed: 26f,
                launchHomingDegPerSec: 0f,
                launchHitRadius: 1.05f,
                launchNearMissRadius: 2.65f,
                launchMaxLifetime: 4f,
                launchWorldLayers: 0,
                visualScale: 2.15f);

            for (int i = 0; i < 30; i++)
            {
                missile.Step(0.02f);
            }

            Assert.IsFalse(hitFired, "Invulnerability predicate should cleanly ignore hits during dodge i-frames.");
            Assert.IsTrue(nearMissFired, "I-framed close pass should still report a near miss.");
        }

        [Test]
        public void GunnerRobot_FiresFastMediumCubeBulletsAndExposesPerfectDodgeWindow()
        {
            GameObject playerGo = Track(new GameObject("TestPlayer"));
            playerGo.transform.position = new Vector3(0f, 0f, 18f);

            GameObject gunnerGo = Track(new GameObject("TestGunnerRobot"));
            gunnerGo.transform.position = Vector3.zero;
            GameObject muzzleGo = new("Muzzle");
            muzzleGo.transform.SetParent(gunnerGo.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 1.08f, 2f);

            TestGunnerRobot gunner = gunnerGo.AddComponent<TestGunnerRobot>();
            gunner.ConfigureRuntime(
                target: playerGo.transform,
                prefab: null,
                fallbackMat: null,
                upperBody: null,
                gun: null,
                barrelSlide: null,
                muzzle: muzzleGo.transform,
                muzzleFlash: null,
                visor: null,
                barrelCore: null,
                laser: null);

            Assert.GreaterOrEqual(gunner.BulletSpeed, 35f, "Gunner bullets should be fast for dodge testing.");
            Assert.Less(gunner.BulletCubeSize, 1.0f, "Gunner bullets should be medium-sized cubes.");

            TestCubeMissile bullet = gunner.FireCubeBullet(playerGo.transform.position + Vector3.up * 1.08f);
            Assert.IsNotNull(bullet);
            Track(bullet.gameObject);
            Assert.AreEqual(1, gunner.BulletsFired);

            // Advance bullet until it enters the ~0.26s Perfect Dodge window ahead of Niko
            bool sawWindow = false;
            EtherealStar.Locomotion.DodgeThreatInfo threat = default;
            for (int i = 0; i < 20 && !sawWindow; i++)
            {
                bullet.Step(0.02f);
                sawWindow = gunner.TryQueryPerfectDodgeWindow(playerGo.transform.position, 4.9f, out threat);
            }
            Assert.IsTrue(sawWindow, "Approaching fast medium cube bullet must open IDodgeableThreat Perfect Dodge window.");
            Assert.Greater(threat.AttackId, 0);

            // Perfect dodging the bullet marks it dodged and prevents a hit as it passes through Niko
            gunner.NotifyAttackDodged(threat.AttackId);
            Assert.AreEqual(1, gunner.PlayerDodges);
            Assert.IsFalse(gunner.TryQueryPerfectDodgeWindow(playerGo.transform.position, 4.9f, out _),
                "Already-dodged bullet must not re-open the Perfect Dodge window.");

            for (int i = 0; i < 20; i++) bullet.Step(0.02f);
            Assert.AreEqual(0, gunner.PlayerHits, "Perfect-dodged cube bullet must pass harmlessly without hitting Niko.");
        }

        [Test]
        public void Drone_ExposesFreeRoamPerfectDodgeWindowAndWhiffsOnNotify()
        {
            GameObject playerGo = Track(new GameObject("TestPlayer"));
            playerGo.transform.position = new Vector3(0f, 0f, 18f);

            GameObject droneGo = Track(new GameObject("TestDrone"));
            droneGo.transform.position = new Vector3(0f, 1.08f, 0f);
            TestMissileDrone drone = droneGo.AddComponent<TestMissileDrone>();
            drone.ConfigureTarget(playerGo.transform);

            TestCubeMissile missile = drone.LaunchCubeMissile(playerGo.transform.position + Vector3.up * 1.08f);
            Assert.IsNotNull(missile);
            Track(missile.gameObject);

            bool sawWindow = false;
            EtherealStar.Locomotion.DodgeThreatInfo threat = default;
            for (int i = 0; i < 30 && !sawWindow; i++)
            {
                missile.Step(0.02f);
                sawWindow = drone.TryQueryPerfectDodgeWindow(playerGo.transform.position, 4.9f, out threat);
            }
            Assert.IsTrue(sawWindow, "Approaching drone cube missile must expose IDodgeableThreat Perfect Dodge window for free-roam dodging.");
            Assert.Greater(threat.AttackId, 0);

            drone.NotifyAttackDodged(threat.AttackId);
            Assert.IsFalse(drone.TryQueryPerfectDodgeWindow(playerGo.transform.position, 4.9f, out _));

            for (int i = 0; i < 25 && missile.IsActive; i++) missile.Step(0.02f);
            Assert.AreEqual(0, drone.PlayerHits, "Dodged drone missile must whiff harmlessly past Niko.");
        }
    }
}
