using System.Collections.Generic;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Bot pathfinding in the room: the floor is split into cells; a cell is taken if it holds (with a margin for the character width)
    /// a solid object — a wall, barrel, crate, chair, counter, the table rails. The path is A* over free cells,
    /// then straightened (walk directly while the straight line has no taken cells). Characters and triggers are not obstacles.
    /// </summary>
    public static class HubNav
    {
        public const float Cell = 0.15f;
        public const float AgentRadius = 0.28f;

        private static bool[,] _blocked;
        private static Vector2 _min;
        private static int _nx, _nz;
        private static float _floorY;

        public static bool Ready => _blocked != null;

        /// <summary>Build the room grid (after all colliders are placed).</summary>
        public static int Build(Vector2 min, Vector2 max, float floorY)
        {
            Physics.SyncTransforms();
            _min = min;
            _floorY = floorY;
            _nx = Mathf.CeilToInt((max.x - min.x) / Cell);
            _nz = Mathf.CeilToInt((max.y - min.y) / Cell);
            _blocked = new bool[_nx, _nz];
            var buffer = new Collider[16];
            // from ankle to head: the floor and carpet don't count, nor the lamps under the ceiling
            var half = new Vector3(AgentRadius, 0.7f, AgentRadius);
            int count = 0;
            for (int x = 0; x < _nx; x++)
            for (int z = 0; z < _nz; z++)
            {
                var c = CellCenter(x, z) + Vector3.up * 0.9f;
                int n = Physics.OverlapBoxNonAlloc(c, half, buffer, Quaternion.identity, BarBottles.InteractMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    if (IsAgent(buffer[i])) continue;
                    _blocked[x, z] = true;
                    count++;
                    break;
                }
            }

            return count;
        }

        public static void Clear() => _blocked = null;

        private static bool IsAgent(Collider c) =>
            c is CharacterController || c.GetComponentInParent<CharacterAvatar>() != null;

        private static Vector3 CellCenter(int x, int z) => new Vector3(_min.x + (x + 0.5f) * Cell, _floorY, _min.y + (z + 0.5f) * Cell);

        private static Vector2Int ToCell(Vector3 p) => new Vector2Int(
            Mathf.Clamp(Mathf.FloorToInt((p.x - _min.x) / Cell), 0, _nx - 1),
            Mathf.Clamp(Mathf.FloorToInt((p.z - _min.y) / Cell), 0, _nz - 1));

        public static bool IsBlocked(Vector3 p)
        {
            if (_blocked == null) return false;
            var c = ToCell(p);
            return _blocked[c.x, c.y];
        }

        /// <summary>Nearest free cell (if the point is inside an obstacle — e.g. right at a chair).</summary>
        private static Vector2Int NearestFree(Vector2Int c)
        {
            if (!_blocked[c.x, c.y]) return c;
            for (int r = 1; r < 20; r++)
            {
                Vector2Int best = c;
                float bestD = float.MaxValue;
                for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != r) continue;
                    int x = c.x + dx, z = c.y + dz;
                    if (x < 0 || z < 0 || x >= _nx || z >= _nz || _blocked[x, z]) continue;
                    float d = dx * dx + dz * dz;
                    if (d < bestD) { bestD = d; best = new Vector2Int(x, z); }
                }

                if (bestD < float.MaxValue) return best;
            }

            return c;
        }

        /// <summary>Path from from to to around obstacles (points on the floor). The last point is the goal itself.</summary>
        public static List<Vector3> FindPath(Vector3 from, Vector3 to) => FindPath(from, to, null, 0f);

        /// <summary>
        /// The same, also walking around a circle (a person standing there — e.g. the human player in a bot's way):
        /// its cells count as taken just for this search.
        /// </summary>
        public static List<Vector3> FindPath(Vector3 from, Vector3 to, Vector3? avoid, float avoidRadius)
        {
            if (_blocked == null || !avoid.HasValue) return Search(from, to);
            var marked = new List<Vector2Int>();
            var a = avoid.Value;
            int r = Mathf.CeilToInt(avoidRadius / Cell) + 1;
            var c0 = ToCell(a);
            for (int x = c0.x - r; x <= c0.x + r; x++)
            for (int z = c0.y - r; z <= c0.y + r; z++)
            {
                if (x < 0 || z < 0 || x >= _nx || z >= _nz || _blocked[x, z]) continue;
                var cc = CellCenter(x, z);
                if (new Vector2(cc.x - a.x, cc.z - a.z).sqrMagnitude > avoidRadius * avoidRadius) continue;
                _blocked[x, z] = true;
                marked.Add(new Vector2Int(x, z));
            }

            try { return Search(from, to); }
            finally { foreach (var m in marked) _blocked[m.x, m.y] = false; }
        }

        private static List<Vector3> Search(Vector3 from, Vector3 to)
        {
            var result = new List<Vector3>();
            if (_blocked == null)
            {
                result.Add(to);
                return result;
            }

            var start = NearestFree(ToCell(from));
            var goal = NearestFree(ToCell(to));
            var cells = AStar(start, goal);
            if (cells == null)
            {
                result.Add(to); // no path (shouldn't happen) — go directly, as before
                return result;
            }

            // straightening: from the current point — to the farthest point visible in a straight line
            var pts = new List<Vector3> { from };
            int i = 0;
            while (i < cells.Count - 1)
            {
                int far = i + 1;
                for (int j = cells.Count - 1; j > i + 1; j--)
                    if (Clear(CellCenter(cells[i].x, cells[i].y), CellCenter(cells[j].x, cells[j].y))) { far = j; break; }
                pts.Add(CellCenter(cells[far].x, cells[far].y));
                i = far;
            }

            // the first point is the bot itself; if it can see farther, skip the extra points
            for (int k = 1; k < pts.Count; k++) result.Add(pts[k]);
            result.Add(to);
            return result;
        }

        /// <summary>No taken cells along the straight line (checked every half cell).</summary>
        public static bool Clear(Vector3 a, Vector3 b)
        {
            float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (Cell * 0.5f)));
            for (int s = 0; s <= steps; s++)
            {
                var p = Vector3.Lerp(a, b, s / (float)steps);
                var c = ToCell(p);
                if (_blocked[c.x, c.y]) return false;
            }

            return true;
        }

        private static readonly Vector2Int[] Dirs =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1),
        };

        private static List<Vector2Int> AStar(Vector2Int start, Vector2Int goal)
        {
            var g = new float[_nx, _nz];
            var from = new Vector2Int[_nx, _nz];
            var closed = new bool[_nx, _nz];
            for (int x = 0; x < _nx; x++)
            for (int z = 0; z < _nz; z++)
                g[x, z] = float.MaxValue;
            g[start.x, start.y] = 0f;
            var open = new List<(float f, Vector2Int c)> { (H(start, goal), start) };
            while (open.Count > 0)
            {
                int bi = 0;
                for (int i = 1; i < open.Count; i++)
                    if (open[i].f < open[bi].f) bi = i;
                var cur = open[bi].c;
                open.RemoveAt(bi);
                if (closed[cur.x, cur.y]) continue;
                closed[cur.x, cur.y] = true;
                if (cur == goal)
                {
                    var path = new List<Vector2Int> { cur };
                    while (cur != start)
                    {
                        cur = from[cur.x, cur.y];
                        path.Add(cur);
                    }

                    path.Reverse();
                    return path;
                }

                foreach (var d in Dirs)
                {
                    int nx = cur.x + d.x, nz = cur.y + d.y;
                    if (nx < 0 || nz < 0 || nx >= _nx || nz >= _nz || _blocked[nx, nz] || closed[nx, nz]) continue;
                    // diagonally — only if both neighbours are free (no corner cutting)
                    if (d.x != 0 && d.y != 0 && (_blocked[cur.x + d.x, cur.y] || _blocked[cur.x, cur.y + d.y])) continue;
                    float ng = g[cur.x, cur.y] + (d.x != 0 && d.y != 0 ? 1.4142f : 1f);
                    if (ng >= g[nx, nz]) continue;
                    g[nx, nz] = ng;
                    from[nx, nz] = cur;
                    open.Add((ng + H(new Vector2Int(nx, nz), goal), new Vector2Int(nx, nz)));
                }
            }

            return null;
        }

        private static float H(Vector2Int a, Vector2Int b)
        {
            int dx = Mathf.Abs(a.x - b.x), dz = Mathf.Abs(a.y - b.y);
            return Mathf.Max(dx, dz) + 0.4142f * Mathf.Min(dx, dz);
        }

        /// <summary>Debug: how many cells are taken and the path between points «x1,z1,x2,z2».</summary>
        public static string DebugPath(string args)
        {
            if (!Ready) return "no grid";
            var v = System.Array.ConvertAll(args.Split(','), s => float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture));
            int blocked = 0;
            foreach (bool b in _blocked) if (b) blocked++;
            var path = FindPath(new Vector3(v[0], _floorY, v[1]), new Vector3(v[2], _floorY, v[3]));
            return $"cells {_nx}x{_nz}, blocked {blocked}; path: " + string.Join(" → ", path.ConvertAll(p => $"({p.x:0.0},{p.z:0.0})"));
        }
    }
}
