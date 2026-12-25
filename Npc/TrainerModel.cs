using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrakesCombatTrainer;

/// <summary>
/// The Trainer's own body and sword: a stocky, one-eyed old fighter a head shorter than a player (built by art/trainer, embedded as trainer.bin).
/// His head and face are the game's own player head (<see cref="AddPlayerHead"/>).
/// Purely a look. The Player skeleton he was cloned with stays full size and hidden, and still runs everything that matters:
/// collider, reach, footing, animation events. A second, stout skeleton copies its joint rotations each frame and carries
/// this mesh, so every player animation plays on his shorter legs without changing how he fights.
/// All surfaces are the game's own materials (<see cref="Sources"/>), found at run time; the mod ships shapes and UVs only.
/// </summary>
[DefaultExecutionOrder(20000)]                                      // after the game's own LateUpdates (head look, foot IK)
public sealed class TrainerModel : MonoBehaviour
{
    private const float LegScale = 0.84f, TorsoScale = 0.89f, HeadScale = 1.05f;       // FIT in art/trainer/lib.py

    /// <summary>Material name in trainer.bin → the item (or Player) it is borrowed from, that material's name, and a tint.</summary>
    private static readonly Dictionary<string, (string Prefab, string Material, Color Tint)> Sources = new()
    {
        ["hair"] = ("Beard10", "PlayerHair", new Color(0.80f, 0.32f, 0.10f)),
        ["grey"] = ("Beard10", "PlayerHair", new Color(0.62f, 0.44f, 0.33f)),
        ["steel"] = ("ArmorPaddedCuirass", "Padded_mat", new Color(1f, 1f, 1.02f)),
        ["padded"] = ("ArmorPaddedCuirass", "Padded_mat", Color.white),
        ["iron"] = ("ArmorIronChest", "IronArmorChest_mat", new Color(0.64f, 0.61f, 0.58f)),
        ["jute"] = ("JuteRed", "jutered_mat", new Color(0.80f, 0.72f, 0.70f)),
        ["fur"] = ("ArmorWolfChest", "SilverArmourChest_mat", new Color(0.80f, 0.74f, 0.68f)),
        ["krom"] = ("THSwordKrom", "Krom_mat", Color.white),
    };

    private sealed class Bone { public string Name = "", Parent = ""; public Vector3 Rest; public Quaternion Rot; }
    private sealed class Part { public Mesh Mesh = null!; public string[] Materials = Array.Empty<string>(); }

    private static List<Bone>? _bones;
    private static int _skinned;                                    // the first _skinned bones carry the mesh; the rest are attach points
    private static Part? _body, _sword;
    private static bool _failed;
    private static readonly Dictionary<string, Material> Materials = new();
    private static readonly System.Reflection.FieldInfo? RightItem = AccessTools.Field(typeof(VisEquipment), "m_rightItemInstance");
    private static readonly System.Reflection.FieldInfo? RightBack = AccessTools.Field(typeof(VisEquipment), "m_rightBackItemInstance");

    private Transform[] _from = Array.Empty<Transform>(), _to = Array.Empty<Transform>();
    private Transform _visual = null!, _root = null!, _hips = null!, _chest = null!, _legL = null!, _legR = null!;
    private Vector3 _legMid;                                        // hip-joint midpoint in the hips' own axes
    private Transform _hand = null!, _back = null!;
    private GameObject _swordObject = null!;
    private VisEquipment? _vis;
    private readonly List<Renderer> _hidden = new();

    /// <summary>What it found and how it stands (tests read it).</summary>
    public string Report = "";
    public SkinnedMeshRenderer Renderer = null!;
    public SkinnedMeshRenderer? Head;

