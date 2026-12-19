using Newtonsoft.Json;
using oomtm450PuckMod_CurvedStick.SystemFunc;
using System;
using System.IO;

namespace oomtm450PuckMod_CurvedStick.Configs {
    /// <summary>
    /// Class containing the configuration from oomtm450_curvedstick_clientconfig.json used for this mod.
    /// </summary>
    public class ClientConfig : IConfig {
        #region Constants
        /// <summary>
        /// Const string, name used when sending the config data to the client.
        /// </summary>
        private const string CONFIG_DATA_NAME = Constants.MOD_NAME + "_clientconfig.json";

        /// <summary>
        /// String, old full path for the config folder.
        /// </summary>
        [JsonIgnore]
        private static readonly string OLD_CONFIG_FOLDER_PATH = Path.Combine(Path.GetFullPath("."));

        /// <summary>
        /// String, old full path for the config file.
        /// </summary>
        [JsonIgnore]
        private static readonly string OLD_CONFIG_PATH = Path.Combine(OLD_CONFIG_FOLDER_PATH, CONFIG_DATA_NAME);

        /// <summary>
        /// String, full path for the config folder.
        /// </summary>
        [JsonIgnore]
        private static readonly string CONFIG_FOLDER_PATH = Path.Combine(Path.GetFullPath("."), "config");

        /// <summary>
        /// String, full path for the config file.
        /// </summary>
        [JsonIgnore]
        private static readonly string CONFIG_PATH = Path.Combine(CONFIG_FOLDER_PATH, CONFIG_DATA_NAME);

        public const int HEEL_MAX = 100;
        public const int HEEL_MIN = HEEL_MAX * -1;

        public const int MIDDLE_MAX = 100;
        public const int MIDDLE_MIN = MIDDLE_MAX * -1;

        public const int TOE_MAX = 100;
        public const int TOE_MIN = TOE_MAX * -1;

        public const int TIP_MAX = 400;
        public const int TIP_MIN = TIP_MAX * -1;

        /// <summary>
        /// Const int, most the blade of the skater stick can be made longer, in percent of its length.
        /// </summary>
        public const int BLADE_LENGTH_MAX = 15;
        public const int BLADE_LENGTH_MIN = 0;

        /// <summary>
        /// Array of float, where the heel, middle, toe and tip joints are along the blade of the curved attacker stick of the assets
        /// (0 is where the blade leaves the shaft, 1 is the end of the blade).
        /// </summary>
        internal static readonly float[] JOINT_POSITIONS = new float[] { 0.198f, 0.369f, 0.615f, 0.897f };

        /// <summary>
        /// Array of float, how much of the turn of each joint (heel, middle, toe, tip) ends up in the bend of the attacker blade.
        /// Measured on the curved attacker stick of the assets. Making the blade longer doesn't change it, nor where the joints are along the blade.
        /// </summary>
        private static readonly float[] SKATER_JOINT_BENDS = new float[] { 1f, 1f, 1.05f, 0.8f };

        /// <summary>
        /// Array of float, same as SKATER_JOINT_BENDS for the goalie stick, which has no tip joint.
        /// </summary>
        private static readonly float[] GOALIE_JOINT_BENDS = new float[] { 1f, 1f, 1f, 0f };

        /// <summary>
        /// Const float, deepest curve allowed on a skater stick, as a part of the length of the blade.
        /// NHL rule 10.1 : the curve can't be more than 3/4 inch (1.9 cm) deep, measured from a straight line going from the heel
        /// to the end of the blade, on a blade that can be 12 1/2 inches (32 cm) long.
        /// </summary>
        public const float SKATER_MAX_CURVE_DEPTH = 1.9f / 32f;

        /// <summary>
        /// Const float, deepest curve allowed on a goalie stick, as a part of the length of the blade.
        /// The NHL doesn't limit or measure the curve of a goalie stick (rule 10.2), so the IIHF rule 10.2 is used :
        /// the curve can't be more than 1.5 cm deep, on a blade that can be 39.5 cm long.
        /// </summary>
        public const float GOALIE_MAX_CURVE_DEPTH = 1.5f / 39.5f;
        #endregion

