using PocketHex.Audio;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Dining table with crabs: three crabs on the plate (DiningCrab_0..2), each chair has its own beer mug (DiningMug_k).
    ///  • eat a crab — the crab flies to the mouth and disappears; when the plate is empty, a whole new batch appears 5 s later;
    ///  • drink beer — the mug rises to the mouth, tilts, the beer level drops to the bottom; the mug goes back
    ///    and is filled again after 15 s (the beer is its own object «…_Beer» in the room model).
    /// Both the player (seated, E) and the bots can do this.
    /// </summary>
    public sealed class DiningTable : MonoBehaviour
    {
        private const float CrabRefill = 5f, BeerRefill = 15f;

        /// <summary>The beer inside a mug: its rest place (in the mug's space), the axis that points up and how far to lower it.</summary>
        private sealed class Beer
        {
            public Transform T;
            public Vector3 Pos, Scale, Drop;
            public int Axis;
            public float Level = 1f;
        }

        private readonly Dictionary<int, Beer> _beer = new Dictionary<int, Beer>();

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
                string name = seat < HubLayout.DiningSeats ? $"DiningMug_{seat}" : $"BarMug_{seat - HubLayout.DiningSeats}";
                var m = find(name);
                if (m == null) continue;
                _mugs[seat] = (m, m.position, m.rotation);
                var beer = find(name + "_Beer");
                if (beer == null) continue;
                beer.SetParent(m, true); // the beer travels with its mug
                RemoveColliders(beer);
                var up = beer.InverseTransformDirection(Vector3.up);
                int axis = Mathf.Abs(up.x) > Mathf.Abs(up.y) ? (Mathf.Abs(up.x) > Mathf.Abs(up.z) ? 0 : 2) : (Mathf.Abs(up.y) > Mathf.Abs(up.z) ? 1 : 2);
                var r = beer.GetComponent<Renderer>();
                float h = r != null ? r.bounds.size.y : 0.07f;
                _beer[seat] = new Beer { T = beer, Pos = beer.localPosition, Scale = beer.localScale, Axis = axis, Drop = m.InverseTransformVector(Vector3.up * h * 0.5f) };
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

        /// <summary>The mug is on the table and full (an empty one is being refilled).</summary>
        public bool MugFree(int seat) => _mugs.TryGetValue(seat, out var m) && !_busy.Contains(m.t) && (!_beer.TryGetValue(seat, out var b) || b.Level >= 0.999f);

        /// <summary>Beer level 0..1: the top goes down, the bottom stays at the bottom of the mug.</summary>
        private static void SetLevel(Beer b, float level)
        {
            b.Level = Mathf.Clamp01(level);
            var scale = b.Scale;
            scale[b.Axis] *= Mathf.Max(0.001f, b.Level);
            b.T.localScale = scale;
            b.T.localPosition = b.Pos - b.Drop * (1f - b.Level);
            b.T.gameObject.SetActive(b.Level > 0.01f);
        }

        private IEnumerator Refill(Beer b)
        {
            yield return new WaitForSeconds(BeerRefill);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.2f)
            {
                SetLevel(b, t);
                yield return null;
            }

            SetLevel(b, 1f);
        }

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
            // the plate is empty — a new batch of crabs (all of them) comes in a moment
            if (!_refilling && _crabs.TrueForAll(c => !c.t.gameObject.activeSelf)) StartCoroutine(RefillPlate());
        }

        private bool _refilling;

        private IEnumerator RefillPlate()
        {
            _refilling = true;
            yield return new WaitForSeconds(CrabRefill);
            foreach (var c in _crabs) StartCoroutine(Respawn(c));
            _refilling = false;
        }

        private IEnumerator Respawn((Transform t, Vector3 pos, Quaternion rot, Vector3 scale) crab)
        {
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
            if (!MugFree(seat)) yield break;
            var mug = _mugs[seat];
            _beer.TryGetValue(seat, out var beer);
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
                if (beer != null) SetLevel(beer, 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.75f))); // drained while it is tilted
                yield return null;
            }

            if (beer != null) SetLevel(beer, 0f); // nothing left in the mug, even on a slow frame

            var held = mug.t.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
            {
                mug.t.position = Vector3.Lerp(held, mug.pos, Mathf.SmoothStep(0f, 1f, t));
                mug.t.rotation = mug.rot;
                yield return null;
            }

            mug.t.SetPositionAndRotation(mug.pos, mug.rot);
            _busy.Remove(mug.t);
            if (beer != null)
            {
                SetLevel(beer, 0f);
                StartCoroutine(Refill(beer));
            }
        }
    }
}
