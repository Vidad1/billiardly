using PocketHex.Audio;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// A bot in the room: walks between interesting places (roulette, painting, windows, bar), sits on chairs and stools.
    /// Route: from a place — to the nearest point of the ring around the pool table, along the ring, then to the goal
    /// (furniture stands by the walls and the space around the table is free — straight segments touch nothing).
    /// When the human presses Ready at the table, the bot gets up and walks to its spot at the pool table.
    /// The bot never walks into the human: when they stand ahead it steps around them, and if there's no room it waits.
    /// </summary>
    public sealed class BotWalker : MonoBehaviour
    {
        public float speed = 1.15f;

        /// <summary>Closer than this (centre to centre) the bot never steps to the player (capsules 0.22 + 0.25 and a gap).</summary>
        private const float PlayerGap = 0.62f;
        /// <summary>The human counts as "in the way" only this close to the bot (farther they'll likely move).</summary>
        private const float AvoidRadius = 1.6f;

        private CharacterAvatar _avatar;
        private System.Random _rng;
        private HubController _hub;
        private Coroutine _routine;
        private int _seat = -1;
        private bool _seated; // on the seat (or sitting down) — not just walking to it
        private float _baseY;

        public bool ArrivedAtTable { get; private set; }

        public void Init(HubController hub, CharacterAvatar avatar, int seed)
        {
            _hub = hub;
            _avatar = avatar;
            _rng = new System.Random(seed);
            _baseY = HubLayout.FloorY;
            _routine = StartCoroutine(Wander());
        }

        /// <summary>Walk to the pool table (point feet, look at lookAt).</summary>
        public void GoToTable(Vector3 feet, Vector3 lookAt)
        {
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(ToTable(feet, lookAt));
        }

        private IEnumerator ToTable(Vector3 feet, Vector3 lookAt)
        {
            yield return StandUp();
            yield return Walk(feet);
            yield return Face(lookAt - feet);
            ArrivedAtTable = true;
        }

        private IEnumerator Wander()
        {
            yield return new WaitForSeconds((float)_rng.NextDouble() * 1.5f);
            while (true)
            {
                if (_rng.NextDouble() < 0.45 && _hub.TryTakeSeat(this, _rng, out int seat))
                {
                    _seat = seat;
                    var s = HubLayout.Seats[seat];
                    yield return Walk(s.approach);
                    yield return Face(s.look);
                    yield return SitDown(s.seat, s.height, s.legs);
                    float until = Time.time + 8f + (float)_rng.NextDouble() * 10f;
                    while (Time.time < until)
                    {
                        yield return new WaitForSeconds(2f + (float)_rng.NextDouble() * 3f);
                        // at the dining table the bot eats crabs and drinks beer
                        var dining = _hub.Dining;
                        if (dining == null) continue;
                        bool atDinner = seat < HubLayout.DiningSeats;
                        if ((!atDinner || _rng.NextDouble() < 0.5) && dining.MugFree(seat))
                        {
                            _avatar.HandToMouth(1.9f);
                            yield return dining.Drink(seat, () => _avatar.MouthPosition, transform.forward);
                        }
                        else if (atDinner && dining.HasCrab)
                        {
                            _avatar.HandToMouth(1.1f);
                            yield return dining.Eat(() => _avatar.MouthPosition);
                        }
                    }

                    yield return StandUp();
                }
                else
                {
                    var spot = HubLayout.Spots[_rng.Next(HubLayout.Spots.Length)];
                    var jitter = new Vector3((float)_rng.NextDouble() - 0.5f, 0f, (float)_rng.NextDouble() - 0.5f) * 0.5f;
                    yield return Walk(spot.pos + jitter);
                    yield return Face(spot.look);
                    yield return new WaitForSeconds(2.5f + (float)_rng.NextDouble() * 4f);
                }
            }
        }

        private IEnumerator SitDown(Vector3 seat, float height, float legs)
        {
            var from = transform.position;
            var to = new Vector3(seat.x, _baseY - CharacterAvatar.SitDrop(height), seat.z);
            _seated = true;
            _avatar.Sit(legs);
            Sfx.Play(SoundId.Chair, seat);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
            {
                transform.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }

            transform.position = to;
        }

        private IEnumerator StandUp()
        {
            if (_seat < 0) yield break;
            if (!_seated)
            {
                // still on the way to the seat (e.g. the human pressed E at the table at once) — just give the seat up
                // and walk on from here (before, the bot jumped to the seat's approach point, behind the bar)
                _hub.FreeSeat(_seat);
                _seat = -1;
                yield break;
            }

            var s = HubLayout.Seats[_seat];
            var from = transform.position;
            _avatar.Stand();
            Sfx.Play(SoundId.Chair, s.seat, 0.7f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
            {
                transform.position = Vector3.Lerp(from, s.approach, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }

            transform.position = s.approach;
            _hub.FreeSeat(_seat);
            _seat = -1;
            _seated = false;
        }

        /// <summary>
        /// Walk to a point (around the furniture). When the human stands in the way the bot plans a new way around
        /// them, as around furniture; it never steps into the gap around them — if there's no way past, it waits.
        /// </summary>
        private IEnumerator Walk(Vector3 target)
        {
            var route = Route(transform.position, target);
            int next = 0;
            float replanAt = 0f;
            while (next < route.Count)
            {
                var p = route[next];
                var pos = transform.position;
                var d = new Vector3(p.x - pos.x, 0f, p.z - pos.z);
                if (d.magnitude < 0.06f)
                {
                    next++;
                    continue;
                }

                var player = _hub != null ? _hub.PlayerPosition : null;
                if (player.HasValue && Time.time >= replanAt && InTheWay(pos, p, player.Value))
                {
                    replanAt = Time.time + 0.4f;
                    route = HubNav.Ready
                        ? HubNav.FindPath(pos, target, player.Value, PlayerGap + 0.12f)
                        : Route(pos, target);
                    next = 0;
                    continue;
                }

                var dir = d.normalized;
                float step = Mathf.Min(d.magnitude, speed * Time.deltaTime);
                if (player.HasValue && !Clear(pos + dir * step, player.Value, Flat(pos - player.Value)))
                {
                    _avatar.Walk = 0f; // no way past the human right now — wait (turned to them, not walking on the spot)
                    yield return null;
                    continue;
                }

                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 8f);
                transform.position = new Vector3(pos.x + dir.x * step, _baseY, pos.z + dir.z * step);
                _avatar.Walk = speed;
                yield return null;
            }

            _avatar.Walk = 0f;
        }

        /// <summary>Does the human stand near the next leg of the way (the bot would brush them).</summary>
        private static bool InTheWay(Vector3 a, Vector3 b, Vector3 player)
        {
            var ab = new Vector2(b.x - a.x, b.z - a.z);
            var ap = new Vector2(player.x - a.x, player.z - a.z);
            if (ap.magnitude > AvoidRadius) return false;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(ap, ab) / ab.sqrMagnitude) : 0f;
            return (ap - ab * t).magnitude < PlayerGap + 0.05f;
        }

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>
        /// Not into the gap around the player — if the player came too close themself, any step that doesn't bring
        /// the bot even closer is fine (so it never gets stuck next to them).
        /// </summary>
        private static bool Clear(Vector3 p, Vector3 player, float currentDist)
        {
            float d = Flat(p - player);
            return d >= PlayerGap || d > currentDist + 1e-4f;
        }

        private IEnumerator Face(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f) yield break;
            var target = Quaternion.LookRotation(direction.normalized);
            while (Quaternion.Angle(transform.rotation, target) > 2f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, 240f * Time.deltaTime);
                yield return null;
            }
        }

        /// <summary>
        /// Route: in the room — around all obstacles on the grid (HubNav);
        /// without the grid — nearest ring point to the start → along the ring (shorter way) → nearest to the goal → goal.
        /// </summary>
        public static List<Vector3> Route(Vector3 from, Vector3 to)
        {
            if (HubNav.Ready) return HubNav.FindPath(from, to);
            var ring = HubLayout.Ring;
            var route = new List<Vector3>();
            // if the segment doesn't pass close to the pool table — go straight
            if (!CrossesTable(from, to))
            {
                route.Add(to);
                return route;
            }

            int a = Nearest(ring, from), b = Nearest(ring, to);
            int n = ring.Length;
            int fwd = (b - a + n) % n, back = (a - b + n) % n;
            int dir = fwd <= back ? 1 : -1;
            for (int i = a; ; i = (i + dir + n) % n)
            {
                route.Add(ring[i]);
                if (i == b) break;
            }

            route.Add(to);
            return route;
        }

        private static int Nearest(Vector3[] points, Vector3 p)
        {
            int best = 0;
            for (int i = 1; i < points.Length; i++)
                if ((points[i] - p).sqrMagnitude < (points[best] - p).sqrMagnitude) best = i;
            return best;
        }

        /// <summary>Does the segment pass through the pool table rectangle with a margin.</summary>
        private static bool CrossesTable(Vector3 a, Vector3 b)
        {
            const float hx = 1.75f, hz = 1.15f;
            for (int i = 0; i <= 20; i++)
            {
                var p = Vector3.Lerp(a, b, i / 20f);
                if (Mathf.Abs(p.x) < hx && Mathf.Abs(p.z) < hz) return true;
            }

            return false;
        }
    }
}
