using System;
using System.Collections.Generic;
using UnityEngine;

namespace oomtm450PuckMod_CurvedStick {
    /// <summary>
    /// Part of the CurvedStick class that contains the rigs of the blades.
    /// The mod doesn't ship any mesh : the sticks of the game are rigged here, in code. A rig tells where the joints of a blade are,
    /// how they turn for a curve, and how much every point of the stick follows each of them.
    /// </summary>
    public partial class CurvedStick {
        #region Constants
        /// <summary>
        /// Const float, half of the length of blade over which the goalie blade goes from one joint to the next, as a part of the length of the blade.
        /// </summary>
        private const float GOALIE_JOINT_BLEND = 0.08f;
        #endregion

        #region Fields
        /// <summary>
        /// AttackerCurveModel, rig of the attacker stick, null if not made yet.
        /// </summary>
        private static AttackerCurveModel _attackerCurveModel = null;

        /// <summary>
        /// Dictionary of int and BladeRig, rig of the attacker stick (value) for each length of its blade (key, in percent),
        /// in the space of the mesh of the attacker stick of the game.
        /// </summary>
        private static readonly Dictionary<int, BladeRig> _skaterBladeRigs = new Dictionary<int, BladeRig>();
        #endregion

        /// <summary>
        /// Function that returns the rig of the attacker stick, made the first time.
        /// </summary>
        /// <returns>AttackerCurveModel, rig of the attacker stick.</returns>
        private static AttackerCurveModel GetAttackerCurveModel() {
            if (_attackerCurveModel == null)
                _attackerCurveModel = new AttackerCurveModel();

            return _attackerCurveModel;
        }

        /// <summary>
        /// Function that returns the rig of the attacker stick for a length of its blade, made the first time.
        /// </summary>
        /// <param name="bladeLength">Int, how much longer the blade is, in percent of its length.</param>
        /// <returns>BladeRig, rig of the stick, in the space of the mesh of the attacker stick of the game.</returns>
        private static BladeRig GetSkaterBladeRig(int bladeLength) {
            if (!_skaterBladeRigs.TryGetValue(bladeLength, out BladeRig rig)) {
                rig = BladeRig.CreateSkater(GetAttackerCurveModel(), bladeLength);
                _skaterBladeRigs.Add(bladeLength, rig);
            }

            return rig;
        }

        /// <summary>
        /// Function that returns how much longer the blade of a skater stick is for a curve, within what the mod allows.
        /// </summary>
        /// <param name="curve">ClientConfig, curve of the player.</param>
        /// <returns>Int, how much longer the blade is, in percent of its length.</returns>
        private static int GetBladeLength(Configs.ClientConfig curve) {
            return Math.Max(Configs.ClientConfig.BLADE_LENGTH_MIN, Math.Min(Configs.ClientConfig.BLADE_LENGTH_MAX, curve.BladeLength));
        }

        /// <summary>
        /// Method that forgets the rigs that were made. Used when the mod is disabled.
        /// </summary>
        private static void ClearBladeRigs() {
            _attackerCurveModel = null;
            _skaterBladeRigs.Clear();
        }

