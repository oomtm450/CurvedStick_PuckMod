using HarmonyLib;
using oomtm450PuckMod_CurvedStick.Configs;
using oomtm450PuckMod_CurvedStick.SystemFunc;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using Unity.Netcode;
using UnityEngine;

namespace oomtm450PuckMod_CurvedStick {
    /// <summary>
    /// Class containing the main code for the CurvedStick patch.
    /// </summary>
    public partial class CurvedStick : IPuckPlugin {
        #region Constants
        /// <summary>
        /// Const string, version of the mod.
        /// </summary>
        private const string MOD_VERSION = "0.5.0DEV6";

        /// <summary>
        /// List of string, last released versions of the mod.
        /// </summary>
        private static readonly ReadOnlyCollection<string> OLD_MOD_VERSIONS = new ReadOnlyCollection<string>(new List<string> {
            "0.1.0",
            "0.2.0",
            "0.2.1",
            "0.3.0",
            "0.3.1",
            "0.3.2",
            "0.3.3",
            "0.3.4",
            "0.3.4a",
            "0.3.5",
            "0.3.6",
            "0.3.6a",
            "0.4.0",
            "0.4.1",
            "0.4.2",
            "0.4.2a",
            "0.4.2b",
            "0.5.0DEV",
            "0.5.0DEV2",
            "0.5.0DEV3",
            "0.5.0DEV4",
            "0.5.0DEV5",
        });

        private const string ASK_SERVER_FOR_DATA = Constants.MOD_NAME + "ASKDATA";

        /// <summary>
        /// Const string, end of the chat messages about the blade length when the server doesn't allow a longer blade.
        /// </summary>
        private const string BLADE_LENGTH_NOT_ALLOWED_MESSAGE = ", but this server doesn't allow a longer blade.";

        /// <summary>
        /// Const int, number of bytes of text (UTF-8) that fit in a chat message of the game (ChatMessage.Content is a FixedString512Bytes).
        /// The game cuts the rest without a warning.
        /// </summary>
        private const int MAX_CHAT_MESSAGE_BYTES = 509;

        /// <summary>
        /// Array of string, names of the joints of the curve, as used in the chat commands (/heelcurve, /middlecurve, /toecurve, /tipcurve).
        /// </summary>
        private static readonly string[] CURVE_JOINT_NAMES = new string[] { "heel", "middle", "toe", "tip" };

        /// <summary>
        /// Const int, index of the tip in CURVE_JOINT_NAMES. The goalie stick has no tip curve.
        /// </summary>
        private const int TIP_JOINT_INDEX = 3;

        private static string HELP_MESSAGE { get; } = $"Curve stick commands:\n<b>/curve</b> - Adjust all curve values heel, middle, toe and tip ({Configs.ClientConfig.HEEL_MIN}-{Configs.ClientConfig.HEEL_MAX} {Configs.ClientConfig.MIDDLE_MIN}-{Configs.ClientConfig.MIDDLE_MAX} {Configs.ClientConfig.TOE_MIN}-{Configs.ClientConfig.TOE_MAX} {Configs.ClientConfig.TIP_MIN}-{Configs.ClientConfig.TIP_MAX})\n<b>/resetcurve</b> - Reset all curve values\n<b>/heelcurve</b> - Adjust the curve on the heel ({Configs.ClientConfig.HEEL_MIN}-{Configs.ClientConfig.HEEL_MAX})\n<b>/middlecurve</b> - Adjust the curve on the middle ({Configs.ClientConfig.MIDDLE_MIN}-{Configs.ClientConfig.MIDDLE_MAX})\n<b>/toecurve</b> - Adjust the curve on the toe ({Configs.ClientConfig.TOE_MIN}-{Configs.ClientConfig.TOE_MAX})\n<b>/tipcurve</b> - Adjust the curve on the tip ({Configs.ClientConfig.TIP_MIN}-{Configs.ClientConfig.TIP_MAX})\n<b>/bladelength</b> - Adjust how much longer the skater blade is, in % ({Configs.ClientConfig.BLADE_LENGTH_MIN}-{Configs.ClientConfig.BLADE_LENGTH_MAX}), if the server allows it\nThe whole curve can't be deeper than the NHL limit (3/4 inch), the values are lowered together when it is.\nAs a goalie, the commands change the curve of the goalie stick, which is saved apart from the skater one. It has no tip curve and a lower limit (1.5 cm).\n";

        private const ulong REPLAY_PLAYER_OFFSET = 1337UL;

        /// <summary>
        /// Const string, prefix of the name of the meshes created by the mod.
        /// </summary>
        private const string CURVED_STICK_MESH_NAME_PREFIX = "curvedStickMesh_";

        /// <summary>
        /// Const string, prefix of the name of the blade collider meshes baked by the mod (server-side).
        /// Only meshes with this prefix are ever destroyed by the mod.
        /// </summary>
        private const string CURVED_STICK_COLLIDER_MESH_NAME_PREFIX = "curvedStickColliderMesh_";

        /// <summary>
        /// Const int, number of slices the curved blade is cut in along its length for its collision (server-side).
        /// More slices follow the curve closer, with more colliders per stick.
        /// </summary>
        private const int CURVED_STICK_COLLIDER_SLICE_COUNT = 8;

        /// <summary>
        /// Const int, number of triangles a slice of the curved blade needs to get a collider of its own.
        /// </summary>
        private const int CURVED_STICK_COLLIDER_SLICE_MIN_TRIANGLES = 4;

        /// <summary>
        /// Const string, prefix of the name of the skinned blade tape meshes created by the mod (client-side).
        /// Must not start with the prefix of the stick meshes, the tape would be mistaken for the stick.
        /// </summary>
        private const string CURVED_STICK_TAPE_MESH_NAME_PREFIX = "curvedStickTapeMesh_";

        /// <summary>
        /// Const string, tag used by the game for the blade colliders of a stick.
        /// </summary>
        private const string STICK_BLADE_TAG = "Stick Blade";

        /// <summary>
        /// Const string, name of the GameObject created by the mod to render the curved blade tape.
        /// </summary>
        private const string CURVED_TAPE_NAME = Constants.MOD_NAME + "_bladetape";

        /// <summary>
        /// Const string, name of the GameObject created by the mod to render the curved stick.
        /// </summary>
        private const string CURVED_STICK_NAME = Constants.MOD_NAME + "_stick";

        /// <summary>
        /// Const double, maximum time in milliseconds used per frame to make the skinned copy of a blade tape mesh.
        /// </summary>
        private const double MAX_TAPE_SKINNING_MILLISECONDS_PER_FRAME = 1.5d;

        /// <summary>
        /// Const int, number of frames between two checks that the renderers of the game replaced by the mod are still hidden. (client-side)
        /// </summary>
        private const int GAME_RENDERERS_CHECK_FRAMES = 30;
        #endregion

        #region Fields/Properties
        /// <summary>
        /// Harmony, harmony instance to patch the Puck's code.
        /// </summary>
        private static readonly Harmony _harmony = new Harmony(Constants.MOD_NAME);

        /// <summary>
        /// Configs.ServerConfig, config set and sent by the server.
        /// </summary>
        private static Configs.ServerConfig ServerConfig { get; set; } = new Configs.ServerConfig();

        /// <summary>
        /// Configs.ServerConfig, config set by the client.
        /// </summary>
        private static Configs.ClientConfig ClientConfig { get; set; } = new Configs.ClientConfig();

        private static CurvedStickAsset _curvedStickAsset = null;

        /// <summary>
        /// ChatManager, cached instance of the ChatManager of the game.
        /// </summary>
        private static ChatManager _chatManager = null;

        /// <summary>
        /// HashSet of string, errors that were already logged by LogErrorOnce.
        /// </summary>
        private static readonly HashSet<string> _loggedErrors = new HashSet<string>();

        private static readonly LockDictionary<ulong, Configs.ClientConfig> _playersCurve = new LockDictionary<ulong, Configs.ClientConfig>();

        #region Client-Side
        private static DateTime _lastDateTimeAskStartupData = DateTime.MinValue;

        private static bool _hasRegisteredWithNamedMessageHandler = false;

        private static bool _serverHasResponded = false;

        /// <summary>
        /// Int, number of time client asked the server for startup data.
        /// </summary>
        private static int _askServerForStartupDataCount = 0;

        /// <summary>
        /// Dictionary of Mesh, Mesh and Mesh, skinned copies made by the mod (value) of the blade tape meshes wound by the game (key Mesh),
        /// for each curved stick mesh they are skinned on (key Value) : the skater sticks have a mesh per blade length.
        /// </summary>
        private static readonly Dictionary<KeyValuePair<Mesh, Mesh>, Mesh> _curvedTapeMeshes = new Dictionary<KeyValuePair<Mesh, Mesh>, Mesh>();

        /// <summary>
        /// List of GameObject, GameObjects added by the mod to the sticks to render the curved stick and the curved blade tape.
        /// Each one is the child of the renderer of the game that it replaces.
        /// </summary>
        private static readonly List<GameObject> _createdGameObjects = new List<GameObject>();

        /// <summary>
        /// Dictionary of Mesh and Mesh, skinned copies (value) of the goalie stick meshes of the game (key) that are shared by all the curved goalie sticks.
        /// </summary>
        private static readonly Dictionary<Mesh, Mesh> _sharedMeshes = new Dictionary<Mesh, Mesh>();

        /// <summary>
        /// Dictionary of Mesh, int and Mesh, copies (value) of the meshes of the assets of the mod (key Mesh) with the blade made longer
        /// (key int, in percent), that are shared by all the curved skater sticks that have that blade length.
        /// </summary>
        private static readonly Dictionary<KeyValuePair<Mesh, int>, Mesh> _sharedBladeLengthMeshes = new Dictionary<KeyValuePair<Mesh, int>, Mesh>();

        /// <summary>
        /// Dictionary of Mesh and StickSkin, skinning data of the curved stick meshes (skater and goalie), used to skin the blade tapes.
        /// </summary>
        private static readonly Dictionary<Mesh, StickSkin> _stickSkins = new Dictionary<Mesh, StickSkin>();

        /// <summary>
        /// Dictionary of Mesh, Mesh and list of MeshFilter and SkinnedMeshRenderer, blade tape meshes wound by the game (key Mesh) that are being
        /// copied for a curved stick mesh (key Value), with the blade tape and the curved stick renderer of the sticks that are waiting for the copy (value).
        /// </summary>
        private static readonly Dictionary<KeyValuePair<Mesh, Mesh>, List<KeyValuePair<MeshFilter, SkinnedMeshRenderer>>> _pendingTapeMeshes = new Dictionary<KeyValuePair<Mesh, Mesh>, List<KeyValuePair<MeshFilter, SkinnedMeshRenderer>>>();

        /// <summary>
        /// Int, number of frames since the renderers of the game replaced by the mod were last checked.
        /// </summary>
        private static int _clientFrameCounter = 0;

        /// <summary>
        /// Bool, true if the client asked to be warned because of versionning problems.
        /// </summary>
        private static bool _askForModOutOfDateWarning = false;

        /// <summary>
        /// Bool, true if the client needs to notify the user that the server is running an out of date version of the mod.
        /// </summary>
        private static bool _addServerModVersionOutOfDateMessage = false;
        #endregion

        #region Server-Side
        private static bool _updateAllSticksForReplay = false;
        private static readonly LockList<ulong> _sticksToUpdate = new LockList<ulong>();

        private static int _frameCounter = 0;

        /// <summary>
        /// LockDictionary of ulong and DateTime, last time a mod out of date message was sent to a client (ulong clientId).
        /// </summary>
        private static readonly LockDictionary<ulong, DateTime> _sentOutOfDateMessage = new LockDictionary<ulong, DateTime>();
        #endregion
        #endregion

        /// <summary>
        /// Class that patches the Update event from PhysicsManager.
        /// </summary>
        [HarmonyPatch(typeof(PhysicsManager), "Update")]
        public class PhysicsManager_Update_Patch {
            [HarmonyPrefix]
            public static bool Prefix() {
                if (!ServerFunc.IsDedicatedServer())
                    return true;

                try {
                    if (_updateAllSticksForReplay) {
                        _updateAllSticksForReplay = false;

                        foreach (Player player in PlayerRegistry.GetReplayPlayers().ToList()) {
                            Configs.ClientConfig playerCurve;
                            PlayerHandedness handedness;
                            try {
                                playerCurve = _playersCurve[player.OwnerClientId - REPLAY_PLAYER_OFFSET];
                                Player realPlayer = PlayerRegistry.GetPlayerByClientId(player.OwnerClientId - REPLAY_PLAYER_OFFSET);
                                if (!realPlayer)
                                    continue;

                                handedness = realPlayer.Handedness;
                            }
                            catch (KeyNotFoundException) {
                                continue;
                            }
                            catch (NullReferenceException) {
                                continue;
                            }

                            SetCurvedStick(player, playerCurve, handedness);
                        }

                        NetworkCommunication.SendDataToAll(nameof(SetCurvedStick) + "ALLREPLAY", "1", Constants.FROM_SERVER_TO_CLIENT, ServerConfig);
                    }
                    else {
                        if (++_frameCounter % 8 == 0) { // Check and send sticks update every x frames.
                            _frameCounter = 0;
                            // Taken in one step : the sticks are added from the threads of the timers (UpdateStickTimerCallback),
                            // one added between a copy and a clear would never be updated.
                            List<ulong> sticksToUpdate = _sticksToUpdate.TakeAll();

                            StringBuilder dataToSend = new StringBuilder();
                            foreach (ulong clientId in sticksToUpdate) {
                                Player player = PlayerRegistry.GetPlayerByClientId(clientId);
                                if (player == null || !player)
                                    continue;

                                Configs.ClientConfig playerCurve;
                                try {
                                    playerCurve = _playersCurve[clientId];
                                }
                                catch (KeyNotFoundException) {
                                    continue;
                                }

                                SetCurvedStick(player, playerCurve);
                                dataToSend.Append($"{clientId};{FormatCurveStickForCommunication(playerCurve)}!");
                            }

                            string dataToSendStr = dataToSend.ToString();
                            if (!string.IsNullOrEmpty(dataToSendStr))
                                NetworkCommunication.SendDataToAll(nameof(SetCurvedStick) + "ALL", dataToSendStr.Substring(0, dataToSendStr.Length - 1), Constants.FROM_SERVER_TO_CLIENT, ServerConfig);
                        }
                    }
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(PhysicsManager_Update_Patch)} Prefix().\n{ex}");
                }

                return true;
            }
        }

