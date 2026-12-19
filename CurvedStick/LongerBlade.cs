using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace oomtm450PuckMod_CurvedStick {
    /// <summary>
    /// Part of the CurvedStick class that makes the blade of the skater stick longer than the one of the assets of the mod.
    /// The curved stick (client-side), the curved blade used for the collisions (server-side), their bones and the blade tape
    /// are all stretched the same way, along the length of the blade, from where the blade leaves the shaft.
    /// </summary>
    public partial class CurvedStick {
        /// <summary>
        /// Float, length of the blade of the skater stick compared to the one of the assets of the mod. 1 leaves the blade as it is.
        /// The blade of the assets is about 2.6 times longer than it is high, the biggest blade allowed in the NHL
        /// (12 1/2 inches long, 3 inches high) is about 4.2 times.
        /// </summary>
        private static readonly float ATTACKER_BLADE_LENGTH_MULTIPLIER = 1.15f;

        /// <summary>
        /// Dictionary of Mesh and BladeLengthening, how the blade of the meshes shared by the curved skater sticks (key) was made longer (value).
        /// </summary>
        private static readonly Dictionary<Mesh, BladeLengthening> _bladeLengthenings = new Dictionary<Mesh, BladeLengthening>();

        /// <summary>
        /// Method that makes the blade of a copy of a mesh of the assets of the mod longer : its points, normals, tangents,
        /// and where its bones are (bind poses).
        /// </summary>
        /// <param name="mesh">Mesh, copy of the mesh of the stick or of the blade of the assets.</param>
        /// <param name="prefabSkinnedMeshRenderer">SkinnedMeshRenderer, renderer of the assets the mesh is from.</param>
        private static void LengthenBlade(Mesh mesh, SkinnedMeshRenderer prefabSkinnedMeshRenderer) {
            if (ATTACKER_BLADE_LENGTH_MULTIPLIER == 1f)
                return;

            Matrix4x4[] bindposes = mesh.bindposes;
            BladeLengthening lengthening = BladeLengthening.Create(bindposes, prefabSkinnedMeshRenderer.bones, ATTACKER_BLADE_LENGTH_MULTIPLIER);
            if (lengthening == null) {
                LogErrorOnce("The bones of the blade were not found in the assets, the blade of the skater stick can't be made longer.");
                return;
            }

            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector4[] tangents = mesh.tangents;
            for (int i = 0; i < vertices.Length; i++) {
                if (!lengthening.IsOnBlade(vertices[i]))
                    continue;

                vertices[i] = lengthening.GetPoint(vertices[i]);
                if (i < normals.Length)
                    normals[i] = lengthening.GetNormal(normals[i]);
                if (i < tangents.Length) {
                    Vector3 tangent = lengthening.GetDirection(tangents[i]);
                    tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, tangents[i].w);
                }
            }

            // The bones move with the blade and keep their rotation.
            for (int i = 0; i < bindposes.Length; i++) {
                Matrix4x4 bone = bindposes[i].inverse;
                Vector3 position = bone.MultiplyPoint3x4(Vector3.zero);
                bindposes[i] = (Matrix4x4.Translate(lengthening.GetPoint(position) - position) * bone).inverse;
            }

            mesh.vertices = vertices;
            if (normals.Length == vertices.Length)
                mesh.normals = normals;
            if (tangents.Length == vertices.Length)
                mesh.tangents = tangents;
            mesh.bindposes = bindposes;
            mesh.RecalculateBounds();

            _bladeLengthenings[mesh] = lengthening;
        }

        /// <summary>
        /// Method that puts the bones of a curved stick where the mesh expects them (bind poses), keeping their rotation.
        /// The bones are made from the assets of the mod, where the blade is shorter.
        /// Has to be called when the bones were just made, before they are turned for the curve.
        /// </summary>
        /// <param name="skinnedMeshRenderer">SkinnedMeshRenderer, renderer of the curved stick or of the curved blade.</param>
        private static void SetBonesOnBindPoses(SkinnedMeshRenderer skinnedMeshRenderer) {
            Transform[] bones = skinnedMeshRenderer.bones;
            Matrix4x4[] bindposes = skinnedMeshRenderer.sharedMesh.bindposes;
            int rootBoneIndex = Array.IndexOf(bones, skinnedMeshRenderer.rootBone);
            if (rootBoneIndex < 0 || bindposes.Length != bones.Length)
                return;

            // The root bone is where the blade leaves the shaft : it doesn't move, and gives where the mesh is.
            Matrix4x4 meshToWorld = bones[rootBoneIndex].localToWorldMatrix * bindposes[rootBoneIndex];

            Vector3[] positions = new Vector3[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                positions[i] = meshToWorld.MultiplyPoint3x4(bindposes[i].inverse.MultiplyPoint3x4(Vector3.zero));

            // Parents first, as moving a bone moves its children.
            foreach (int i in Enumerable.Range(0, bones.Length).OrderBy(x => GetDepth(bones[x]))) {
                if (i != rootBoneIndex)
                    bones[i].position = positions[i];
            }
        }

        private static int GetDepth(Transform transform) {
            int depth = 0;
            for (Transform parent = transform.parent; parent; parent = parent.parent)
                depth++;

            return depth;
        }

        /// <summary>
        /// Method that stretches the points of a blade tape wound by the game like the blade of the curved stick was. (client-side)
        /// The game winds the tape around its own stick, which has the blade of the assets.
        /// </summary>
        /// <param name="tapeVertices">Array of Vector3, points of the tape mesh, changed by the method.</param>
        /// <param name="tapeToStickMesh">Matrix4x4, matrix from the space of the tape mesh to the space of the curved stick mesh.</param>
        /// <param name="stickMesh">Mesh, mesh of the curved stick.</param>
        private static void LengthenBladeTape(Vector3[] tapeVertices, Matrix4x4 tapeToStickMesh, Mesh stickMesh) {
            if (!_bladeLengthenings.TryGetValue(stickMesh, out BladeLengthening lengthening))
                return;

            Matrix4x4 stickMeshToTape = tapeToStickMesh.inverse;
            for (int i = 0; i < tapeVertices.Length; i++)
                tapeVertices[i] = stickMeshToTape.MultiplyPoint3x4(lengthening.GetPoint(tapeToStickMesh.MultiplyPoint3x4(tapeVertices[i])));
        }

        /// <summary>
        /// Class containing how a blade is made longer : everything that is after where the blade leaves the shaft
        /// is stretched along the length of the blade. The height and the thickness of the blade don't change.
        /// </summary>
        internal class BladeLengthening {
            /// <summary>
            /// Vector3, where the blade leaves the shaft.
            /// </summary>
            private Vector3 _origin;

            /// <summary>
            /// Vector3, direction of the length of the blade.
            /// </summary>
            private Vector3 _direction;

            private float _multiplier;

            /// <summary>
            /// Function that reads where the blade is from the bones of the stick, where they were when the mesh was skinned.
            /// </summary>
            /// <param name="bindposes">Array of Matrix4x4, bind poses of the mesh.</param>
            /// <param name="bones">Array of Transform, bones of the mesh in the assets.</param>
            /// <param name="multiplier">Float, length of the blade compared to its current length.</param>
            /// <returns>BladeLengthening, or null if the bones are not found.</returns>
            internal static BladeLengthening Create(Matrix4x4[] bindposes, Transform[] bones, float multiplier) {
                int baseIndex = Array.FindIndex(bones, x => x && x.name.StartsWith("Base"));
                int tipIndex = Array.FindIndex(bones, x => x && x.name.StartsWith("Tip"));
                if (baseIndex < 0 || tipIndex < 0 || baseIndex >= bindposes.Length || tipIndex >= bindposes.Length)
                    return null;

                Vector3 origin = bindposes[baseIndex].inverse.MultiplyPoint3x4(Vector3.zero);
                Vector3 direction = bindposes[tipIndex].inverse.MultiplyPoint3x4(Vector3.zero) - origin;
                if (direction.sqrMagnitude < 0.000001f)
                    return null;

                return new BladeLengthening {
                    _origin = origin,
                    _direction = direction.normalized,
                    _multiplier = multiplier,
                };
            }

            internal bool IsOnBlade(Vector3 point) {
                return Vector3.Dot(point - _origin, _direction) > 0f;
            }

            internal Vector3 GetPoint(Vector3 point) {
                float position = Vector3.Dot(point - _origin, _direction);
                return position > 0f ? point + _direction * (position * (_multiplier - 1f)) : point;
            }

            /// <summary>
            /// Function that returns the direction of a line of the blade (a tangent) once the blade is longer.
            /// </summary>
            internal Vector3 GetDirection(Vector3 direction) {
                return (direction + _direction * (Vector3.Dot(direction, _direction) * (_multiplier - 1f))).normalized;
            }

            /// <summary>
            /// Function that returns the normal of a surface of the blade once the blade is longer.
            /// </summary>
            internal Vector3 GetNormal(Vector3 normal) {
                return (normal + _direction * (Vector3.Dot(normal, _direction) * (1f / _multiplier - 1f))).normalized;
            }
        }
    }
}
