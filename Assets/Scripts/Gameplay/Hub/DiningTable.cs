using PocketHex.Audio;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Dining table with crabs: three crabs on the plate (DiningCrab_0..2), each chair has its own beer mug (DiningMug_k).
    ///  • eat a crab — the crab flies to the mouth and disappears, a new one appears on the plate after half a minute;
    ///  • drink beer — the mug rises to the mouth, tilts and goes back on the table.
    /// Both the player (seated, E) and the bots can do this.
    /// </summary>
    public sealed class DiningTable : MonoBehaviour
    {
        private const float CrabRespawn = 30f;

        private readonly List<(Transform t, Vector3 pos, Quaternion rot, Vector3 scale)> _crabs = new List<(Transform, Vector3, Quaternion, Vector3)>();
        private readonly Dictionary<int, (Transform t, Vector3 pos, Quaternion rot)> _mugs = new Dictionary<int, (Transform, Vector3, Quaternion)>();
        private readonly HashSet<Transform> _busy = new HashSet<Transform>();

        public Vector3 PlateCenter { get; private set; }

        public void Init(System.Func<string, Transform> find)
        {
            for (int k = 0; k < 3; k++)
            {
                var c = find($"DiningCrab_{k}");
                if (c != null) _crabs.Add((c, c.position, c.rotation, c.localScale));
            }

            // a mug at each seat: at the dining table — DiningMug_k, at the bar — BarMug_k
            for (int seat = 0; seat < HubLayout.Seats.Length; seat++)
            {
                var m = find(seat < HubLayout.DiningSeats ? $"DiningMug_{seat}" : $"BarMug_{seat - HubLayout.DiningSeats}");
                if (m != null) _mugs[seat] = (m, m.position, m.rotation);
            }

            // individual props must not have colliders (the model import added them) — otherwise they block the crosshair ray
            foreach (var c in _crabs) RemoveColliders(c.t);
            foreach (var m in _mugs.Values) RemoveColliders(m.t);
            PlateCenter = HubLayout.DiningTable + Vector3.up * 0.03f;
        }

        private static void RemoveColliders(Transform t)
        {
            foreach (var col in t.GetComponentsInChildren<Collider>()) Destroy(col);
        }

        public bool HasCrab
        {
            get
            {
                foreach (var c in _crabs)
                    if (c.t.gameObject.activeSelf && !_busy.Contains(c.t)) return true;
                return false;
            }
        }

        public bool MugFree(int seat) => _mugs.TryGetValue(seat, out var m) && !_busy.Contains(m.t);

        public bool HasMug(int seat) => _mugs.ContainsKey(seat);

        public Vector3 MugPosition(int seat) => _mugs.TryGetValue(seat, out var m) ? m.pos : HubLayout.DiningTable;

        /// <summary>Eat a crab: mouth() — where the mouth is at each moment (the player's camera or the bot's head).</summary>
        public IEnumerator Eat(System.Func<Vector3> mouth, System.Action onEaten = null)
        {
            int index = -1;
            for (int i = 0; i < _crabs.Count; i++)
                if (_crabs[i].t.gameObject.activeSelf && !_busy.Contains(_crabs[i].t)) { index = i; break; }
            if (index < 0) yield break;

            var crab = _crabs[index];
            _busy.Add(crab.t);
            var from = crab.t.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.7f)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                crab.t.position = Vector3.Lerp(from, mouth(), e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.15f;
                crab.t.localScale = crab.scale * Mathf.Lerp(1f, 0.6f, e);
                yield return null;
            }

            // "nom" — the crab shrinks in the mouth
            Sfx.Play(SoundId.Eat, mouth());
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f)
            {
                crab.t.position = mouth();
                crab.t.localScale = crab.scale * Mathf.Lerp(0.6f, 0f, t);
                yield return null;
            }

            crab.t.gameObject.SetActive(false);
            _busy.Remove(crab.t);
            onEaten?.Invoke();
            StartCoroutine(Respawn(crab));
        }

        private IEnumerator Respawn((Transform t, Vector3 pos, Quaternion rot, Vector3 scale) crab)
        {
            yield return new WaitForSeconds(CrabRespawn);
            crab.t.SetPositionAndRotation(crab.pos, crab.rot);
            crab.t.localScale = Vector3.zero;
            crab.t.gameObject.SetActive(true);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.4f)
            {
                crab.t.localScale = crab.scale * Mathf.SmoothStep(0f, 1f, t);
                yield return null;
            }

            crab.t.localScale = crab.scale;
        }

        /// <summary>Drink beer from the mug at chair seat.</summary>
        public IEnumerator Drink(int seat, System.Func<Vector3> mouth, Vector3 faceDirection)
        {
            if (!_mugs.TryGetValue(seat, out var mug) || _busy.Contains(mug.t)) yield break;
            _busy.Add(mug.t);
            var tilt = Quaternion.AngleAxis(-65f, Vector3.Cross(Vector3.up, faceDirection.normalized)) * mug.rot;

            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                mug.t.position = Vector3.Lerp(mug.pos, mouth() - faceDirection.normalized * 0.05f - Vector3.up * 0.06f, e);
                yield return null;
            }

            Sfx.Play(SoundId.Drink, mouth());
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.9f)
            {
                mug.t.position = mouth() - faceDirection.normalized * 0.05f - Vector3.up * 0.06f;
                mug.t.rotation = Quaternion.Slerp(mug.rot, tilt, Mathf.Sin(t * Mathf.PI));
                yield return null;
            }

            var held = mug.t.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
            {
                mug.t.position = Vector3.Lerp(held, mug.pos, Mathf.SmoothStep(0f, 1f, t));
                mug.t.rotation = mug.rot;
                yield return null;
            }

            mug.t.SetPositionAndRotation(mug.pos, mug.rot);
            _busy.Remove(mug.t);
        }
    }
}
