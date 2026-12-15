using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>The Training Bjorn / Bjorn fighter: a sparring partner with the Player's body (ForgePack/items/training_bjorn.json).</summary>
public sealed class TrainingBjorn : TrainerBody
{
}

/// <summary>Lookup for the prefab Forge Runtime builds from ForgePack/items/training_bjorn.json.</summary>
internal static class TrainingBjornPrefab
{
    public const string PrefabName = "DCT_TrainingBjorn";

    public static GameObject? Prefab => ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(PrefabName) : null;

    public static List<TrainingBjorn> All() =>
        Character.GetAllCharacters().OfType<TrainingBjorn>().Where(c => c != null).ToList();
}
