using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

// What the copied DrakeModsLibs UI (Libs/) used to get from Jotunn, done here without it: the Trainer has no Jotunn
// dependency. tools/vendor_libs.py points the copied code at these.

namespace DrakesCombatTrainer.LibsShims
{
    /// <summary>Valheim's own Averia fonts (the ones Jotunn hands out), found among the loaded fonts.</summary>
    internal static class ValheimFonts
    {
        private static Font? _regular, _bold;
        public static Font? Regular => _regular != null ? _regular : _regular = Find("AveriaSerifLibre-Regular");
        public static Font? Bold => _bold != null ? _bold : _bold = Find("AveriaSerifLibre-Bold");

        private static Font? Find(string name) =>
            Resources.FindObjectsOfTypeAll<Font>().FirstOrDefault(f => f != null && f.name == name);
    }

    internal static class LibsLog
    {
        public static void Warning(string msg) => TrainerPlugin.Log.LogWarning(msg);
        public static void Error(string msg) => TrainerPlugin.Log.LogError(msg);
    }

    /// <summary>
    /// Player input off while one of our windows is open, the way Jotunn's GUIManager.BlockInput does it: counted
    /// requests; the mouse is freed; Player.TakeInput answers false; TextInput.IsVisible answers true so the game's
    /// hotkeys stay quiet. The two patches go in on the first block.
    /// </summary>
    internal static class GameInputBlock
    {
        private static int _requests;
        public static bool Blocked { get; private set; }
        private static bool _patched;

        private static readonly FieldInfo? MouseCapture = AccessTools.Field(typeof(GameCamera), "m_mouseCapture");
        private static readonly MethodInfo? UpdateMouseCapture = AccessTools.Method(typeof(GameCamera), "UpdateMouseCapture");

        public static void BlockInput(bool on)
        {
            if (SceneManager.GetActiveScene().name != "main") return;
            _requests = on ? _requests + 1 : Math.Max(0, _requests - 1);
            if (!Blocked && _requests > 0) Set(true);
            else if (Blocked && _requests == 0) Set(false);
        }

        private static void Set(bool on)
        {
            if (on) EnsurePatched();
            Blocked = on;
            if (!on) _requests = 0;
            var cam = GameCamera.instance;
            if (cam == null) return;
            MouseCapture?.SetValue(cam, !on);
            UpdateMouseCapture?.Invoke(cam, null);
        }

        private static void EnsurePatched()
        {
            if (_patched) return;
            _patched = true;
            var h = new Harmony(TrainerPlugin.Guid + ".inputblock");
            h.Patch(AccessTools.Method(typeof(Player), nameof(Player.TakeInput)),
                    postfix: new HarmonyMethod(typeof(GameInputBlock), nameof(TakeInputPostfix)));
            h.Patch(AccessTools.Method(typeof(TextInput), nameof(TextInput.IsVisible)),
                    postfix: new HarmonyMethod(typeof(GameInputBlock), nameof(TextInputVisiblePostfix)));
        }

        private static void TakeInputPostfix(ref bool __result)
        {
            if (Blocked) __result = false;
        }

        private static void TextInputVisiblePostfix(ref bool __result)
        {
            if (Blocked) __result = true;
        }
    }
}
