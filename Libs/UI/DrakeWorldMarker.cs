// Copied from DrakeModsLibs UI/DrakeWorldMarker.cs @ d7577a9 by tools/vendor_libs.py. Edit there, then rerun.
using System.Linq;
using TMPro;
using UnityEngine;

namespace DrakesCombatTrainer.Libs.UI;

/// <summary>
/// A floating mark over something in the world (a "!" over a quest giver's head): camera-facing text that bobs gently and
/// hides beyond <see cref="ShowWithin"/> metres. Nothing exists until a mod calls <see cref="Attach"/>: no patches, no
/// per-frame cost for mods that never use it. Size and height come from the caller, not from fixed pixels.
/// </summary>
public sealed class DrakeWorldMarker : MonoBehaviour
{
    public float Height = 2.4f;
    public float ShowWithin = 30f;
    public float Bob = 0.08f;

    private TextMeshPro? _text;
    private Transform? _target;

    /// <summary>
    /// Puts a marker over <paramref name="target"/> (or replaces the text of the one already there).
    /// <paramref name="height"/> is metres above the target's origin; <paramref name="size"/> is the text height in metres.
    /// </summary>
    public static DrakeWorldMarker Attach(Transform target, string text, Color color, float height = 2.4f, float size = 0.9f)
    {
        var existing = target.GetComponentInChildren<DrakeWorldMarker>(true);
        var marker = existing != null ? existing : new GameObject("DrakeWorldMarker").AddComponent<DrakeWorldMarker>();
        if (existing == null)
        {
            marker.transform.SetParent(target, false);
            marker._text = marker.gameObject.AddComponent<TextMeshPro>();
            marker._text.alignment = TextAlignmentOptions.Center;
            marker._text.enableWordWrapping = false;
            marker._text.outlineWidth = 0.2f;
            marker._text.outlineColor = new Color32(0, 0, 0, 200);
            var font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(f => f.name.Contains("Averia"))
                       ?? Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault();
            if (font != null) marker._text.font = font;
        }
        marker._target = target;
        marker.Height = height;
        marker._text!.text = text;
        marker._text.color = color;
        marker._text.fontSize = size * 10f;   // TextMeshPro world text: font size 10 is about 1 m
        marker.gameObject.SetActive(true);
        return marker;
    }

    /// <summary>Removes the marker over <paramref name="target"/>, if any.</summary>
    public static void Detach(Transform target)
    {
        var existing = target.GetComponentInChildren<DrakeWorldMarker>(true);
        if (existing != null) Destroy(existing.gameObject);
    }

    public void SetVisible(bool on) { if (_text != null) _text.enabled = on; }

    private void LateUpdate()
    {
        if (_text == null || _target == null) return;
        var cam = Camera.main;
        if (cam == null) return;
        var lossy = _target.lossyScale.y > 0.01f ? _target.lossyScale.y : 1f;
        transform.localPosition = new Vector3(0f, Height / lossy + Mathf.Sin(Time.time * 2f) * Bob, 0f);
        var near = (cam.transform.position - transform.position).sqrMagnitude < ShowWithin * ShowWithin;
        if (_text.enabled != near) _text.enabled = near;
        transform.rotation = cam.transform.rotation;
    }
}
