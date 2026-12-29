using System;
using UnityEngine;

namespace oomtm450PuckMod_CurvedStick {
    /// <summary>
    /// Part of the CurvedStick class that makes the blade of the skater stick longer than the one of the game.
    /// Every player chooses how much longer the blade of their stick is (ClientConfig.BladeLength).
    /// The curved stick (client-side), the curved blade used for the collisions (server-side), their joints and the blade tape
    /// are all stretched the same way, along the length of the blade, from where the blade leaves the shaft.
    /// The blade of the game is about 2.6 times longer than it is high, the biggest blade allowed in the NHL
    /// (12 1/2 inches long, 3 inches high) is about 4.2 times.
    /// </summary>
    public partial class CurvedStick {
        /// <summary>
        /// Method that puts the bones of a curved stick where its mesh expects them (bind poses), keeping their rotation.
        /// The bones of a stick are not where its mesh expects them anymore when the length of its blade has changed.
        /// Every bone is placed from its parent bone, so it doesn't matter if the bones are already turned for a curve.
        /// </summary>
        /// <param name="skinnedMeshRenderer">SkinnedMeshRenderer, renderer of the curved stick.</param>
        private static void SetBonesOnBindPoses(SkinnedMeshRenderer skinnedMeshRenderer) {
            Transform[] bones = skinnedMeshRenderer.bones;
            Matrix4x4[] bindposes = skinnedMeshRenderer.sharedMesh.bindposes;
            if (bindposes.Length != bones.Length)
                return;

            for (int i = 0; i < bones.Length; i++) {
                // The root bone holds everything that is not curved : it doesn't move.
                if (!bones[i] || bones[i] == skinnedMeshRenderer.rootBone)
                    continue;

                int parentIndex = Array.IndexOf(bones, bones[i].parent);
                if (parentIndex < 0)
                    continue;

                // Where the bone is in the mesh, seen from its parent bone.
                bones[i].localPosition = (bindposes[parentIndex] * bindposes[i].inverse).MultiplyPoint3x4(Vector3.zero);
            }
        }

        /// <summary>
        /// Method that stretches the points of a blade tape wound by the game like the blade of the curved stick was. (client-side)
        /// The game winds the tape around its own stick, which has the blade of the game.
        /// </summary>
        /// <param name="tapeVertices">Array of Vector3, points of the tape mesh, changed by the method.</param>
        /// <param name="tapeToStickMesh">Matrix4x4, matrix from the space of the tape mesh to the space of the curved stick mesh.</param>
        /// <param name="lengthening">BladeLengthening, how the blade of the curved stick was made longer, null if it was not.</param>
        private static void LengthenBladeTape(Vector3[] tapeVertices, Matrix4x4 tapeToStickMesh, BladeLengthening lengthening) {
            if (lengthening == null)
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
            private readonly Vector3 _origin;

            /// <summary>
            /// Vector3, direction of the length of the blade.
            /// </summary>
            private readonly Vector3 _direction;

            private readonly float _multiplier;

            /// <summary>
            /// Constructor.
            /// </summary>
            /// <param name="origin">Vector3, where the blade leaves the shaft.</param>
            /// <param name="direction">Vector3, direction of the length of the blade.</param>
            /// <param name="multiplier">Float, length of the blade compared to its current length.</param>
            internal BladeLengthening(Vector3 origin, Vector3 direction, float multiplier) {
                _origin = origin;
                _direction = direction.normalized;
                _multiplier = multiplier;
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
