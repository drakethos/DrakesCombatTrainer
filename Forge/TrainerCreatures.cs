using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrakesCombatTrainer.Forge;

/// <summary>
/// The Trainer and the Training Bjorn, built inside the Trainer: no Forge Runtime needed. This is Forge Runtime's
/// "creature" recipe path (Forge/Runtime ComponentChanges, FieldSetter, ForgeGame clone and registration) cut down to
/// what these two need, with the recipes written in code instead of a ForgePack:
/// clone the base prefab under an inactive holder (no Awake runs) → swap, remove and add components → name → fields →
/// register it in every ZNetScene, which makes it a network prefab that saves with the world.
/// </summary>
internal static class TrainerCreatures
{
    private sealed class Recipe
    {
        public string Id = "", Base = "Player", Name = "";
        public (string From, Type To) Replace;
        public string[] Remove = Array.Empty<string>();
        public Type[] Add = Array.Empty<Type>();
        public Dictionary<string, Dictionary<string, object>> Fields = new();
    }

    private static Recipe[] Recipes() => new[]
    {
        new Recipe
        {
            Id = ArenaTrainer.PrefabName, Name = "the Trainer",
            Replace = ("Player", typeof(ArenaTrainer)),
            Remove = new[] { "PlayerController", "Talker", "Skills" },
            Add = new[] { typeof(TrainerAI), typeof(TrainerTalk), typeof(CharacterDrop) },
            Fields = new()
            {
                ["ArenaTrainer"] = new()
                {
                    ["m_group"] = "DCT_Trainer", ["m_faction"] = "Players", ["m_health"] = 600f, ["m_boss"] = false,
                    ["m_maxStamina"] = 80f, ["m_staminaRegen"] = 8f, ["m_staminaRegenDelay"] = 1f, ["m_dodgeStamina"] = 15f,
                    ["m_hairItem"] = "Hair6", ["m_beardItem"] = "Beard10",
                    ["m_defaultItems"] = new[] { "THSwordKrom", "ArmorPaddedCuirass", "ArmorPaddedGreaves" },
                },
                ["TrainerAI"] = new() { ["m_viewRange"] = 30f, ["m_hearRange"] = 30f, ["m_pathAgentType"] = "Humanoid" },
                ["ZNetView"] = new() { ["m_persistent"] = true },
            },
        },
        new Recipe
        {
            Id = TrainingBjornPrefab.PrefabName, Name = "Training Bjorn",
            Replace = ("Player", typeof(TrainingBjorn)),
            Remove = new[] { "PlayerController", "Talker", "Skills" },
            Add = new[] { typeof(TrainerAI), typeof(CharacterDrop) },
            Fields = new()
            {
                ["TrainingBjorn"] = new()
                {
                    ["m_group"] = "DCT_Training", ["m_faction"] = "ForestMonsters", ["m_health"] = 300f, ["m_boss"] = false,
                    ["m_maxStamina"] = 50f, ["m_staminaRegen"] = 6f, ["m_staminaRegenDelay"] = 1f, ["m_dodgeStamina"] = 15f,
                    ["m_defaultItems"] = new[] { "SwordBronze", "ShieldBronzeBuckler", "HelmetBronze", "ArmorBronzeChest", "ArmorBronzeLegs" },
                },
                ["TrainerAI"] = new() { ["m_viewRange"] = 30f, ["m_hearRange"] = 30f, ["m_pathAgentType"] = "Humanoid" },
                ["ZNetView"] = new() { ["m_persistent"] = true },
            },
        },
    };

    private static readonly Dictionary<string, GameObject> Built = new();
    private static GameObject? _holder;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private static readonly AccessTools.FieldRef<ZNetScene, Dictionary<int, GameObject>> NamedPrefabs =
        AccessTools.FieldRefAccess<ZNetScene, Dictionary<int, GameObject>>("m_namedPrefabs");

    /// <summary>ZNetScene.Awake postfix: build once (the game's prefabs are there now), register in this scene.</summary>
    public static void OnSceneAwake(ZNetScene scene)
    {
        foreach (var r in Recipes())
        {
            try
            {
                if (!Built.TryGetValue(r.Id, out var prefab) || prefab == null)
                {
                    if (scene.GetPrefab(r.Id) != null)
                    {
                        TrainerPlugin.Log.LogInfo($"{r.Id}: already registered by another mod; using that one.");
                        continue;
                    }
                    prefab = Build(scene, r);
                    if (prefab == null) continue;
                    Built[r.Id] = prefab;
                }
                Register(scene, prefab);
            }
            catch (Exception ex)
            {
                TrainerPlugin.Log.LogError($"{r.Id}: could not build: {ex}");
            }
        }
    }

