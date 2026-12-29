using oomtm450PuckMod_CurvedStick.SystemFunc;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace oomtm450PuckMod_CurvedStick {
    /// <summary>
    /// Part of the CurvedStick class that curves the sticks of the game.
    /// The mod only uses the sticks included with the game : a stick is rigged in code (see BladeRig), then a copy of its mesh
    /// skinned on the bones of the rig is shown in place of the stick of the game (client-side), and the blade colliders of the game
    /// are replaced by colliders that follow the curve (server-side).
    /// The attacker stick has a rig made for it. The goalie stick is rigged from its blade collider, with three joints
    /// (heel, middle and toe, no tip) that turn the same way the joints of the attacker stick do.
    /// </summary>
    public partial class CurvedStick {
        #region Constants
        /// <summary>
        /// Const int, number of pieces the goalie stick mesh is cut in along the blade around each joint. (client-side)
        /// The mesh of the game has few points along its blade, too few to bend : without the cuts the blade stays straight
        /// between its points and comes out of the blade tape, which has many points and follows the curve.
        /// </summary>
        private const int GOALIE_JOINT_CUT_COUNT = 8;

        /// <summary>
        /// Const float, longest part of the blade of the attacker stick mesh that can have no point, as a part of the length of the blade. (client-side)
        /// The attacker stick of the game has points all along its blade, closer than that : its mesh is only cut if that changes.
        /// </summary>
        private const float SKATER_MAX_POINT_GAP = 0.04f;

        /// <summary>
        /// Const float, how far the bounds of the attacker stick mesh of the game can be from the ones the rig was made for,
        /// as a part of their size, before it is logged.
        /// </summary>
        private const float ATTACKER_STICK_MESH_BOUNDS_TOLERANCE = 0.02f;

        /// <summary>
        /// Bounds, bounds of the attacker stick mesh of the game that the rig of the attacker stick was made for.
        /// </summary>
        private static readonly Bounds ATTACKER_STICK_MESH_BOUNDS = new Bounds(new Vector3(0f, 0.2288182f, -0.2256652f), new Vector3(0.0495009f, 2.8252157f, 0.5858212f));
        #endregion

        #region Fields
        /// <summary>
        /// Dictionary of Mesh and BladeRig, rig (value) of the goalie stick meshes of the game (key), in the space of the mesh. (client-side)
        /// </summary>
        private static readonly Dictionary<Mesh, BladeRig> _goalieStickRigs = new Dictionary<Mesh, BladeRig>();

        /// <summary>
        /// Dictionary of Mesh, int and Mesh, skinned copies (value) of the stick meshes of the game (key Mesh) that are shared by all the
        /// curved sticks that have the same blade length (key int, in percent, always 0 for a goalie stick). (client-side)
        /// </summary>
        private static readonly Dictionary<KeyValuePair<Mesh, int>, Mesh> _sharedMeshes = new Dictionary<KeyValuePair<Mesh, int>, Mesh>();

        /// <summary>
        /// Dictionary of Mesh and BladeRig, rig (value) of the skinned copies made by the mod of the stick meshes (key). (client-side)
        /// </summary>
        private static readonly Dictionary<Mesh, BladeRig> _skinnedMeshRigs = new Dictionary<Mesh, BladeRig>();
        #endregion

        /// <summary>
        /// Method that forgets everything that was read or made to curve the sticks. Used when the mod is disabled.
        /// </summary>
        private static void ClearCurvedStickData() {
            foreach (Mesh sharedMesh in _sharedMeshes.Values) {
                if (sharedMesh)
                    UnityEngine.Object.Destroy(sharedMesh);
            }

            _sharedMeshes.Clear();
            _skinnedMeshRigs.Clear();
            _goalieStickRigs.Clear();
            ClearBladeRigs();
        }

        #region Client-Side
        /// <summary>
        /// Method that curves the stick of a player on the client-side : a copy of the mesh of the stick of the game, skinned on the bones
        /// of the rig of the stick, is rendered in place of the stick of the game, and its joints are turned for the curve.
        /// </summary>
        /// <param name="player">Player, owner of the stick.</param>
        /// <param name="stickMesh">GameObject, stick mesh GameObject of the stick.</param>
        /// <param name="curve">ClientConfig, curve of the stick.</param>
        /// <param name="handedness">String, handedness of the player.</param>
        /// <param name="isGoalieStick">Bool, true if the stick is a goalie stick.</param>
        private static void SetCurvedStickClient(Player player, GameObject stickMesh, Configs.ClientConfig curve, string handedness, bool isGoalieStick) {
            try {
                string stickName = isGoalieStick ? "goalie stick" : "stick";

                // The renderer of the game is kept (but not rendered) : the game still uses it to set the skin of the stick,
                // to wind the tapes around its mesh, and to destroy its material when the stick is destroyed.
                // The curved stick is rendered by a child of it.
                GameObject stickGameObject = GetStickGameObject(stickMesh);
                MeshRenderer originalMeshRenderer = stickGameObject ? stickGameObject.GetComponent<MeshRenderer>() : null;
                MeshFilter originalMeshFilter = stickGameObject ? stickGameObject.GetComponent<MeshFilter>() : null;
                if (!originalMeshRenderer || !originalMeshFilter || !originalMeshFilter.sharedMesh) {
                    LogErrorOnce($"Stick mesh not found in the {stickName}, the curve can't be shown.");
                    return;
                }

                // Only the blade of the skater stick can be made longer.
                int bladeLength = isGoalieStick ? Configs.ClientConfig.BLADE_LENGTH_MIN : GetBladeLength(curve);
                SkinnedMeshRenderer skinnedMeshRenderer = GetCurvedStickRenderer(stickGameObject);

                // A stick that was never curved is left as the game made it.
                if (!skinnedMeshRenderer && curve.NoCurve && bladeLength == Configs.ClientConfig.BLADE_LENGTH_MIN)
                    return;

                Mesh sourceMesh = originalMeshFilter.sharedMesh;
                BladeRig rig = GetStickRigClient(player, stickMesh, stickGameObject, sourceMesh, isGoalieStick, bladeLength);
                if (rig == null)
                    return;

                Mesh skinnedMesh = GetSkinnedMesh(sourceMesh, rig, isGoalieStick, bladeLength);
                if (!skinnedMeshRenderer)
                    skinnedMeshRenderer = CreateCurvedStickRenderer(stickGameObject, originalMeshRenderer, skinnedMesh, rig);
                else if (skinnedMeshRenderer.sharedMesh != skinnedMesh) {
                    // The player has changed the length of the blade since the stick was curved.
                    skinnedMeshRenderer.sharedMesh = skinnedMesh;
                    SetBonesOnBindPoses(skinnedMeshRenderer);
                    skinnedMeshRenderer.localBounds = GetCurvedStickBounds(skinnedMesh, rig);
                }

                skinnedMeshRenderer.sharedMaterials = originalMeshRenderer.sharedMaterials;
                SetGameRendererHidden(originalMeshRenderer, true);

                // Turn the joints. The bones are the base, then one per joint.
                Quaternion[] jointRotations = rig.GetJointRotations(GetAttackerCurveModel(), curve, handedness);
                Transform[] bones = skinnedMeshRenderer.bones;
                for (int i = 0; i < jointRotations.Length && i + 1 < bones.Length; i++)
                    bones[i + 1].localRotation = jointRotations[i];

                // Set blade tape mesh.
                MeshFilter tapeMeshFilter = GetBladeTapeMeshFilter(stickMesh);
                if (!tapeMeshFilter) {
                    LogErrorOnce($"Blade tape mesh not found in the {stickName}, the blade tape can't be adjusted for the curve.");
                    return;
                }

                SetCurvedTapeClient(tapeMeshFilter, skinnedMeshRenderer);
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetCurvedStickClient)}.\n{ex}");
            }
        }

        /// <summary>
        /// Function that returns the rig of a stick mesh of the game, in the space of that mesh. (client-side)
        /// The rig is made the first time and is the same for all the sticks that use the mesh with the same blade length.
        /// </summary>
        /// <returns>BladeRig, rig of the mesh or null if it can't be made.</returns>
        private static BladeRig GetStickRigClient(Player player, GameObject stickMesh, GameObject stickGameObject, Mesh sourceMesh, bool isGoalieStick,
            int bladeLength) {
            if (!isGoalieStick) {
                if (!sourceMesh.isReadable) {
                    LogErrorOnce("The mesh of the stick can't be read, the curve can't be shown.");
                    return null;
                }

                CheckAttackerStickMesh(sourceMesh);
                return GetSkaterBladeRig(bladeLength);
            }

            if (_goalieStickRigs.TryGetValue(sourceMesh, out BladeRig rig))
                return rig;

            foreach (Mesh destroyedMesh in _goalieStickRigs.Keys.Where(x => !x).ToList())
                _goalieStickRigs.Remove(destroyedMesh);

            if (!sourceMesh.isReadable) {
                LogErrorOnce("The mesh of the goalie stick can't be read, the curve can't be shown.");
                return null;
            }

            StickMesh stickMeshComponent = GetStickMeshComponent(stickMesh);
            Collider bladeCollider = stickMeshComponent ? stickMeshComponent.BladeCollider : null;
            if (!bladeCollider || !TryGetBladeGeometry(bladeCollider, stickGameObject.GetComponent<MeshFilter>(), out Vector3[] bladeVertices, out _)) {
                LogErrorOnce("The blade of the goalie stick can't be found from its blade collider, the curve can't be shown.");
                return null;
            }

            // From the space of the blade collider to the space of the stick mesh.
            Matrix4x4 colliderToMesh = stickGameObject.transform.worldToLocalMatrix * bladeCollider.transform.localToWorldMatrix;
            for (int i = 0; i < bladeVertices.Length; i++)
                bladeVertices[i] = colliderToMesh.MultiplyPoint3x4(bladeVertices[i]);

            rig = CreateGoalieBladeRig(player, stickMeshComponent, stickGameObject.transform, bladeVertices);
            if (rig != null)
                _goalieStickRigs[sourceMesh] = rig;

            return rig;
        }

        /// <summary>
        /// Method that logs, once, that the attacker stick mesh of the game is not the one the rig of the attacker stick was made for :
        /// the joints of the rig are placed for that mesh, so the stick would not bend where its blade is. (client-side)
        /// </summary>
        /// <param name="sourceMesh">Mesh, attacker stick mesh of the game.</param>
        private static void CheckAttackerStickMesh(Mesh sourceMesh) {
            Bounds bounds = sourceMesh.bounds;
            float tolerance = ATTACKER_STICK_MESH_BOUNDS.size.magnitude * ATTACKER_STICK_MESH_BOUNDS_TOLERANCE;
            if ((bounds.min - ATTACKER_STICK_MESH_BOUNDS.min).magnitude <= tolerance && (bounds.max - ATTACKER_STICK_MESH_BOUNDS.max).magnitude <= tolerance)
                return;

            LogErrorOnce($"The mesh of the stick of the game ({sourceMesh.name}, from {bounds.min:F4} to {bounds.max:F4}) is not the one the mod was made for (from {ATTACKER_STICK_MESH_BOUNDS.min:F4} to {ATTACKER_STICK_MESH_BOUNDS.max:F4}), the curve may not be where the blade is.");
        }

        /// <summary>
        /// Function that returns the copy of a stick mesh of the game that is skinned on the bones of its rig, made the first time. (client-side)
        /// The copy is shared by all the curved sticks that use the mesh with the same blade length.
        /// </summary>
        /// <param name="sourceMesh">Mesh, stick mesh of the game.</param>
        /// <param name="rig">BladeRig, rig of the mesh.</param>
        /// <param name="isGoalieStick">Bool, true if the mesh is the one of a goalie stick.</param>
        /// <param name="bladeLength">Int, how much longer the blade is, in percent of its length.</param>
        /// <returns>Mesh, skinned copy of the mesh.</returns>
        private static Mesh GetSkinnedMesh(Mesh sourceMesh, BladeRig rig, bool isGoalieStick, int bladeLength) {
            KeyValuePair<Mesh, int> key = new KeyValuePair<Mesh, int>(sourceMesh, bladeLength);
            if (_sharedMeshes.TryGetValue(key, out Mesh skinnedMesh) && skinnedMesh)
                return skinnedMesh;

            // Remove the copies of the meshes that the game has destroyed.
            foreach (KeyValuePair<KeyValuePair<Mesh, int>, Mesh> destroyedMesh in _sharedMeshes.Where(x => !x.Key.Key).ToList()) {
                if (destroyedMesh.Value)
                    UnityEngine.Object.Destroy(destroyedMesh.Value);
                _sharedMeshes.Remove(destroyedMesh.Key);
            }

            foreach (Mesh destroyedMesh in _skinnedMeshRigs.Keys.Where(x => !x).ToList())
                _skinnedMeshRigs.Remove(destroyedMesh);

            // The mesh needs enough points along the blade to bend.
            MeshCutter meshCutter = new MeshCutter(sourceMesh, rig);
            if (isGoalieStick) {
                foreach (float cutPosition in rig.GetJointCutPositions(GOALIE_JOINT_CUT_COUNT))
                    meshCutter.Cut(cutPosition);
            }
            else
                meshCutter.CutGaps(0f, rig.Length, rig.Length * SKATER_MAX_POINT_GAP);

            skinnedMesh = meshCutter.CreateMesh();
            skinnedMesh.name = CURVED_STICK_MESH_NAME_PREFIX + new System.Random().Next(1000000);

            _sharedMeshes[key] = skinnedMesh;
            _skinnedMeshRigs[skinnedMesh] = rig;
            return skinnedMesh;
        }

        /// <summary>
        /// Function that adds to a stick the renderer of its curved copy, with the bones of its rig. (client-side)
        /// The renderer of the game is kept and the curved stick is rendered by a child of it.
        /// </summary>
        /// <returns>SkinnedMeshRenderer, renderer of the curved stick.</returns>
        private static SkinnedMeshRenderer CreateCurvedStickRenderer(GameObject stickGameObject, MeshRenderer originalMeshRenderer, Mesh skinnedMesh, BladeRig rig) {
            GameObject curvedStickGameObject = new GameObject(CURVED_STICK_NAME) {
                layer = stickGameObject.layer,
            };
            curvedStickGameObject.transform.SetParent(stickGameObject.transform, false);
            AddCreatedGameObject(curvedStickGameObject);

            // Bones : the base stays where the mesh is, each joint is the child of the previous one.
            Transform[] bones = new Transform[rig.BoneCount];
            Transform parent = curvedStickGameObject.transform;
            Vector3 parentPosition = Vector3.zero;
            for (int i = 0; i < bones.Length; i++) {
                Vector3 position = i == 0 ? Vector3.zero : rig.JointPositions[i - 1];
                GameObject bone = new GameObject(rig.BoneNames[i]) {
                    layer = stickGameObject.layer,
                };
                bone.transform.SetParent(parent, false);
                bone.transform.localPosition = position - parentPosition;

                bones[i] = bone.transform;
                parent = bone.transform;
                parentPosition = position;
            }

            SkinnedMeshRenderer skinnedMeshRenderer = curvedStickGameObject.AddComponent<SkinnedMeshRenderer>();
            skinnedMeshRenderer.sharedMesh = skinnedMesh;
            skinnedMeshRenderer.bones = bones;
            skinnedMeshRenderer.rootBone = bones[0];
            skinnedMeshRenderer.shadowCastingMode = originalMeshRenderer.shadowCastingMode;
            skinnedMeshRenderer.receiveShadows = originalMeshRenderer.receiveShadows;
            skinnedMeshRenderer.lightProbeUsage = originalMeshRenderer.lightProbeUsage;
            skinnedMeshRenderer.reflectionProbeUsage = originalMeshRenderer.reflectionProbeUsage;
            skinnedMeshRenderer.renderingLayerMask = originalMeshRenderer.renderingLayerMask;
            skinnedMeshRenderer.localBounds = GetCurvedStickBounds(skinnedMesh, rig);

            return skinnedMeshRenderer;
        }

        /// <summary>
        /// Function that returns the bounds of a curved stick, with room for the curved blade, so the stick is not hidden
        /// when only its curved part is on screen. (client-side)
        /// </summary>
        private static Bounds GetCurvedStickBounds(Mesh skinnedMesh, BladeRig rig) {
            Bounds localBounds = skinnedMesh.bounds;
            localBounds.Expand(rig.Length);
            return localBounds;
        }

        /// <summary>
        /// Function that returns the rig of the skinned copy of a stick mesh. (client-side)
        /// </summary>
        /// <param name="skinnedMesh">Mesh, mesh of a curved stick.</param>
        /// <returns>BladeRig, rig of the mesh, or null if the mesh was not made by the mod.</returns>
        private static BladeRig GetSkinnedMeshRig(Mesh skinnedMesh) {
            return _skinnedMeshRigs.TryGetValue(skinnedMesh, out BladeRig rig) ? rig : null;
        }
        #endregion

        #region Server-Side
        /// <summary>
        /// Method that curves the stick of a player on the server-side : the blade colliders of the game are replaced by
        /// colliders that have the shape of the curved blade.
        /// </summary>
        /// <param name="player">Player, owner of the stick.</param>
        /// <param name="stickMesh">GameObject, stick mesh GameObject of the stick.</param>
        /// <param name="curve">ClientConfig, curve of the stick.</param>
        /// <param name="handedness">String, handedness of the player.</param>
        /// <param name="isGoalieStick">Bool, true if the stick is a goalie stick.</param>
        private static void SetCurvedStickServer(Player player, GameObject stickMesh, Configs.ClientConfig curve, string handedness, bool isGoalieStick) {
            try {
                string stickName = isGoalieStick ? "goalie stick" : "stick";

                StickMesh stickMeshComponent = GetStickMeshComponent(stickMesh);
                if (isGoalieStick && !stickMeshComponent) {
                    LogErrorOnce("Stick mesh not found in the goalie stick, the curve can't be applied to the collisions.");
                    return;
                }

                List<GameObject> bladeGameObjects = isGoalieStick ? GetGoalieBladeColliderGameObjects(stickMesh, stickMeshComponent) : GetBladeColliderGameObjects(stickMesh);
                if (bladeGameObjects.Count == 0) {
                    LogErrorOnce($"No blade collider found in the {stickName}, the curve can't be applied to the collisions.");
                    return;
                }

                GameObject stickGameObject = GetStickGameObject(stickMesh);
                MeshFilter stickMeshFilter = stickGameObject ? stickGameObject.GetComponent<MeshFilter>() : null;

                // Only the blade of the skater stick can be made longer.
                int bladeLength = isGoalieStick ? Configs.ClientConfig.BLADE_LENGTH_MIN : GetBladeLength(curve);

                foreach (GameObject bladeGameObject in bladeGameObjects) {
                    MeshCollider mainCollider = bladeGameObject.GetComponent<MeshCollider>();
                    CurvedBladeCollider curvedBladeCollider = bladeGameObject.GetComponent<CurvedBladeCollider>();
                    if (!curvedBladeCollider) {
                        // A stick that was never curved keeps the colliders of the game.
                        if (curve.NoCurve && bladeLength == Configs.ClientConfig.BLADE_LENGTH_MIN)
                            continue;

                        // The shape of the blade is read once, before its colliders are replaced by the ones of the curved blade.
                        if (!TryGetBladeGeometry(mainCollider, stickMeshFilter, out Vector3[] vertices, out int[] triangles)) {
                            LogErrorOnce($"The shape of the blade collider of the {stickName} can't be read, the curve can't be applied to the collisions.");
                            continue;
                        }

                        BladeRig goalieRig = null;
                        Matrix4x4 rigToCollider = Matrix4x4.identity;
                        if (isGoalieStick) {
                            // The rig of a goalie stick is made from the shape of its blade, in the space of the collider.
                            goalieRig = CreateGoalieBladeRig(player, stickMeshComponent, bladeGameObject.transform, vertices);
                            if (goalieRig == null)
                                continue;
                        }
                        else if (stickGameObject) {
                            // The rig of the attacker stick is in the space of the mesh of the stick : the blade is brought there.
                            rigToCollider = bladeGameObject.transform.worldToLocalMatrix * stickGameObject.transform.localToWorldMatrix;
                            Matrix4x4 colliderToRig = rigToCollider.inverse;
                            for (int i = 0; i < vertices.Length; i++)
                                vertices[i] = colliderToRig.MultiplyPoint3x4(vertices[i]);
                        }

                        curvedBladeCollider = bladeGameObject.AddComponent<CurvedBladeCollider>();
                        curvedBladeCollider.Vertices = vertices;
                        curvedBladeCollider.Triangles = triangles;
                        curvedBladeCollider.GoalieRig = goalieRig;
                        curvedBladeCollider.RigToCollider = rigToCollider;

                        // Two sticks have the same blade if it is read from the same mesh by a collider set the same way in its stick.
                        Mesh colliderMesh = mainCollider ? mainCollider.sharedMesh : null;
                        Mesh renderedMesh = stickMeshFilter ? stickMeshFilter.sharedMesh : null;
                        Transform stickMeshTransform = stickMeshComponent ? stickMeshComponent.transform : null;
                        curvedBladeCollider.BladeKey = $"{(colliderMesh ? colliderMesh.GetHashCode() : 0)}|{(renderedMesh ? renderedMesh.GetHashCode() : 0)}|{vertices.Length}|{GetBladeColliderTransformKey(bladeGameObject.transform, stickMeshTransform)}";
                    }

                    // The colliders are made once for all the sticks that have the same blade, curve, handedness and blade length.
                    CurvedBladeCollider bladeCollider = curvedBladeCollider;
                    BladeRig rig = isGoalieStick ? bladeCollider.GoalieRig : GetSkaterBladeRig(bladeLength);
                    string key = $"{(isGoalieStick ? "goalie" : "skater")}|{bladeCollider.BladeKey}|{handedness}|{curve.HeelCurve}|{curve.MiddleCurve}|{curve.ToeCurve}|{curve.TipCurve}|{bladeLength}";
                    if (rig == null || !SetBladeColliderMeshes(bladeGameObject, mainCollider, key, () => CreateBladeSliceMeshes(bladeCollider, rig, curve, handedness)))
                        LogErrorOnce($"The blade collider of the {stickName} can't be cut in slices, the curve can't be applied to the collisions.");
                }
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetCurvedStickServer)}.\n{ex}");
            }
        }

        /// <summary>
        /// Function that finds the GameObjects containing the mesh colliders of the blade of a goalie stick. (server-side)
        /// Only the colliders that are where the blade collider kept by the game is are returned, so a collider of the paddle
        /// is never taken for the blade.
        /// </summary>
        private static List<GameObject> GetGoalieBladeColliderGameObjects(GameObject stickMesh, StickMesh stickMeshComponent) {
            List<GameObject> bladeGameObjects = new List<GameObject>();
            Collider bladeCollider = stickMeshComponent.BladeCollider;

            foreach (GameObject bladeGameObject in GetBladeColliderGameObjects(stickMesh)) {
                MeshCollider meshCollider = bladeGameObject.GetComponent<MeshCollider>();
                if (!meshCollider)
                    continue;

                // Already curved, or the blade collider of the game.
                if (bladeGameObject.GetComponent<CurvedBladeCollider>() || !bladeCollider || bladeGameObject == bladeCollider.gameObject) {
                    bladeGameObjects.Add(bladeGameObject);
                    continue;
                }

                Bounds bladeBounds = bladeCollider.bounds;
                if ((meshCollider.bounds.center - bladeBounds.center).magnitude <= bladeBounds.size.magnitude * 0.25f)
                    bladeGameObjects.Add(bladeGameObject);
            }

            return bladeGameObjects;
        }

        /// <summary>
        /// Function that makes the collision of a curved blade. (server-side)
        /// The stick is a moving rigidbody, so each of its mesh colliders has to be convex : a single collider wraps the whole
        /// curved blade like a stretched film and fills the hollow of the curve, the puck then hits the blade where there is nothing to see.
        /// The blade is cut in slices along its length instead, with one convex collider per slice, so the collision follows the curve.
        /// Each slice is made of the points of the blade that are in it and of the outline of the blade where it is cut,
        /// then curved like the blade is. The colliders are all on the GameObject of the blade collider of the game,
        /// to keep its tag, layer and transform.
        /// </summary>
        /// <param name="curvedBladeCollider">CurvedBladeCollider, shape of the blade of the game.</param>
        /// <param name="rig">BladeRig, rig of the blade.</param>
        /// <param name="curve">ClientConfig, curve of the stick.</param>
        /// <param name="handedness">String, handedness of the player.</param>
        /// <returns>List of Mesh, one mesh per slice from the heel to the toe, empty if the blade can't be cut.</returns>
        private static List<Mesh> CreateBladeSliceMeshes(CurvedBladeCollider curvedBladeCollider, BladeRig rig, Configs.ClientConfig curve, string handedness) {
            List<Mesh> sliceMeshes = new List<Mesh>();

            int[] triangles = curvedBladeCollider.Triangles;
            if (curvedBladeCollider.Vertices.Length < 4)
                return sliceMeshes;

            // The blade is made longer before it is curved.
            Vector3[] vertices = (Vector3[])curvedBladeCollider.Vertices.Clone();
            if (rig.Lengthening != null) {
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i] = rig.Lengthening.GetPoint(vertices[i]);
            }

            // Position of every point along the length of the blade.
            float[] positions = new float[vertices.Length];
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < vertices.Length; i++) {
                positions[i] = rig.GetLengthPosition(vertices[i]);
                min = Math.Min(min, positions[i]);
                max = Math.Max(max, positions[i]);
            }

            if (max - min <= 0f)
                return sliceMeshes;

            Matrix4x4[] boneMatrices = rig.GetBoneMatrices(rig.GetJointRotations(GetAttackerCurveModel(), curve, handedness));
            float[] weights = new float[rig.BoneCount];

            // Outline of the blade at every cut between two slices.
            List<Vector3>[] cutPoints = new List<Vector3>[CURVED_STICK_COLLIDER_SLICE_COUNT + 1];
            for (int cut = 0; cut < cutPoints.Length; cut++) {
                cutPoints[cut] = new List<Vector3>();
                if (cut == 0 || cut == CURVED_STICK_COLLIDER_SLICE_COUNT)
                    continue; // Ends of the blade.

                float cutPosition = min + (max - min) * cut / CURVED_STICK_COLLIDER_SLICE_COUNT;
                for (int i = 0; i + 2 < triangles.Length; i += 3) {
                    for (int edge = 0; edge < 3; edge++) {
                        int a = triangles[i + edge], b = triangles[i + (edge + 1) % 3];
                        if ((positions[a] < cutPosition) == (positions[b] < cutPosition))
                            continue;

                        cutPoints[cut].Add(Vector3.Lerp(vertices[a], vertices[b], (cutPosition - positions[a]) / (positions[b] - positions[a])));
                    }
                }
            }

            // A slice that is too thin to have a volume is joined to the next one (the last one to the previous one).
            List<List<Vector3>> slices = new List<List<Vector3>>();
            List<Vector3> pendingPoints = new List<Vector3>();
            bool pendingHasVolume = false;
            for (int slice = 0; slice < CURVED_STICK_COLLIDER_SLICE_COUNT; slice++) {
                float sliceMin = min + (max - min) * slice / CURVED_STICK_COLLIDER_SLICE_COUNT;
                float sliceMax = min + (max - min) * (slice + 1) / CURVED_STICK_COLLIDER_SLICE_COUNT;

                List<Vector3> slicePoints = new List<Vector3>(cutPoints[slice]);
                slicePoints.AddRange(cutPoints[slice + 1]);
                for (int i = 0; i < vertices.Length; i++) {
                    if (positions[i] >= sliceMin && positions[i] <= sliceMax)
                        slicePoints.Add(vertices[i]);
                }

                pendingPoints.AddRange(slicePoints);
                pendingHasVolume |= HasVolume(slicePoints);
                if (pendingHasVolume) {
                    slices.Add(pendingPoints);
                    pendingPoints = new List<Vector3>();
                    pendingHasVolume = false;
                }
            }

            if (pendingPoints.Count != 0) {
                if (slices.Count == 0)
                    return sliceMeshes;

                slices[slices.Count - 1].AddRange(pendingPoints);
            }

            Matrix4x4 rigToCollider = curvedBladeCollider.RigToCollider;
            foreach (List<Vector3> slicePoints in slices) {
                for (int i = 0; i < slicePoints.Count; i++)
                    slicePoints[i] = rigToCollider.MultiplyPoint3x4(rig.Deform(slicePoints[i], boneMatrices, weights));

                // A convex collider is the hull of the points of its mesh : the triangles only have to use all of them.
                int[] sliceTriangles = new int[(slicePoints.Count - 2) * 3];
                for (int i = 0; i + 2 < slicePoints.Count; i++) {
                    sliceTriangles[i * 3] = i;
                    sliceTriangles[i * 3 + 1] = i + 1;
                    sliceTriangles[i * 3 + 2] = i + 2;
                }

                Mesh sliceMesh = new Mesh {
                    name = CURVED_STICK_COLLIDER_MESH_NAME_PREFIX + new System.Random().Next(1000000),
                };
                sliceMesh.SetVertices(slicePoints);
                sliceMesh.triangles = sliceTriangles;
                sliceMesh.RecalculateBounds();
                sliceMeshes.Add(sliceMesh);
            }

            return sliceMeshes;
        }

        /// <summary>
        /// Function that tells if points are spread enough in all the directions to be the corners of a convex collider.
        /// </summary>
        private static bool HasVolume(List<Vector3> points) {
            if (points.Count < 4)
                return false;

            GetPrincipalAxes(points, out _, out _, out float[] variances);
            return variances[0] > 0f && variances[2] > variances[0] * 0.000001f;
        }
        #endregion

        #region Blade
        /// <summary>
        /// Function that reads the shape of the blade of a stick from its blade collider, in the space of the collider.
        /// If the mesh of the collider can't be read, the part of the rendered stick mesh that is in the bounds of the collider is used.
        /// </summary>
        /// <param name="bladeCollider">Collider, blade collider of the stick.</param>
        /// <param name="stickMeshFilter">MeshFilter, MeshFilter of the rendered stick mesh, can be null.</param>
        /// <param name="vertices">Array of Vector3, points of the blade.</param>
        /// <param name="triangles">Array of int, triangles of the blade.</param>
        /// <returns>Bool, true if the shape was read.</returns>
        private static bool TryGetBladeGeometry(Collider bladeCollider, MeshFilter stickMeshFilter, out Vector3[] vertices, out int[] triangles) {
            vertices = null;
            triangles = null;
            if (!bladeCollider)
                return false;

            Bounds bounds;
            MeshCollider meshCollider = bladeCollider as MeshCollider;
            if (meshCollider && meshCollider.sharedMesh) {
                Mesh colliderMesh = meshCollider.sharedMesh;
                if (colliderMesh.isReadable && colliderMesh.vertexCount >= 4) {
                    vertices = colliderMesh.vertices;
                    triangles = colliderMesh.triangles;
                    return true;
                }

                bounds = colliderMesh.bounds;
            }
            else if (bladeCollider is BoxCollider boxCollider)
                bounds = new Bounds(boxCollider.center, boxCollider.size);
            else
                return false;

            Mesh stickMesh = stickMeshFilter ? stickMeshFilter.sharedMesh : null;
            if (!stickMesh || !stickMesh.isReadable)
                return false;

            bounds.Expand(bounds.size.magnitude * 0.02f);
            Matrix4x4 meshToCollider = bladeCollider.transform.worldToLocalMatrix * stickMeshFilter.transform.localToWorldMatrix;
            Vector3[] stickVertices = stickMesh.vertices;
            int[] stickTriangles = stickMesh.triangles;

            int[] newIndexes = new int[stickVertices.Length];
            List<Vector3> bladeVertices = new List<Vector3>();
            for (int i = 0; i < stickVertices.Length; i++) {
                Vector3 vertex = meshToCollider.MultiplyPoint3x4(stickVertices[i]);
                if (bounds.Contains(vertex)) {
                    newIndexes[i] = bladeVertices.Count;
                    bladeVertices.Add(vertex);
                }
                else
                    newIndexes[i] = -1;
            }

            List<int> bladeTriangles = new List<int>();
            for (int i = 0; i + 2 < stickTriangles.Length; i += 3) {
                int a = newIndexes[stickTriangles[i]], b = newIndexes[stickTriangles[i + 1]], c = newIndexes[stickTriangles[i + 2]];
                if (a >= 0 && b >= 0 && c >= 0)
                    bladeTriangles.AddRange(new int[] { a, b, c });
            }

            if (bladeVertices.Count < 4)
                return false;

            vertices = bladeVertices.ToArray();
            triangles = bladeTriangles.ToArray();
            return true;
        }

        /// <summary>
        /// Function that makes the rig of the blade of a goalie stick, in the space of a transform of the stick.
        /// </summary>
        /// <param name="player">Player, owner of the stick.</param>
        /// <param name="stickMeshComponent">StickMesh, StickMesh component of the stick.</param>
        /// <param name="space">Transform, transform of the stick the points are in the space of.</param>
        /// <param name="bladeVertices">Array of Vector3, points of the blade.</param>
        /// <returns>BladeRig, rig of the blade or null if it can't be made.</returns>
        private static BladeRig CreateGoalieBladeRig(Player player, StickMesh stickMeshComponent, Transform space, Vector3[] bladeVertices) {
            // A point of the shaft tells which end of the blade is the heel.
            Vector3 shaftPosition;
            Stick stick = stickMeshComponent.GetComponentInParent<Stick>();
            try {
                shaftPosition = stick.ShaftHandlePosition;
            }
            catch (Exception) {
                if (!stickMeshComponent.ShaftCollider) {
                    LogErrorOnce("The shaft of the goalie stick can't be found, the stick can't be curved.");
                    return null;
                }

                shaftPosition = stickMeshComponent.ShaftCollider.bounds.center;
            }

            // The sticks of the game are driven by the same code, so the attacker stick and the goalie stick are set the same way
            // under their StickMesh : a rotation of the attacker blade is brought to the goalie blade through that space.
            Quaternion stickMeshToSpace = Quaternion.Inverse(space.rotation) * stickMeshComponent.transform.rotation;
            Quaternion attackerToStickMesh = GetAttackerStickToStickMeshRotation(player, stickMeshComponent);

            BladeRig rig = BladeRig.CreateGoalie(bladeVertices, space.InverseTransformPoint(shaftPosition), GetAttackerCurveModel(), attackerToStickMesh, stickMeshToSpace);
            if (rig == null)
                LogErrorOnce("The blade of the goalie stick has no length, the stick can't be curved.");

            return rig;
        }

        /// <summary>
        /// Function that returns the rotation from the space of the mesh of the attacker stick (the renderer of the attacker stick
        /// of the game) to the space of the StickMesh of the attacker stick, read from the attacker stick prefab of the game.
        /// </summary>
        private static Quaternion GetAttackerStickToStickMeshRotation(Player player, StickMesh goalieStickMeshComponent) {
            StickMesh stickMeshComponent = null;
            try {
                Stick attackerPrefab = GetPrivateField<Stick>(typeof(Player), player, "stickAttackerPrefab");
                if (attackerPrefab)
                    stickMeshComponent = attackerPrefab.StickMesh;
            }
            catch (Exception ex) {
                LogErrorOnce($"Can't read {nameof(Player)}.stickAttackerPrefab.\n{ex}");
            }

            // Prefab not found : the renderer of the goalie stick is taken to be set like the one of the attacker stick.
            if (!stickMeshComponent)
                stickMeshComponent = goalieStickMeshComponent;

            GameObject stickGameObject = GetStickGameObject(stickMeshComponent.gameObject);
            if (!stickGameObject)
                return Quaternion.identity;

            return Quaternion.Inverse(stickMeshComponent.transform.rotation) * stickGameObject.transform.rotation;
        }
        #endregion

        /// <summary>
        /// Component added by the mod to the GameObject of a blade collider of a stick that it has curved. (server-side)
        /// Keeps the shape the blade had before it was curved, as its colliders are replaced by the ones of the curved blade.
        /// </summary>
        internal class CurvedBladeCollider : MonoBehaviour {
            /// <summary>
            /// Array of Vector3, points of the straight blade of the game, in the space of the rig of the blade.
            /// </summary>
            internal Vector3[] Vertices;

            /// <summary>
            /// Array of int, triangles of the straight blade.
            /// </summary>
            internal int[] Triangles;

            /// <summary>
            /// BladeRig, rig of the blade of a goalie stick, in the space of the collider. Null for a skater stick,
            /// whose rig doesn't depend on the stick but on the length of its blade.
            /// </summary>
            internal BladeRig GoalieRig;

            /// <summary>
            /// Matrix4x4, matrix from the space of the rig of the blade to the space of the collider.
            /// </summary>
            internal Matrix4x4 RigToCollider = Matrix4x4.identity;

            /// <summary>
            /// String, what tells the blade apart from the blade of another stick : two blades with the same key have the same shape.
            /// </summary>
            internal string BladeKey;
        }
    }
}
