using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// The sparring partners' brain (the Trainer, a Bjorn fighter): a BaseAI (so the game treats it like any creature's AI: it runs only on the owner, it uses the
/// game's pathing) that calls Humanoid methods directly: MoveTowards, StartAttack, our SetBlocking and Dodge. The spike has
/// a small version of CombatBot's fighter logic: it reads the trainee's swing, raises the guard just before the hit
/// (parry) or rolls, and in Spar mode swings back. Phase 1 moves CombatBot's full decision logic onto this body.
/// </summary>
public sealed class TrainerAI : BaseAI
{
    public enum Mode { Idle, Hold, Spar, DefendParry, DefendDodge, Dummy }   // Hold: hands off (code drives it directly); Dummy: stands and takes it

    public Mode m_mode = Mode.Idle;
    public Character? m_trainee;
    public float m_parryLead = 0.12f;          // raise the guard this long before the predicted hit
    /// <summary>How well it plays: human reaction times, jitter, lapses (<see cref="FighterProfile"/>).</summary>
    internal FighterProfile m_profile = FighterProfile.Get("Fighter");
    public int Lapses, LateReads;
    public float LastReaction;
    public float m_hitDelayGuess = 0.45f;      // trainee swing start -> hit, learned from real hits

    private TrainerBody _me = null!;
    private bool _traineeWasAttacking;
    private float _traineeSwingAt = -1f;
    private float _blockFrom = -1f, _blockTo = -1f, _dodgeAt = -1f;
    private float _nextSwing;
    public int Swings, Dodges, GuardsRaised;

    public override void Awake()
    {
        base.Awake();
        _me = GetComponent<TrainerBody>();
        _me.m_onDamaged += (dmg, attacker) => Learn(attacker);
    }

    /// <summary>Learn the trainee's swing timing from hits that reached us (blocked or not).</summary>
    private void Learn(Character? attacker)
    {
        if (attacker == null || attacker != m_trainee || _traineeSwingAt < 0f) return;
        var d = Time.time - _traineeSwingAt;
        if (d > 0.1f && d < 2f) m_hitDelayGuess = Mathf.Lerp(m_hitDelayGuess, d, 0.5f);
    }

    /// <summary>MonsterAI equips the best weapon every update; a BaseAI does not, so the sword would stay in the bag.</summary>
    private void EnsureWeapon()
    {
        var current = _me.GetCurrentWeapon();
        if (current != null && current.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Hands && current != _me.m_unarmedWeapon?.m_itemData) return;
        foreach (var item in _me.GetInventory().GetAllItems())
            if (item.IsWeapon() && !item.m_equipped)
            {
                _me.EquipItem(item, false);
                return;
            }
    }

    /// <summary>Idle: walk back to the post if pushed off it, then face the nearest player who is close (people talk to him).</summary>
    private void IdleAtPost()
    {
        var post = _me is ArenaTrainer trainer ? trainer.Post : transform.position;
        var off = post - transform.position;
        off.y = 0f;
        if (off.magnitude > 1.5f)
        {
            MoveTowards(off.normalized, false);
            return;
        }
        StopMoving();
        Player? nearest = null;
        var best = 36f;
        foreach (var p in Player.GetAllPlayers())
        {
            var d = (p.transform.position - transform.position).sqrMagnitude;
            if (d < best) { best = d; nearest = p; }
        }
        if (nearest != null)
        {
            var look = nearest.transform.position - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f) _me.SetLookDir(look.normalized);
        }
    }

    public override bool UpdateAI(float dt)
    {
        if (!base.UpdateAI(dt)) return false;    // not the owner, or dead: nothing to drive
        EnsureWeapon();
        if (m_mode == Mode.Hold) return true;
        var t = m_trainee;
        if (m_mode == Mode.Idle || t == null || t.IsDead())
        {
            _me.SetBlocking(false);
            IdleAtPost();
            return true;
        }

        var now = Time.time;
        var to = t.transform.position - transform.position;
        to.y = 0f;
        var dist = to.magnitude;
        var dir = dist > 0.01f ? to / dist : transform.forward;
        if (!_me.InAttack() && !_me.InDodge()) _me.SetLookDir(dir);

        // combo practice: a dummy that faces you and keeps within reach, guard down, hands down
        if (m_mode == Mode.Dummy)
        {
            _me.SetBlocking(false);
            if (dist > 3.2f) MoveTowards(dir, false);
            else StopMoving();
            return true;
        }

        // read the trainee's swing once, like a person watching the shoulder: it can only act after a human reaction time
        var attacking = t is Humanoid h && h.InAttack();
        if (attacking && !_traineeWasAttacking && dist < 4f)
        {
            _traineeSwingAt = now;
            var hitAt = now + m_hitDelayGuess;
            var prof = m_profile;
            var reaction = prof.SampleReaction();
            LastReaction = reaction;
            var canAct = now + reaction;
            if (Random.value < prof.Lapse) Lapses++;                                       // didn't see it coming
            else if (m_mode == Mode.DefendDodge) _dodgeAt = Mathf.Max(canAct, hitAt - 0.2f + FighterProfile.Gauss(prof.Jitter));
            else if (m_mode == Mode.DefendParry)
            {
                _blockFrom = Mathf.Max(canAct, hitAt - m_parryLead + FighterProfile.Gauss(prof.Jitter));
                _blockTo = hitAt + 0.35f;
                GuardsRaised++;
            }
            else if (m_mode == Mode.Spar)
            {
                if (canAct > hitAt) LateReads++;                                           // saw it too late to answer
                else
                {
                    var roll = Random.value;
                    if (roll < prof.Parry)
                    {
                        _blockFrom = Mathf.Max(canAct, hitAt - m_parryLead + FighterProfile.Gauss(prof.Jitter));
                        _blockTo = hitAt + 0.35f;
                        GuardsRaised++;
                    }
                    else if (roll < prof.Parry + prof.Block)
                    {
                        _blockFrom = canAct;                                               // plain block: up as soon as it can
                        _blockTo = hitAt + 0.35f;
                        GuardsRaised++;
                    }
                    else if (roll < prof.Parry + prof.Block + prof.Dodge)
                        _dodgeAt = Mathf.Max(canAct, hitAt - 0.2f + FighterProfile.Gauss(prof.Jitter));
                }
            }
        }
        _traineeWasAttacking = attacking;

        if (_dodgeAt > 0f && now >= _dodgeAt)
        {
            _dodgeAt = -1f;
            var side = Vector3.Cross(Vector3.up, dir) * (Random.value < 0.5f ? 1f : -1f);
            if (_me.Dodge(side - dir * 0.3f)) Dodges++;
        }

        var block = now >= _blockFrom && now <= _blockTo;
        _me.SetBlocking(block);
        if (block || _me.InAttack() || _me.InDodge()) { StopMoving(); return true; }

        if (dist > 2.2f) MoveTowards(dir, dist > 6f);
        else
        {
            StopMoving();
            if (m_mode == Mode.Spar && now >= _nextSwing && _me.GetStamina() > 25f && _me.StartAttack(t, false))
            {
                Swings++;
                _nextSwing = now + m_profile.SwingGap * (0.8f + Random.value * 0.4f);
            }
        }
        return true;
    }
}