        #region Properties
        /// <summary>
        /// Bool, true if the info logs must be printed.
        /// </summary>
        public bool LogInfo { get; set; } = true;

        /// <summary>
        /// Int, curve of the heel.
        /// </summary>
        public int HeelCurve { get; set; } = 0;

        /// <summary>
        /// Float, curve of the heel for the rotation.
        /// </summary>
        [JsonIgnore]
        public float HeelCurveF => ((float)HeelCurve) / 1000f;

        /// <summary>
        /// Int, curve of the middle.
        /// </summary>
        public int MiddleCurve { get; set; } = 0;

        /// <summary>
        /// Float, curve of the middle for the rotation.
        /// </summary>
        [JsonIgnore]
        public float MiddleCurveF => ((float)MiddleCurve) / 1000f;

        /// <summary>
        /// Int, curve of the toe.
        /// </summary>
        public int ToeCurve { get; set; } = 0;

        /// <summary>
        /// Float, curve of the toe for the rotation.
        /// </summary>
        [JsonIgnore]
        public float ToeCurveF => ((float)ToeCurve) / 1000f;

        /// <summary>
        /// Int, curve of the tip.
        /// </summary>
        public int TipCurve { get; set; } = 0;

        /// <summary>
        /// Float, curve of the tip for the rotation.
        /// </summary>
        [JsonIgnore]
        public float TipCurveF => ((float)TipCurve) / 1000f;

        /// <summary>
        /// Int, curve of the heel when the stick is a goalie stick.
        /// </summary>
        public int GoalieHeelCurve { get; set; } = 0;

        /// <summary>
        /// Int, curve of the middle when the stick is a goalie stick.
        /// </summary>
        public int GoalieMiddleCurve { get; set; } = 0;

        /// <summary>
        /// Int, curve of the toe when the stick is a goalie stick. A goalie stick has no tip curve.
        /// </summary>
        public int GoalieToeCurve { get; set; } = 0;

        /// <summary>
        /// Int, how much longer the blade of the skater stick is, in percent of its length (0 leaves the blade as it is).
        /// </summary>
        public int BladeLength { get; set; } = BLADE_LENGTH_MIN;

        /// <summary>
        /// Bool, true if the stick has no curve.
        /// </summary>
        [JsonIgnore]
        public bool NoCurve => HeelCurve == 0 && MiddleCurve == 0 && ToeCurve == 0 && TipCurve == 0;
        #endregion

        /// <summary>
        /// Function that serialize the ClientConfig object.
        /// </summary>
        /// <returns>String, serialized ClientConfig.</returns>
        public override string ToString() {
            return JsonConvert.SerializeObject(this, Formatting.Indented);
        }

        /// <summary>
        /// Function that unserialize a ClientConfig.
        /// </summary>
        /// <param name="json">String, JSON that is the serialized ClientConfig.</param>
        /// <returns>ClientConfig, unserialized ClientConfig.</returns>
        internal static ClientConfig SetConfig(string json) {
            return JsonConvert.DeserializeObject<ClientConfig>(json);
        }

        /// <summary>
        /// Function that reads the config file for the mod and create a ClientConfig object with it.
        /// Also creates the file with the default values, if it doesn't exists.
        /// </summary>
        /// <returns>ClientConfig, parsed config.</returns>
        internal static ClientConfig ReadConfig() {
            ClientConfig config;

            try {
                if (!Directory.Exists(CONFIG_FOLDER_PATH))
                    Directory.CreateDirectory(CONFIG_FOLDER_PATH);

                if (File.Exists(CONFIG_PATH)) {
                    string configFileContent = File.ReadAllText(CONFIG_PATH);
                    config = SetConfig(configFileContent);
                    Logging.Log($"Client config read.", config, true);
                }
                else if (File.Exists(OLD_CONFIG_PATH)) {
                    string configFileContent = File.ReadAllText(OLD_CONFIG_PATH);
                    config = SetConfig(configFileContent);
                    Logging.Log($"Old client config read.", config, true);
                }
                else
                    config = new ClientConfig();

                config.Save();

                return config;
            }
            catch (Exception ex) {
                Logging.LogError($"Can't read the server config file/folder. (Permission error ?)\n{ex}");
            }

            return new ClientConfig();
        }