        /// <summary>
        /// Class that patches the Server_SpawnStick event from Player.
        /// </summary>
        [HarmonyPatch(typeof(Player), nameof(Player.Server_SpawnStick))]
        public static class Player_Server_SpawnStick_Patch {
            [HarmonyPostfix]
            public static void Postfix(Player __instance, Vector3 position, Quaternion rotation, PlayerRole role) {
                if (!ServerFunc.IsDedicatedServer())
                    return;

                try {
                    new Timer(UpdateStickTimerCallback, __instance.OwnerClientId, 150, Timeout.Infinite);
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(Player_Server_SpawnStick_Patch)} Postfix().\n{ex}");
                }
            }
        }

        /// <summary>
        /// Class that patches the Update event from PhysicsManager.
        /// </summary>
        [HarmonyPatch(typeof(PhysicsManager), "Update")]
        public class PhysicsManager_Update_ClientPatch { // TODO : Check for better function for this.
            [HarmonyPostfix]
            public static void Postfix() {
                // If this is the server, do not use the patch.
                if (ServerFunc.IsDedicatedServer() || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsConnectedClient)
                    return;

                try {
                    if (++_clientFrameCounter >= GAME_RENDERERS_CHECK_FRAMES) {
                        _clientFrameCounter = 0;
                        CheckGameRenderersHidden();
                    }

                    if (!_hasRegisteredWithNamedMessageHandler || !_serverHasResponded) {
                        NetworkManager.Singleton.CustomMessagingManager.RegisterNamedMessageHandler(Constants.FROM_SERVER_TO_CLIENT, ReceiveData);
                        _hasRegisteredWithNamedMessageHandler = true;

                        DateTime now = DateTime.UtcNow;
                        if (_lastDateTimeAskStartupData + TimeSpan.FromSeconds(5) < now && _askServerForStartupDataCount++ < 12) {
                            _lastDateTimeAskStartupData = now;
                            NetworkCommunication.SendData(ASK_SERVER_FOR_DATA, "1", NetworkManager.ServerClientId, Constants.FROM_CLIENT_TO_SERVER, ClientConfig);
                            SendNewCurvedStickValues();
                        }
                    }
                    else if (_askForModOutOfDateWarning) {
                        _askForModOutOfDateWarning = false;
                        NetworkCommunication.SendData(Constants.MOD_NAME + "_modoutofdate", "1", NetworkManager.ServerClientId, Constants.FROM_CLIENT_TO_SERVER, ClientConfig);
                    }
                    else if (_addServerModVersionOutOfDateMessage) {
                        _addServerModVersionOutOfDateMessage = false;
                        AddClientChatMessage($"Server's {Constants.WORKSHOP_MOD_NAME} mod is out of date. Some functionalities might not work properly.");
                    }
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(PhysicsManager_Update_ClientPatch)} Postfix().\n{ex}");
                }
            }
        }

        /// <summary>
        /// Class that patches the Client_SendChatMessage event from ChatManager.
        /// </summary>
        [HarmonyPatch(typeof(ChatManager), "Client_SendChatMessage")]
        public class ChatManager_Client_SendChatMessage_Patch {
            [HarmonyPrefix]
            public static bool Prefix(string content, bool isQuickChat, bool isTeamChat) {
                try {
                    // If this is the server, do not use the patch.
                    if (ServerFunc.IsDedicatedServer())
                        return true;

                    if (content.StartsWith(@"/")) {
                        content = content.ToLowerInvariant();

                        bool changeCurve = false;

                        // A goalie changes the curve of the goalie stick, which is saved apart from the one of the skater stick.
                        bool isGoalie = IsLocalPlayerGoalie();
                        if ((content.StartsWith(@"/curve") && !content.StartsWith(@"/curvehelp")) || content.StartsWith(@"/resetcurve")) {
                            if (content.StartsWith(@"/resetcurve"))
                                content += "0 0 0 0";

                            content = content.Replace("/resetcurve", "").Replace(@"/curve", "").Trim();

                            if (string.IsNullOrEmpty(content)) {
                                AddClientChatMessage($"The {(isGoalie ? "goalie " : "")}curve is {FormatCurveStickForChat(ClientConfig, isGoalie)}");
                                return false;
                            }
                            else {
                                string[] splittedMessageCurve = content.Split(' ');
                                for (int i = 0; i < splittedMessageCurve.Length && i < CURVE_JOINT_NAMES.Length; i++) {
                                    if (!int.TryParse(splittedMessageCurve[i], out int curveValue))
                                        continue;

                                    if (SetClientCurveValue(i, curveValue, isGoalie))
                                        changeCurve = true;
                                }
                            }
                        }
                        else if (content.StartsWith(@"/bladelength")) {
                            content = content.Replace(@"/bladelength", "").Trim().TrimEnd('%').Trim();

                            if (string.IsNullOrEmpty(content)) {
                                AddClientChatMessage($"The blade of the skater stick is {ClientConfig.BladeLength}% longer{(ServerConfig.AllowBladeLength ? "" : BLADE_LENGTH_NOT_ALLOWED_MESSAGE)}");
                                return false;
                            }

                            if (int.TryParse(content, out int bladeLength)) {
                                // The value is saved and sent even if the server doesn't allow a longer blade : the server is the one
                                // that leaves it out, and the value is there for the servers that allow it.
                                ClientConfig.BladeLength = Math.Max(Configs.ClientConfig.BLADE_LENGTH_MIN, Math.Min(Configs.ClientConfig.BLADE_LENGTH_MAX, bladeLength));
                                changeCurve = true;

                                if (!ServerConfig.AllowBladeLength)
                                    AddClientChatMessage($"The blade length is saved as {ClientConfig.BladeLength}%{BLADE_LENGTH_NOT_ALLOWED_MESSAGE}");
                            }
                        }
                        else {
                            for (int i = 0; i < CURVE_JOINT_NAMES.Length; i++) {
                                string command = $"/{CURVE_JOINT_NAMES[i]}curve";
                                if (!content.StartsWith(command))
                                    continue;

                                content = content.Replace(command, "").Trim();

                                if (isGoalie && i == TIP_JOINT_INDEX) {
                                    AddClientChatMessage("The goalie stick has no tip curve.");
                                    return false;
                                }

                                if (string.IsNullOrEmpty(content)) {
                                    AddClientChatMessage($"The {(isGoalie ? "goalie " : "")}{CURVE_JOINT_NAMES[i]} curve is {GetClientCurveValue(i, isGoalie)}");
                                    return false;
                                }

                                if (int.TryParse(content, out int curveValue) && SetClientCurveValue(i, curveValue, isGoalie))
                                    changeCurve = true;

                                break;
                            }
                        }

                        if (content.StartsWith(@"/curvehelp")) {
                            AddClientChatMessage(HELP_MESSAGE);
                            return false;
                        }

                        if (changeCurve) {
                            SendNewCurvedStickValues();
                            return false;
                        }
                    }
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(ChatManager_Client_SendChatMessage_Patch)} Prefix().\n{ex}");
                }

                return true;
            }

            [HarmonyPostfix]
            public static void Postfix(string content, bool isQuickChat, bool isTeamChat) {
                try {
                    // If this is the server, do not use the patch.
                    if (ServerFunc.IsDedicatedServer())
                        return;

                    if (content.StartsWith(@"/")) {
                        content = content.ToLowerInvariant();

                        if (content == @"/help")
                            AddClientChatMessage(HELP_MESSAGE);
                    }
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(ChatManager_Client_SendChatMessage_Patch)} Postfix().\n{ex}");
                }
            }
        }

        /// <summary>
        /// Class that patches the Server_SetGameState event from GameManager.
        /// </summary>
        [HarmonyPatch(typeof(GameManager), nameof(GameManager.Server_SetGameState))]
        public class GameManager_Server_SetGameState_Patch {
            [HarmonyPostfix]
            public static void Postfix(GamePhase? phase, int? tick, int? period, int? blueScore, int? redScore, bool? isOvertime) {
                try {
                    // If this is not the server, do not use the patch.
                    if (!ServerFunc.IsDedicatedServer())
                        return;

                    if (phase != GamePhase.PreGame)
                        return;

                    _sentOutOfDateMessage.Clear();
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(GameManager_Server_SetGameState_Patch)} Postfix().\n{ex}");
                }
            }
        }

        /// <summary>
        /// Class that patches the OnDestroy method from StickMesh, so a stick frees the skin material
        /// the game made for it.
        /// The game's own OnDestroy reads stickMeshRenderer.material, which hands back a fresh copy
        /// instead of the material SwapMaterial put there, so it destroys that copy and the real one stays
        /// behind: one material per stick spawn. The game's method still runs after this.
        /// The curved stick renderer shares the same material objects (StickMesh_SetSkinID_Patch), so they are freed once, here.
        /// Meshes are left alone: the curved meshes are shared between sticks and freed in OnDisable.
        /// </summary>
        [HarmonyPatch(typeof(StickMesh), "OnDestroy")]
        public class StickMesh_OnDestroy_Patch {
            [HarmonyPrefix]
            public static void Prefix(StickMesh __instance) {
                try {
                    foreach (MeshRenderer meshRenderer in __instance.GetComponentsInChildren<MeshRenderer>(true))
                        RendererUtils_SwapMaterial_Patch.FreeMaterial(meshRenderer);
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(StickMesh_OnDestroy_Patch)} Prefix().\n{ex}");
                }
            }
        }

        /// <summary>
        /// Class that patches RendererUtils.SwapMaterial, which the game uses to give a stick its skin.
        /// The game's version reads renderer.materials, which copies the material already in the slot, then
        /// destroys that fresh copy instead of the material it replaces. So every time a stick's skin is set
        /// again, the previous material stays behind.
        /// The game's method is left to run as is. This only remembers the material it made for each renderer,
        /// and frees the one from the previous swap. StickMesh_OnDestroy_Patch frees the last one.
        /// </summary>
        [HarmonyPatch(typeof(RendererUtils), nameof(RendererUtils.SwapMaterial))]
        public class RendererUtils_SwapMaterial_Patch {
            private const int PRUNE_THRESHOLD = 64;

            /// <summary>
            /// The material the game's SwapMaterial last made for each renderer.
            /// </summary>
            private static readonly Dictionary<MeshRenderer, Material> _swappedMaterials = new Dictionary<MeshRenderer, Material>();

            [HarmonyPostfix]
            public static void Postfix(MeshRenderer meshRenderer) {
                try {
                    if (!meshRenderer)
                        return;

                    // Read with sharedMaterial: material would make another copy.
                    Material current = meshRenderer.sharedMaterial;

                    if (_swappedMaterials.TryGetValue(meshRenderer, out Material previous)) {
                        if (previous && previous != current)
                            UnityEngine.Object.Destroy(previous);
                    }
                    else
                        FreeDestroyedRenderers();

                    if (current)
                        _swappedMaterials[meshRenderer] = current;
                    else
                        _swappedMaterials.Remove(meshRenderer);
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(RendererUtils_SwapMaterial_Patch)} Postfix().\n{ex}");
                }
            }

            /// <summary>
            /// Frees the material the game's SwapMaterial last made for the given renderer, if any.
            /// </summary>
            internal static void FreeMaterial(MeshRenderer meshRenderer) {
                if (!meshRenderer || !_swappedMaterials.TryGetValue(meshRenderer, out Material material))
                    return;

                _swappedMaterials.Remove(meshRenderer);
                if (material)
                    UnityEngine.Object.Destroy(material);
            }

            /// <summary>
            /// Forgets every material without destroying it, as live sticks still use them.
            /// Used when the mod is disabled.
            /// </summary>
            internal static void Clear() {
                _swappedMaterials.Clear();
            }

            // Renderers destroyed without StickMesh.OnDestroy running (never active, or not under a StickMesh):
            // free their materials the next time a new renderer gets one, so the list cannot grow without end.
            private static void FreeDestroyedRenderers() {
                if (_swappedMaterials.Count < PRUNE_THRESHOLD)
                    return;

                List<MeshRenderer> gone = new List<MeshRenderer>();
                foreach (KeyValuePair<MeshRenderer, Material> pair in _swappedMaterials) {
                    if (pair.Key)
                        continue;

                    gone.Add(pair.Key);
                    if (pair.Value)
                        UnityEngine.Object.Destroy(pair.Value);
                }

                foreach (MeshRenderer key in gone)
                    _swappedMaterials.Remove(key);
            }
        }

        /// <summary>
        /// Class that patches the SetSkinID event from StickMesh.
        /// Used to give the material set by the game to the curved stick of the mod.
        /// </summary>
        [HarmonyPatch(typeof(StickMesh), nameof(StickMesh.SetSkinID))]
        public class StickMesh_SetSkinID_Patch {
            [HarmonyPostfix]
            public static void Postfix(StickMesh __instance) {
                // If this is the server, do not use the patch.
                if (ServerFunc.IsDedicatedServer())
                    return;

                try {
                    GameObject stickGameObject = GetStickGameObject(__instance.gameObject);
                    if (!stickGameObject)
                        return;

                    // Nothing to do if the stick has not been curved by the mod yet.
                    SkinnedMeshRenderer curvedStickRenderer = GetCurvedStickRenderer(stickGameObject);
                    MeshRenderer stickMeshRenderer = stickGameObject.GetComponent<MeshRenderer>();
                    if (curvedStickRenderer && stickMeshRenderer) {
                        curvedStickRenderer.sharedMaterials = stickMeshRenderer.sharedMaterials;
                        SetGameRendererHidden(stickMeshRenderer, true);
                    }
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(StickMesh_SetSkinID_Patch)} Postfix().\n{ex}");
                }
            }
        }

        /// <summary>
        /// Class that patches the SetBladeTapeID event from StickMesh.
        /// Used to give the tape just wound by the game to the curved blade tape of the mod.
        /// </summary>
        [HarmonyPatch(typeof(StickMesh), nameof(StickMesh.SetBladeTapeID))]
        public class StickMesh_SetBladeTapeID_Patch {
            [HarmonyPostfix]
            public static void Postfix(StickMesh __instance) {
                // If this is the server, do not use the patch.
                if (ServerFunc.IsDedicatedServer())
                    return;

                try {
                    // Nothing to do if the stick has not been curved by the mod yet.
                    MeshFilter tapeMeshFilter = GetBladeTapeMeshFilter(__instance.gameObject);
                    if (!tapeMeshFilter || !tapeMeshFilter.transform.Find(CURVED_TAPE_NAME))
                        return;

                    GameObject stickGameObject = GetStickGameObject(__instance.gameObject);
                    if (!stickGameObject)
                        return;

                    SetCurvedTapeClient(tapeMeshFilter, GetCurvedStickRenderer(stickGameObject));
                }
                catch (Exception ex) {
                    Logging.LogError($"Error in {nameof(StickMesh_SetBladeTapeID_Patch)} Postfix().\n{ex}");
                }
            }
        }

        /// <summary>
        /// Method called when the game state has changed.
        /// Used on the server-side to update the sticks of the replay players when a replay starts.
        /// </summary>
        /// <param name="message">GameStateChanged, content of the event.</param>
        public static void Event_OnGameStateChanged(GameStateChanged message) {
            if (!ServerFunc.IsDedicatedServer())
                return;

            try {
                GameState oldGameState = message.OldGameState;
                GameState newGameState = message.NewGameState;

                if (oldGameState.Phase == newGameState.Phase)
                    return;

                if (newGameState.Phase != GamePhase.Replay)
                    return;

                _ = Resources.UnloadUnusedAssets();
                new Timer(UpdateAllSticksForReplayTimerCallback, null, 500, Timeout.Infinite);
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(Event_OnGameStateChanged)}.\n{ex}");
            }
        }

        /// <summary>
        /// Method called when a client has connected (joined a server) on the server-side.
        /// Used to set server-sided stuff after the game has loaded.
        /// </summary>
        /// <param name="message">ClientConnectedToServer, content of the event.</param>
        public static void Event_OnClientConnectedToServer(ClientConnectedToServer message) {
            if (!ServerFunc.IsDedicatedServer())
                return;

            try {
                if (NetworkManager.Singleton != null && !_hasRegisteredWithNamedMessageHandler) {
                    Logging.Log($"RegisterNamedMessageHandler {Constants.FROM_CLIENT_TO_SERVER}.", ServerConfig);
                    NetworkManager.Singleton.CustomMessagingManager.RegisterNamedMessageHandler(Constants.FROM_CLIENT_TO_SERVER, ReceiveData);
                    _hasRegisteredWithNamedMessageHandler = true;
                }
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(Event_OnClientConnectedToServer)}.\n{ex}");
            }
        }

        /// <summary>
        /// Method called when a client has disconnected (left a server) on the server-side.
        /// Used to remove the data kept for that client.
        /// </summary>
        /// <param name="message">ClientDisconnectedFromServer, content of the event.</param>
        public static void Event_OnClientDisconnectedFromServer(ClientDisconnectedFromServer message) {
            if (!ServerFunc.IsDedicatedServer())
                return;

            try {
                ulong clientId = message.ClientId;

                _sentOutOfDateMessage.Remove(clientId);
                _playersCurve.Remove(clientId);
                _sticksToUpdate.Remove(clientId);
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(Event_OnClientDisconnectedFromServer)}.\n{ex}");
            }
        }

        /// <summary>
        /// Method that manages received data from client-server communications.
        /// </summary>
        /// <param name="clientId">Ulong, Id of the client that sent the data. (0 if the server sent the data)</param>
        /// <param name="reader">FastBufferReader, stream containing the received data.</param>
        public static void ReceiveData(ulong clientId, FastBufferReader reader) {
            try {
                string dataName, dataStr;
                if (clientId == NetworkManager.ServerClientId) // If client Id is 0, we received data from the server, so we are client-sided.
                    (dataName, dataStr) = NetworkCommunication.GetData(clientId, reader, ClientConfig);
                else
                    (dataName, dataStr) = NetworkCommunication.GetData(clientId, reader, ServerConfig);

                switch (dataName) {
                    case Constants.MOD_NAME + "_" + nameof(MOD_VERSION): // CLIENT-SIDE : Mod version check, warn if client and server versions are not the same.
                        _serverHasResponded = true;
                        if (MOD_VERSION == dataStr)
                            break;
                        else if (OLD_MOD_VERSIONS.Contains(dataStr)) {
                            _addServerModVersionOutOfDateMessage = true;
                            break;
                        }

                        _askForModOutOfDateWarning = true;
                        break;

                    case Configs.ServerConfig.CONFIG_DATA_NAME: // CLIENT-SIDE : Config of the server, to know what the server allows.
                        if (clientId != NetworkManager.ServerClientId)
                            break;

                        ServerConfig = Configs.ServerConfig.SetConfig(dataStr) ?? new Configs.ServerConfig();
                        break;

                    case nameof(SetCurvedStick):
                        SetCurvedStickClientReceiveData(dataStr);
                        break;

                    case nameof(SetCurvedStick) + "ALL":
                        foreach (string playerCurvedStickDataStr in dataStr.Split('!'))
                            SetCurvedStickClientReceiveData(playerCurvedStickDataStr);
                        break;

                    case nameof(SetCurvedStick) + "ALLREPLAY":
                        if (dataStr != "1")
                            return;

                        foreach (Player _player in PlayerRegistry.GetReplayPlayers().ToList()) {
                            Player realPlayer = PlayerRegistry.GetPlayerByClientId(_player.OwnerClientId - REPLAY_PLAYER_OFFSET);
                            if (!realPlayer)
                                continue;

                            if (realPlayer.IsLocalPlayer)
                                SetCurvedStick(_player, GetLocalPlayerCurve(), realPlayer.Handedness);
                            else if (_playersCurve.TryGetValue(_player.OwnerClientId - REPLAY_PLAYER_OFFSET, out Configs.ClientConfig replayPlayerCurve))
                                SetCurvedStick(_player, replayPlayerCurve, realPlayer.Handedness);
                        }
                        break;

                    case Constants.MOD_NAME + "_modoutofdate": // SERVER-SIDE : Warn the client that the mod is out of date.
                        if (dataStr != "1")
                            break;

                        Managers.Server.Server_KickPlayer(PlayerRegistry.GetPlayerByClientId(clientId), DisconnectionCode.Kicked, // TODO : Remove TEST.
                            $"TEST - {Constants.WORKSHOP_MOD_NAME} mod is out of date or TEST - {Constants.WORKSHOP_MOD_NAME} is enabled. Disable all Curved Stick mods, unsubscribe in the workshop and restart your game to update.", false);

                        if (!_sentOutOfDateMessage.TryGetValue(clientId, out DateTime lastCheckTime)) {
                            lastCheckTime = DateTime.MinValue;
                            _sentOutOfDateMessage.Add(clientId, lastCheckTime);
                        }

                        DateTime utcNow = DateTime.UtcNow;
                        if (lastCheckTime + TimeSpan.FromSeconds(900) < utcNow) {
                            Player outOfDatePlayer = PlayerRegistry.GetPlayerByClientId(clientId);
                            if (!outOfDatePlayer || string.IsNullOrEmpty(outOfDatePlayer.Username))
                                break;

                            ChatManager chatManager = GetChatManager();
                            if (!chatManager)
                                break;

                            Logging.Log($"Warning client {clientId} mod out of date.", ServerConfig);
                            chatManager.Server_BroadcastChatMessage($"{outOfDatePlayer.Username} : {Constants.WORKSHOP_MOD_NAME} Mod is out of date. Please unsubscribe from {Constants.WORKSHOP_MOD_NAME} in the workshop and restart your game to update.");
                            _sentOutOfDateMessage[clientId] = utcNow;
                        }
                        break;

                    case ASK_SERVER_FOR_DATA: // SERVER-SIDE : Send the necessary data to client.
                        if (dataStr != "1")
                            break;

                        NetworkCommunication.SendData(Constants.MOD_NAME + "_" + nameof(MOD_VERSION), MOD_VERSION, clientId, Constants.FROM_SERVER_TO_CLIENT, ServerConfig);
                        NetworkCommunication.SendData(Configs.ServerConfig.CONFIG_DATA_NAME, ServerConfig.ToString(), clientId, Constants.FROM_SERVER_TO_CLIENT, ServerConfig);
                        StringBuilder dataToSend = new StringBuilder();
                        Dictionary<ulong, Configs.ClientConfig> playersCurve = new Dictionary<ulong, Configs.ClientConfig>(_playersCurve);
                        foreach (KeyValuePair<ulong, Configs.ClientConfig> curve in playersCurve)
                            dataToSend.Append($"{curve.Key};{FormatCurveStickForCommunication(curve.Value)}!");

                        string dataToSendStr = dataToSend.ToString();
                        if (!string.IsNullOrEmpty(dataToSendStr))
                            NetworkCommunication.SendData(nameof(SetCurvedStick) + "ALL", dataToSendStr.Substring(0, dataToSendStr.Length - 1), clientId, Constants.FROM_SERVER_TO_CLIENT, ServerConfig);
                        break;

                    case Constants.NEW_CURVED_STICK_VALUES: // SERVER-SIDE : Receive new stick values and asks everyone to update it.
                        string[] splittedDataStrNewCurveStickValues = dataStr.Split(';');

                        // The values are read and checked apart from the stored ones, so a message that can't be read
                        // to the end leaves nothing unchecked in the curve of the player.
                        Configs.ClientConfig curveNewCurveStickValues = new Configs.ClientConfig();
                        ReadCurveStickFromCommunication(curveNewCurveStickValues, splittedDataStrNewCurveStickValues, 0);

                        curveNewCurveStickValues.CheckCurveValues();
                        curveNewCurveStickValues.CheckGoalieCurveValues();

                        // Left out here, before the values are stored : the colliders of the server and the sticks
                        // every client is told to show all come from the stored values.
                        if (!ServerConfig.AllowBladeLength)
                            curveNewCurveStickValues.BladeLength = Configs.ClientConfig.BLADE_LENGTH_MIN;

                        _playersCurve.AddOrUpdate(clientId, curveNewCurveStickValues);
                        _sticksToUpdate.Add(clientId);
                        break;
                }
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(ReceiveData)}.\n{ex}");
            }
        }

        private static void SetCurvedStickClientReceiveData(string dataStr) {
            try {
                string[] splittedDataStrSetCurvedStick = dataStr.Split(';');
                ulong clientId = ulong.Parse(splittedDataStrSetCurvedStick[0]);

                // Stored only once the whole message is read, so a message cut short doesn't leave half a curve.
                Configs.ClientConfig curveSetCurvedStick = new Configs.ClientConfig();
                ReadCurveStickFromCommunication(curveSetCurvedStick, splittedDataStrSetCurvedStick, 1);
                _playersCurve.AddOrUpdate(clientId, curveSetCurvedStick);

                Player player = PlayerRegistry.GetPlayerByClientId(clientId);
                if (player == null || !player)
                    return;

                SetCurvedStick(player, curveSetCurvedStick);
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetCurvedStickClientReceiveData)}.\n{ex}");
            }
        }

        private static void UpdateStickTimerCallback(object stateInfo) {
            try {
                _sticksToUpdate.Add((ulong)stateInfo);
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(UpdateStickTimerCallback)}.\n{ex}");
            }
        }

        private static void UpdateAllSticksForReplayTimerCallback(object stateInfo) {
            try {
                _updateAllSticksForReplay = true;
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(UpdateAllSticksForReplayTimerCallback)}.\n{ex}");
            }
        }

        private static void SetCurvedStick(Player player, Configs.ClientConfig curve) {
            if (!player)
                return;

            SetCurvedStick(player, curve, player.Handedness);
        }

        private static void SetCurvedStick(Player player, Configs.ClientConfig curve, PlayerHandedness handedness) {
            try {
                if (!player)
                    return;

                if (_curvedStickAsset == null) {
                    _curvedStickAsset = new GameObject(Constants.MOD_NAME + "CurvedStickAsset").AddComponent<CurvedStickAsset>();
                    _curvedStickAsset.LoadAssets();
                }

                if (_curvedStickAsset.Meshes.Count == 0 || _curvedStickAsset.Errors.Count != 0) {
                    if (_curvedStickAsset.Meshes.Count == 0)
                        Logging.LogError("No mesh found in the assets.");
                    foreach (string error in _curvedStickAsset.Errors)
                        Logging.LogError(error);

                    return;
                }

                // Find parent stickMesh object.
                GameObject stickMesh = GetStickMeshGameObject(player, out bool isGoalieStick);
                if (!stickMesh)
                    return;

                // The stick keeps the center of mass and the inertia it has with the colliders of the game. (server-side)
                StickMassProperties massProperties = ServerFunc.IsDedicatedServer() ? GetStickMassProperties(stickMesh) : null;

                string handednessStr;
                if (handedness == PlayerHandedness.Right)
                    handednessStr = CurvedStickAsset.RIGHT;
                else
                    handednessStr = CurvedStickAsset.LEFT;

                if (isGoalieStick) {
                    SetCurvedGoalieStick(player, stickMesh, curve, handednessStr);
                    if (massProperties)
                        massProperties.Apply();
                    return;
                }

                if (!ServerFunc.IsDedicatedServer()) {
                    SkinnedMeshRenderer prefabSkinnedMeshRendererStick = _curvedStickAsset.Meshes[CurvedStickAsset.STICK].transform.GetComponentInChildren<SkinnedMeshRenderer>();
                    SetCurvedStickMagicClient(stickMesh, prefabSkinnedMeshRendererStick, curve, handednessStr);
                }
                else {
                    Transform curvedBladeTransform = _curvedStickAsset.Meshes[CurvedStickAsset.BLADE].transform;
                    SkinnedMeshRenderer prefabSkinnedMeshRendererBlade = curvedBladeTransform.GetComponentInChildren<SkinnedMeshRenderer>();

                    // Set blade colliders for puck and stick.
                    List<GameObject> bladeGameObjects = GetBladeColliderGameObjects(stickMesh);
                    if (bladeGameObjects.Count == 0) {
                        LogErrorOnce("No blade collider found in the stick, the curve can't be applied to the collisions.");
                        return;
                    }

                    foreach (GameObject bladeGameObject in bladeGameObjects) {
                        SetCurvedStickMagicServer(bladeGameObject, prefabSkinnedMeshRendererBlade, curve, handednessStr);
                        ChangeLayerOfAllChild(bladeGameObject.transform, bladeGameObject.layer);
                    }

                    if (massProperties)
                        massProperties.Apply();
                }
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetCurvedStick)}.\n{ex}");
            }
        }

        #region Stick hierarchy
        /// <summary>
        /// Function that finds the stick mesh GameObject (parent of the meshes and colliders) of the stick of a player.
        /// </summary>
        /// <param name="player">Player, player to find the stick mesh for.</param>
        /// <param name="isGoalieStick">Bool, true if the stick is a goalie stick. The curved assets of the mod are made for the attacker stick,
        /// so a goalie stick is curved another way (see SetCurvedGoalieStick).</param>
        /// <returns>GameObject, stick mesh GameObject or null if the player has no stick.</returns>
        private static GameObject GetStickMeshGameObject(Player player, out bool isGoalieStick) {
            isGoalieStick = false;

            Stick stick = GetStick(player);
            if (!stick)
                return null;

            if (stick.gameObject.name == "Stick (Attacker)(Clone)") {
                Transform stickMeshTransform = FindChildByPath(stick.transform, "Rotation Container", "Stick Mesh (Attacker)");
                if (stickMeshTransform)
                    return stickMeshTransform.gameObject;
            }

            // The references kept by the game are used for the goalie stick, and for the attacker stick if its objects are not named as expected.
            if (stick.StickMesh) {
                isGoalieStick = IsGoalieStick(player, stick);
                return stick.StickMesh.gameObject;
            }

            return null;
        }

        /// <summary>
        /// Function that finds the stick a player currently has.
        /// The sticks are not searched by name under the player : when a player respawns, the stick that was despawned stays
        /// a child of the player until the end of the frame, in front of the stick that replaces it. The curve would go to the
        /// stick that is about to be destroyed, and the new stick would stay as the game made it until the curve is sent again.
        /// </summary>
        /// <param name="player">Player, player to find the stick for.</param>
        /// <returns>Stick, stick of the player or null if the player has no stick.</returns>
        private static Stick GetStick(Player player) {
            // The reference kept by the game is the last stick that was spawned for the player.
            if (player.Stick)
                return player.Stick;

            // Stick that the game has not linked to its player : only one that is still spawned.
            foreach (Transform child in player.transform) {
                Stick stick = child.GetComponent<Stick>();
                if (stick && stick.IsSpawned)
                    return stick;
            }

            return null;
        }

        /// <summary>
        /// Function that tells if a stick was spawned from the goalie stick prefab of the game.
        /// </summary>
        /// <param name="player">Player, owner of the stick.</param>
        /// <param name="stick">Stick, stick to check.</param>
        /// <returns>Bool, true if the stick is a goalie stick, or if that can't be told.</returns>
        private static bool IsGoalieStick(Player player, Stick stick) {
            try {
                Stick goaliePrefab = GetPrivateField<Stick>(typeof(Player), player, "stickGoaliePrefab");
                if (goaliePrefab)
                    return stick.gameObject.name.StartsWith(goaliePrefab.gameObject.name);
            }
            catch (Exception ex) {
                LogErrorOnce($"Can't read {nameof(Player)}.stickGoaliePrefab.\n{ex}");
            }

            // Prefab not found : only trust a stick named as an attacker one.
            return !stick.gameObject.name.Contains("Attacker");
        }

        /// <summary>
        /// Function that finds the GameObject containing the renderer of the stick. (client-side)
        /// </summary>
        /// <param name="stickMesh">GameObject, stick mesh GameObject of the stick.</param>
        /// <returns>GameObject, GameObject containing the renderer of the stick or null if not found.</returns>
        private static GameObject GetStickGameObject(GameObject stickMesh) {
            Transform stickTransform = FindChildByPath(stickMesh.transform, "stick_attacker", "Stick (Attacker)");
            if (stickTransform)
                return stickTransform.gameObject;

            // Fallback on the reference kept by the game if the objects are not named as expected.
            MeshRenderer stickMeshRenderer = GetStickMeshField<MeshRenderer>(stickMesh, "stickMeshRenderer");
            if (stickMeshRenderer)
                return stickMeshRenderer.gameObject;

            return null;
        }

        /// <summary>
        /// Function that finds the renderer of the curved stick added by the mod to a stick. (client-side)
        /// </summary>
        /// <param name="stickGameObject">GameObject, GameObject containing the renderer of the stick of the game.</param>
        /// <returns>SkinnedMeshRenderer, renderer of the curved stick or null if the stick has not been curved by the mod yet.</returns>
        private static SkinnedMeshRenderer GetCurvedStickRenderer(GameObject stickGameObject) {
            Transform curvedStickTransform = stickGameObject.transform.Find(CURVED_STICK_NAME);
            return curvedStickTransform ? curvedStickTransform.GetComponent<SkinnedMeshRenderer>() : null;
        }

        /// <summary>
        /// Function that finds the MeshFilter of the blade tape of the stick. (client-side)
        /// </summary>
        /// <param name="stickMesh">GameObject, stick mesh GameObject of the stick.</param>
        /// <returns>MeshFilter, MeshFilter of the blade tape or null if not found.</returns>
        private static MeshFilter GetBladeTapeMeshFilter(GameObject stickMesh) {
            Transform bladeTapeTransform = FindChildByPath(stickMesh.transform, "stick_attacker", "Blade Tape (Attacker)");
            if (bladeTapeTransform) {
                MeshFilter bladeTapeMeshFilter = bladeTapeTransform.GetComponent<MeshFilter>();
                if (bladeTapeMeshFilter)
                    return bladeTapeMeshFilter;
            }

            // Fallback on the reference kept by the game if the objects are not named as expected.
            StickMesh stickMeshComponent = GetStickMeshComponent(stickMesh);
            if (stickMeshComponent && stickMeshComponent.BladeTapeRenderer)
                return stickMeshComponent.BladeTapeRenderer.GetComponent<MeshFilter>();

            return null;
        }

        /// <summary>
        /// Function that finds the GameObjects containing the colliders of the blade of the stick. (server-side)
        /// </summary>
        /// <param name="stickMesh">GameObject, stick mesh GameObject of the stick.</param>
        /// <returns>List of GameObject, GameObjects containing the blade colliders.</returns>
        private static List<GameObject> GetBladeColliderGameObjects(GameObject stickMesh) {
            List<GameObject> bladeGameObjects = new List<GameObject>();

            foreach (string collidersName in new string[] { "Puck Colliders", "Stick Colliders" }) {
                Transform bladeTransform = FindChildByPath(stickMesh.transform, collidersName, "Blade");
                if (bladeTransform && bladeTransform.GetComponent<MeshCollider>())
                    bladeGameObjects.Add(bladeTransform.gameObject);
            }

            if (bladeGameObjects.Count != 0)
                return bladeGameObjects;

            // Fallback on the reference kept by the game and on the blade tag if the objects are not named as expected.
            StickMesh stickMeshComponent = GetStickMeshComponent(stickMesh);
            if (stickMeshComponent && stickMeshComponent.BladeCollider is MeshCollider)
                bladeGameObjects.Add(stickMeshComponent.BladeCollider.gameObject);

            foreach (MeshCollider meshCollider in stickMesh.GetComponentsInChildren<MeshCollider>(true)) {
                try {
                    if (meshCollider.CompareTag(STICK_BLADE_TAG) && !bladeGameObjects.Contains(meshCollider.gameObject))
                        bladeGameObjects.Add(meshCollider.gameObject);
                }
                catch (UnityException) { } // Tag not defined in the game.
            }

            return bladeGameObjects;
        }

        /// <summary>
        /// Function that finds the StickMesh component linked to a stick mesh GameObject.
        /// </summary>
        /// <param name="stickMesh">GameObject, stick mesh GameObject of the stick.</param>
        /// <returns>StickMesh, StickMesh component or null if not found.</returns>
        private static StickMesh GetStickMeshComponent(GameObject stickMesh) {
            StickMesh stickMeshComponent = stickMesh.GetComponent<StickMesh>();
            if (!stickMeshComponent)
                stickMeshComponent = stickMesh.GetComponentInParent<StickMesh>();
            if (!stickMeshComponent)
                stickMeshComponent = stickMesh.GetComponentInChildren<StickMesh>(true);

            return stickMeshComponent;
        }

        /// <summary>
        /// Function that reads a private reference of the StickMesh component linked to a stick mesh GameObject.
        /// </summary>
        /// <typeparam name="T">Type of the reference.</typeparam>
        /// <param name="stickMesh">GameObject, stick mesh GameObject of the stick.</param>
        /// <param name="fieldName">String, name of the private field of StickMesh.</param>
        /// <returns>T, value of the field or null if not found.</returns>
        private static T GetStickMeshField<T>(GameObject stickMesh, string fieldName) where T : UnityEngine.Object {
            try {
                StickMesh stickMeshComponent = GetStickMeshComponent(stickMesh);
                if (!stickMeshComponent)
                    return null;

                return GetPrivateField<T>(typeof(StickMesh), stickMeshComponent, fieldName);
            }
            catch (Exception ex) {
                LogErrorOnce($"Can't read {nameof(StickMesh)}.{fieldName}.\n{ex}");
            }

            return null;
        }

        /// <summary>
        /// Function that finds a child of a transform by following a path of names.
        /// </summary>
        /// <param name="root">Transform, transform where to start the search.</param>
        /// <param name="names">Array of string, names of the children to follow.</param>
        /// <returns>Transform, child found or null if one of the names was not found.</returns>
        private static Transform FindChildByPath(Transform root, params string[] names) {
            Transform current = root;
            foreach (string name in names) {
                if (!current)
                    return null;

                current = current.Find(name);
            }

            return current;
        }

        /// <summary>
        /// Method that logs an error only the first time it happens, to not flood the logs with an error that happens for every stick.
        /// </summary>
        /// <param name="msg">String, message to log.</param>
        private static void LogErrorOnce(string msg) {
            lock (_loggedErrors) {
                if (!_loggedErrors.Add(msg))
                    return;
            }

            Logging.LogError(msg);
        }
        #endregion

        /// <summary>
        /// Method that keeps track of a GameObject added by the mod to a stick, to remove it when the mod is disabled.
        /// </summary>
        /// <param name="gameObject">GameObject, GameObject added by the mod.</param>
        private static void AddCreatedGameObject(GameObject gameObject) {
            _createdGameObjects.RemoveAll(x => !x);
            _createdGameObjects.Add(gameObject);
        }

        /// <summary>
        /// Method that removes the curved sticks and curved blade tapes added by the mod, and shows the ones of the game again.
        /// </summary>
        private static void RemoveCreatedGameObjects() {
            foreach (GameObject createdGameObject in _createdGameObjects) {
                if (!createdGameObject)
                    continue;

                if (createdGameObject.transform.parent) {
                    MeshRenderer originalMeshRenderer = createdGameObject.transform.parent.GetComponent<MeshRenderer>();
                    if (originalMeshRenderer)
                        SetGameRendererHidden(originalMeshRenderer, false);
                }

                UnityEngine.Object.Destroy(createdGameObject);
            }

            _createdGameObjects.Clear();
        }

        /// <summary>
        /// Method that hides or shows a renderer of the game that the mod replaces by a curved one (stick or blade tape). (client-side)
        /// The renderer is kept, the game still uses it, but it is disabled on top of being told not to render : a stick
        /// was sometimes seen straight under its curved blade tape, which is what a renderer of the game that is still drawn looks like.
        /// The game never enables or disables these renderers itself.
        /// </summary>
        /// <param name="meshRenderer">MeshRenderer, renderer of the game.</param>
        /// <param name="hidden">Bool, true to hide the renderer, false to show it.</param>
        private static void SetGameRendererHidden(MeshRenderer meshRenderer, bool hidden) {
            meshRenderer.enabled = !hidden;
            meshRenderer.forceRenderingOff = hidden;
        }

        /// <summary>
        /// Method that checks that the renderers of the game replaced by the mod are still hidden, and hides again the ones that are not. (client-side)
        /// Nothing in the game or in the mod shows them again, so this is only a safety net : it is logged once when it happens,
        /// to know that something does.
        /// </summary>
        private static void CheckGameRenderersHidden() {
            foreach (GameObject createdGameObject in _createdGameObjects) {
                if (!createdGameObject || !createdGameObject.transform.parent)
                    continue;

                SkinnedMeshRenderer curvedRenderer = createdGameObject.GetComponent<SkinnedMeshRenderer>();
                MeshRenderer originalMeshRenderer = createdGameObject.transform.parent.GetComponent<MeshRenderer>();
                if (!curvedRenderer || !originalMeshRenderer)
                    continue;

                // A curved blade tape that has no mesh (yet) is not shown : the tape of the game is, see SetCurvedTapeClient.
                // Same for a curved renderer that could not be set up to its bones : the one of the game is left as it is.
                if (!curvedRenderer.enabled || !curvedRenderer.sharedMesh || !curvedRenderer.rootBone)
                    continue;

                if (!originalMeshRenderer.enabled && originalMeshRenderer.forceRenderingOff)
                    continue;

                SetGameRendererHidden(originalMeshRenderer, true);
                LogErrorOnce($"The renderer of the game \"{originalMeshRenderer.name}\" was shown again under the curved one of the mod, it was hidden again.");
            }
        }

        private static void ChangeLayerOfAllChild(Transform transform, int layer) {
            try {
                for (int i = 0; i < transform.childCount; i++)
                    ChangeLayerOfAllChild(transform.GetChild(i), layer);

                transform.gameObject.layer = layer;
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(ChangeLayerOfAllChild)}.\n{ex}");
            }
        }

        private static void SetCurvedStickMagicClient(GameObject stickMesh, SkinnedMeshRenderer prefabSkinnedMeshRenderer, Configs.ClientConfig curve,
            string handedness) {
            try {
                GameObject stickGameObject = GetStickGameObject(stickMesh);
                if (!stickGameObject) {
                    LogErrorOnce("Stick mesh renderer not found in the stick, the curve can't be shown.");
                    return;
                }

                // The renderer of the game is kept (but not rendered) : the game still uses it to set the skin of the stick,
                // to wind the tapes around its mesh, and to destroy its material when the stick is destroyed.
                // The curved stick is rendered by a child of it.
                MeshRenderer originalMeshRenderer = stickGameObject.GetComponent<MeshRenderer>();
                if (!originalMeshRenderer) {
                    LogErrorOnce("Stick mesh renderer not found in the stick, the curve can't be shown.");
                    return;
                }

                SkinnedMeshRenderer skinnedMeshRenderer = GetCurvedStickRenderer(stickGameObject);
                if (!skinnedMeshRenderer) {
                    GameObject curvedStickGameObject = new GameObject(CURVED_STICK_NAME) {
                        layer = stickGameObject.layer,
                    };
                    curvedStickGameObject.transform.SetParent(stickGameObject.transform, false);
                    AddCreatedGameObject(curvedStickGameObject);

                    skinnedMeshRenderer = curvedStickGameObject.AddComponent<SkinnedMeshRenderer>();
                    skinnedMeshRenderer.sharedMesh = GetSharedMesh(prefabSkinnedMeshRenderer, curve.BladeLength);
                    skinnedMeshRenderer.shadowCastingMode = originalMeshRenderer.shadowCastingMode;
                    skinnedMeshRenderer.receiveShadows = originalMeshRenderer.receiveShadows;
                    skinnedMeshRenderer.lightProbeUsage = originalMeshRenderer.lightProbeUsage;
                    skinnedMeshRenderer.reflectionProbeUsage = originalMeshRenderer.reflectionProbeUsage;
                    skinnedMeshRenderer.renderingLayerMask = originalMeshRenderer.renderingLayerMask;

                    // --- 1. Get the bone mapping ---
                    // Create a dictionary of the target skeleton's bones for efficient lookup
                    var boneMap = new Dictionary<string, Transform>();
                    var boneInfo = new Dictionary<string, BoneInfo>();
                    foreach (var t in prefabSkinnedMeshRenderer.rootBone.GetComponentsInChildren<Transform>()) {
                        boneMap[t.name] = t;
                        boneInfo[t.name] = new BoneInfo {
                            name = t.name,
                            localPosition = t.localPosition,
                            localRotation = t.localRotation,
                            localScale = t.localScale,
                        };
                    }

                    // Create the new bones array for the SkinnedMeshRenderer
                    Transform[] newBones = new Transform[prefabSkinnedMeshRenderer.bones.Length];
                    for (int i = 0; i < prefabSkinnedMeshRenderer.bones.Length; i++) {
                        string boneName = prefabSkinnedMeshRenderer.bones[i].name;
                        boneInfo[boneName].parentIndex = i;
                        if (boneMap.TryGetValue(boneName, out Transform mappedBone)) {
                            newBones[i] = UnityEngine.Object.Instantiate(mappedBone, mappedBone.position, mappedBone.rotation);
                        }
                        else {
                            Logging.LogError($"Could not find bone '{boneName}' in the target skeleton.");
                            foreach (Transform newBone in newBones) {
                                if (newBone)
                                    UnityEngine.Object.Destroy(newBone.gameObject);
                            }
                            UnityEngine.Object.Destroy(curvedStickGameObject);
                            return;
                        }
                    }

                    // Store the parent index for each bone
                    for (int i = 0; i < prefabSkinnedMeshRenderer.bones.Length; i++) {
                        Transform parent = prefabSkinnedMeshRenderer.bones[i].parent;
                        if (parent != null && boneMap.ContainsKey(parent.name))
                            newBones[i].SetParent(newBones.First(x => x.name.StartsWith(parent.name)), false);
                        else
                            newBones[i].SetParent(curvedStickGameObject.transform, false);

                        newBones[i].localPosition = boneInfo.Values.First(x => x.parentIndex == i).localPosition;
                        newBones[i].localRotation = boneInfo.Values.First(x => x.parentIndex == i).localRotation;
                        newBones[i].localScale = boneInfo.Values.First(x => x.parentIndex == i).localScale;
                    }

                    boneMap.Clear();
                    boneInfo.Clear();

                    skinnedMeshRenderer.bones = newBones;
                    skinnedMeshRenderer.rootBone = skinnedMeshRenderer.bones.First(x => x.name.StartsWith("Base"));

                    skinnedMeshRenderer.rootBone.SetParent(curvedStickGameObject.transform, false);
                    SetBonesOnBindPoses(skinnedMeshRenderer);
                }

                skinnedMeshRenderer.sharedMaterials = originalMeshRenderer.sharedMaterials;
                SetGameRendererHidden(originalMeshRenderer, true);

                // The player can have changed the length of the blade since the stick was curved.
                SetBladeLength(skinnedMeshRenderer, prefabSkinnedMeshRenderer, curve.BladeLength);

                // Set stick mesh values.
                SetTransformRotationForCurve(skinnedMeshRenderer, handedness, curve);

                // Set blade tape mesh.
                MeshFilter tapeMeshFilter = GetBladeTapeMeshFilter(stickMesh);
                if (!tapeMeshFilter) {
                    LogErrorOnce("Blade tape mesh not found in the stick, the blade tape can't be adjusted for the curve.");
                    return;
                }

                SetCurvedTapeClient(tapeMeshFilter, skinnedMeshRenderer);
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetCurvedStickMagicClient)}.\n{ex}");
            }
        }

        /// <summary>
        /// Method that replaces the blade tape of the game by a skinned copy of it that uses the bones of the curved stick,
        /// so the tape follows the curve of the blade. (client-side)
        /// The renderer of the game is kept (but not rendered), because the game still winds the tape on it when the tape is changed.
        /// </summary>
        /// <param name="tapeMeshFilter">MeshFilter, MeshFilter of the blade tape of the game.</param>
        /// <param name="stickSkinnedMeshRenderer">SkinnedMeshRenderer, renderer of the curved stick.</param>
        private static void SetCurvedTapeClient(MeshFilter tapeMeshFilter, SkinnedMeshRenderer stickSkinnedMeshRenderer) {
            try {
                MeshRenderer tapeMeshRenderer = tapeMeshFilter.GetComponent<MeshRenderer>();
                if (!tapeMeshRenderer || !stickSkinnedMeshRenderer)
                    return;

                Transform curvedTapeTransform = tapeMeshFilter.transform.Find(CURVED_TAPE_NAME);
                SkinnedMeshRenderer curvedTapeRenderer = curvedTapeTransform ? curvedTapeTransform.GetComponent<SkinnedMeshRenderer>() : null;
                if (!curvedTapeRenderer) {
                    GameObject curvedTapeGameObject = new GameObject(CURVED_TAPE_NAME) {
                        layer = tapeMeshFilter.gameObject.layer,
                    };
                    curvedTapeGameObject.transform.SetParent(tapeMeshFilter.transform, false);
                    AddCreatedGameObject(curvedTapeGameObject);

                    curvedTapeRenderer = curvedTapeGameObject.AddComponent<SkinnedMeshRenderer>();
                    curvedTapeRenderer.shadowCastingMode = tapeMeshRenderer.shadowCastingMode;
                    curvedTapeRenderer.receiveShadows = tapeMeshRenderer.receiveShadows;
                    curvedTapeRenderer.lightProbeUsage = tapeMeshRenderer.lightProbeUsage;
                    curvedTapeRenderer.reflectionProbeUsage = tapeMeshRenderer.reflectionProbeUsage;
                    curvedTapeRenderer.renderingLayerMask = tapeMeshRenderer.renderingLayerMask;
                }

                // The game winds a new tape mesh every time the tape is changed, and has none when the blade has no tape.
                Mesh tapeMesh = tapeMeshFilter.sharedMesh;
                Mesh curvedTapeMesh = tapeMesh ? GetCurvedTapeMesh(tapeMesh, tapeMeshFilter, stickSkinnedMeshRenderer) : null;
                if (!curvedTapeMesh) {
                    // No tape, or a tape that can't be curved : the renderer of the game is shown as is.
                    curvedTapeRenderer.sharedMesh = null;
                    curvedTapeRenderer.enabled = false;
                    SetGameRendererHidden(tapeMeshRenderer, false);
                    return;
                }

                // The curved tape is bound to the bones of the stick, so curving the stick curves both at the same time.
                curvedTapeRenderer.sharedMesh = curvedTapeMesh;
                curvedTapeRenderer.bones = stickSkinnedMeshRenderer.bones;
                curvedTapeRenderer.rootBone = stickSkinnedMeshRenderer.rootBone;
                curvedTapeRenderer.localBounds = stickSkinnedMeshRenderer.localBounds;
                curvedTapeRenderer.sharedMaterials = tapeMeshRenderer.sharedMaterials;
                curvedTapeRenderer.enabled = true;

                SetGameRendererHidden(tapeMeshRenderer, true);
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetCurvedTapeClient)}.\n{ex}");
            }
        }

        /// <summary>
        /// Function that returns a copy of a blade tape mesh wound by the game that is skinned on the bones of the curved stick.
        /// Every vertex of the tape gets the bone weights of the closest point of the surface of the stick, so the tape stays on the blade.
        /// The game shares its tape meshes between the sticks, so the copies are shared the same way.
        /// </summary>
        /// <param name="tapeMesh">Mesh, blade tape mesh wound by the game.</param>
        /// <param name="tapeMeshFilter">MeshFilter, MeshFilter of the blade tape of the game.</param>
        /// <param name="stickSkinnedMeshRenderer">SkinnedMeshRenderer, renderer of the curved stick.</param>
        /// <returns>Mesh, skinned copy of the tape mesh, or null if it is not ready yet or can't be made.</returns>
        private static Mesh GetCurvedTapeMesh(Mesh tapeMesh, MeshFilter tapeMeshFilter, SkinnedMeshRenderer stickSkinnedMeshRenderer) {
            // A copy is skinned on a stick mesh : the same tape has a copy for each blade length it is seen on.
            Mesh stickMesh = stickSkinnedMeshRenderer.sharedMesh;
            KeyValuePair<Mesh, Mesh> key = new KeyValuePair<Mesh, Mesh>(tapeMesh, stickMesh);
            if (_curvedTapeMeshes.TryGetValue(key, out Mesh curvedTapeMesh) && curvedTapeMesh)
                return curvedTapeMesh;

            // Remove the copies of the tape meshes that the game has destroyed.
            foreach (KeyValuePair<KeyValuePair<Mesh, Mesh>, Mesh> destroyedTapeMesh in _curvedTapeMeshes.Where(x => !x.Key.Key || !x.Key.Value).ToList()) {
                if (destroyedTapeMesh.Value)
                    UnityEngine.Object.Destroy(destroyedTapeMesh.Value);
                _curvedTapeMeshes.Remove(destroyedTapeMesh.Key);
            }

            // Copy already being made for another stick : this stick gets it when it is ready.
            if (_pendingTapeMeshes.TryGetValue(key, out List<KeyValuePair<MeshFilter, SkinnedMeshRenderer>> waitingSticks)) {
                if (!waitingSticks.Any(x => x.Key == tapeMeshFilter))
                    waitingSticks.Add(new KeyValuePair<MeshFilter, SkinnedMeshRenderer>(tapeMeshFilter, stickSkinnedMeshRenderer));
                return null;
            }

            Transform[] bones = stickSkinnedMeshRenderer.bones;
            int rootBoneIndex = Array.IndexOf(bones, stickSkinnedMeshRenderer.rootBone);
            if (!_curvedStickAsset || !stickMesh || rootBoneIndex < 0 || !tapeMesh.isReadable) {
                LogErrorOnce("The blade tape can't be read or the curved stick has no root bone, the blade tape can't follow the curve.");
                return null;
            }

            StickSkin stickSkin = GetStickSkin(stickMesh);
            Vector3[] tapeVertices = tapeMesh.vertices;
            if (stickSkin == null || stickSkin.Bindposes.Length != bones.Length || tapeVertices.Length == 0) {
                LogErrorOnce("The curved stick mesh has no usable bone weights, the blade tape can't follow the curve.");
                return null;
            }

            // The root bone is never rotated by the curve, so it gives where the mesh of the stick is, whatever the curve currently is.
            Matrix4x4 stickMeshToWorld = bones[rootBoneIndex].localToWorldMatrix * stickSkin.Bindposes[rootBoneIndex];
            Matrix4x4 tapeToStickMesh = stickMeshToWorld.inverse * tapeMeshFilter.transform.localToWorldMatrix;

            // The tape was wound around the blade of the game : it is stretched like the blade of the curved stick was.
            LengthenBladeTape(tapeVertices, tapeToStickMesh, stickMesh);

            // The copy is made over a few frames, to not freeze the game when a new tape is seen. The tape of the game is shown until it is ready.
            _pendingTapeMeshes[key] = new List<KeyValuePair<MeshFilter, SkinnedMeshRenderer>> {
                new KeyValuePair<MeshFilter, SkinnedMeshRenderer>(tapeMeshFilter, stickSkinnedMeshRenderer),
            };
            _curvedStickAsset.StartCoroutine(CreateCurvedTapeMesh(tapeMesh, tapeVertices, tapeToStickMesh, stickSkin, rootBoneIndex, GetGoalieSkinnedMeshRig(stickMesh)));

            // A copy that is quick to make (the one of a goalie stick is) is already done : the coroutine ran to its end when it was started.
            // Returning null here would put back the tape of the game on the stick, right after the copy was given to it.
            return _curvedTapeMeshes.TryGetValue(key, out curvedTapeMesh) && curvedTapeMesh ? curvedTapeMesh : null;
        }

        /// <summary>
        /// Coroutine that makes the skinned copy of a blade tape mesh wound by the game, a few milliseconds per frame,
        /// then gives it to the sticks that are waiting for it.
        /// </summary>
        /// <param name="tapeMesh">Mesh, blade tape mesh wound by the game.</param>
        /// <param name="tapeVertices">Array of Vector3, vertices of the tape mesh.</param>
        /// <param name="tapeToStickMesh">Matrix4x4, matrix from the space of the tape mesh to the space of the curved stick mesh.</param>
        /// <param name="stickSkin">StickSkin, skinning data of the curved stick mesh.</param>
        /// <param name="rootBoneIndex">Int, index of the root bone of the curved stick.</param>
        /// <param name="goalieBladeRig">GoalieBladeRig, rig of the stick if it is a goalie stick, null if not.</param>
        private static System.Collections.IEnumerator CreateCurvedTapeMesh(Mesh tapeMesh, Vector3[] tapeVertices, Matrix4x4 tapeToStickMesh, StickSkin stickSkin,
            int rootBoneIndex, GoalieBladeRig goalieBladeRig) {
            BoneWeight[] tapeBoneWeights = new BoneWeight[tapeVertices.Length];
            int[] blendBones = new int[12];
            float[] blendWeights = new float[12];
            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();

            int nextVertex = 0;
            while (nextVertex >= 0 && nextVertex < tapeVertices.Length) {
                nextVertex = SetTapeBoneWeights(tapeBoneWeights, tapeVertices, nextVertex, tapeToStickMesh, stickSkin, rootBoneIndex, goalieBladeRig, blendBones, blendWeights, stopwatch);
                if (nextVertex >= 0 && nextVertex < tapeVertices.Length) {
                    yield return null;
                    stopwatch.Restart();
                }
            }

            FinishCurvedTapeMesh(tapeMesh, nextVertex >= 0 ? tapeBoneWeights : null, tapeVertices, tapeToStickMesh, stickSkin);
        }

        /// <summary>
        /// Function that sets the bone weights of the vertices of a tape mesh, until all are set or the time for this frame is used.
        /// </summary>
        /// <returns>Int, index of the next vertex to set, or -1 if there was an error.</returns>
        private static int SetTapeBoneWeights(BoneWeight[] tapeBoneWeights, Vector3[] tapeVertices, int firstVertex, Matrix4x4 tapeToStickMesh, StickSkin stickSkin,
            int rootBoneIndex, GoalieBladeRig goalieBladeRig, int[] blendBones, float[] blendWeights, System.Diagnostics.Stopwatch stopwatch) {
            try {
                float[] goalieWeights = goalieBladeRig != null ? new float[GOALIE_BONE_NAMES.Length] : null;

                for (int i = firstVertex; i < tapeVertices.Length; i++) {
                    if ((i & 31) == 0 && i != firstVertex && stopwatch.Elapsed.TotalMilliseconds >= MAX_TAPE_SKINNING_MILLISECONDS_PER_FRAME)
                        return i;

                    // The rig of a goalie stick gives the weights of any point of the stick, so the tape gets the exact ones.
                    if (goalieBladeRig != null) {
                        goalieBladeRig.GetWeights(tapeToStickMesh.MultiplyPoint3x4(tapeVertices[i]), goalieWeights);
                        tapeBoneWeights[i] = GetGoalieBoneWeight(goalieWeights);
                        continue;
                    }

                    int closestTriangle = stickSkin.GetClosestTriangle(tapeToStickMesh.MultiplyPoint3x4(tapeVertices[i]), out float u, out float v, out float w);
                    if (closestTriangle == -1) {
                        tapeBoneWeights[i] = new BoneWeight { boneIndex0 = rootBoneIndex, weight0 = 1f };
                        continue;
                    }

                    int blendCount = 0;
                    AddBoneWeight(blendBones, blendWeights, ref blendCount, stickSkin.BoneWeights[stickSkin.Triangles[closestTriangle]], u);
                    AddBoneWeight(blendBones, blendWeights, ref blendCount, stickSkin.BoneWeights[stickSkin.Triangles[closestTriangle + 1]], v);
                    AddBoneWeight(blendBones, blendWeights, ref blendCount, stickSkin.BoneWeights[stickSkin.Triangles[closestTriangle + 2]], w);
                    tapeBoneWeights[i] = GetBoneWeight(blendBones, blendWeights, blendCount, rootBoneIndex);
                }

                return tapeVertices.Length;
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetTapeBoneWeights)}.\n{ex}");
                return -1;
            }
        }

        /// <summary>
        /// Method that creates the skinned copy of a blade tape mesh with its bone weights, and gives it to the sticks that are waiting for it.
        /// </summary>
        /// <param name="tapeMesh">Mesh, blade tape mesh wound by the game.</param>
        /// <param name="tapeBoneWeights">Array of BoneWeight, bone weights of the vertices of the tape mesh, or null if they could not be set.</param>
        /// <param name="tapeVertices">Array of Vector3, vertices of the tape mesh, stretched like the blade of the curved stick.</param>
        /// <param name="tapeToStickMesh">Matrix4x4, matrix from the space of the tape mesh to the space of the curved stick mesh.</param>
        /// <param name="stickSkin">StickSkin, skinning data of the curved stick mesh.</param>
        private static void FinishCurvedTapeMesh(Mesh tapeMesh, BoneWeight[] tapeBoneWeights, Vector3[] tapeVertices, Matrix4x4 tapeToStickMesh, StickSkin stickSkin) {
            try {
                KeyValuePair<Mesh, Mesh> key = new KeyValuePair<Mesh, Mesh>(tapeMesh, stickSkin.Mesh);
                _pendingTapeMeshes.TryGetValue(key, out List<KeyValuePair<MeshFilter, SkinnedMeshRenderer>> waitingSticks);
                _pendingTapeMeshes.Remove(key);

                // Nothing to do if the game has destroyed the tape mesh in the meantime.
                if (tapeBoneWeights == null || !tapeMesh || !stickSkin.Mesh)
                    return;

                Matrix4x4[] tapeBindposes = new Matrix4x4[stickSkin.Bindposes.Length];
                for (int i = 0; i < tapeBindposes.Length; i++)
                    tapeBindposes[i] = stickSkin.Bindposes[i] * tapeToStickMesh;

                Mesh curvedTapeMesh = UnityEngine.Object.Instantiate(tapeMesh);
                curvedTapeMesh.name = CURVED_STICK_TAPE_MESH_NAME_PREFIX + new System.Random().Next(1000000);
                curvedTapeMesh.vertices = tapeVertices;
                curvedTapeMesh.boneWeights = tapeBoneWeights;
                curvedTapeMesh.bindposes = tapeBindposes;
                _curvedTapeMeshes[key] = curvedTapeMesh;

                if (waitingSticks == null)
                    return;

                foreach (KeyValuePair<MeshFilter, SkinnedMeshRenderer> waitingStick in waitingSticks) {
                    // The stick can have been destroyed, or can have another tape or another blade length now.
                    if (waitingStick.Key && waitingStick.Value && waitingStick.Key.sharedMesh == tapeMesh && waitingStick.Value.sharedMesh == stickSkin.Mesh)
                        SetCurvedTapeClient(waitingStick.Key, waitingStick.Value);
                }
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(FinishCurvedTapeMesh)}.\n{ex}");
            }
        }

        /// <summary>
        /// Function that returns the skinning data of the curved stick mesh, read from the mesh only the first time.
        /// </summary>
        /// <param name="stickMesh">Mesh, mesh of the curved stick.</param>
        /// <returns>StickSkin, skinning data of the mesh or null if the mesh has no usable bone weights.</returns>
        private static StickSkin GetStickSkin(Mesh stickMesh) {
            if (_stickSkins.TryGetValue(stickMesh, out StickSkin stickSkin))
                return stickSkin;

            // Remove the skinning data of the meshes that were destroyed.
            foreach (Mesh destroyedMesh in _stickSkins.Keys.Where(x => !x).ToList())
                _stickSkins.Remove(destroyedMesh);

            Vector3[] vertices = stickMesh.vertices;
            BoneWeight[] boneWeights = stickMesh.boneWeights;
            int[] triangles = stickMesh.triangles;
            if (boneWeights.Length != vertices.Length || triangles.Length < 3)
                return null;

            stickSkin = new StickSkin(stickMesh, vertices, boneWeights, triangles, stickMesh.bindposes);
            _stickSkins[stickMesh] = stickSkin;
            return stickSkin;
        }

        /// <summary>
        /// Function that returns the copy of a mesh of the assets of the mod with its blade made longer.
        /// The copy is shared by all the skater sticks curved by the mod that have that blade length.
        /// </summary>
        /// <param name="prefabSkinnedMeshRenderer">SkinnedMeshRenderer, renderer of the assets of the mod.</param>
        /// <param name="bladeLength">Int, how much longer the blade is, in percent of its length.</param>
        /// <returns>Mesh, copy of the mesh.</returns>
        private static Mesh GetSharedMesh(SkinnedMeshRenderer prefabSkinnedMeshRenderer, int bladeLength) {
            bladeLength = Math.Max(Configs.ClientConfig.BLADE_LENGTH_MIN, Math.Min(Configs.ClientConfig.BLADE_LENGTH_MAX, bladeLength));

            KeyValuePair<Mesh, int> key = new KeyValuePair<Mesh, int>(prefabSkinnedMeshRenderer.sharedMesh, bladeLength);
            if (!_sharedBladeLengthMeshes.TryGetValue(key, out Mesh sharedMesh) || !sharedMesh) {
                sharedMesh = DuplicateMesh(key.Key);
                LengthenBlade(sharedMesh, prefabSkinnedMeshRenderer, bladeLength);
                _sharedBladeLengthMeshes[key] = sharedMesh;
            }

            return sharedMesh;
        }

        /// <summary>
        /// Function that finds the closest point to a point on a triangle.
        /// </summary>
        /// <param name="p">Vector3, point to find the closest point for.</param>
        /// <param name="a">Vector3, first corner of the triangle.</param>
        /// <param name="b">Vector3, second corner of the triangle.</param>
        /// <param name="c">Vector3, third corner of the triangle.</param>
        /// <param name="u">Float, weight of the first corner in the closest point.</param>
        /// <param name="v">Float, weight of the second corner in the closest point.</param>
        /// <param name="w">Float, weight of the third corner in the closest point.</param>
        /// <returns>Float, squared distance between the point and the closest point. Not a number if the triangle is degenerate.</returns>
        internal static float GetClosestPointOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out float u, out float v, out float w) {
            Vector3 ab = b - a;
            Vector3 ac = c - a;
            Vector3 ap = p - a;
            float d1 = Vector3.Dot(ab, ap);
            float d2 = Vector3.Dot(ac, ap);
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp);
            float d4 = Vector3.Dot(ac, bp);
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp);
            float d6 = Vector3.Dot(ac, cp);
            float va = d3 * d6 - d5 * d4;
            float vb = d5 * d2 - d1 * d6;
            float vc = d1 * d4 - d3 * d2;

            if (d1 <= 0f && d2 <= 0f) { // Closest to the first corner.
                u = 1f;
                v = 0f;
                w = 0f;
            }
            else if (d3 >= 0f && d4 <= d3) { // Closest to the second corner.
                u = 0f;
                v = 1f;
                w = 0f;
            }
            else if (vc <= 0f && d1 >= 0f && d3 <= 0f) { // Closest to the edge between the first and second corners.
                v = d1 / (d1 - d3);
                u = 1f - v;
                w = 0f;
            }
            else if (d6 >= 0f && d5 <= d6) { // Closest to the third corner.
                u = 0f;
                v = 0f;
                w = 1f;
            }
            else if (vb <= 0f && d2 >= 0f && d6 <= 0f) { // Closest to the edge between the first and third corners.
                w = d2 / (d2 - d6);
                u = 1f - w;
                v = 0f;
            }
            else if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) { // Closest to the edge between the second and third corners.
                w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                u = 0f;
                v = 1f - w;
            }
            else { // Closest to the inside of the triangle.
                float denominator = 1f / (va + vb + vc);
                v = vb * denominator;
                w = vc * denominator;
                u = 1f - v - w;
            }

            return (p - (a * u + b * v + c * w)).sqrMagnitude;
        }

        /// <summary>
        /// Method that adds the bones of a BoneWeight to a list of bones being blended.
        /// </summary>
        /// <param name="bones">Array of int, indexes of the bones being blended.</param>
        /// <param name="weights">Array of float, weights of the bones being blended.</param>
        /// <param name="count">Int, number of bones being blended.</param>
        /// <param name="boneWeight">BoneWeight, bones to add.</param>
        /// <param name="factor">Float, share of the BoneWeight in the blend.</param>
        private static void AddBoneWeight(int[] bones, float[] weights, ref int count, BoneWeight boneWeight, float factor) {
            AddBoneWeight(bones, weights, ref count, boneWeight.boneIndex0, boneWeight.weight0 * factor);
            AddBoneWeight(bones, weights, ref count, boneWeight.boneIndex1, boneWeight.weight1 * factor);
            AddBoneWeight(bones, weights, ref count, boneWeight.boneIndex2, boneWeight.weight2 * factor);
            AddBoneWeight(bones, weights, ref count, boneWeight.boneIndex3, boneWeight.weight3 * factor);
        }

        private static void AddBoneWeight(int[] bones, float[] weights, ref int count, int bone, float weight) {
            if (!(weight > 0f))
                return;

            for (int i = 0; i < count; i++) {
                if (bones[i] == bone) {
                    weights[i] += weight;
                    return;
                }
            }

            bones[count] = bone;
            weights[count++] = weight;
        }

        /// <summary>
        /// Function that makes a BoneWeight with the four heaviest bones of a list of bones being blended.
        /// </summary>
        /// <param name="bones">Array of int, indexes of the bones being blended.</param>
        /// <param name="weights">Array of float, weights of the bones being blended.</param>
        /// <param name="count">Int, number of bones being blended.</param>
        /// <param name="defaultBone">Int, index of the bone to use if there is no bone being blended.</param>
        /// <returns>BoneWeight, normalized weights of the four heaviest bones.</returns>
        private static BoneWeight GetBoneWeight(int[] bones, float[] weights, int count, int defaultBone) {
            // Put the four heaviest bones first.
            int keptCount = Math.Min(count, 4);
            float total = 0f;
            for (int i = 0; i < keptCount; i++) {
                int heaviest = i;
                for (int j = i + 1; j < count; j++) {
                    if (weights[j] > weights[heaviest])
                        heaviest = j;
                }

                (bones[i], bones[heaviest]) = (bones[heaviest], bones[i]);
                (weights[i], weights[heaviest]) = (weights[heaviest], weights[i]);
                total += weights[i];
            }

            if (keptCount == 0 || !(total > 0f))
                return new BoneWeight { boneIndex0 = defaultBone, weight0 = 1f };

            BoneWeight boneWeight = new BoneWeight { boneIndex0 = bones[0], weight0 = weights[0] / total };
            if (keptCount > 1) {
                boneWeight.boneIndex1 = bones[1];
                boneWeight.weight1 = weights[1] / total;
            }
            if (keptCount > 2) {
                boneWeight.boneIndex2 = bones[2];
                boneWeight.weight2 = weights[2] / total;
            }
            if (keptCount > 3) {
                boneWeight.boneIndex3 = bones[3];
                boneWeight.weight3 = weights[3] / total;
            }

            return boneWeight;
        }

        private static void SetCurvedStickMagicServer(GameObject gameObject, SkinnedMeshRenderer prefabSkinnedMeshRenderer, Configs.ClientConfig curve,
            string handedness) {
            try {
                SkinnedMeshRenderer skinnedMeshRenderer = null;
                bool replaceOldStick = false;
                try {
                    skinnedMeshRenderer = gameObject.GetComponent<SkinnedMeshRenderer>();
                    if (skinnedMeshRenderer == null)
                        replaceOldStick = true;
                }
                catch {
                    replaceOldStick = true;
                }

                MeshCollider meshCollider = gameObject.GetComponent<MeshCollider>();

                if (replaceOldStick) {
                    meshCollider.convex = true;

                    skinnedMeshRenderer = gameObject.AddComponent<SkinnedMeshRenderer>();
                    if (skinnedMeshRenderer.sharedMesh != null)
                        UnityEngine.GameObject.Destroy(skinnedMeshRenderer.sharedMesh);
                    skinnedMeshRenderer.sharedMesh = GetSharedMesh(prefabSkinnedMeshRenderer, curve.BladeLength);
                    skinnedMeshRenderer.updateWhenOffscreen = true;

                    // Create a dictionary of the target skeleton's bones for efficient lookup
                    Dictionary<string, Transform> boneMap = new Dictionary<string, Transform>();
                    Dictionary<string, BoneInfo> boneInfo = new Dictionary<string, BoneInfo>();

                    foreach (var t in prefabSkinnedMeshRenderer.rootBone.GetComponentsInChildren<Transform>()) {
                        boneMap[t.name] = t;
                        boneInfo[t.name] = new BoneInfo {
                            name = t.name,
                            localPosition = t.localPosition,
                            localRotation = t.localRotation,
                            localScale = t.localScale,
                        };
                    }

                    // Create the new bones array for the SkinnedMeshRenderer
                    Transform[] newBones = new Transform[prefabSkinnedMeshRenderer.bones.Length];
                    for (int i = 0; i < prefabSkinnedMeshRenderer.bones.Length; i++) {
                        string boneName = prefabSkinnedMeshRenderer.bones[i].name;
                        boneInfo[boneName].parentIndex = i;
                        if (boneMap.TryGetValue(boneName, out Transform mappedBone))
                            newBones[i] = UnityEngine.Object.Instantiate(mappedBone, mappedBone.position, mappedBone.rotation);
                        else {
                            Logging.LogError($"Could not find bone '{boneName}' in the target skeleton.");
                            return;
                        }
                    }

                    // Store the parent index for each bone
                    for (int i = 0; i < prefabSkinnedMeshRenderer.bones.Length; i++) {
                        Transform parent = prefabSkinnedMeshRenderer.bones[i].parent;
                        if (parent != null && boneMap.ContainsKey(parent.name))
                            newBones[i].SetParent(newBones.First(x => x.name.StartsWith(parent.name)), false);
                        else
                            newBones[i].SetParent(gameObject.transform, false);

                        newBones[i].localPosition = boneInfo.Values.First(x => x.parentIndex == i).localPosition;
                        newBones[i].localRotation = boneInfo.Values.First(x => x.parentIndex == i).localRotation;
                        newBones[i].localScale = boneInfo.Values.First(x => x.parentIndex == i).localScale;
                    }

                    skinnedMeshRenderer.bones = newBones;
                    skinnedMeshRenderer.rootBone = skinnedMeshRenderer.bones.First(x => x.name.StartsWith("Base"));

                    skinnedMeshRenderer.rootBone.SetParent(gameObject.transform, false);
                    SetBonesOnBindPoses(skinnedMeshRenderer);

                    // Remove old prefab gameObjects.
                    Transform baseClone = gameObject.transform.GetChild(0);
                    UnityEngine.GameObject.Destroy(baseClone.GetChild(0).gameObject);
                    Transform heelClone = baseClone.GetChild(2);
                    UnityEngine.GameObject.Destroy(heelClone.GetChild(0).gameObject);
                    Transform middleClone = heelClone.GetChild(1);
                    UnityEngine.GameObject.Destroy(middleClone.GetChild(0).gameObject);
                    Transform toeClone = middleClone.GetChild(1);
                    UnityEngine.GameObject.Destroy(toeClone.GetChild(0).gameObject);
                    Transform tipClone = toeClone.GetChild(1);
                    UnityEngine.GameObject.Destroy(tipClone.GetChild(0).gameObject);
                }

                // The player can have changed the length of the blade since the blade was curved.
                SetBladeLength(skinnedMeshRenderer, prefabSkinnedMeshRenderer, curve.BladeLength);

                // Set stick mesh values.
                SetTransformRotationForCurve(skinnedMeshRenderer, handedness, curve);

                // The blade is the same for every stick that has the same curve, handedness and blade length : its colliders are made once.
                int bladeLength = Math.Max(Configs.ClientConfig.BLADE_LENGTH_MIN, Math.Min(Configs.ClientConfig.BLADE_LENGTH_MAX, curve.BladeLength));
                string key = $"skater|{prefabSkinnedMeshRenderer.sharedMesh.GetHashCode()}|{handedness}|{curve.HeelCurve}|{curve.MiddleCurve}|{curve.ToeCurve}|{curve.TipCurve}|{bladeLength}|{GetBladeColliderTransformKey(gameObject.transform, null)}";
                SetBladeColliderMeshes(gameObject, meshCollider, key, () => CreateCurvedBladeColliderMeshes(skinnedMeshRenderer));
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetCurvedStickMagicServer)}.\n{ex}");
            }
        }

        /// <summary>
        /// Function that makes the collision of a curved blade. (server-side)
        /// The stick is a moving rigidbody, so each of its mesh colliders has to be convex : a single collider wraps the whole
        /// curved blade like a stretched film and fills the hollow of the curve, the puck then hits the blade where there is nothing to see.
        /// The blade is cut in slices along its length instead, with one convex collider per slice, so the collision follows the curve.
        /// The colliders are all on the GameObject of the blade collider of the game, to keep its tag, layer and transform.
        /// </summary>
        /// <param name="skinnedMeshRenderer">SkinnedMeshRenderer, curved blade to bake the colliders from.</param>
        /// <returns>List of Mesh, one mesh per slice from the heel to the tip. Not empty.</returns>
        private static List<Mesh> CreateCurvedBladeColliderMeshes(SkinnedMeshRenderer skinnedMeshRenderer) {
            Mesh bakedMesh = new Mesh();
            List<Mesh> sliceMeshes;
            try {
                skinnedMeshRenderer.BakeMesh(bakedMesh);
                sliceMeshes = SliceCurvedBladeMesh(skinnedMeshRenderer, bakedMesh);
            }
            catch (Exception ex) {
                LogErrorOnce($"The curved blade can't be cut in slices, its collision will not follow the hollow of the curve.\n{ex}");
                sliceMeshes = new List<Mesh>();
            }

            if (sliceMeshes.Count == 0) {
                // Fallback on one collider for the whole blade.
                bakedMesh.name = CURVED_STICK_COLLIDER_MESH_NAME_PREFIX + new System.Random().Next(1000000);
                sliceMeshes.Add(bakedMesh);
            }
            else
                UnityEngine.Object.Destroy(bakedMesh);

            return sliceMeshes;
        }

        /// <summary>
        /// Function that cuts the mesh of a curved blade in slices along the length of the blade. (server-side)
        /// The slices are chosen on the blade before it is curved, where its length is a straight line.
        /// </summary>
        /// <param name="skinnedMeshRenderer">SkinnedMeshRenderer, curved blade.</param>
        /// <param name="bakedMesh">Mesh, mesh baked from the curved blade.</param>
        /// <returns>List of Mesh, one mesh per slice from the heel to the tip, empty if the blade can't be cut.</returns>
        private static List<Mesh> SliceCurvedBladeMesh(SkinnedMeshRenderer skinnedMeshRenderer, Mesh bakedMesh) {
            List<Mesh> sliceMeshes = new List<Mesh>();

            Mesh straightMesh = skinnedMeshRenderer.sharedMesh;
            Vector3[] straightVertices = straightMesh.vertices;
            Vector3[] curvedVertices = bakedMesh.vertices;
            int[] triangles = straightMesh.triangles;
            if (straightVertices.Length == 0 || straightVertices.Length != curvedVertices.Length || triangles.Length < 3)
                return sliceMeshes;

            // Direction of the length of the straight blade, from the bones where they were when the mesh was skinned.
            Vector3 lengthDirection = Vector3.zero;
            Matrix4x4[] bindposes = straightMesh.bindposes;
            Transform[] bones = skinnedMeshRenderer.bones;
            int heelIndex = Array.FindIndex(bones, x => x && x.name.StartsWith("Heel"));
            int tipIndex = Array.FindIndex(bones, x => x && x.name.StartsWith("Tip"));
            if (heelIndex >= 0 && tipIndex >= 0 && heelIndex < bindposes.Length && tipIndex < bindposes.Length) {
                lengthDirection = bindposes[tipIndex].inverse.MultiplyPoint3x4(Vector3.zero)
                    - bindposes[heelIndex].inverse.MultiplyPoint3x4(Vector3.zero);
            }

            if (lengthDirection.sqrMagnitude < 0.000001f) {
                // Bones not found : the length of the blade is its longest side.
                Vector3 size = straightMesh.bounds.size;
                if (size.x >= size.y && size.x >= size.z)
                    lengthDirection = Vector3.right;
                else if (size.y >= size.z)
                    lengthDirection = Vector3.up;
                else
                    lengthDirection = Vector3.forward;
            }
            lengthDirection.Normalize();

            float min = float.MaxValue, max = float.MinValue;
            foreach (Vector3 vertex in straightVertices) {
                float position = Vector3.Dot(vertex, lengthDirection);
                min = Math.Min(min, position);
                max = Math.Max(max, position);
            }

            float length = max - min;
            if (length <= 0f)
                return sliceMeshes;

            // Each triangle goes in the slice its center is in. A triangle brings its three corners with it,
            // so the slices overlap a little and leave no gap between them.
            List<int>[] slicesTriangles = new List<int>[CURVED_STICK_COLLIDER_SLICE_COUNT];
            for (int i = 0; i < slicesTriangles.Length; i++)
                slicesTriangles[i] = new List<int>();

            for (int i = 0; i + 2 < triangles.Length; i += 3) {
                Vector3 center = (straightVertices[triangles[i]] + straightVertices[triangles[i + 1]] + straightVertices[triangles[i + 2]]) / 3f;
                int slice = (int)((Vector3.Dot(center, lengthDirection) - min) / length * CURVED_STICK_COLLIDER_SLICE_COUNT);
                slice = Math.Max(0, Math.Min(CURVED_STICK_COLLIDER_SLICE_COUNT - 1, slice));
                slicesTriangles[slice].AddRange(new int[] { triangles[i], triangles[i + 1], triangles[i + 2] });
            }

            // A slice without enough triangles to have a volume is joined to the next one (the last one to the previous one).
            List<List<int>> keptSlices = new List<List<int>>();
            List<int> pendingTriangles = new List<int>();
            foreach (List<int> sliceTriangles in slicesTriangles) {
                pendingTriangles.AddRange(sliceTriangles);
                if (pendingTriangles.Count >= CURVED_STICK_COLLIDER_SLICE_MIN_TRIANGLES * 3) {
                    keptSlices.Add(pendingTriangles);
                    pendingTriangles = new List<int>();
                }
            }

            if (pendingTriangles.Count != 0) {
                if (keptSlices.Count == 0)
                    return sliceMeshes; // One slice for the whole blade : nothing to gain over the baked mesh.

                keptSlices[keptSlices.Count - 1].AddRange(pendingTriangles);
            }

            foreach (List<int> sliceTriangles in keptSlices) {
                Dictionary<int, int> newIndexes = new Dictionary<int, int>();
                List<Vector3> sliceVertices = new List<Vector3>();
                int[] newTriangles = new int[sliceTriangles.Count];
                for (int i = 0; i < sliceTriangles.Count; i++) {
                    if (!newIndexes.TryGetValue(sliceTriangles[i], out int newIndex)) {
                        newIndex = sliceVertices.Count;
                        newIndexes.Add(sliceTriangles[i], newIndex);
                        sliceVertices.Add(curvedVertices[sliceTriangles[i]]);
                    }

                    newTriangles[i] = newIndex;
                }

                Mesh sliceMesh = new Mesh {
                    name = CURVED_STICK_COLLIDER_MESH_NAME_PREFIX + new System.Random().Next(1000000),
                };
                sliceMesh.SetVertices(sliceVertices);
                sliceMesh.triangles = newTriangles;
                sliceMesh.RecalculateBounds();
                sliceMeshes.Add(sliceMesh);
            }

            return sliceMeshes;
        }

        private static void SetTransformRotationForCurve(SkinnedMeshRenderer skinnedMeshRenderer, string handedness, Configs.ClientConfig curve) {
            try {
                Transform heelTransform = skinnedMeshRenderer.bones.First(x => x.name.StartsWith("Heel")).transform;
                heelTransform.localRotation = new Quaternion(
                    heelTransform.localRotation.x,
                    handedness == CurvedStickAsset.RIGHT ? curve.HeelCurveF / -2f : curve.HeelCurveF / 2f,
                    handedness == CurvedStickAsset.RIGHT ? curve.HeelCurveF : curve.HeelCurveF / -1,
                    heelTransform.localRotation.w);

                Transform middleTransform = skinnedMeshRenderer.bones.First(x => x.name.StartsWith("Middle")).transform;
                middleTransform.localRotation = new Quaternion(
                    middleTransform.localRotation.x,
                    handedness == CurvedStickAsset.RIGHT ? curve.MiddleCurveF / -2f : curve.MiddleCurveF / 2f,
                    handedness == CurvedStickAsset.RIGHT ? curve.MiddleCurveF : curve.MiddleCurveF / -1,
                    middleTransform.localRotation.w);

                Transform toeTransform = skinnedMeshRenderer.bones.First(x => x.name.StartsWith("Toe")).transform;
                toeTransform.localRotation = new Quaternion(
                    toeTransform.localRotation.x,
                    handedness == CurvedStickAsset.RIGHT ? curve.ToeCurveF / -2f : curve.ToeCurveF / 2f,
                    handedness == CurvedStickAsset.RIGHT ? curve.ToeCurveF : curve.ToeCurveF / -1,
                    toeTransform.localRotation.w);

                Transform tipTransform = skinnedMeshRenderer.bones.First(x => x.name.StartsWith("Tip")).transform;
                float tipYValue = handedness == CurvedStickAsset.RIGHT ? curve.TipCurveF / -2f : curve.TipCurveF / 2f;
                if (tipYValue > 0.5f)
                    tipYValue = 0.5f;
                tipTransform.localRotation = new Quaternion(
                    tipTransform.localRotation.x,
                    tipYValue,
                    handedness == CurvedStickAsset.RIGHT ? curve.TipCurveF : curve.TipCurveF / -1,
                    tipTransform.localRotation.w);
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(SetTransformRotationForCurve)}.\n{ex}");
            }
        }

        private static Mesh DuplicateMesh(Mesh sourceMesh) {
            Mesh targetMesh = new Mesh {
                name = CURVED_STICK_MESH_NAME_PREFIX + new System.Random().Next(1000000),
                vertices = sourceMesh.vertices,
                normals = sourceMesh.normals,
                tangents = sourceMesh.tangents,
                triangles = sourceMesh.triangles,
                uv = sourceMesh.uv,
                colors = sourceMesh.colors,
                subMeshCount = sourceMesh.subMeshCount,
                bindposes = sourceMesh.bindposes,
                boneWeights = sourceMesh.boneWeights,
            };

            for (int i = 0; i < targetMesh.subMeshCount; ++i)
                targetMesh.SetSubMesh(i, sourceMesh.GetSubMesh(i));

            return targetMesh;
        }

        private static void SendNewCurvedStickValues() {
            if (ClientConfig.CheckCurveValues())
                AddClientChatMessage($"The curve was lowered to {FormatCurveStickForChat(ClientConfig, false)} to stay within the NHL limit (3/4 inch deep).");

            if (ClientConfig.CheckGoalieCurveValues())
                AddClientChatMessage($"The goalie curve was lowered to {FormatCurveStickForChat(ClientConfig, true)} to stay within the limit of a goalie stick (1.5 cm deep).");

            ClientConfig.Save();
            NetworkCommunication.SendData(
                Constants.NEW_CURVED_STICK_VALUES,
                FormatCurveStickForCommunication(ClientConfig),
                NetworkManager.ServerClientId,
                Constants.FROM_CLIENT_TO_SERVER,
                ClientConfig);
        }

        /// <summary>
        /// Function that writes the curves of a player for the messages between the server and the clients :
        /// the heel, middle, toe and tip curves of the skater stick, then the heel, middle and toe curves of the goalie stick,
        /// then the length of the blade of the skater stick.
        /// The newer values are at the end, so a mod version that doesn't know them still reads the ones it knows.
        /// </summary>
        /// <param name="config">ClientConfig, curves of the player.</param>
        /// <returns>String, curves separated by semicolons.</returns>
        private static string FormatCurveStickForCommunication(Configs.ClientConfig config) {
            return $"{config.HeelCurve};{config.MiddleCurve};{config.ToeCurve};{config.TipCurve};{config.GoalieHeelCurve};{config.GoalieMiddleCurve};{config.GoalieToeCurve};{config.BladeLength}";
        }

        /// <summary>
        /// Method that reads the curves of a player written by FormatCurveStickForCommunication.
        /// If the goalie curves are missing (message from a mod version that doesn't know them), the goalie stick takes
        /// the heel, middle and toe curves of the skater stick, which is what that version does.
        /// </summary>
        /// <param name="curve">ClientConfig, curves of the player to set.</param>
        /// <param name="values">Array of string, splitted message.</param>
        /// <param name="index">Int, index of the first curve value in the splitted message.</param>
        private static void ReadCurveStickFromCommunication(Configs.ClientConfig curve, string[] values, int index) {
            curve.HeelCurve = int.Parse(values[index]);
            curve.MiddleCurve = int.Parse(values[index + 1]);
            curve.ToeCurve = int.Parse(values[index + 2]);
            curve.TipCurve = int.Parse(values[index + 3]);

            if (values.Length >= index + 7) {
                curve.GoalieHeelCurve = int.Parse(values[index + 4]);
                curve.GoalieMiddleCurve = int.Parse(values[index + 5]);
                curve.GoalieToeCurve = int.Parse(values[index + 6]);
            }
            else {
                curve.GoalieHeelCurve = curve.HeelCurve;
                curve.GoalieMiddleCurve = curve.MiddleCurve;
                curve.GoalieToeCurve = curve.ToeCurve;
            }

            // A message without the length of the blade is from a mod version that doesn't make the blade longer.
            curve.BladeLength = values.Length >= index + 8 ? int.Parse(values[index + 7]) : Configs.ClientConfig.BLADE_LENGTH_MIN;
        }

        /// <summary>
        /// Function that gives the curves to show on the stick of the local player (client-side) : the ones of the client config,
        /// without the longer blade if the server doesn't allow it.
        /// </summary>
        /// <returns>ClientConfig, curves of the local player.</returns>
        private static Configs.ClientConfig GetLocalPlayerCurve() {
            if (ServerConfig.AllowBladeLength || ClientConfig.BladeLength == Configs.ClientConfig.BLADE_LENGTH_MIN)
                return ClientConfig;

            Configs.ClientConfig curve = new Configs.ClientConfig();
            ReadCurveStickFromCommunication(curve, FormatCurveStickForCommunication(ClientConfig).Split(';'), 0);
            curve.BladeLength = Configs.ClientConfig.BLADE_LENGTH_MIN;
            return curve;
        }

        /// <summary>
        /// Function that writes a curve to show it in the chat.
        /// </summary>
        /// <param name="config">ClientConfig, curves of the player.</param>
        /// <param name="isGoalie">Bool, true to write the curve of the goalie stick (heel, middle, toe),
        /// false for the one of the skater stick (heel, middle, toe, tip).</param>
        /// <returns>String, curve values separated by spaces.</returns>
        private static string FormatCurveStickForChat(Configs.ClientConfig config, bool isGoalie) {
            if (isGoalie)
                return $"{config.GoalieHeelCurve} {config.GoalieMiddleCurve} {config.GoalieToeCurve}";

            return $"{config.HeelCurve} {config.MiddleCurve} {config.ToeCurve} {config.TipCurve}";
        }

        /// <summary>
        /// Function that tells if the local player is playing as a goalie.
        /// </summary>
        /// <returns>Bool, true if the local player is a goalie.</returns>
        private static bool IsLocalPlayerGoalie() {
            Player localPlayer = PlayerRegistry.LocalPlayer;
            return localPlayer && localPlayer.Role == PlayerRole.Goalie;
        }

        /// <summary>
        /// Function that reads a curve value of the client config.
        /// </summary>
        /// <param name="jointIndex">Int, index of the joint in CURVE_JOINT_NAMES.</param>
        /// <param name="isGoalie">Bool, true for the curve of the goalie stick, false for the one of the skater stick.</param>
        /// <returns>Int, curve value.</returns>
        private static int GetClientCurveValue(int jointIndex, bool isGoalie) {
            switch (jointIndex) {
                case 0:
                    return isGoalie ? ClientConfig.GoalieHeelCurve : ClientConfig.HeelCurve;

                case 1:
                    return isGoalie ? ClientConfig.GoalieMiddleCurve : ClientConfig.MiddleCurve;

                case 2:
                    return isGoalie ? ClientConfig.GoalieToeCurve : ClientConfig.ToeCurve;

                default:
                    return isGoalie ? 0 : ClientConfig.TipCurve;
            }
        }

        /// <summary>
        /// Function that sets a curve value of the client config, kept within the minimum and maximum of its joint.
        /// </summary>
        /// <param name="jointIndex">Int, index of the joint in CURVE_JOINT_NAMES.</param>
        /// <param name="curveValue">Int, curve value.</param>
        /// <param name="isGoalie">Bool, true for the curve of the goalie stick, false for the one of the skater stick.</param>
        /// <returns>Bool, true if a value was set. False for the tip of the goalie stick, which has no tip curve.</returns>
        private static bool SetClientCurveValue(int jointIndex, int curveValue, bool isGoalie) {
            switch (jointIndex) {
                case 0:
                    curveValue = Math.Max(Configs.ClientConfig.HEEL_MIN, Math.Min(Configs.ClientConfig.HEEL_MAX, curveValue));
                    if (isGoalie)
                        ClientConfig.GoalieHeelCurve = curveValue;
                    else
                        ClientConfig.HeelCurve = curveValue;
                    return true;

                case 1:
                    curveValue = Math.Max(Configs.ClientConfig.MIDDLE_MIN, Math.Min(Configs.ClientConfig.MIDDLE_MAX, curveValue));
                    if (isGoalie)
                        ClientConfig.GoalieMiddleCurve = curveValue;
                    else
                        ClientConfig.MiddleCurve = curveValue;
                    return true;

                case 2:
                    curveValue = Math.Max(Configs.ClientConfig.TOE_MIN, Math.Min(Configs.ClientConfig.TOE_MAX, curveValue));
                    if (isGoalie)
                        ClientConfig.GoalieToeCurve = curveValue;
                    else
                        ClientConfig.ToeCurve = curveValue;
                    return true;

                case TIP_JOINT_INDEX:
                    if (isGoalie)
                        return false;

                    ClientConfig.TipCurve = Math.Max(Configs.ClientConfig.TIP_MIN, Math.Min(Configs.ClientConfig.TIP_MAX, curveValue));
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Method called when the handedness of a player has changed.
        /// Used to mirror the curve of the stick of that player.
        /// </summary>
        /// <param name="message">PlayerHandednessChanged, content of the event.</param>
        private static void Event_OnPlayerHandednessChanged(PlayerHandednessChanged message) {
            try {
                Player player = message.Player;
                if (!player || player.IsReplay || player.OwnerClientId > REPLAY_PLAYER_OFFSET)
                    return;

                if (player.IsLocalPlayer)
                    SetCurvedStick(player, GetLocalPlayerCurve());
                else
                    SetCurvedStick(player, _playersCurve[player.OwnerClientId]);
            }
            catch (KeyNotFoundException) { }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(Event_OnPlayerHandednessChanged)}.\n{ex}");
            }
        }

        /// <summary>
        /// Method called when the client has stopped on the client-side.
        /// Used to reset the config so that it doesn't carry over between servers.
        /// </summary>
        /// <param name="message">ClientStopped, content of the event.</param>
        public static void Event_OnClientStopped(ClientStopped message) {
            try {
                if (NetworkManager.Singleton == null || ServerFunc.IsDedicatedServer())
                    return;

                ServerConfig = new Configs.ServerConfig();

                _serverHasResponded = false;
                _askServerForStartupDataCount = 0;
            }
            catch (Exception ex) {
                Logging.LogError($"Error in {nameof(Event_OnClientStopped)}.\n{ex}");
            }
        }

        public static void AddClientChatMessage(string message) {
            ChatManager chatManager = GetChatManager();
            if (!chatManager) {
                Logging.LogError($"{nameof(ChatManager)} not found, can't add the chat message : {message}");
                return;
            }

            // The game cuts what doesn't fit in a chat message, so a long message is added as many.
            foreach (string messagePart in SplitChatMessage(message))
                chatManager.AddChatMessage(ChatMessage.CreateSystem(messagePart));
        }

        /// <summary>
        /// Function that splits a message between its lines in parts that fit in a chat message of the game.
        /// A line that is too long by itself is left as is, the game cuts it.
        /// </summary>
        /// <param name="message">String, message to split.</param>
        /// <returns>List of string, parts of the message, in order.</returns>
        internal static List<string> SplitChatMessage(string message) {
            List<string> messageParts = new List<string>();
            if (string.IsNullOrEmpty(message) || Encoding.UTF8.GetByteCount(message) <= MAX_CHAT_MESSAGE_BYTES) {
                messageParts.Add(message);
                return messageParts;
            }

            StringBuilder messagePart = new StringBuilder();
            int messagePartBytes = 0;
            bool hasLine = false;
            foreach (string line in message.Split('\n')) {
                int lineBytes = Encoding.UTF8.GetByteCount(line);
                if (hasLine && messagePartBytes + 1 + lineBytes > MAX_CHAT_MESSAGE_BYTES) {
                    messageParts.Add(messagePart.ToString());
                    messagePart.Clear();
                    messagePartBytes = 0;
                    hasLine = false;
                }

                if (hasLine) {
                    messagePart.Append('\n');
                    messagePartBytes++;
                }

                messagePart.Append(line);
                messagePartBytes += lineBytes;
                hasLine = true;
            }

            // A message that ends with a line break doesn't get a part that is only that line break.
            if (messagePart.Length != 0)
                messageParts.Add(messagePart.ToString());
            else if (messageParts.Count != 0)
                messageParts[messageParts.Count - 1] += "\n";

            return messageParts;
        }

        /// <summary>
        /// Function that returns the ChatManager of the game.
        /// The singletons of the game don't expose their instance anymore, so it has to be searched for.
        /// </summary>
        /// <returns>ChatManager, instance used by the game or null if there is none.</returns>
        private static ChatManager GetChatManager() {
            if (!_chatManager)
                _chatManager = UnityEngine.Object.FindAnyObjectByType<ChatManager>();

            return _chatManager;
        }

        /// <summary>
        /// Method that launches when the mod is being enabled.
        /// </summary>
        /// <returns>Bool, true if the mod successfully enabled.</returns>
        public bool OnEnable() {
            try {
                Logging.Log($"Enabling...", ServerConfig, true);

                if (Application.version != Constants.CURRENT_APPLICATION_VERSION)
                    Logging.LogWarning($"Server game version is {Application.version} and not {Constants.CURRENT_APPLICATION_VERSION} !");

                _harmony.PatchAll();

                Logging.Log($"Enabled.", ServerConfig, true);

                if (ServerFunc.IsDedicatedServer()) {
                    if (NetworkManager.Singleton != null && NetworkManager.Singleton.CustomMessagingManager != null) {
                        Logging.Log($"RegisterNamedMessageHandler {Constants.FROM_CLIENT_TO_SERVER}.", ServerConfig);
                        NetworkManager.Singleton.CustomMessagingManager.RegisterNamedMessageHandler(Constants.FROM_CLIENT_TO_SERVER, ReceiveData);
                        _hasRegisteredWithNamedMessageHandler = true;
                    }

                    Logging.Log("Setting server sided config.", ServerConfig, true);
                    ServerConfig = Configs.ServerConfig.ReadConfig();
                }
                else {
                    Logging.Log("Setting client sided config.", ServerConfig, true);
                    ClientConfig = Configs.ClientConfig.ReadConfig();
                }

                Logging.Log("Subscribing to events.", ServerConfig, true);

                if (ServerFunc.IsDedicatedServer()) {
                    EventManager.Subscribe<ClientConnectedToServer>(Event_OnClientConnectedToServer);
                    EventManager.Subscribe<ClientDisconnectedFromServer>(Event_OnClientDisconnectedFromServer);
                    EventManager.Subscribe<GameStateChanged>(Event_OnGameStateChanged);
                }
                else {
                    EventManager.Subscribe<ClientStopped>(Event_OnClientStopped);
                }

                EventManager.Subscribe<PlayerHandednessChanged>(Event_OnPlayerHandednessChanged);

                return true;
            }
            catch (Exception ex) {
                Logging.LogError($"Failed to enable.\n{ex}");
                return false;
            }
        }

        /// <summary>
        /// Method that launches when the mod is being disabled.
        /// </summary>
        /// <returns>Bool, true if the mod successfully disabled.</returns>
        public bool OnDisable() {
            try {
                Logging.Log("Unsubscribing from events.", ServerConfig, true);

                if (ServerFunc.IsDedicatedServer()) {
                    EventManager.Unsubscribe<ClientConnectedToServer>(Event_OnClientConnectedToServer);
                    EventManager.Unsubscribe<ClientDisconnectedFromServer>(Event_OnClientDisconnectedFromServer);
                    EventManager.Unsubscribe<GameStateChanged>(Event_OnGameStateChanged);
                }
                else {
                    EventManager.Unsubscribe<ClientStopped>(Event_OnClientStopped);
                }

                EventManager.Unsubscribe<PlayerHandednessChanged>(Event_OnPlayerHandednessChanged);

                _hasRegisteredWithNamedMessageHandler = false;
                _serverHasResponded = false;
                _askServerForStartupDataCount = 0;
                _playersCurve.Clear();
                _chatManager = null;
                RemoveCreatedGameObjects();
                foreach (Mesh curvedTapeMesh in _curvedTapeMeshes.Values) {
                    if (curvedTapeMesh)
                        UnityEngine.Object.Destroy(curvedTapeMesh);
                }
                _curvedTapeMeshes.Clear();
                foreach (Mesh sharedMesh in _sharedMeshes.Values) {
                    if (sharedMesh)
                        UnityEngine.Object.Destroy(sharedMesh);
                }
                _sharedMeshes.Clear();
                foreach (Mesh sharedMesh in _sharedBladeLengthMeshes.Values) {
                    if (sharedMesh)
                        UnityEngine.Object.Destroy(sharedMesh);
                }
                _sharedBladeLengthMeshes.Clear();
                _bladeLengthenings.Clear();
                _stickSkins.Clear();
                _pendingTapeMeshes.Clear();
                ClearGoalieStickData();
                ClearBladeColliderMeshes();
                lock (_loggedErrors)
                    _loggedErrors.Clear();

                try {
                    if (_curvedStickAsset != null)
                        _curvedStickAsset.DestroyGameObjects();
                }
                catch (Exception ex) {
                    Logging.LogError($"Failed {nameof(_curvedStickAsset)}.{nameof(_curvedStickAsset.DestroyGameObjects)} in {nameof(OnDisable)}.\n{ex}");
                }

                Logging.Log($"Disabling...", ServerConfig, true);

                _harmony.UnpatchSelf();
                RendererUtils_SwapMaterial_Patch.Clear();

                Logging.Log($"Disabled.", ServerConfig, true);
                return true;
            }
            catch (Exception ex) {
                Logging.LogError($"Failed to disable.\n{ex}");
                return false;
            }
        }

        public static T GetPrivateField<T>(Type typeContainingField, object instanceOfType, string fieldName) {
            if (instanceOfType == null)
                return (T)typeContainingField.GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static).GetValue(instanceOfType);
            else
                return (T)typeContainingField.GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(instanceOfType);
        }

        /// <summary>
        /// Class containing the skinning data of the curved stick mesh, with its triangles sorted in a grid
        /// to quickly find the closest one to a point.
        /// </summary>
        internal class StickSkin {
            /// <summary>
            /// Const float, size of the cells of the grid. The closest triangle is found right away for the points closer than that to the stick.
            /// </summary>
            private const float CELL_SIZE = 0.008f;

            /// <summary>
            /// Const int, maximum number of cells a triangle is added to. Bigger triangles are checked for every point instead.
            /// </summary>
            private const int MAX_CELLS_PER_TRIANGLE = 512;

            private readonly Dictionary<long, List<int>> _grid = new Dictionary<long, List<int>>();
            private readonly List<int> _bigTriangles = new List<int>();

            internal Mesh Mesh { get; }
            internal Vector3[] Vertices { get; }
            internal BoneWeight[] BoneWeights { get; }
            internal int[] Triangles { get; }
            internal Matrix4x4[] Bindposes { get; }

            internal StickSkin(Mesh mesh, Vector3[] vertices, BoneWeight[] boneWeights, int[] triangles, Matrix4x4[] bindposes) {
                Mesh = mesh;
                Vertices = vertices;
                BoneWeights = boneWeights;
                Triangles = triangles;
                Bindposes = bindposes;

                // Every triangle is added to all the cells that are at less than a cell of it,
                // so the cell of a point contains all the triangles that are at less than a cell of that point.
                for (int i = 0; i + 2 < triangles.Length; i += 3) {
                    Vector3 a = vertices[triangles[i]];
                    Vector3 b = vertices[triangles[i + 1]];
                    Vector3 c = vertices[triangles[i + 2]];

                    int minX = GetCell(Math.Min(a.x, Math.Min(b.x, c.x)) - CELL_SIZE), maxX = GetCell(Math.Max(a.x, Math.Max(b.x, c.x)) + CELL_SIZE);
                    int minY = GetCell(Math.Min(a.y, Math.Min(b.y, c.y)) - CELL_SIZE), maxY = GetCell(Math.Max(a.y, Math.Max(b.y, c.y)) + CELL_SIZE);
                    int minZ = GetCell(Math.Min(a.z, Math.Min(b.z, c.z)) - CELL_SIZE), maxZ = GetCell(Math.Max(a.z, Math.Max(b.z, c.z)) + CELL_SIZE);

                    if ((long)(maxX - minX + 1) * (maxY - minY + 1) * (maxZ - minZ + 1) > MAX_CELLS_PER_TRIANGLE) {
                        _bigTriangles.Add(i);
                        continue;
                    }

                    for (int x = minX; x <= maxX; x++) {
                        for (int y = minY; y <= maxY; y++) {
                            for (int z = minZ; z <= maxZ; z++) {
                                long key = GetKey(x, y, z);
                                if (!_grid.TryGetValue(key, out List<int> cell)) {
                                    cell = new List<int>();
                                    _grid.Add(key, cell);
                                }

                                cell.Add(i);
                            }
                        }
                    }
                }
            }

            /// <summary>
            /// Function that finds the closest triangle of the stick to a point.
            /// </summary>
            /// <param name="point">Vector3, point in the space of the mesh of the stick.</param>
            /// <param name="u">Float, weight of the first corner of the triangle in the closest point.</param>
            /// <param name="v">Float, weight of the second corner of the triangle in the closest point.</param>
            /// <param name="w">Float, weight of the third corner of the triangle in the closest point.</param>
            /// <returns>Int, index in Triangles of the first corner of the closest triangle, or -1 if there is none.</returns>
            internal int GetClosestTriangle(Vector3 point, out float u, out float v, out float w) {
                int closestTriangle = -1;
                float closestSqrDistance = float.MaxValue;
                u = v = w = 0f;

                if (_grid.TryGetValue(GetKey(GetCell(point.x), GetCell(point.y), GetCell(point.z)), out List<int> cell)) {
                    foreach (int triangle in cell)
                        CheckTriangle(triangle, point, ref closestTriangle, ref closestSqrDistance, ref u, ref v, ref w);
                }

                foreach (int triangle in _bigTriangles)
                    CheckTriangle(triangle, point, ref closestTriangle, ref closestSqrDistance, ref u, ref v, ref w);

                // A triangle found at less than a cell is the closest one, because all the ones that close were checked.
                if (closestSqrDistance <= CELL_SIZE * CELL_SIZE)
                    return closestTriangle;

                // The cells around the one of the point contain all the triangles that are at less than two cells of the point.
                int cellX = GetCell(point.x), cellY = GetCell(point.y), cellZ = GetCell(point.z);
                for (int x = cellX - 1; x <= cellX + 1; x++) {
                    for (int y = cellY - 1; y <= cellY + 1; y++) {
                        for (int z = cellZ - 1; z <= cellZ + 1; z++) {
                            if ((x != cellX || y != cellY || z != cellZ) && _grid.TryGetValue(GetKey(x, y, z), out cell)) {
                                foreach (int triangle in cell)
                                    CheckTriangle(triangle, point, ref closestTriangle, ref closestSqrDistance, ref u, ref v, ref w);
                            }
                        }
                    }
                }

                if (closestSqrDistance <= 4f * CELL_SIZE * CELL_SIZE)
                    return closestTriangle;

                // Point far from the stick : all the triangles are checked.
                for (int triangle = 0; triangle + 2 < Triangles.Length; triangle += 3)
                    CheckTriangle(triangle, point, ref closestTriangle, ref closestSqrDistance, ref u, ref v, ref w);

                return closestTriangle;
            }

            private void CheckTriangle(int triangle, Vector3 point, ref int closestTriangle, ref float closestSqrDistance, ref float closestU, ref float closestV,
                ref float closestW) {
                float sqrDistance = GetClosestPointOnTriangle(point, Vertices[Triangles[triangle]], Vertices[Triangles[triangle + 1]], Vertices[Triangles[triangle + 2]],
                    out float u, out float v, out float w);

                // Never true for a degenerate triangle, because its distance is not a number.
                if (sqrDistance < closestSqrDistance) {
                    closestSqrDistance = sqrDistance;
                    closestTriangle = triangle;
                    closestU = u;
                    closestV = v;
                    closestW = w;
                }
            }

            private static int GetCell(float position) {
                return (int)Math.Floor(position / CELL_SIZE);
            }

            private static long GetKey(int x, int y, int z) {
                return ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
            }
        }

        private class BoneInfo {
            public string name;
            public int parentIndex;
            public Vector3 localPosition;
            public Quaternion localRotation;
            public Vector3 localScale;
        }
    }
}
