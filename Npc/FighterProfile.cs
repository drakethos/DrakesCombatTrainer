using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// How well a sparring partner (the Trainer, a Bjorn fighter) plays: human, not machine. Every read of your swing takes a
/// reaction time drawn around <see cref="Reaction"/> (log-normal, like people), never under <see cref="MinReaction"/>: about
/// what a pro gamer manages, so even a Veteran can't answer a swing it hasn't had time to see. Timing has jitter, and now
/// and then it simply misses your swing (<see cref="Lapse"/>). The numbers follow DrakesTestLab's CombatBot profiles.
/// </summary>
internal sealed class FighterProfile
{
    /// <summary>The fastest a person reacts to a seen swing (visual reaction of a trained pro is ~0.15-0.2 s).</summary>
    public const float MinReaction = 0.18f;

    public string Name = "", Blurb = "";
    public float Reaction, ReactionSpread;
    public float Parry, Block, Dodge;       // chances to answer a swing it read in time, in that order
    public float Lapse;                     // a swing it doesn't see coming
    public float Jitter;                    // standard deviation of its timing (seconds)
    public float ParryLead = 0.12f;         // how early before the hit it aims to raise the guard for a parry
    public float SwingGap;                  // seconds between its own swings (± 20%)

    public static readonly FighterProfile[] All =
    {
        new() { Name = "Twig", Blurb = "Slow to react, rarely guards, swings when it remembers.",
                Reaction = 0.6f, ReactionSpread = 0.35f, Parry = 0.05f, Block = 0.35f, Dodge = 0.05f, Lapse = 0.25f, Jitter = 0.12f, SwingGap = 2.6f },
        new() { Name = "Trained", Blurb = "Blocks half your swings, parries now and then.",
                Reaction = 0.42f, ReactionSpread = 0.3f, Parry = 0.2f, Block = 0.45f, Dodge = 0.15f, Lapse = 0.15f, Jitter = 0.09f, SwingGap = 2.0f },
        new() { Name = "Fighter", Blurb = "Reads you well: parries, rolls, keeps the pressure on.",
                Reaction = 0.3f, ReactionSpread = 0.3f, Parry = 0.45f, Block = 0.3f, Dodge = 0.3f, Lapse = 0.1f, Jitter = 0.07f, SwingGap = 1.6f },
        new() { Name = "Veteran", Blurb = "Fast hands and few mistakes. Still only human.",
                Reaction = 0.22f, ReactionSpread = 0.25f, Parry = 0.75f, Block = 0.1f, Dodge = 0.5f, Lapse = 0.05f, Jitter = 0.045f, SwingGap = 1.3f },
    };

    public static FighterProfile Get(string name) =>
        System.Array.Find(All, p => p.Name.Equals(name, System.StringComparison.OrdinalIgnoreCase)) ?? All[2];

    /// <summary>A reaction time for one read: log-normal around <see cref="Reaction"/>, never faster than a human can.</summary>
    public float SampleReaction() => Mathf.Max(MinReaction, Reaction * Mathf.Exp(Gauss(ReactionSpread)));

    public static float Gauss(float sd)
    {
        var u1 = 1f - Random.value;
        var u2 = Random.value;
        return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Sin(2f * Mathf.PI * u2) * sd;
    }
}