        internal void Save() {
            if (string.IsNullOrEmpty(CONFIG_PATH)) {
                Logging.LogError($"Can't write the client config file. ({nameof(CONFIG_PATH)} null or empty)");
                return;
            }

            try {
                if (!Directory.Exists(CONFIG_FOLDER_PATH))
                    Directory.CreateDirectory(CONFIG_FOLDER_PATH);

                File.WriteAllText(CONFIG_PATH, ToString());
            }
            catch (Exception ex) {
                Logging.LogError($"Can't write the client config file. (Permission error ?)\n{ex}");
            }

            Logging.Log($"Wrote client config : {ToString()}", this, true);
        }

        /// <summary>
        /// Function that returns the curve to use when the stick is a goalie stick : the goalie heel, middle and toe curves
        /// as the heel, middle and toe curves, and no tip curve, lowered if the curve is deeper than what is allowed for a goalie stick.
        /// The values of the config are not changed.
        /// </summary>
        /// <returns>ClientConfig, copy of the config with the curve of the goalie stick.</returns>
        internal ClientConfig GetGoalieCurve() {
            return GetGoalieCurve(out _);
        }

        /// <summary>
        /// Function that returns the curve to use when the stick is a goalie stick (see GetGoalieCurve).
        /// </summary>
        /// <param name="curveLowered">Bool, true if the values were lowered together because the curve was deeper than the limit.</param>
        /// <returns>ClientConfig, copy of the config with the curve of the goalie stick.</returns>
        private ClientConfig GetGoalieCurve(out bool curveLowered) {
            ClientConfig goalieCurve = new ClientConfig {
                LogInfo = LogInfo,
                HeelCurve = GoalieHeelCurve,
                MiddleCurve = GoalieMiddleCurve,
                ToeCurve = GoalieToeCurve,
                TipCurve = 0,
            };

            goalieCurve.CheckJointValues();
            curveLowered = goalieCurve.LimitCurveDepth(GOALIE_JOINT_BENDS, GOALIE_MAX_CURVE_DEPTH);
            return goalieCurve;
        }

        /// <summary>
        /// Function that brings the goalie curve within what is allowed for a goalie stick : each value within its minimum and maximum,
        /// then the whole curve not deeper than the limit of a goalie stick.
        /// </summary>
        /// <returns>Bool, true if the values were lowered together because the curve was deeper than the limit of a goalie stick.</returns>
        internal bool CheckGoalieCurveValues() {
            ClientConfig goalieCurve = GetGoalieCurve(out bool curveLowered);
            GoalieHeelCurve = goalieCurve.HeelCurve;
            GoalieMiddleCurve = goalieCurve.MiddleCurve;
            GoalieToeCurve = goalieCurve.ToeCurve;
            return curveLowered;
        }

