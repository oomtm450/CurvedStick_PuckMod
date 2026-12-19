using oomtm450PuckMod_CurvedStick.SystemFunc;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace oomtm450PuckMod_CurvedStick {
    /// <summary>
    /// Part of the CurvedStick class that shares the collider meshes of the curved blades between the sticks. (server-side)
    /// The game spawns a new stick for every player after every goal, and one more per player for every replay.
    /// Two sticks with the same curve have the same blade : they use the same collider meshes instead of each making its own,
    /// so a curve is only cut in slices and prepared for the physics (cooked) the first time it is seen,
    /// and the meshes are freed when no stick has that curve anymore.
    /// </summary>
    public partial class CurvedStick {
        /// <summary>
        /// Const int, number of curves that no stick is using that keep their collider meshes, for the next stick that has one of them.
        /// A stick that is spawned again after a goal finds the meshes of the stick it replaces.
        /// </summary>
        private const int MAX_UNUSED_BLADE_COLLIDER_MESH_SETS = 32;

        /// <summary>
        /// Dictionary of string and BladeColliderMeshSet, collider meshes of the curved blades (value) for each blade and curve (key).
        /// </summary>
        private static readonly Dictionary<string, BladeColliderMeshSet> _bladeColliderMeshSets = new Dictionary<string, BladeColliderMeshSet>();

        /// <summary>
        /// Long, counter used to know which unused collider meshes were left by their last stick first.
        /// </summary>
        private static long _bladeColliderMeshSetReleaseCount = 0;

        /// <summary>
        /// Function that gives the collider meshes of a curved blade to the colliders of the blade, one convex collider per mesh. (server-side)
        /// The meshes are made only if no stick had the same blade with the same curve before.
        /// Colliders are added or removed to match the number of meshes.
        /// </summary>
        /// <param name="gameObject">GameObject, GameObject containing the blade collider of the game.</param>
        /// <param name="mainCollider">MeshCollider, blade collider of the game.</param>
        /// <param name="key">String, what the meshes are made from : the blade, its curve and everything else that changes them.</param>
        /// <param name="createMeshes">Function that makes the meshes, one per slice from the heel to the tip. Called only if they are not made yet.</param>
        /// <returns>Bool, true if the colliders have the meshes of the curved blade, false if the meshes can't be made.</returns>
        private static bool SetBladeColliderMeshes(GameObject gameObject, MeshCollider mainCollider, string key, Func<List<Mesh>> createMeshes) {
            if (!_bladeColliderMeshSets.TryGetValue(key, out BladeColliderMeshSet meshSet) || meshSet.Meshes.Any(x => !x)) {
                List<Mesh> meshes = createMeshes();
                if (meshes == null || meshes.Count == 0)
                    return false;

                // The game reads the bounds of its own blade collider to place pucks at the stick : it gets the slice of the middle of the blade.
                int mainSliceIndex = meshes.Count / 2;
                Mesh mainSliceMesh = meshes[mainSliceIndex];
                meshes.RemoveAt(mainSliceIndex);
                meshes.Insert(0, mainSliceMesh);

                // Sticks that still use a set that lost a mesh keep counting on the new one.
                meshSet = new BladeColliderMeshSet {
                    Meshes = meshes,
                    UseCount = meshSet != null ? meshSet.UseCount : 0,
                };
                _bladeColliderMeshSets[key] = meshSet;
            }

            BladeColliderMeshUser meshUser = gameObject.GetComponent<BladeColliderMeshUser>();
            if (!meshUser)
                meshUser = gameObject.AddComponent<BladeColliderMeshUser>();

            // The new meshes are taken before the old ones are left, so meshes that stay in use are never freed in between.
            string oldKey = meshUser.Key;
            meshUser.Key = key;
            meshSet.UseCount++;

            List<MeshCollider> meshColliders = new List<MeshCollider> { mainCollider };
            foreach (MeshCollider otherCollider in gameObject.GetComponents<MeshCollider>()) {
                if (otherCollider != mainCollider)
                    meshColliders.Add(otherCollider);
            }

            for (int i = 0; i < meshSet.Meshes.Count; i++) {
                MeshCollider meshCollider;
                if (i < meshColliders.Count)
                    meshCollider = meshColliders[i];
                else {
                    meshCollider = gameObject.AddComponent<MeshCollider>();
                    meshCollider.convex = true;
                    meshCollider.isTrigger = mainCollider.isTrigger;
                    meshCollider.sharedMaterial = mainCollider.sharedMaterial;
                    meshCollider.contactOffset = mainCollider.contactOffset;
                    meshCollider.cookingOptions = mainCollider.cookingOptions;
                    meshCollider.includeLayers = mainCollider.includeLayers;
                    meshCollider.excludeLayers = mainCollider.excludeLayers;
                    meshCollider.layerOverridePriority = mainCollider.layerOverridePriority;
                    meshCollider.providesContacts = mainCollider.providesContacts;
                }

                if (meshCollider.sharedMesh != meshSet.Meshes[i])
                    meshCollider.sharedMesh = meshSet.Meshes[i];
                meshCollider.enabled = mainCollider.enabled;
            }

            // Colliders left from a curve that needed more slices.
            for (int i = meshSet.Meshes.Count; i < meshColliders.Count; i++) {
                meshColliders[i].sharedMesh = null;
                UnityEngine.Object.Destroy(meshColliders[i]);
            }

            ReleaseBladeColliderMeshes(oldKey);
            return true;
        }

        /// <summary>
        /// Method that tells that a blade stopped using the collider meshes of a curve : its curve changed or its stick was destroyed.
        /// The meshes are kept for the next stick that has the curve, the oldest unused ones are freed when there are too many.
        /// The first time a stick is curved, its collider holds the mesh of the stick prefab of the game, shared by every stick
        /// spawned from that prefab : only the meshes made by the mod are ever destroyed.
        /// </summary>
        /// <param name="key">String, key of the meshes, can be null.</param>
        private static void ReleaseBladeColliderMeshes(string key) {
            if (key == null || !_bladeColliderMeshSets.TryGetValue(key, out BladeColliderMeshSet meshSet))
                return;

            if (meshSet.UseCount > 0)
                meshSet.UseCount--;
            if (meshSet.UseCount != 0)
                return;

            meshSet.ReleasedAt = ++_bladeColliderMeshSetReleaseCount;

            List<KeyValuePair<string, BladeColliderMeshSet>> unusedMeshSets = _bladeColliderMeshSets.Where(x => x.Value.UseCount == 0).ToList();
            if (unusedMeshSets.Count <= MAX_UNUSED_BLADE_COLLIDER_MESH_SETS)
                return;

            foreach (KeyValuePair<string, BladeColliderMeshSet> unusedMeshSet in unusedMeshSets.OrderBy(x => x.Value.ReleasedAt)
                .Take(unusedMeshSets.Count - MAX_UNUSED_BLADE_COLLIDER_MESH_SETS)) {
                unusedMeshSet.Value.Destroy();
                _bladeColliderMeshSets.Remove(unusedMeshSet.Key);
            }
        }

        /// <summary>
        /// Method that frees the collider meshes that no stick is using. Used when the mod is disabled.
        /// The meshes of the sticks that are still in game are left to them.
        /// </summary>
        private static void ClearBladeColliderMeshes() {
            foreach (BladeColliderMeshSet meshSet in _bladeColliderMeshSets.Values) {
                if (meshSet.UseCount == 0)
                    meshSet.Destroy();
            }

            _bladeColliderMeshSets.Clear();
        }

        /// <summary>
        /// Function that writes the scale of a transform and its rotation seen from another transform, to tell apart
        /// colliders that are not set the same way in their stick : their meshes can't be shared.
        /// </summary>
        private static string GetBladeColliderTransformKey(Transform transform, Transform relativeTo) {
            Vector3 scale = transform.lossyScale;
            Quaternion rotation = relativeTo ? Quaternion.Inverse(relativeTo.rotation) * transform.rotation : Quaternion.identity;
            if (rotation.w < 0f)
                rotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);

            return string.Format(CultureInfo.InvariantCulture, "{0:F3},{1:F3},{2:F3},{3:F3},{4:F3},{5:F3},{6:F3}",
                scale.x, scale.y, scale.z, rotation.x, rotation.y, rotation.z, rotation.w);
        }

        #region Stick mass
        /// <summary>
        /// Function that reads how the weight of a stick is spread (center of mass and inertia), the first time it is called for the stick,
        /// when the stick still has the colliders of the game. (server-side)
        /// Unity works these out from the colliders of the stick when they are not set by the game : a blade that is curved or longer
        /// changes them, and the stick doesn't turn like the stick of the game anymore under the same forces.
        /// </summary>
        /// <param name="stickMesh">GameObject, stick mesh GameObject of the stick.</param>
        /// <returns>StickMassProperties, component of the stick that holds the values, null if the stick has no rigidbody.</returns>
        private static StickMassProperties GetStickMassProperties(GameObject stickMesh) {
            Rigidbody rigidbody = stickMesh.GetComponentInParent<Rigidbody>();
            if (!rigidbody)
                return null;

            StickMassProperties massProperties = rigidbody.GetComponent<StickMassProperties>();
            if (!massProperties) {
                massProperties = rigidbody.gameObject.AddComponent<StickMassProperties>();
                massProperties.Rigidbody = rigidbody;
                massProperties.CenterOfMass = rigidbody.centerOfMass;
                massProperties.InertiaTensor = rigidbody.inertiaTensor;
                massProperties.InertiaTensorRotation = rigidbody.inertiaTensorRotation;

                // Written once per kind of stick in the logs of the server, to know what the game gives its sticks.
                string log = $"Mass of the stick {rigidbody.name} with the colliders of the game : mass {rigidbody.mass}, center of mass {massProperties.CenterOfMass.ToString("F4")}, inertia {massProperties.InertiaTensor.ToString("F6")}, worked out by Unity from the colliders : center of mass {rigidbody.automaticCenterOfMass}, inertia {rigidbody.automaticInertiaTensor}.";
                bool logged;
                lock (_loggedErrors)
                    logged = !_loggedErrors.Add(log);
                if (!logged)
                    Logging.Log(log, ServerConfig, true);
            }

            return massProperties;
        }
        #endregion

        /// <summary>
        /// Class containing the collider meshes of a curved blade, shared by the sticks that have that blade with that curve.
        /// </summary>
        internal class BladeColliderMeshSet {
            /// <summary>
            /// List of Mesh, one mesh per slice of the blade, the slice of the middle of the blade first.
            /// </summary>
            internal List<Mesh> Meshes;

            /// <summary>
            /// Int, number of blade collider GameObjects that are using the meshes.
            /// </summary>
            internal int UseCount;

            /// <summary>
            /// Long, when the meshes stopped being used, from a counter.
            /// </summary>
            internal long ReleasedAt;

            internal void Destroy() {
                foreach (Mesh mesh in Meshes) {
                    if (mesh)
                        UnityEngine.Object.Destroy(mesh);
                }
            }
        }

        /// <summary>
        /// Component added by the mod to the GameObject of a blade collider it has curved, to know when the stick is destroyed
        /// and stops using its collider meshes. (server-side)
        /// </summary>
        internal class BladeColliderMeshUser : MonoBehaviour {
            /// <summary>
            /// String, key of the collider meshes the blade is using.
            /// </summary>
            internal string Key;

            private void OnDestroy() {
                ReleaseBladeColliderMeshes(Key);
                Key = null;
            }
        }

        /// <summary>
        /// Component added by the mod to a stick, that holds how the weight of the stick was spread with the colliders of the game. (server-side)
        /// </summary>
        internal class StickMassProperties : MonoBehaviour {
            internal Rigidbody Rigidbody;
            internal Vector3 CenterOfMass;
            internal Vector3 InertiaTensor;
            internal Quaternion InertiaTensorRotation;

            /// <summary>
            /// Method that gives back to the stick the center of mass and the inertia it had with the colliders of the game.
            /// Has to be called after the colliders of the stick are changed.
            /// </summary>
            internal void Apply() {
                if (!Rigidbody)
                    return;

                Rigidbody.centerOfMass = CenterOfMass;

                // Unity refuses an inertia that is not above zero on every axis.
                if (InertiaTensor.x > 0f && InertiaTensor.y > 0f && InertiaTensor.z > 0f) {
                    Rigidbody.inertiaTensorRotation = InertiaTensorRotation;
                    Rigidbody.inertiaTensor = InertiaTensor;
                }
            }
        }
    }
}