        /// <summary>
        /// Function that makes a BoneWeight from the weights of the bones of a rig.
        /// </summary>
        /// <param name="weights">Array of float, weight of each bone, their sum is 1.</param>
        /// <returns>BoneWeight, weights of the four heaviest bones, the heaviest first.</returns>
        internal static BoneWeight GetBoneWeight(float[] weights) {
            int bone0 = 0, bone1 = 0, bone2 = 0, bone3 = 0;
            float weight0 = 0f, weight1 = 0f, weight2 = 0f, weight3 = 0f;
            for (int i = 0; i < weights.Length; i++) {
                float weight = weights[i];
                if (!(weight > weight3))
                    continue;

                if (weight > weight0) {
                    (bone3, weight3) = (bone2, weight2);
                    (bone2, weight2) = (bone1, weight1);
                    (bone1, weight1) = (bone0, weight0);
                    (bone0, weight0) = (i, weight);
                }
                else if (weight > weight1) {
                    (bone3, weight3) = (bone2, weight2);
                    (bone2, weight2) = (bone1, weight1);
                    (bone1, weight1) = (i, weight);
                }
                else if (weight > weight2) {
                    (bone3, weight3) = (bone2, weight2);
                    (bone2, weight2) = (i, weight);
                }
                else
                    (bone3, weight3) = (i, weight);
            }

            float total = weight0 + weight1 + weight2 + weight3;
            if (!(total > 0f))
                return new BoneWeight { boneIndex0 = 0, weight0 = 1f };

            return new BoneWeight {
                boneIndex0 = bone0,
                weight0 = weight0 / total,
                boneIndex1 = bone1,
                weight1 = weight1 / total,
                boneIndex2 = bone2,
                weight2 = weight2 / total,
                boneIndex3 = bone3,
                weight3 = weight3 / total,
            };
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

        /// <summary>
        /// Class containing the rig of the attacker stick : where its joints (heel, middle, toe and tip) are on the stick of the game,
        /// how they turn for a curve, and how much every point of the blade follows each of them.
        /// The rig used to be a skinned copy of the attacker stick in an asset bundle shipped with the mod. It is now only the numbers below,
        /// and it is applied to the stick included with the game. The joints of the goalie stick turn the same way.
        /// </summary>
        internal class AttackerCurveModel {
            /// <summary>
            /// Const int, number of joints of the attacker stick (heel, middle, toe, tip).
            /// </summary>
            internal const int JOINT_COUNT = 4;

            /// <summary>
            /// Const float, length of the blade of the attacker stick of the game, from where it leaves the shaft to its end,
            /// in the space of the mesh of the stick.
            /// </summary>
            private const float BLADE_LENGTH = 0.8326484f;

            /// <summary>
            /// Array of string, names of the bones of the curved attacker stick. The first one holds everything that is not curved.
            /// </summary>
            internal static readonly string[] BONE_NAMES = new string[] { "Base", "Heel", "Middle", "Toe", "Tip" };

            /// <summary>
            /// Array of Vector3, position of each bone seen from the previous one, the first one (where the blade leaves the shaft)
            /// seen from the mesh of the attacker stick of the game. Each bone points along its Y axis.
            /// </summary>
            private static readonly Vector3[] BONE_LOCAL_POSITIONS = new Vector3[] {
                new Vector3(0f, 0.859986782f, -0.0138492808f),
                new Vector3(0f, 0.165487558f, 0f),
                new Vector3(0f, 0.142245874f, 0f),
                new Vector3(0f, 0.204149947f, 0f),
                new Vector3(0f, 0.234028116f, 0f),
            };

            /// <summary>
            /// Array of Quaternion, rotation of each bone seen from the previous one, when the blade is straight.
            /// The bones follow the rocker of the blade.
            /// </summary>
            private static readonly Quaternion[] BONE_LOCAL_ROTATIONS = new Quaternion[] {
                new Quaternion(-0.199634597f, 0f, 0f, 0.979870439f),
                new Quaternion(-0.0201108251f, 0f, 0f, 0.999797761f),
                new Quaternion(-0.0606542975f, 0f, 0f, 0.998158872f),
                new Quaternion(-0.00511072576f, 0f, 0f, 0.999986947f),
                new Quaternion(-0.00467487331f, 0f, 0f, 0.999989092f),
            };

            /// <summary>
            /// Array of float, places along the blade where WEIGHTS is given, as a part of the length of the blade
            /// (0 is where the blade leaves the shaft, 1 is the end of the blade).
            /// </summary>
            private static readonly float[] WEIGHT_POSITIONS = new float[] {
                -0.020f, 0.000f, 0.030f, 0.060f, 0.090f, 0.120f, 0.150f, 0.180f, 0.210f, 0.240f, 0.270f, 0.300f, 0.335f, 0.370f, 0.405f, 0.440f, 0.475f,
                0.510f, 0.545f, 0.580f, 0.610f, 0.640f, 0.675f, 0.710f, 0.745f, 0.762f, 0.778f, 0.800f, 0.840f, 0.875f, 0.910f, 0.945f, 1.000f,
            };

            /// <summary>
            /// Array of array of float, how much the blade follows each bone (base, heel, middle, toe, tip) at each place of WEIGHT_POSITIONS.
            /// The blade goes slowly from a bone to the next, so its curve is smooth. The end of the blade never fully follows the tip.
            /// </summary>
            private static readonly float[][] WEIGHTS = new float[][] {
                new float[] { 1.000f, 0.000f, 0.000f, 0.000f, 0.000f },
                new float[] { 1.000f, 0.000f, 0.000f, 0.000f, 0.000f },
                new float[] { 0.958f, 0.042f, 0.000f, 0.000f, 0.000f },
                new float[] { 0.934f, 0.066f, 0.000f, 0.000f, 0.000f },
                new float[] { 0.750f, 0.250f, 0.000f, 0.000f, 0.000f },
                new float[] { 0.562f, 0.438f, 0.000f, 0.000f, 0.000f },
                new float[] { 0.469f, 0.502f, 0.029f, 0.000f, 0.000f },
                new float[] { 0.332f, 0.632f, 0.036f, 0.000f, 0.000f },
                new float[] { 0.235f, 0.709f, 0.056f, 0.000f, 0.000f },
                new float[] { 0.183f, 0.732f, 0.085f, 0.000f, 0.000f },
                new float[] { 0.127f, 0.753f, 0.120f, 0.000f, 0.000f },
                new float[] { 0.087f, 0.747f, 0.166f, 0.000f, 0.000f },
                new float[] { 0.057f, 0.689f, 0.254f, 0.000f, 0.000f },
                new float[] { 0.042f, 0.446f, 0.485f, 0.027f, 0.000f },
                new float[] { 0.021f, 0.253f, 0.689f, 0.037f, 0.000f },
                new float[] { 0.000f, 0.173f, 0.769f, 0.058f, 0.000f },
                new float[] { 0.000f, 0.122f, 0.793f, 0.085f, 0.000f },
                new float[] { 0.000f, 0.082f, 0.796f, 0.122f, 0.000f },
                new float[] { 0.000f, 0.054f, 0.775f, 0.171f, 0.000f },
                new float[] { 0.000f, 0.036f, 0.720f, 0.244f, 0.000f },
                new float[] { 0.000f, 0.027f, 0.638f, 0.335f, 0.000f },
                new float[] { 0.000f, 0.000f, 0.510f, 0.490f, 0.000f },
                new float[] { 0.000f, 0.000f, 0.285f, 0.702f, 0.013f },
                new float[] { 0.000f, 0.000f, 0.137f, 0.863f, 0.000f },
                new float[] { 0.000f, 0.000f, 0.107f, 0.852f, 0.041f },
                new float[] { 0.000f, 0.000f, 0.103f, 0.897f, 0.000f },
                new float[] { 0.000f, 0.000f, 0.050f, 0.619f, 0.331f },
                new float[] { 0.000f, 0.000f, 0.049f, 0.658f, 0.293f },
                new float[] { 0.000f, 0.000f, 0.031f, 0.583f, 0.386f },
                new float[] { 0.000f, 0.000f, 0.023f, 0.453f, 0.524f },
                new float[] { 0.000f, 0.000f, 0.000f, 0.364f, 0.636f },
                new float[] { 0.000f, 0.000f, 0.000f, 0.312f, 0.688f },
                new float[] { 0.000f, 0.000f, 0.000f, 0.277f, 0.723f },
            };

            /// <summary>
            /// Array of Quaternion, rotation of the parent of each joint, in the space of the mesh of the attacker stick.
            /// </summary>
            private readonly Quaternion[] _parentRotations = new Quaternion[JOINT_COUNT];

            /// <summary>
            /// Array of Quaternion, rotation of each joint seen from its parent, when the blade is straight.
            /// </summary>
            private readonly Quaternion[] _restRotations = new Quaternion[JOINT_COUNT];

            /// <summary>
            /// Vector3, where the blade of the attacker stick leaves the shaft, in the space of the mesh of the attacker stick.
            /// </summary>
            internal Vector3 BasePosition { get; private set; }

            /// <summary>
            /// Array of Vector3, position of each joint (heel, middle, toe, tip), in the space of the mesh of the attacker stick.
            /// </summary>
            internal Vector3[] JointPositions { get; } = new Vector3[JOINT_COUNT];

            /// <summary>
            /// Vector3, direction of the attacker blade from its heel to its tip, in the space of the mesh of the attacker stick.
            /// </summary>
            internal Vector3 BladeDirection { get; private set; }

            /// <summary>
            /// Vector3, direction of the length of the attacker blade, from where it leaves the shaft to its tip,
            /// in the space of the mesh of the attacker stick.
            /// </summary>
            internal Vector3 LengthDirection { get; private set; }

            /// <summary>
            /// Float, length of the attacker blade, from where it leaves the shaft to its end.
            /// </summary>
            internal float BladeLength => BLADE_LENGTH;

            internal AttackerCurveModel() {
                // Every bone is placed from the previous one.
                Vector3 position = Vector3.zero;
                Quaternion rotation = Quaternion.identity;
                for (int i = 0; i < BONE_LOCAL_POSITIONS.Length; i++) {
                    position += rotation * BONE_LOCAL_POSITIONS[i];
                    if (i == 0)
                        BasePosition = position;
                    else {
                        JointPositions[i - 1] = position;
                        _parentRotations[i - 1] = rotation;
                        _restRotations[i - 1] = BONE_LOCAL_ROTATIONS[i];
                    }

                    rotation *= BONE_LOCAL_ROTATIONS[i];
                }

                BladeDirection = (JointPositions[JOINT_COUNT - 1] - JointPositions[0]).normalized;
                LengthDirection = (JointPositions[JOINT_COUNT - 1] - BasePosition).normalized;
            }

            /// <summary>
            /// Function that returns how much the part of the attacker blade that is after a joint turns for a curve,
            /// in the space of the mesh of the attacker stick.
            /// </summary>
            /// <param name="joint">Int, index of the joint (heel, middle, toe, tip).</param>
            /// <param name="curveValue">Float, curve of the joint.</param>
            /// <param name="handedness">String, handedness of the player.</param>
            /// <returns>Quaternion, rotation of the blade after the joint, from the straight blade.</returns>
            internal Quaternion GetJointRotation(int joint, float curveValue, string handedness) {
                Quaternion straight = GetBoneRotation(joint, 0f, handedness);
                Quaternion curved = GetBoneRotation(joint, curveValue, handedness);
                Quaternion parent = _parentRotations[joint];
                return parent * curved * Quaternion.Inverse(straight) * Quaternion.Inverse(parent);
            }

            /// <summary>
            /// Function that returns the rotation of a joint seen from its parent for a curve : the blade is bent around the height
            /// of the blade (Z of the joint), and twisted half as much around its length (Y of the joint), which opens its face.
            /// </summary>
            private Quaternion GetBoneRotation(int joint, float curveValue, string handedness) {
                Quaternion rest = _restRotations[joint];
                return Quaternion.Normalize(new Quaternion(
                    rest.x,
                    handedness == RIGHT ? curveValue / -2f : curveValue / 2f,
                    handedness == RIGHT ? curveValue : curveValue / -1,
                    rest.w));
            }

            /// <summary>
            /// Method that gives how much a point of the attacker stick follows each bone (base, heel, middle, toe, tip).
            /// </summary>
            /// <param name="lengthPosition">Float, where the point is along the blade, as a part of the length of the blade
            /// (0 is where the blade leaves the shaft, 1 is the end of the blade).</param>
            /// <param name="weights">Array of float, filled with the weight of each bone, their sum is 1.</param>
            internal void GetWeights(float lengthPosition, float[] weights) {
                int last = WEIGHT_POSITIONS.Length - 1;
                float[] before, after;
                float t;
                if (!(lengthPosition > WEIGHT_POSITIONS[0])) {
                    before = after = WEIGHTS[0];
                    t = 0f;
                }
                else if (lengthPosition >= WEIGHT_POSITIONS[last]) {
                    before = after = WEIGHTS[last];
                    t = 0f;
                }
                else {
                    int index = Array.BinarySearch(WEIGHT_POSITIONS, lengthPosition);
                    if (index < 0)
                        index = ~index - 1;
                    index = Math.Max(0, Math.Min(last - 1, index));

                    before = WEIGHTS[index];
                    after = WEIGHTS[index + 1];
                    t = (lengthPosition - WEIGHT_POSITIONS[index]) / (WEIGHT_POSITIONS[index + 1] - WEIGHT_POSITIONS[index]);
                }

                float total = 0f;
                for (int i = 0; i < weights.Length; i++) {
                    weights[i] = i < before.Length ? before[i] + (after[i] - before[i]) * t : 0f;
                    total += weights[i];
                }

                // The rows are rounded, their sum is not exactly 1.
                if (total > 0f) {
                    for (int i = 0; i < weights.Length; i++)
                        weights[i] /= total;
                }
            }
        }

        /// <summary>
        /// Class containing the rig of the blade of a stick, in a space of that stick : where the blade is, where its joints are,
        /// and how much every point of the stick follows each of them.
        /// The rig of an attacker stick is the one of AttackerCurveModel. The rig of a goalie stick is made from the shape of its blade.
        /// </summary>
        internal class BladeRig {
            /// <summary>
            /// Array of string, names of the bones of the curved goalie stick. The first one holds everything that is not curved.
            /// The goalie stick has no tip joint.
            /// </summary>
            private static readonly string[] GOALIE_BONE_NAMES = new string[] { "Base", "Heel", "Middle", "Toe" };

            /// <summary>
            /// Vector3, start of the blade : where the attacker blade leaves the shaft, the heel end of the goalie blade.
            /// </summary>
            private Vector3 _origin;

            /// <summary>
            /// Vector3, direction of the length of the blade, from the heel to the toe.
            /// </summary>
            private Vector3 _lengthDirection;

            /// <summary>
            /// AttackerCurveModel, where the weights of the bones come from for an attacker stick, null for a goalie stick.
            /// </summary>
            private AttackerCurveModel _weightsModel;

            /// <summary>
            /// Array of float, position of each joint along the length of the blade. (goalie stick)
            /// </summary>
            private float[] _jointLengthPositions;

            /// <summary>
            /// Array of float, half of the length over which the blade goes from the previous bone to the one of each joint. (goalie stick)
            /// </summary>
            private float[] _jointBlends;

            /// <summary>
            /// Quaternion, rotation from the space of the mesh of the attacker stick to the space of the rig, with the attacker blade
            /// brought on the blade of the rig.
            /// </summary>
            private Quaternion _attackerToRig = Quaternion.identity;

            /// <summary>
            /// Float, length of the blade.
            /// </summary>
            internal float Length { get; private set; }

            /// <summary>
            /// Array of Vector3, position of each joint (heel, middle, toe, and tip for an attacker stick).
            /// </summary>
            internal Vector3[] JointPositions { get; private set; }

            /// <summary>
            /// Array of string, names of the bones of the rig : the base, that holds everything that is not curved, then one per joint.
            /// </summary>
            internal string[] BoneNames { get; private set; }

            /// <summary>
            /// BladeLengthening, how the blade was made longer than the one of the game, null if it was not.
            /// The rig is the one of the longer blade.
            /// </summary>
            internal BladeLengthening Lengthening { get; private set; }

            /// <summary>
            /// Int, number of bones of the rig.
            /// </summary>
            internal int BoneCount => JointPositions.Length + 1;

            /// <summary>
            /// Function that makes the rig of the attacker stick, in the space of the mesh of the attacker stick of the game.
            /// </summary>
            /// <param name="attackerCurveModel">AttackerCurveModel, rig of the attacker stick.</param>
            /// <param name="bladeLength">Int, how much longer than the blade of the game the blade is, in percent of its length.</param>
            /// <returns>BladeRig, rig of the stick.</returns>
            internal static BladeRig CreateSkater(AttackerCurveModel attackerCurveModel, int bladeLength) {
                float multiplier = 1f + bladeLength / 100f;
                BladeRig rig = new BladeRig {
                    _origin = attackerCurveModel.BasePosition,
                    _lengthDirection = attackerCurveModel.LengthDirection,
                    _weightsModel = attackerCurveModel,
                    Length = attackerCurveModel.BladeLength * multiplier,
                    BoneNames = AttackerCurveModel.BONE_NAMES,
                    JointPositions = new Vector3[AttackerCurveModel.JOINT_COUNT],
                };

                // Everything that is after where the blade leaves the shaft is stretched along the length of the blade.
                if (bladeLength > 0)
                    rig.Lengthening = new BladeLengthening(rig._origin, rig._lengthDirection, multiplier);

                // The joints move with the blade and turn the same way.
                for (int i = 0; i < rig.JointPositions.Length; i++) {
                    Vector3 jointPosition = attackerCurveModel.JointPositions[i];
                    rig.JointPositions[i] = rig.Lengthening != null ? rig.Lengthening.GetPoint(jointPosition) : jointPosition;
                }

                return rig;
            }

            /// <summary>
            /// Function that makes the rig of the blade of a goalie stick from the shape of the blade.
            /// </summary>
            /// <param name="bladeVertices">Array of Vector3, points of the blade.</param>
            /// <param name="shaftPosition">Vector3, a point of the shaft, far from the blade.</param>
            /// <param name="attackerCurveModel">AttackerCurveModel, rig of the attacker stick.</param>
            /// <param name="attackerToStickMesh">Quaternion, rotation from the space of the mesh of the attacker stick to the space of the StickMesh
            /// of the attacker stick.</param>
            /// <param name="stickMeshToRig">Quaternion, rotation from the space of the StickMesh of the goalie stick to the space of the points.</param>
            /// <returns>BladeRig, rig of the blade or null if the blade has no length.</returns>
            internal static BladeRig CreateGoalie(Vector3[] bladeVertices, Vector3 shaftPosition, AttackerCurveModel attackerCurveModel,
                Quaternion attackerToStickMesh, Quaternion stickMeshToRig) {
                // The blade is long, not as high, and thin : its length is where its points are the most spread.
                GetPrincipalAxes(bladeVertices, out Vector3 center, out Vector3[] axes, out _);
                Vector3 lengthDirection = axes[0];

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

                BladeRig rig = new BladeRig {
                    _origin = center + lengthDirection * min,
                    _lengthDirection = lengthDirection,
                    Length = max - min,
                    BoneNames = GOALIE_BONE_NAMES,
                };

                // The joints are at the same places along the blade as on the attacker stick.
                int jointCount = GOALIE_BONE_NAMES.Length - 1;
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
            /// <param name="attackerCurveModel">AttackerCurveModel, rig of the attacker stick.</param>
            /// <param name="curve">ClientConfig, curve of the stick.</param>
            /// <param name="handedness">String, handedness of the player.</param>
            /// <returns>Array of Quaternion, rotation of each joint.</returns>
            internal Quaternion[] GetJointRotations(AttackerCurveModel attackerCurveModel, Configs.ClientConfig curve, string handedness) {
                float[] curveValues = new float[] { curve.HeelCurveF, curve.MiddleCurveF, curve.ToeCurveF, curve.TipCurveF };
                Quaternion[] jointRotations = new Quaternion[JointPositions.Length];
                for (int i = 0; i < jointRotations.Length; i++) {
                    if (attackerCurveModel == null || i >= curveValues.Length || curveValues[i] == 0f) {
                        jointRotations[i] = Quaternion.identity;
                        continue;
                    }

                    jointRotations[i] = _attackerToRig * attackerCurveModel.GetJointRotation(i, curveValues[i], handedness) * Quaternion.Inverse(_attackerToRig);
                }

                return jointRotations;
            }

            /// <summary>
            /// Function that returns where to cut the mesh of a goalie stick along the length of the blade so it can bend :
            /// the goalie blade only bends around its joints, where it goes from a bone to the next.
            /// </summary>
            /// <param name="cutCount">Int, number of pieces to cut the blade in around each joint.</param>
            /// <returns>List of float, positions of the cuts along the length of the blade, from the heel to the toe.
            /// Empty for an attacker stick, that bends all along its blade.</returns>
            internal List<float> GetJointCutPositions(int cutCount) {
                List<float> cutPositions = new List<float>();
                if (_weightsModel != null)
                    return cutPositions;

                for (int i = 0; i < _jointLengthPositions.Length; i++) {
                    for (int cut = 0; cut <= cutCount; cut++)
                        cutPositions.Add(_jointLengthPositions[i] - _jointBlends[i] + 2f * _jointBlends[i] * cut / cutCount);
                }

                cutPositions.Sort();
                return cutPositions;
            }

            /// <summary>
            /// Function that returns where a point is along the length of the blade, from the start of the blade.
            /// </summary>
            internal float GetLengthPosition(Vector3 point) {
                return Vector3.Dot(point - _origin, _lengthDirection);
            }

            /// <summary>
            /// Method that gives how much a point of the stick follows each bone (the base, then one per joint).
            /// The shaft (and the paddle of a goalie stick) is before the first joint, so it stays on the base.
            /// </summary>
            /// <param name="point">Vector3, point of the stick.</param>
            /// <param name="weights">Array of float, filled with the weight of each bone, their sum is 1.</param>
            internal void GetWeights(Vector3 point, float[] weights) {
                float lengthPosition = Vector3.Dot(point - _origin, _lengthDirection);
                if (_weightsModel != null) {
                    _weightsModel.GetWeights(lengthPosition / Length, weights);
                    return;
                }

                // A point follows the last joint that is before it on the blade, and goes smoothly from a bone to the next around a joint.
                float previous = 1f;
                for (int i = 0; i < _jointLengthPositions.Length; i++) {
                    float t = (lengthPosition - (_jointLengthPositions[i] - _jointBlends[i])) / (2f * _jointBlends[i]);
                    t = Math.Max(0f, Math.Min(1f, t));
                    float after = Math.Min(previous, t * t * (3f - 2f * t));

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

        /// <summary>
        /// Class that makes the copy of a stick mesh of the game that is skinned on the bones of a rig.
        /// It can also cut the triangles of the mesh along the length of the blade, to give the mesh more points where it has to bend.
        /// The shape of the mesh doesn't change : the new points are on the sides of the triangles that are cut.
        /// </summary>
        internal class MeshCutter {
            private readonly BladeRig _rig;
            private readonly List<Vector3> _vertices;
            private readonly List<Vector3> _normals;
            private readonly List<Vector4> _tangents;
            private readonly List<Color> _colors;
            private readonly List<Vector2>[] _uvs = new List<Vector2>[4];
            private readonly List<float> _lengthPositions = new List<float>();
            private readonly List<int>[] _triangles;

            /// <summary>
            /// Constructor that reads a stick mesh of the game. The blade of the copy is made longer if the rig is the one of a longer blade.
            /// </summary>
            /// <param name="mesh">Mesh, stick mesh of the game.</param>
            /// <param name="rig">BladeRig, rig of the mesh.</param>
            internal MeshCutter(Mesh mesh, BladeRig rig) {
                _rig = rig;
                _vertices = new List<Vector3>(mesh.vertices);

                // The data that the mesh doesn't have is left out.
                _normals = GetList(mesh.normals);
                _tangents = GetList(mesh.tangents);
                _colors = GetList(mesh.colors);
                for (int channel = 0; channel < _uvs.Length; channel++) {
                    List<Vector2> uvs = new List<Vector2>();
                    mesh.GetUVs(channel, uvs);
                    _uvs[channel] = uvs.Count == _vertices.Count ? uvs : null;
                }

                BladeLengthening lengthening = rig.Lengthening;
                if (lengthening != null) {
                    for (int i = 0; i < _vertices.Count; i++) {
                        if (!lengthening.IsOnBlade(_vertices[i]))
                            continue;

                        _vertices[i] = lengthening.GetPoint(_vertices[i]);
                        if (_normals != null)
                            _normals[i] = lengthening.GetNormal(_normals[i]);
                        if (_tangents != null) {
                            Vector3 tangent = lengthening.GetDirection(_tangents[i]);
                            _tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, _tangents[i].w);
                        }
                    }
                }

                foreach (Vector3 vertex in _vertices)
                    _lengthPositions.Add(rig.GetLengthPosition(vertex));

                _triangles = new List<int>[mesh.subMeshCount];
                for (int subMesh = 0; subMesh < _triangles.Length; subMesh++)
                    _triangles[subMesh] = new List<int>(mesh.GetTriangles(subMesh));
            }

            private List<T> GetList<T>(T[] values) {
                return values != null && values.Length == _vertices.Count ? new List<T>(values) : null;
            }

            /// <summary>
            /// Method that cuts the mesh where it has no point along a part of the length of the blade that is too long to bend smoothly.
            /// Nothing is cut in a mesh that has enough points along its blade.
            /// </summary>
            /// <param name="from">Float, start of the part of the blade that bends, along the length of the blade.</param>
            /// <param name="to">Float, end of the part of the blade that bends, along the length of the blade.</param>
            /// <param name="maxGap">Float, longest part of the blade that can be left without a point.</param>
            internal void CutGaps(float from, float to, float maxGap) {
                if (!(to > from) || !(maxGap > 0f))
                    return;

                List<float> positions = new List<float> { from, to };
                foreach (float lengthPosition in _lengthPositions) {
                    if (lengthPosition > from && lengthPosition < to)
                        positions.Add(lengthPosition);
                }
                positions.Sort();

                List<float> cutPositions = new List<float>();
                for (int i = 1; i < positions.Count; i++) {
                    float gap = positions[i] - positions[i - 1];
                    if (!(gap > maxGap))
                        continue;

                    int pieceCount = (int)Math.Ceiling(gap / maxGap);
                    for (int piece = 1; piece < pieceCount; piece++)
                        cutPositions.Add(positions[i - 1] + gap * piece / pieceCount);
                }

                foreach (float cutPosition in cutPositions)
                    Cut(cutPosition);
            }

            /// <summary>
            /// Method that cuts all the triangles that go across a position along the length of the blade.
            /// </summary>
            /// <param name="cutPosition">Float, position of the cut along the length of the blade.</param>
            internal void Cut(float cutPosition) {
                // Points closer than that to the cut are taken as being on it, to not make triangles without a surface.
                float tolerance = Math.Max(_rig.Length, 0.000001f) * 0.0001f;
                Dictionary<long, int> cutVertices = new Dictionary<long, int>();
                List<int> before = new List<int>(4), after = new List<int>(4);

                for (int subMesh = 0; subMesh < _triangles.Length; subMesh++) {
                    List<int> triangles = _triangles[subMesh];
                    List<int> newTriangles = new List<int>(triangles.Count);

                    for (int i = 0; i + 2 < triangles.Count; i += 3) {
                        bool hasBefore = false, hasAfter = false;
                        for (int corner = 0; corner < 3; corner++) {
                            int side = GetSide(triangles[i + corner], cutPosition, tolerance);
                            hasBefore |= side < 0;
                            hasAfter |= side > 0;
                        }

                        if (!hasBefore || !hasAfter) {
                            newTriangles.Add(triangles[i]);
                            newTriangles.Add(triangles[i + 1]);
                            newTriangles.Add(triangles[i + 2]);
                            continue;
                        }

                        // The triangle is cut in two shapes, one on each side of the cut, that keep the order of its corners.
                        before.Clear();
                        after.Clear();
                        for (int corner = 0; corner < 3; corner++) {
                            int vertex = triangles[i + corner], nextVertex = triangles[i + (corner + 1) % 3];
                            int side = GetSide(vertex, cutPosition, tolerance), nextSide = GetSide(nextVertex, cutPosition, tolerance);

                            if (side <= 0)
                                before.Add(vertex);
                            if (side >= 0)
                                after.Add(vertex);

                            if (side * nextSide < 0) {
                                int cutVertex = GetCutVertex(vertex, nextVertex, cutPosition, cutVertices);
                                before.Add(cutVertex);
                                after.Add(cutVertex);
                            }
                        }

                        AddTriangles(newTriangles, before);
                        AddTriangles(newTriangles, after);
                    }

                    _triangles[subMesh] = newTriangles;
                }
            }

            private int GetSide(int vertex, float cutPosition, float tolerance) {
                float distance = _lengthPositions[vertex] - cutPosition;
                return distance < -tolerance ? -1 : (distance > tolerance ? 1 : 0);
            }

            /// <summary>
            /// Function that returns the point where the side of a triangle is cut, added to the mesh the first time.
            /// Two triangles that share the side share the point, so the mesh stays closed.
            /// </summary>
            private int GetCutVertex(int a, int b, float cutPosition, Dictionary<long, int> cutVertices) {
                if (a > b)
                    (a, b) = (b, a);

                long key = ((long)a << 32) | (uint)b;
                if (cutVertices.TryGetValue(key, out int cutVertex))
                    return cutVertex;

                float t = (cutPosition - _lengthPositions[a]) / (_lengthPositions[b] - _lengthPositions[a]);

                cutVertex = _vertices.Count;
                _vertices.Add(Vector3.LerpUnclamped(_vertices[a], _vertices[b], t));
                _lengthPositions.Add(cutPosition);
                if (_normals != null)
                    _normals.Add(Vector3.LerpUnclamped(_normals[a], _normals[b], t).normalized);
                if (_tangents != null) {
                    Vector3 tangent = Vector3.LerpUnclamped(_tangents[a], _tangents[b], t).normalized;
                    _tangents.Add(new Vector4(tangent.x, tangent.y, tangent.z, _tangents[a].w));
                }
                if (_colors != null)
                    _colors.Add(Color.LerpUnclamped(_colors[a], _colors[b], t));
                foreach (List<Vector2> uvs in _uvs) {
                    if (uvs != null)
                        uvs.Add(Vector2.LerpUnclamped(uvs[a], uvs[b], t));
                }

                cutVertices.Add(key, cutVertex);
                return cutVertex;
            }

            private static void AddTriangles(List<int> triangles, List<int> shape) {
                for (int i = 1; i + 1 < shape.Count; i++) {
                    triangles.Add(shape[0]);
                    triangles.Add(shape[i]);
                    triangles.Add(shape[i + 1]);
                }
            }

            /// <summary>
            /// Function that makes the mesh : the copy of the stick mesh of the game, with its cuts, skinned on the bones of the rig.
            /// </summary>
            internal Mesh CreateMesh() {
                Mesh mesh = new Mesh();
                if (_vertices.Count > 65535)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

                mesh.SetVertices(_vertices);
                if (_normals != null)
                    mesh.SetNormals(_normals);
                if (_tangents != null)
                    mesh.SetTangents(_tangents);
                if (_colors != null)
                    mesh.SetColors(_colors);
                for (int channel = 0; channel < _uvs.Length; channel++) {
                    if (_uvs[channel] != null)
                        mesh.SetUVs(channel, _uvs[channel]);
                }

                mesh.subMeshCount = _triangles.Length;
                for (int subMesh = 0; subMesh < _triangles.Length; subMesh++)
                    mesh.SetTriangles(_triangles[subMesh], subMesh);

                // Every point gets the weights of the bones of the rig. The bones are not turned when the blade is straight :
                // each one only has to be where its joint is.
                BoneWeight[] boneWeights = new BoneWeight[_vertices.Count];
                float[] weights = new float[_rig.BoneCount];
                for (int i = 0; i < boneWeights.Length; i++) {
                    _rig.GetWeights(_vertices[i], weights);
                    boneWeights[i] = GetBoneWeight(weights);
                }

                Matrix4x4[] bindposes = new Matrix4x4[_rig.BoneCount];
                bindposes[0] = Matrix4x4.identity;
                for (int i = 1; i < bindposes.Length; i++)
                    bindposes[i] = Matrix4x4.Translate(-_rig.JointPositions[i - 1]);

                mesh.boneWeights = boneWeights;
                mesh.bindposes = bindposes;
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