    /// <summary>Gives <paramref name="trainer"/> his own body. False (and he keeps the Player look) if anything is missing.</summary>
    public static bool Attach(ArenaTrainer trainer, GameObject visual)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || _failed) return false;   // dedicated server: nothing to draw
        if (trainer.GetComponent<TrainerModel>() != null) return true;
        try
        {
            Load();
            var model = trainer.gameObject.AddComponent<TrainerModel>();
            if (model.Build(visual.transform)) return true;
            Destroy(model);
        }
        catch (Exception ex) { TrainerPlugin.Log.LogError($"Trainer model: {ex}"); }
        _failed = true;
        return false;
    }

    // ---- the file ------------------------------------------------------------------------------------------------------
    private static void Load()
    {
        if (_body != null && _body.Mesh != null) return;
        using var raw = typeof(TrainerModel).Assembly.GetManifestResourceStream("trainer.bin") ?? throw new InvalidDataException("trainer.bin is not in the mod");
        using var r = new BinaryReader(new GZipStream(raw, CompressionMode.Decompress), Encoding.UTF8);
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "DCTM") throw new InvalidDataException("trainer.bin: not a Trainer model");
        var count = r.ReadInt32();
        _skinned = r.ReadInt32();
        _bones = new List<Bone>(count);
        for (var i = 0; i < count; i++)
        {
            var b = new Bone { Name = Name(r), Parent = Name(r), Rest = V3(r) };
            V3(r);                                                  // x axis (follows from the other two)
            var up = V3(r);
            b.Rot = Quaternion.LookRotation(V3(r), up);
            _bones.Add(b);
        }
        _body = ReadPart(r, "DCT_TrainerBody", true);
        _sword = ReadPart(r, "DCT_TrainerSword", false);
    }

    private static string Name(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
    private static Vector3 V3(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    private static Part ReadPart(BinaryReader r, string name, bool skinned)
    {
        var n = r.ReadInt32();
        var subs = r.ReadInt32();
        var pos = new Vector3[n];
        var normals = new Vector3[n];
        var uv = new Vector2[n];
        for (var i = 0; i < n; i++) pos[i] = V3(r);
        for (var i = 0; i < n; i++) normals[i] = V3(r);
        for (var i = 0; i < n; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
        var bi = r.ReadBytes(n * 4);
        var bw = r.ReadBytes(n * 4);
        var mesh = new Mesh { name = name, vertices = pos, normals = normals, uv = uv, subMeshCount = subs };
        var names = new string[subs];
        for (var s = 0; s < subs; s++)
        {
            names[s] = Name(r);
            var tris = new int[r.ReadInt32() * 3];
            for (var i = 0; i < tris.Length; i++) tris[i] = r.ReadUInt16();
            mesh.SetTriangles(tris, s);
        }
        if (skinned)
        {
            var weights = new BoneWeight[n];
            for (var i = 0; i < n; i++)
            {
                var k = i * 4;
                weights[i] = new BoneWeight
                {
                    boneIndex0 = bi[k], boneIndex1 = bi[k + 1], boneIndex2 = bi[k + 2], boneIndex3 = bi[k + 3],
                    weight0 = bw[k] / 255f, weight1 = bw[k + 1] / 255f, weight2 = bw[k + 2] / 255f, weight3 = bw[k + 3] / 255f,
                };
            }
            mesh.boneWeights = weights;
            mesh.bindposes = _bones!.Take(_skinned).Select(b => Matrix4x4.TRS(b.Rest, b.Rot, Vector3.one).inverse).ToArray();
        }
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return new Part { Mesh = mesh, Materials = names };
    }

    // ---- the game's materials --------------------------------------------------------------------------------------------
    private static Material? Borrow(string name)
    {
        if (Materials.TryGetValue(name, out var made) && made != null) return made;
        var (prefab, material, tint) = Sources[name];
        var go = prefab == "Player" ? ZNetScene.instance.GetPrefab(prefab) : ObjectDB.instance.GetItemPrefab(prefab);
        var source = go == null ? null : go.GetComponentsInChildren<Renderer>(true).SelectMany(x => x.sharedMaterials).FirstOrDefault(m => m != null && m.name.StartsWith(material, StringComparison.Ordinal));
        if (source == null) { TrainerPlugin.Log.LogWarning($"Trainer model: no material {material} on {prefab}."); return null; }
        var copy = new Material(source) { name = "DCT_" + name };
        // skin and hair are drawn by the game's Player shader, which tints with _SkinColor; the rest use _Color
        if (copy.HasProperty("_SkinColor") && copy.shader.name.EndsWith("Player", StringComparison.Ordinal)) copy.SetColor("_SkinColor", tint);
        else if (copy.HasProperty("_Color")) copy.SetColor("_Color", tint);
        // worn old plate, not polished: full metal mirrors the dark arena and turns black
        if (name is "steel" or "iron")
        {
            if (copy.HasProperty("_Metallic")) copy.SetFloat("_Metallic", copy.GetFloat("_Metallic") * 0.5f);
            if (copy.HasProperty("_MetalGloss")) copy.SetFloat("_MetalGloss", copy.GetFloat("_MetalGloss") * 0.6f);
            if (copy.HasProperty("_Glossiness")) copy.SetFloat("_Glossiness", copy.GetFloat("_Glossiness") * 0.6f);
        }
        TrainerPlugin.Log.LogDebug($"Trainer model: {name} = {source.name} | {source.shader.name} metal={(copy.HasProperty("_Metallic") ? copy.GetFloat("_Metallic") : -1f)} metalMap={copy.HasProperty("_MetallicGlossMap") && copy.GetTexture("_MetallicGlossMap") != null}");
        return Materials[name] = copy;
    }

    // ---- his body --------------------------------------------------------------------------------------------------------
    private bool Build(Transform visual)
    {
        _visual = visual;
        _vis = GetComponent<VisEquipment>();
        var mats = _body!.Materials.Select(Borrow).ToArray();
        var swordMats = _sword!.Materials.Select(Borrow).ToArray();
        if (mats.Concat(swordMats).Any(m => m == null)) return false;

        var theirs = new Dictionary<string, Transform>(StringComparer.Ordinal);
        foreach (var t in visual.GetComponentsInChildren<Transform>(true)) if (!theirs.ContainsKey(t.name)) theirs[t.name] = t;
        var lost = _bones!.Where(b => !theirs.ContainsKey(b.Name)).Select(b => b.Name).ToList();
        if (lost.Count > 0) { TrainerPlugin.Log.LogWarning("Trainer model: the Player skeleton has no " + string.Join(", ", lost)); return false; }

        _root = new GameObject("DCT_TrainerModel").transform;
        _root.SetParent(transform, false);
        var layer = _vis != null && _vis.m_bodyModel != null ? _vis.m_bodyModel.gameObject.layer : gameObject.layer;
        var mine = new Dictionary<string, Transform>(StringComparer.Ordinal);
        var rest = _bones!.ToDictionary(b => b.Name);
        _from = new Transform[_bones!.Count];
        _to = new Transform[_bones.Count];
        foreach (var b in _bones) mine[b.Name] = new GameObject(b.Name).transform;
        for (var i = 0; i < _bones.Count; i++)
        {
            var b = _bones[i];
            var t = mine[b.Name];
            if (rest.TryGetValue(b.Parent, out var p))
            {
                t.SetParent(mine[b.Parent], false);
                t.localPosition = Quaternion.Inverse(p.Rot) * (b.Rest - p.Rest);
                t.localRotation = Quaternion.Inverse(p.Rot) * b.Rot;
            }
            else
            {
                t.SetParent(_root, false);
                t.localPosition = b.Rest;
                t.localRotation = b.Rot;
            }
            _from[i] = theirs[b.Name];
            _to[i] = t;
        }
        _hips = mine["Hips"]; _hand = mine["RightHand_Attach"]; _back = mine["BackTwohanded_attach"];
        _legL = theirs["LeftUpLeg"]; _legR = theirs["RightUpLeg"]; _chest = theirs["Spine2"];
        _legMid = Quaternion.Inverse(rest["Hips"].Rot) * ((rest["LeftUpLeg"].Rest + rest["RightUpLeg"].Rest) / 2f - rest["Hips"].Rest);

        var body = new GameObject("DCT_Body") { layer = layer };
        body.transform.SetParent(_root, false);
        Renderer = body.AddComponent<SkinnedMeshRenderer>();
        Renderer.sharedMesh = _body.Mesh;
        Renderer.bones = _to.Take(_skinned).ToArray();
        Renderer.rootBone = _hips;
        Renderer.sharedMaterials = mats!;
        Renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * 3.2f);          // any pose, any roll

        if (!AddPlayerHead(theirs, mine, layer)) return false;

        _swordObject = new GameObject("DCT_Sword") { layer = layer };
        _swordObject.transform.SetParent(_hand, false);
        _swordObject.AddComponent<MeshFilter>().sharedMesh = _sword.Mesh;
        _swordObject.AddComponent<MeshRenderer>().sharedMaterials = swordMats!;

        // his Player renderers are hidden, so nothing "visible" is left to keep the animator awake
        if (visual.GetComponentInChildren<Animator>() is { } animator) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        Follow();
        Report = $"bones={_bones.Count} head={Head!.sharedMesh.name} verts={_body.Mesh.vertexCount} materials=[{string.Join(",", _body.Materials)}]";
        return true;
    }

    /// <summary>
    /// The game's player body, drawn a second time on his skeleton with everything below the shoulders folded away inside the
    /// chest: what shows is a real Valheim head and neck. Works on the mesh as it is (no need to read it).
    /// </summary>
    private bool AddPlayerHead(Dictionary<string, Transform> theirs, Dictionary<string, Transform> mine, int layer)
    {
        var body = _vis != null ? _vis.m_bodyModel : null;
        if (body == null || body.bones == null || body.bones.Length == 0) { TrainerPlugin.Log.LogWarning("Trainer model: no player body to take the head from."); return false; }
        var made = new Dictionary<string, Transform>(StringComparer.Ordinal);
        var bones = new Transform[body.bones.Length];
        for (var i = 0; i < bones.Length; i++)
        {
            var name = body.bones[i] != null ? body.bones[i].name : "";
            var scale = name is "Head" or "Jaw" or "Neck" ? HeadScale : name is "Spine2" or "LeftShoulder" or "RightShoulder" ? 0.85f : 0.001f;
            var on = scale > 0.01f && mine.ContainsKey(name) ? name : "Spine2";
            if (on != name) { name = "folded"; scale = 0.001f; }
            if (!made.TryGetValue(name, out var t))
            {
                t = new GameObject("DCT_Head_" + name).transform;
                t.SetParent(mine[on], false);
                // the mesh is in the armature's units: keep the size its own bone gives it
                t.localScale = theirs[on].lossyScale * (scale / Mathf.Max(0.0001f, transform.lossyScale.y));
                made[name] = t;
            }
            bones[i] = t;
        }
        var go = new GameObject("DCT_Head") { layer = layer };
        go.transform.SetParent(_root, false);
        Head = go.AddComponent<SkinnedMeshRenderer>();
        Head.sharedMesh = body.sharedMesh;
        Head.bones = bones;
        Head.rootBone = _hips;
        Head.localBounds = Renderer.localBounds;
        var from = ZNetScene.instance.GetPrefab("Player").GetComponent<VisEquipment>().m_bodyModel.sharedMaterials;
        Head.sharedMaterials = from.Select((m, i) =>
        {
            if (m == null) return m!;
            var key = "head" + i;
            if (Materials.TryGetValue(key, out var have) && have != null) return have;
            var copy = new Material(m) { name = "DCT_" + key };
            copy.SetColor("_SkinColor", i == 0 ? new Color(0.96f, 0.86f, 0.78f) : Sources["hair"].Tint);        // 0 = skin, 1 = eyebrows
            return Materials[key] = copy;
        }).ToArray();
        return true;
    }

    private void OnDestroy() { if (_root != null) Object.Destroy(_root.gameObject); }

    private void LateUpdate()
    {
        if (_root == null || _visual == null) return;
        Follow();
        HidePlayerLook();
        CarrySword();
    }

    /// <summary>Same joint rotations, own proportions; the hips stand as high as his shorter legs reach.</summary>
    private void Follow()
    {
        for (var i = 0; i < _from.Length; i++) _to[i].rotation = _from[i].rotation;          // parents come first in the file
        var legs = transform.InverseTransformPoint((_legL.position + _legR.position) / 2f);
        var hips = _from[0];
        // upright, height is legs; rolling or lying down, it is the thickness of his body
        var upright = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.8f, Vector3.Dot((_chest.position - hips.position).normalized, transform.up)));
        legs.y *= Mathf.Lerp(TorsoScale, LegScale, upright);
        _hips.position = transform.TransformPoint(legs) - _hips.rotation * _legMid;
    }

    /// <summary>The Player body, hair and worn items stay (they carry the mechanics) but are not drawn.</summary>
    private void HidePlayerLook()
    {
        _visual.GetComponentsInChildren(true, _hidden);
        foreach (var r in _hidden) if (r is MeshRenderer or SkinnedMeshRenderer && !r.forceRenderingOff) r.forceRenderingOff = true;
    }

    /// <summary>His sword goes where the real one is: in hand or on his back. The real one (hidden) follows, so its swing trail is drawn from his hands.</summary>
    private void CarrySword()
    {
        if (_vis == null) return;
        var held = RightItem?.GetValue(_vis) as GameObject;
        var worn = held != null ? null : RightBack?.GetValue(_vis) as GameObject;
        var at = held != null ? _hand : _back;
        if (_swordObject.activeSelf != (held != null || worn != null)) _swordObject.SetActive(held != null || worn != null);
        if (_swordObject.transform.parent != at) _swordObject.transform.SetParent(at, false);
        if (held != null) held.transform.SetPositionAndRotation(_hand.position, _hand.rotation);
    }

    /// <summary>How he stands now: drawn height, how high his soles are, hand positions (tests).</summary>
    public string Measure()
    {
        var baked = new Mesh();
        Renderer.BakeMesh(baked, true);
        float lo = 99f, hi = -99f;
        foreach (var v in baked.vertices) { var y = transform.InverseTransformPoint(Renderer.transform.TransformPoint(v)).y; lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
        Object.Destroy(baked);
        var shown = _hidden.Count(r => r != null && r is MeshRenderer or SkinnedMeshRenderer && !r.forceRenderingOff);
        return $"height={hi - lo:0.00} soles={lo:0.00} playerPartsDrawn={shown} sword={(_swordObject.activeSelf ? _swordObject.transform.parent.name : "none")}";
    }
}
