using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

// Stand-ins for the cross-mod parts of DrakeModsLibs that the copied UI code (Libs/) mentions but the Trainer does not
// use: the shared item-tab host, the cross-mod settings and the HUD message patch. The Trainer has no DrakeModsLibs
// dependency and no cross-mod coordination, so these are inert. Hand-written (not copied): tools/vendor_libs.py
// leaves this folder alone.

namespace DrakesCombatTrainer.Libs.UI
{
    /// <summary>A tab in Libs' item tab host. The Trainer has none; only the shape the toolkit reads.</summary>
    public sealed class DrakeTabRegistration
    {
        public string Id = "";
        public string Title = "";
        public int Priority;
    }

    /// <summary>Libs' shared item tab host: never open in the Trainer.</summary>
    internal static class DrakeTabHost
    {
        public static bool IsOpen => false;
        public static string? ActiveTabId => null;
        public static ItemDrop.ItemData? CurrentItem => null;
        public static List<DrakeTabRegistration> GetUsableTabs(ItemDrop.ItemData? item) => new();
        public static bool OpenForItem(ItemDrop.ItemData? item, string? preferredTabId = null, Action? onClosed = null) => false;
        internal static void HideStripForToolkit() { }
    }
}

namespace DrakesCombatTrainer.Libs.Integration
{
    /// <summary>Libs' cross-mod settings: the Trainer always uses the new UI.</summary>
    internal static class DrakeIntegrationConfig
    {
        public static bool UseToolkitUi => true;
    }
}

namespace DrakesCombatTrainer.Libs.Patches
{
    /// <summary>Character.Message on Valheim 1.0 (5 arguments) or older builds (4), bound at run time.</summary>
    internal static class CharacterMessageInvoker
    {
        private static readonly MethodInfo? Message5 = AccessTools.Method(typeof(Character), nameof(Character.Message),
            new[] { typeof(MessageHud.MessageType), typeof(string), typeof(int), typeof(UnityEngine.Sprite), typeof(bool) });
        private static readonly MethodInfo? Message4 = AccessTools.Method(typeof(Character), nameof(Character.Message),
            new[] { typeof(MessageHud.MessageType), typeof(string), typeof(int), typeof(UnityEngine.Sprite) });

        internal static void Show(Character character, MessageHud.MessageType type, string msg, int amount, UnityEngine.Sprite? icon)
        {
            if (!character) return;
            try
            {
                if (Message5 != null) { Message5.Invoke(character, new object?[] { type, msg, amount, icon, false }); return; }
                Message4?.Invoke(character, new object?[] { type, msg, amount, icon });
            }
            catch (Exception) { /* a HUD line is never worth an error */ }
        }
    }
}