        /// <summary>
        /// Function that estimates how deep a curve is, as a part of the length of the blade, the way a referee measures it :
        /// the biggest distance between the blade and a straight line going from the heel to the end of the blade.
        /// The blade is taken as straight pieces that turn at each joint.
        /// </summary>
        /// <param name="curveValues">Array of int, curve of the heel, middle, toe and tip.</param>
        /// <param name="jointBends">Array of float, how much of the turn of each joint ends up in the bend of the blade.</param>
        /// <returns>Float, depth of the curve divided by the length of the blade.</returns>
        internal static float GetCurveDepth(int[] curveValues, float[] jointBends) {
            // Corners of the blade, seen from above : where it leaves the shaft, the joints, then its end.
            double[] x = new double[JOINT_POSITIONS.Length + 2], y = new double[JOINT_POSITIONS.Length + 2];
            double angle = 0d, previousPosition = 0d;
            for (int i = 0; i <= JOINT_POSITIONS.Length; i++) {
                double position = i < JOINT_POSITIONS.Length ? JOINT_POSITIONS[i] : 1d;
                x[i + 1] = x[i] + (position - previousPosition) * Math.Cos(angle);
                y[i + 1] = y[i] + (position - previousPosition) * Math.Sin(angle);
                previousPosition = position;

                // Same turn as the one given to the bones of the stick for the curve value.
                if (i < JOINT_POSITIONS.Length)
                    angle += jointBends[i] * 2d * Math.Atan(curveValues[i] / 1000d);
            }

            int end = x.Length - 1;
            double lineLength = Math.Sqrt(x[end] * x[end] + y[end] * y[end]);
            if (lineLength <= 0d)
                return 0f;

            double depth = 0d;
            for (int i = 1; i < end; i++)
                depth = Math.Max(depth, Math.Abs(x[end] * y[i] - x[i] * y[end]) / lineLength);

            return (float)depth;
        }

        /// <summary>
        /// Function that lowers all the curve values together, keeping the shape of the curve, if the curve is deeper than allowed.
        /// </summary>
        /// <param name="jointBends">Array of float, how much of the turn of each joint ends up in the bend of the blade.</param>
        /// <param name="maxDepth">Float, deepest curve allowed, as a part of the length of the blade.</param>
        /// <returns>Bool, true if the curve was lowered.</returns>
        private bool LimitCurveDepth(float[] jointBends, float maxDepth) {
            int[] curveValues = new int[] { HeelCurve, MiddleCurve, ToeCurve, TipCurve };
            if (GetCurveDepth(curveValues, jointBends) <= maxDepth)
                return false;

            // Biggest part of the curve that is not too deep.
            int[] loweredValues = new int[curveValues.Length];
            double min = 0d, max = 1d;
            for (int step = 0; step < 24; step++) {
                double scale = (min + max) / 2d;
                for (int i = 0; i < curveValues.Length; i++)
                    loweredValues[i] = (int)(curveValues[i] * scale);

                if (GetCurveDepth(loweredValues, jointBends) <= maxDepth)
                    min = scale;
                else
                    max = scale;
            }

            for (int i = 0; i < curveValues.Length; i++)
                loweredValues[i] = (int)(curveValues[i] * min);

            HeelCurve = loweredValues[0];
            MiddleCurve = loweredValues[1];
            ToeCurve = loweredValues[2];
            TipCurve = loweredValues[3];
            return true;
        }

        /// <summary>
        /// Function that brings the curve within what is allowed for a skater stick : each value within its minimum and maximum
        /// (the length of the blade too), then the whole curve not deeper than the NHL limit.
        /// </summary>
        /// <returns>Bool, true if the values were lowered together because the curve was deeper than the NHL limit.</returns>
        internal bool CheckCurveValues() {
            BladeLength = Math.Max(BLADE_LENGTH_MIN, Math.Min(BLADE_LENGTH_MAX, BladeLength));
            CheckJointValues();
            return LimitCurveDepth(SKATER_JOINT_BENDS, SKATER_MAX_CURVE_DEPTH);
        }

        private void CheckJointValues() {
            if (HeelCurve > HEEL_MAX)
                HeelCurve = HEEL_MAX;
            else if (HeelCurve < HEEL_MIN)
                HeelCurve = HEEL_MIN;

            if (MiddleCurve > MIDDLE_MAX)
                MiddleCurve = MIDDLE_MAX;
            else if (MiddleCurve < MIDDLE_MIN)
                MiddleCurve = MIDDLE_MIN;

            if (ToeCurve > TOE_MAX)
                ToeCurve = TOE_MAX;
            else if (ToeCurve < TOE_MIN)
                ToeCurve = TOE_MIN;

            if (TipCurve > TIP_MAX)
                TipCurve = TIP_MAX;
            else if (TipCurve < TIP_MIN)
                TipCurve = TIP_MIN;
        }
    }
}