    private static GameObject? Build(ZNetScene scene, Recipe r)
    {
        var source = scene.GetPrefab(r.Base);
        if (source == null || source.GetComponent<Character>() == null)
        {
            TrainerPlugin.Log.LogError($"{r.Id}: no creature prefab '{r.Base}'.");
            return null;
        }
        if (_holder == null)
        {
            _holder = new GameObject("DCT_Prefabs");
            _holder.SetActive(false);
            Object.DontDestroyOnLoad(_holder);
        }
        var prefab = Object.Instantiate(source, _holder.transform, false);
        prefab.name = r.Id;

        var warnings = new List<string>();
        Replace(prefab, r.Replace.From, r.Replace.To, warnings);
        foreach (var name in r.Remove)
        {
            var type = AccessTools.TypeByName(name);
            foreach (var c in type != null ? prefab.GetComponents(type) : Array.Empty<Component>())
                Object.DestroyImmediate(c);
        }
        foreach (var type in r.Add)
            if (prefab.GetComponent(type) == null) prefab.AddComponent(type);
        if (prefab.GetComponent<Character>() is { } character) character.m_name = r.Name;

        foreach (var comp in r.Fields)
        {
            var target = prefab.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == comp.Key);
            if (target == null) { warnings.Add($"no {comp.Key} component"); continue; }
            foreach (var f in comp.Value)
            {
                try { SetField(scene, target, f.Key, f.Value); }
                catch (Exception ex) { warnings.Add($"{comp.Key}.{f.Key}: {ex.Message}"); }
            }
        }
        foreach (var w in warnings) TrainerPlugin.Log.LogWarning($"{r.Id}: {w}");
        TrainerPlugin.Log.LogInfo($"{r.Id}: built from {r.Base}.");
        return prefab;
    }

    /// <summary>
    /// Player → a Humanoid subclass of ours: the shared base classes' fields are copied (speeds, eye, effects, unarmed
    /// weapon...), every reference to the old component elsewhere on the prefab is pointed at the new one, then the old one
    /// goes. The prefab is inactive, so no Awake runs on either.
    /// </summary>
    private static void Replace(GameObject prefab, string fromName, Type to, List<string> warnings)
    {
        var from = AccessTools.TypeByName(fromName);
        var old = from != null ? prefab.GetComponent(from) : null;
        if (old == null) { warnings.Add($"replace: no {fromName}"); return; }
        var shared = to.BaseType;
        while (shared != null && !shared.IsAssignableFrom(from)) shared = shared.BaseType;
        if (shared == null || shared.Assembly == typeof(MonoBehaviour).Assembly) { warnings.Add($"replace: {to.Name} shares no base with {fromName}"); return; }

        var neu = prefab.AddComponent(to);
        for (var t = shared; t != null && t.Assembly != typeof(MonoBehaviour).Assembly; t = t.BaseType)
            foreach (var f in t.GetFields(Fields))
            {
                if (f.IsNotSerialized || f.IsInitOnly || f.IsLiteral) continue;
                try { f.SetValue(neu, f.GetValue(old)); }
                catch (Exception ex) { warnings.Add($"replace: {t.Name}.{f.Name} not copied ({ex.Message})"); }
            }
        foreach (var c in prefab.GetComponentsInChildren<Component>(true))
        {
            if (c == null || c == old || c == neu) continue;
            for (var t = c.GetType(); t != null && t.Assembly != typeof(MonoBehaviour).Assembly; t = t.BaseType)
                foreach (var f in t.GetFields(Fields))
                    if (!f.IsInitOnly && f.FieldType.IsAssignableFrom(from) && f.FieldType.IsAssignableFrom(to) && ReferenceEquals(f.GetValue(c), old))
                        f.SetValue(c, neu);
        }
        Object.DestroyImmediate(old);
    }

    private static void SetField(ZNetScene scene, Component target, string name, object value)
    {
        FieldInfo? field = null;
        for (var t = target.GetType(); t != null && field == null; t = t.BaseType) field = t.GetField(name, Fields);
        if (field == null) throw new MissingFieldException($"{target.GetType().Name} has no field '{name}'");
        var type = field.FieldType;
        object? v = value;
        if (type.IsEnum && value is string e) v = Enum.Parse(type, e, true);
        else if (type == typeof(GameObject[]) && value is string[] names)
            v = names.Select(n => scene.GetPrefab(n) ?? throw new FormatException($"no prefab named '{n}'")).ToArray();
        else if (type.IsPrimitive && value is IConvertible) v = Convert.ChangeType(value, type, System.Globalization.CultureInfo.InvariantCulture);
        field.SetValue(target, v);
    }

    private static void Register(ZNetScene scene, GameObject prefab)
    {
        var named = NamedPrefabs(scene);
        var hash = prefab.name.GetStableHashCode();
        if (named == null || named.ContainsKey(hash)) return;
        scene.m_prefabs.Add(prefab);
        named.Add(hash, prefab);
    }

    [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
    internal static class SceneAwakePatch
    {
        private static void Postfix(ZNetScene __instance) => OnSceneAwake(__instance);
    }
}
