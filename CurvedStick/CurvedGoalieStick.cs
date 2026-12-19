using oomtm450PuckMod_CurvedStick.SystemFunc;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace oomtm450PuckMod_CurvedStick {
    /// <summary>
    /// Part of the CurvedStick class that curves the goalie stick.
    /// The assets of the mod only contain a rigged copy of the attacker stick, so the goalie stick of the game is rigged here instead :
    /// its blade is found from its blade collider, three joints (heel, middle and toe, no tip) are placed along it,
    /// and they are turned the same way the joints of the attacker stick are.
    /// </summary>
    public partial class CurvedStick {
        #region Constants
        /// <summary>
        /// Array of string, names of the bones of the curved goalie stick. The first one holds everything that is not curved.
        /// </summary>
        private static readonly string[] GOALIE_BONE_NAMES = new string[] { "Base", "Heel", "Middle", "Toe" };

        /// <summary>
        /// Const float, half of the length of blade over which the blade goes from one joint to the next, as a part of the length of the blade.
        /// </summary>
        private const float GOALIE_JOINT_BLEND = 0.08f;

        /// <summary>
        /// Const float, how far above and under the blade the curve fades out, as a part of the height of the blade.
        /// Keeps the paddle and the shaft out of the curve.
        /// </summary>
        private const float GOALIE_BLADE_HEIGHT_MARGIN = 0.25f;
        #endregion

        #region Fields
        /// <summary>
        /// AttackerCurveModel, how the joints of the curved attacker stick of the assets of the mod turn, null if not read yet.
        /// </summary>
        private static AttackerCurveModel _attackerCurveModel = null;

        /// <summary>
        /// Dictionary of Mesh and GoalieBladeRig, rig (value) of the goalie stick meshes of the game (key), in the space of the mesh. (client-side)
        /// </summary>
        private static readonly Dictionary<Mesh, GoalieBladeRig> _goalieStickRigs = new Dictionary<Mesh, GoalieBladeRig>();
        #endregion

        /// <summary>
        /// Method that curves the goalie stick of a player : its rendered mesh on the client-side, its blade colliders on the server-side.
        /// </summary>
        /// <param name="player">Player, owner of the stick.</param>
        /// <param name="stickMesh">GameObject, stick mesh GameObject of the stick.</param>
        /// <param name="curve">ClientConfig, curve of the player.</param>
        /// <param name="handedness">String, handedness of the player.</param>
        private static void SetCurvedGoalieStick(Player player, GameObject stickMesh, Configs.ClientConfig curve, string handedness) {
            Configs.ClientConfig goalieCurve = curve.GetGoalieCurve();

            if (!ServerFunc.IsDedicatedServer())
                SetCurvedGoalieStickClient(player, stickMesh, goalieCurve, handedness);
            else
                SetCurvedGoalieStickServer(player, stickMesh, goalieCurve, handedness);
        }

        /// <summary>
        /// Method that forgets everything that was read or made for the goalie sticks. Used when the mod is disabled.
        /// </summary>
        private static void ClearGoalieStickData() {
            _attackerCurveModel = null;
            _goalieStickRigs.Clear();
        }

        #region Client-Side
        private static void SetCurvedGoalieStickClient(Player player, GameObject stickMesh, Configs.ClientConfig curve, string handedness) {
            try {
                GameObject stickGameObject = GetStickGameObject(stickMesh);
                MeshRenderer originalMeshRenderer = stickGameObject ? stickGameObject.GetComponent<MeshRenderer>() : null;
                MeshFilter originalMeshFilter = stickGameObject ? stickGameObject.GetComponent<MeshFilter>() : null;
                if (!originalMeshRenderer || !originalMeshFilter || !originalMeshFilter.sharedMesh) {
                    LogErrorOnce("Stick mesh not found in the goalie stick, the curve can't be shown.");
                    return;
                }

                Mesh sourceMesh = originalMeshFilter.sharedMesh;
                SkinnedMeshRenderer skinnedMeshRenderer = GetCurvedStickRenderer(stickGameObject);
                GoalieBladeRig rig;
                if (!skinnedMeshRenderer) {
                    // A goalie stick that was never curved is left as the game made it.
                    if (curve.NoCurve)
                        return;

                    rig = GetGoalieStickRigClient(player, stickMesh, stickGameObject, sourceMesh);
                    if (rig == null)
                        return;

                    skinnedMeshRenderer = CreateCurvedGoalieStickRenderer(stickGameObject, originalMeshRenderer, sourceMesh, rig);
                }
                else if (!_goalieStickRigs.TryGetValue(sourceMesh, out rig))
                    return;

                skinnedMeshRenderer.sharedMaterials = originalMeshRenderer.sharedMaterials;
                originalMeshRenderer.forceRenderingOff = true;

                // Turn the joints. The bones are the base, then one per joint.
                Quaternion[] jointRotations = rig.GetJointRotations(_attackerCurveModel, curve, handedness);
                Transform[] bones = skinnedMeshRenderer.bones;
                for (int i = 0; i < jointRotations.Length && i + 1 < bones.Length; i++)
                    bones[i + 1].localRotation = jointRotations[i];

                // Set blade tape mesh.
                MeshFilter tapeMeshFilter = GetBladeTapeMeshFilter(stickMesh);
                if (!tapeMeshFilter) {
                    LogErrorOnce("Blade tape mesh not found in the goalie stick, the blade tape can't be adjusted for the curve.");
                    return;
                }

                SetCurvedTapeClient(tapeMeshFilter, skinnedMeshRenderer);
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetCurvedGoalieStickClient)}.\n{ex}");
            }
        }

        /// <summary>
        /// Function that returns the rig of a goalie stick mesh of the game, in the space of that mesh. (client-side)
        /// The rig is made the first time and is the same for all the sticks that use the mesh.
        /// </summary>
        /// <returns>GoalieBladeRig, rig of the mesh or null if it can't be made.</returns>
        private static GoalieBladeRig GetGoalieStickRigClient(Player player, GameObject stickMesh, GameObject stickGameObject, Mesh sourceMesh) {
            if (_goalieStickRigs.TryGetValue(sourceMesh, out GoalieBladeRig rig))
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
        /// Function that adds to a goalie stick the renderer of its curved copy : a copy of the mesh of the game skinned on the bones of the rig. (client-side)
        /// Like for the attacker stick, the renderer of the game is kept and the curved stick is rendered by a child of it.
        /// </summary>
        /// <returns>SkinnedMeshRenderer, renderer of the curved goalie stick.</returns>
        private static SkinnedMeshRenderer CreateCurvedGoalieStickRenderer(GameObject stickGameObject, MeshRenderer originalMeshRenderer, Mesh sourceMesh,
            GoalieBladeRig rig) {
            GameObject curvedStickGameObject = new GameObject(CURVED_STICK_NAME) {
                layer = stickGameObject.layer,
            };
            curvedStickGameObject.transform.SetParent(stickGameObject.transform, false);
            AddCreatedGameObject(curvedStickGameObject);

            // Bones : the base stays where the mesh is, each joint is the child of the previous one.
            Transform[] bones = new Transform[GOALIE_BONE_NAMES.Length];
            Matrix4x4[] bindposes = new Matrix4x4[GOALIE_BONE_NAMES.Length];
            Transform parent = curvedStickGameObject.transform;
            Vector3 parentPosition = Vector3.zero;
            for (int i = 0; i < bones.Length; i++) {
                Vector3 position = i == 0 ? Vector3.zero : rig.JointPositions[i - 1];
                GameObject bone = new GameObject(GOALIE_BONE_NAMES[i]) {
                    layer = stickGameObject.layer,
                };
                bone.transform.SetParent(parent, false);
                bone.transform.localPosition = position - parentPosition;

                bones[i] = bone.transform;
                bindposes[i] = Matrix4x4.Translate(-position);
                parent = bone.transform;
                parentPosition = position;
            }

            if (!_sharedMeshes.TryGetValue(sourceMesh, out Mesh skinnedMesh) || !skinnedMesh) {
                Vector3[] vertices = sourceMesh.vertices;
                BoneWeight[] boneWeights = new BoneWeight[vertices.Length];
                float[] weights = new float[GOALIE_BONE_NAMES.Length];
                for (int i = 0; i < vertices.Length; i++) {
                    rig.GetWeights(vertices[i], weights);
                    boneWeights[i] = GetGoalieBoneWeight(weights);
                }

                skinnedMesh = UnityEngine.Object.Instantiate(sourceMesh);
                skinnedMesh.name = CURVED_STICK_MESH_NAME_PREFIX + new System.Random().Next(1000000);
                skinnedMesh.boneWeights = boneWeights;
                skinnedMesh.bindposes = bindposes;
                _sharedMeshes[sourceMesh] = skinnedMesh;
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

            // Room for the curved blade, so the stick is not hidden when only its curved part is on screen.
            Bounds localBounds = sourceMesh.bounds;
            localBounds.Expand(rig.Length);
            skinnedMeshRenderer.localBounds = localBounds;

            return skinnedMeshRenderer;
        }

        /// <summary>
        /// Function that makes a BoneWeight from the weights of the bones of the goalie stick.
        /// </summary>
        /// <param name="weights">Array of float, weight of each bone, their sum is 1.</param>
        /// <returns>BoneWeight, weights of the bones, the heaviest first.</returns>
        private static BoneWeight GetGoalieBoneWeight(float[] weights) {
            int[] order = new int[weights.Length];
            for (int i = 0; i < order.Length; i++)
                order[i] = i;
            Array.Sort(order, (a, b) => weights[b].CompareTo(weights[a]));

            return new BoneWeight {
                boneIndex0 = order[0],
                weight0 = weights[order[0]],
                boneIndex1 = weights[order[1]] > 0f ? order[1] : 0,
                weight1 = weights[order[1]],
                boneIndex2 = weights[order[2]] > 0f ? order[2] : 0,
                weight2 = weights[order[2]],
                boneIndex3 = weights[order[3]] > 0f ? order[3] : 0,
                weight3 = weights[order[3]],
            };
        }
        #endregion

        #region Server-Side
        private static void SetCurvedGoalieStickServer(Player player, GameObject stickMesh, Configs.ClientConfig curve, string handedness) {
            try {
                StickMesh stickMeshComponent = GetStickMeshComponent(stickMesh);
                if (!stickMeshComponent) {
                    LogErrorOnce("Stick mesh not found in the goalie stick, the curve can't be applied to the collisions.");
                    return;
                }

                List<GameObject> bladeGameObjects = GetGoalieBladeColliderGameObjects(stickMesh, stickMeshComponent);
                if (bladeGameObjects.Count == 0) {
                    LogErrorOnce("No blade collider found in the goalie stick, the curve can't be applied to the collisions.");
                    return;
                }

                GameObject stickGameObject = GetStickGameObject(stickMesh);
                MeshFilter stickMeshFilter = stickGameObject ? stickGameObject.GetComponent<MeshFilter>() : null;

                foreach (GameObject bladeGameObject in bladeGameObjects) {
                    MeshCollider mainCollider = bladeGameObject.GetComponent<MeshCollider>();
                    GoalieBladeCollider goalieBladeCollider = bladeGameObject.GetComponent<GoalieBladeCollider>();
                    if (!goalieBladeCollider) {
                        // A goalie stick that was never curved keeps the colliders of the game.
                        if (curve.NoCurve)
                            continue;

                        // The shape of the blade is read once, before its colliders are replaced by the ones of the curved blade.
                        if (!TryGetBladeGeometry(mainCollider, stickMeshFilter, out Vector3[] vertices, out int[] triangles)) {
                            LogErrorOnce("The shape of the blade collider of the goalie stick can't be read, the curve can't be applied to the collisions.");
                            continue;
                        }

                        GoalieBladeRig rig = CreateGoalieBladeRig(player, stickMeshComponent, bladeGameObject.transform, vertices);
                        if (rig == null)
                            continue;

                        goalieBladeCollider = bladeGameObject.AddComponent<GoalieBladeCollider>();
                        goalieBladeCollider.Vertices = vertices;
                        goalieBladeCollider.Triangles = triangles;
                        goalieBladeCollider.Rig = rig;
                    }

                    List<Mesh> sliceMeshes = CreateGoalieBladeSliceMeshes(goalieBladeCollider, curve, handedness);
                    if (sliceMeshes.Count == 0) {
                        LogErrorOnce("The blade collider of the goalie stick can't be cut in slices, the curve can't be applied to the collisions.");
                        continue;
                    }

                    SetBladeColliderMeshes(bladeGameObject, mainCollider, sliceMeshes);
                }
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetCurvedGoalieStickServer)}.\n{ex}");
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
                if (bladeGameObject.GetComponent<GoalieBladeCollider>() || !bladeCollider || bladeGameObject == bladeCollider.gameObject) {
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
        /// Function that makes the collision of a curved goalie blade. (server-side)
        /// Like for the attacker blade, the blade is cut in slices along its length, with one convex collider per slice, so the collision
        /// follows the curve. Each slice is made of the points of the blade that are in it and of the outline of the blade where it is cut,
        /// then curved like the blade is.
        /// </summary>
        /// <returns>List of Mesh, one mesh per slice from the heel to the toe, empty if the blade can't be cut.</returns>
        private static List<Mesh> CreateGoalieBladeSliceMeshes(GoalieBladeCollider goalieBladeCollider, Configs.ClientConfig curve, string handedness) {
            List<Mesh> sliceMeshes = new List<Mesh>();

            GoalieBladeRig rig = goalieBladeCollider.Rig;
            Vector3[] vertices = goalieBladeCollider.Vertices;
            int[] triangles = goalieBladeCollider.Triangles;
            if (vertices.Length < 4)
                return sliceMeshes;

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

            Matrix4x4[] boneMatrices = rig.GetBoneMatrices(rig.GetJointRotations(_attackerCurveModel, curve, handedness));
            float[] weights = new float[GOALIE_BONE_NAMES.Length];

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

            foreach (List<Vector3> slicePoints in slices) {
                for (int i = 0; i < slicePoints.Count; i++)
                    slicePoints[i] = rig.Deform(slicePoints[i], boneMatrices, weights);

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
        /// Function that reads the shape of the blade of a goalie stick from its blade collider, in the space of the collider.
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
        /// <returns>GoalieBladeRig, rig of the blade or null if it can't be made.</returns>
        private static GoalieBladeRig CreateGoalieBladeRig(Player player, StickMesh stickMeshComponent, Transform space, Vector3[] bladeVertices) {
            AttackerCurveModel attackerCurveModel = GetAttackerCurveModel();
            if (attackerCurveModel == null)
                return null;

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

            GoalieBladeRig rig = GoalieBladeRig.Create(bladeVertices, space.InverseTransformPoint(shaftPosition), attackerCurveModel, attackerToStickMesh, stickMeshToSpace);
            if (rig == null)
                LogErrorOnce("The blade of the goalie stick has no length, the stick can't be curved.");

            return rig;
        }

        /// <summary>
        /// Function that returns the rotation from the space of the curved attacker stick of the mod (the renderer of the attacker stick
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

        /// <summary>
        /// Function that returns how the joints of the curved attacker stick of the assets of the mod turn, read the first time.
        /// </summary>
        /// <returns>AttackerCurveModel, model of the curve or null if the assets can't be read.</returns>
        private static AttackerCurveModel GetAttackerCurveModel() {
            if (_attackerCurveModel != null)
                return _attackerCurveModel;

            try {
                SkinnedMeshRenderer stickRenderer = _curvedStickAsset.Meshes[CurvedStickAsset.STICK].transform.GetComponentInChildren<SkinnedMeshRenderer>();
                _attackerCurveModel = AttackerCurveModel.Create(stickRenderer);
            }
            catch (Exception ex) {
                LogErrorOnce($"The curved attacker stick of the assets can't be read, the goalie stick can't be curved.\n{ex}");
            }

            return _attackerCurveModel;
        }

        /// <summary>
        /// Method that finds the directions in which points are the most and the least spread.
        /// </summary>
        /// <param name="points">List of Vector3, points.</param>
        /// <param name="center">Vector3, center of the points.</param>
        /// <param name="axes">Array of Vector3, three directions at right angles, from the one with the most spread to the one with the least.</param>
        /// <param name="variances">Array of float, spread of the points along each direction.</param>
        internal static void GetPrincipalAxes(IList<Vector3> points, out Vector3 center, out Vector3[] axes, out float[] variances) {
            center = Vector3.zero;
            foreach (Vector3 point in points)
                center += point;
            center /= Math.Max(1, points.Count);

            double[,] covariance = new double[3, 3];
            foreach (Vector3 point in points) {
                Vector3 offset = point - center;
                for (int row = 0; row < 3; row++) {
                    for (int column = 0; column < 3; column++)
                        covariance[row, column] += (double)offset[row] * offset[column];
                }
            }

            GetEigenvectors(covariance, out double[] eigenvalues, out double[,] eigenvectors);

            int[] order = new int[] { 0, 1, 2 };
            Array.Sort(order, (a, b) => eigenvalues[b].CompareTo(eigenvalues[a]));

            axes = new Vector3[3];
            variances = new float[3];
            for (int i = 0; i < 3; i++) {
                int column = order[i];
                axes[i] = new Vector3((float)eigenvectors[0, column], (float)eigenvectors[1, column], (float)eigenvectors[2, column]).normalized;
                variances[i] = (float)(eigenvalues[column] / Math.Max(1, points.Count));
            }
        }

        /// <summary>
        /// Method that finds the eigenvalues and eigenvectors of a symmetric 3 by 3 matrix, with the Jacobi method.
        /// </summary>
        /// <param name="matrix">Array of double, symmetric matrix. It is changed by the method.</param>
        /// <param name="eigenvalues">Array of double, eigenvalues.</param>
        /// <param name="eigenvectors">Array of double, eigenvectors, one per column, in the order of the eigenvalues.</param>
        internal static void GetEigenvectors(double[,] matrix, out double[] eigenvalues, out double[,] eigenvectors) {
            eigenvectors = new double[3, 3] { { 1d, 0d, 0d }, { 0d, 1d, 0d }, { 0d, 0d, 1d } };

            for (int sweep = 0; sweep < 32; sweep++) {
                double offDiagonal = Math.Abs(matrix[0, 1]) + Math.Abs(matrix[0, 2]) + Math.Abs(matrix[1, 2]);
                double diagonal = Math.Abs(matrix[0, 0]) + Math.Abs(matrix[1, 1]) + Math.Abs(matrix[2, 2]);
                if (offDiagonal <= diagonal * 1e-15d)
                    break;

                for (int p = 0; p < 2; p++) {
                    for (int q = p + 1; q < 3; q++) {
                        if (matrix[p, q] == 0d)
                            continue;

                        double theta = (matrix[q, q] - matrix[p, p]) / (2d * matrix[p, q]);
                        double t = (theta >= 0d ? 1d : -1d) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1d));
                        double c = 1d / Math.Sqrt(t * t + 1d);
                        double s = t * c;

                        for (int k = 0; k < 3; k++) {
                            double kp = matrix[k, p], kq = matrix[k, q];
                            matrix[k, p] = c * kp - s * kq;
                            matrix[k, q] = s * kp + c * kq;
                        }

                        for (int k = 0; k < 3; k++) {
                            double pk = matrix[p, k], qk = matrix[q, k];
                            matrix[p, k] = c * pk - s * qk;
                            matrix[q, k] = s * pk + c * qk;
                        }

                        for (int k = 0; k < 3; k++) {
                            double kp = eigenvectors[k, p], kq = eigenvectors[k, q];
                            eigenvectors[k, p] = c * kp - s * kq;
                            eigenvectors[k, q] = s * kp + c * kq;
                        }
                    }
                }
            }

            eigenvalues = new double[] { matrix[0, 0], matrix[1, 1], matrix[2, 2] };
        }
        #endregion

        /// <summary>
        /// Component added by the mod to the GameObject of a blade collider of a goalie stick that it has curved. (server-side)
        /// Keeps the shape the blade had before it was curved, as its colliders are replaced by the ones of the curved blade.
        /// </summary>
        internal class GoalieBladeCollider : MonoBehaviour {
            /// <summary>
            /// Array of Vector3, points of the straight blade, in the space of the collider.
            /// </summary>
            internal Vector3[] Vertices;

            /// <summary>
            /// Array of int, triangles of the straight blade.
            /// </summary>
            internal int[] Triangles;

            /// <summary>
            /// GoalieBladeRig, rig of the blade, in the space of the collider.
            /// </summary>
            internal GoalieBladeRig Rig;
        }

        /// <summary>
        /// Class containing how the joints of the curved attacker stick of the assets of the mod turn for a curve,
        /// so the joints of the goalie stick can be turned the same way.
        /// </summary>
        internal class AttackerCurveModel {
            /// <summary>
            /// Array of string, names of the bones of the attacker stick that the joints of the goalie stick follow.
            /// </summary>
            private static readonly string[] JOINT_BONE_NAMES = new string[] { "Heel", "Middle", "Toe" };

            /// <summary>
            /// Array of Quaternion, rotation of the parent of each joint, in the space of the curved attacker stick.
            /// </summary>
            private readonly Quaternion[] _parentRotations = new Quaternion[JOINT_BONE_NAMES.Length];

            /// <summary>
            /// Array of Quaternion, rotation of each joint in the assets.
            /// </summary>
            private readonly Quaternion[] _restRotations = new Quaternion[JOINT_BONE_NAMES.Length];

            /// <summary>
            /// Vector3, direction of the attacker blade from its heel to its tip, in the space of the curved attacker stick.
            /// </summary>
            internal Vector3 BladeDirection { get; private set; }

            /// <summary>
            /// Int, number of joints.
            /// </summary>
            internal int JointCount => JOINT_BONE_NAMES.Length;

            internal static AttackerCurveModel Create(SkinnedMeshRenderer stickRenderer) {
                AttackerCurveModel model = new AttackerCurveModel();

                // The mod puts the first bone of the attacker stick under the renderer of the stick as it is in the assets,
                // so the space of the curved attacker stick is the space of the parent of that bone.
                Transform[] bones = stickRenderer.bones;
                Transform baseBone = bones.First(x => x.name.StartsWith("Base"));
                Quaternion toStick = baseBone.parent ? Quaternion.Inverse(baseBone.parent.rotation) : Quaternion.identity;

                for (int i = 0; i < JOINT_BONE_NAMES.Length; i++) {
                    Transform bone = bones.First(x => x.name.StartsWith(JOINT_BONE_NAMES[i]));
                    model._parentRotations[i] = bone.parent ? toStick * bone.parent.rotation : Quaternion.identity;
                    model._restRotations[i] = bone.localRotation;
                }

                Vector3 heelPosition = bones.First(x => x.name.StartsWith("Heel")).position;
                Vector3 tipPosition = bones.First(x => x.name.StartsWith("Tip")).position;
                model.BladeDirection = (toStick * (tipPosition - heelPosition)).normalized;
                if (model.BladeDirection == Vector3.zero)
                    throw new InvalidOperationException("The heel and tip bones of the curved attacker stick are at the same place.");

                return model;
            }

            /// <summary>
            /// Function that returns how much the part of the attacker blade that is after a joint turns for a curve,
            /// in the space of the curved attacker stick. Same values as the ones given to the bones of the attacker stick.
            /// </summary>
            /// <param name="joint">Int, index of the joint (heel, middle, toe).</param>
            /// <param name="curveValue">Float, curve of the joint.</param>
            /// <param name="handedness">String, handedness of the player.</param>
            /// <returns>Quaternion, rotation of the blade after the joint, from the straight blade.</returns>
            internal Quaternion GetJointRotation(int joint, float curveValue, string handedness) {
                Quaternion straight = GetBoneRotation(joint, 0f, handedness);
                Quaternion curved = GetBoneRotation(joint, curveValue, handedness);
                Quaternion parent = _parentRotations[joint];
                return parent * curved * Quaternion.Inverse(straight) * Quaternion.Inverse(parent);
            }

            private Quaternion GetBoneRotation(int joint, float curveValue, string handedness) {
                Quaternion rest = _restRotations[joint];
                return Quaternion.Normalize(new Quaternion(
                    rest.x,
                    handedness == CurvedStickAsset.RIGHT ? curveValue / -2f : curveValue / 2f,
                    handedness == CurvedStickAsset.RIGHT ? curveValue : curveValue / -1,
                    rest.w));
            }
        }

        /// <summary>
        /// Class containing the rig of the blade of a goalie stick : where the blade is, where its joints are, and how much
        /// every point of the stick follows each of them.
        /// </summary>
        internal class GoalieBladeRig {
            /// <summary>
            /// Vector3, heel end of the blade.
            /// </summary>
            private Vector3 _origin;

            /// <summary>
            /// Vector3, direction of the length of the blade, from the heel to the toe.
            /// </summary>
            private Vector3 _lengthDirection;

            /// <summary>
            /// Vector3, direction of the height of the blade.
            /// </summary>
            private Vector3 _heightDirection;

            private float _heightMin, _heightMax;

            /// <summary>
            /// Array of float, position of each joint along the length of the blade.
            /// </summary>
            private float[] _jointLengthPositions;

            /// <summary>
            /// Array of float, half of the length over which the blade goes from the previous bone to the one of each joint.
            /// </summary>
            private float[] _jointBlends;

            /// <summary>
            /// Quaternion, rotation from the space of the curved attacker stick to the space of the rig, with the attacker blade
            /// brought on the goalie blade.
            /// </summary>
            private Quaternion _attackerToRig;

            /// <summary>
            /// Float, length of the blade.
            /// </summary>
            internal float Length { get; private set; }

            /// <summary>
            /// Array of Vector3, position of each joint (heel, middle, toe).
            /// </summary>
            internal Vector3[] JointPositions { get; private set; }

            /// <summary>
            /// Function that makes the rig of a blade.
            /// </summary>
            /// <param name="bladeVertices">Array of Vector3, points of the blade.</param>
            /// <param name="shaftPosition">Vector3, a point of the shaft, far from the blade.</param>
            /// <param name="attackerCurveModel">AttackerCurveModel, model of the curve of the attacker stick.</param>
            /// <param name="attackerToStickMesh">Quaternion, rotation from the space of the curved attacker stick to the space of the StickMesh
            /// of the attacker stick.</param>
            /// <param name="stickMeshToRig">Quaternion, rotation from the space of the StickMesh of the goalie stick to the space of the points.</param>
            /// <returns>GoalieBladeRig, rig of the blade or null if the blade has no length.</returns>
            internal static GoalieBladeRig Create(Vector3[] bladeVertices, Vector3 shaftPosition, AttackerCurveModel attackerCurveModel,
                Quaternion attackerToStickMesh, Quaternion stickMeshToRig) {
                // The blade is long, not as high, and thin : its length is where its points are the most spread.
                GetPrincipalAxes(bladeVertices, out Vector3 center, out Vector3[] axes, out _);
                Vector3 lengthDirection = axes[0];
                Vector3 heightDirection = axes[1];

                float min = float.MaxValue, max = float.MinValue;
                foreach (Vector3 vertex in bladeVertices) {
                    float position = Vector3.Dot(vertex - center, lengthDirection);
                    min = Math.Min(min, position);
                    max = Math.Max(max, position);
                }

                if (!(max - min > 0f))
                    return null;

                // The heel is the end of the blade that is the closest to the shaft.
                float shaftLengthPosition = Vector3.Dot(shaftPosition - center, lengthDirection);
                if (Math.Abs(shaftLengthPosition - max) < Math.Abs(shaftLengthPosition - min)) {
                    lengthDirection = -lengthDirection;
                    (min, max) = (-max, -min);
                }

                GoalieBladeRig rig = new GoalieBladeRig {
                    _origin = center + lengthDirection * min,
                    _lengthDirection = lengthDirection,
                    _heightDirection = heightDirection,
                    _heightMin = float.MaxValue,
                    _heightMax = float.MinValue,
                    Length = max - min,
                };

                foreach (Vector3 vertex in bladeVertices) {
                    float height = Vector3.Dot(vertex - rig._origin, heightDirection);
                    rig._heightMin = Math.Min(rig._heightMin, height);
                    rig._heightMax = Math.Max(rig._heightMax, height);
                }

                // The joints are at the same places along the blade as on the attacker stick.
                int jointCount = attackerCurveModel.JointCount;
                rig._jointLengthPositions = new float[jointCount];
                rig._jointBlends = new float[jointCount];
                rig.JointPositions = new Vector3[jointCount];
                for (int i = 0; i < jointCount; i++) {
                    rig._jointLengthPositions[i] = Configs.ClientConfig.JOINT_POSITIONS[i] * rig.Length;
                    rig.JointPositions[i] = rig._origin + lengthDirection * rig._jointLengthPositions[i];
                }

                // The blade never goes from more than one bone to the next at the same place.
                for (int i = 0; i < jointCount; i++) {
                    float blend = GOALIE_JOINT_BLEND * rig.Length;
                    if (i > 0)
                        blend = Math.Min(blend, (rig._jointLengthPositions[i] - rig._jointLengthPositions[i - 1]) * 0.45f);
                    if (i + 1 < jointCount)
                        blend = Math.Min(blend, (rig._jointLengthPositions[i + 1] - rig._jointLengthPositions[i]) * 0.45f);
                    rig._jointBlends[i] = Math.Max(blend, rig.Length * 0.0001f);
                }

                // The attacker blade is brought on the goalie blade in the space of the StickMesh, where both sticks are set the same way.
                Vector3 attackerBladeDirection = attackerToStickMesh * attackerCurveModel.BladeDirection;
                Vector3 goalieBladeDirection = Quaternion.Inverse(stickMeshToRig) * lengthDirection;
                rig._attackerToRig = stickMeshToRig * Quaternion.FromToRotation(attackerBladeDirection, goalieBladeDirection) * attackerToStickMesh;

                return rig;
            }

            /// <summary>
            /// Function that returns the rotation of each joint for a curve, in the space of the rig.
            /// </summary>
            /// <param name="attackerCurveModel">AttackerCurveModel, model of the curve of the attacker stick.</param>
            /// <param name="curve">ClientConfig, curve of the goalie stick.</param>
            /// <param name="handedness">String, handedness of the player.</param>
            /// <returns>Array of Quaternion, rotation of the heel, middle and toe joints.</returns>
            internal Quaternion[] GetJointRotations(AttackerCurveModel attackerCurveModel, Configs.ClientConfig curve, string handedness) {
                float[] curveValues = new float[] { curve.HeelCurveF, curve.MiddleCurveF, curve.ToeCurveF };
                Quaternion[] jointRotations = new Quaternion[JointPositions.Length];
                for (int i = 0; i < jointRotations.Length; i++) {
                    if (attackerCurveModel == null || curveValues[i] == 0f) {
                        jointRotations[i] = Quaternion.identity;
                        continue;
                    }

                    jointRotations[i] = _attackerToRig * attackerCurveModel.GetJointRotation(i, curveValues[i], handedness) * Quaternion.Inverse(_attackerToRig);
                }

                return jointRotations;
            }

            /// <summary>
            /// Function that returns where a point is along the length of the blade, from its heel end.
            /// </summary>
            internal float GetLengthPosition(Vector3 point) {
                return Vector3.Dot(point - _origin, _lengthDirection);
            }

            /// <summary>
            /// Method that gives how much a point of the stick follows each bone (the base, then one per joint).
            /// A point follows the last joint that is before it on the blade, and goes smoothly from a bone to the next around a joint.
            /// The points that are above or under the blade (paddle, shaft) stay on the base.
            /// </summary>
            /// <param name="point">Vector3, point of the stick.</param>
            /// <param name="weights">Array of float, filled with the weight of each bone, their sum is 1.</param>
            internal void GetWeights(Vector3 point, float[] weights) {
                float lengthPosition = Vector3.Dot(point - _origin, _lengthDirection);
                float height = Vector3.Dot(point - _origin, _heightDirection);

                float margin = Math.Max(_heightMax - _heightMin, Length * 0.0001f) * GOALIE_BLADE_HEIGHT_MARGIN;
                float onBlade = 1f;
                if (height > _heightMax)
                    onBlade = 1f - (height - _heightMax) / margin;
                else if (height < _heightMin)
                    onBlade = 1f - (_heightMin - height) / margin;
                onBlade = Math.Max(0f, onBlade);

                float previous = 1f;
                for (int i = 0; i < _jointLengthPositions.Length; i++) {
                    float t = (lengthPosition - (_jointLengthPositions[i] - _jointBlends[i])) / (2f * _jointBlends[i]);
                    t = Math.Max(0f, Math.Min(1f, t));
                    float after = Math.Min(previous, t * t * (3f - 2f * t) * onBlade);

                    weights[i] = previous - after;
                    previous = after;
                }

                weights[_jointLengthPositions.Length] = previous;
            }

            /// <summary>
            /// Function that returns where each bone (the base, then one per joint) brings the points that follow it, for the rotations of the joints.
            /// </summary>
            internal Matrix4x4[] GetBoneMatrices(Quaternion[] jointRotations) {
                Matrix4x4[] boneMatrices = new Matrix4x4[jointRotations.Length + 1];
                boneMatrices[0] = Matrix4x4.identity;
                for (int i = 0; i < jointRotations.Length; i++) {
                    boneMatrices[i + 1] = boneMatrices[i]
                        * Matrix4x4.Translate(JointPositions[i])
                        * Matrix4x4.Rotate(jointRotations[i])
                        * Matrix4x4.Translate(-JointPositions[i]);
                }

                return boneMatrices;
            }

            /// <summary>
            /// Function that returns where a point of the straight stick is on the curved stick.
            /// </summary>
            /// <param name="point">Vector3, point of the straight stick.</param>
            /// <param name="boneMatrices">Array of Matrix4x4, from GetBoneMatrices.</param>
            /// <param name="weights">Array of float, work array, one per bone.</param>
            internal Vector3 Deform(Vector3 point, Matrix4x4[] boneMatrices, float[] weights) {
                GetWeights(point, weights);

                Vector3 deformed = Vector3.zero;
                for (int i = 0; i < boneMatrices.Length; i++) {
                    if (weights[i] > 0f)
                        deformed += boneMatrices[i].MultiplyPoint3x4(point) * weights[i];
                }

                return deformed;
            }
        }
    }
}
