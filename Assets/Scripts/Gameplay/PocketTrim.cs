using System.Collections.Generic;
using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// The wood, the brass iron and the hole of each pocket, built from the cushions as they are now — so they follow
    /// the game mode and Big / Tiny Pockets (PocketFx moves the cushion ends, then calls <see cref="Rebuild"/>).
    ///
    /// Like on a real table the wood is cut on the line of the cushion's facing, so the green facing and the wood are one
    /// straight edge; behind the throat the cut is a short corridor as wide as the throat, closed by a half-round. A brass
    /// horseshoe iron sits on that curve, its arms ending in small ears lying on the rail; below it the hole is black.
    /// When the pocket is big the curve is flattened and the iron gets narrower, so nothing hangs over the rail's edge.
    /// The cloth top is built here too, with each hole cut to the pocket's current mouth, and every hole is an open pit
    /// (the model's flat black cups are hidden and its solid apron is made a hollow frame so the pits can go deep).
    ///
    /// The table model has blocks of the rail cut out around the pockets (Art/Blender/PocketHex.blend, the same sizes as
    /// <see cref="CornerArm"/> and <see cref="SideHalf"/>); this class fills them.
    /// </summary>
    public sealed class PocketTrim : MonoBehaviour
    {
        // the rail blocks cut out of the model (table coordinates, metres)
        private const float CornerArm = 0.19f, SideHalf = 0.15f;
        private const float IronMax = 0.02f, IronMin = 0.009f, IronHeight = 0.011f;
        private const float OuterWood = 0.02f; // wood left between the iron and the rail's outer edge: the hole sits in from the edge
        private float IronDrop => _top - _bottom; // the iron's inside face goes all the way down to the cloth, level with the rail's bottom
        private const float EarLength = 0.028f;

        private TablePhysics _table;
        private Transform _root;
        private Renderer[] _cushions;
        private float _top, _bottom;            // the rail's top and bottom (world y)
        private float _ox, _oz, _ix, _iz;       // the rail's outer and inner (cushion back) half-sizes
        private Material _wood, _brass, _pit, _cloth;
        private readonly List<Mesh> _recut = new List<Mesh>();
        private float _cx, _cz;                 // the cloth's half-sizes (it runs a little under the cushions)
        private float _ax, _az, _apronTop;      // the apron's inner half-sizes and top (the pockets' pits stay inside it)
        private readonly MeshFilter[] _filters = new MeshFilter[6];
        private readonly List<Vector2>[] _cuts = new List<Vector2>[6]; // each pocket's cut out of the cloth (table coordinates)
        private MeshFilter _clothTop;

        /// <summary>The table's trim (made and built the first time it's asked for — the room shows the table before any match).</summary>
        public static PocketTrim For(TablePhysics table)
        {
            var trim = table.GetComponent<PocketTrim>();
            if (trim != null) return trim;
            trim = table.gameObject.AddComponent<PocketTrim>();
            trim._table = table;
            trim._root = table.transform.root;
            return trim;
        }

        private void Start() => Rebuild(); // the first frame: everything in the scene is set up by then

        private bool Setup()
        {
            if (_cushions != null) return _cushions.Length > 0;
            var list = new List<Renderer>();
            Renderer rails = null, cloth = null, apron = null;
            var cups = new List<Renderer>();
            foreach (var r in _root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name.StartsWith("Cushion_")) list.Add(r);
                else if (r.name == "Rails") rails = r;
                else if (r.name == "Cloth") cloth = r;
                else if (r.name == "Apron") apron = r;
                else if (r.name.StartsWith("PocketCup")) cups.Add(r);
            }

            _cushions = list.ToArray();
            if (rails == null || _cushions.Length == 0 || cloth == null) return false;
            RecutCornerJaws();

            // the model's cloth has round holes of one size with a flat black cup under each («black paint»): both are replaced —
            // the cloth top is built here with the holes cut for the pockets as they are now, and every hole is a real pit
            _cloth = cloth.sharedMaterial;
            var cb0 = cloth.bounds;
            var clo = _table.ToTable(cb0.min);
            var chi = _table.ToTable(cb0.max);
            _cx = Mathf.Max(Mathf.Abs(clo.x), Mathf.Abs(chi.x));
            _cz = Mathf.Max(Mathf.Abs(clo.y), Mathf.Abs(chi.y));
            cloth.enabled = false;
            foreach (var c in cups) c.enabled = false;
            _ax = _cx;
            _az = _cz;
            _apronTop = _bottom - 0.03f;
            if (apron != null) HollowApron(apron);

            var b = rails.bounds;
            _top = b.max.y;
            _bottom = b.min.y;
            var lo = _table.ToTable(b.min);
            var hi = _table.ToTable(b.max);
            _ox = Mathf.Max(Mathf.Abs(lo.x), Mathf.Abs(hi.x));
            _oz = Mathf.Max(Mathf.Abs(lo.y), Mathf.Abs(hi.y));
            foreach (var c in _cushions)
            {
                var cb = c.bounds;
                var a = _table.ToTable(cb.min);
                var z = _table.ToTable(cb.max);
                if (cb.size.x > cb.size.z) _iz = Mathf.Max(_iz, Mathf.Max(Mathf.Abs(a.y), Mathf.Abs(z.y)));
                else _ix = Mathf.Max(_ix, Mathf.Max(Mathf.Abs(a.x), Mathf.Abs(z.x)));
            }

            _wood = rails.sharedMaterial;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            _brass = new Material(lit) { name = "PocketIron" };
            _brass.SetColor("_BaseColor", new Color(0.83f, 0.66f, 0.3f));
            _brass.SetFloat("_Metallic", 0.6f);
            _brass.SetFloat("_Smoothness", 0.55f);
            _pit = new Material(lit) { name = "PocketPit" };
            _pit.SetColor("_BaseColor", new Color(0.012f, 0.012f, 0.012f));
            _pit.SetFloat("_Smoothness", 0.1f);

            var go = new GameObject("ClothTop");
            go.transform.SetParent(_table.transform, false);
            go.layer = cloth.gameObject.layer;
            _clothTop = go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterial = _cloth;
            _clothTop.sharedMesh = new Mesh { name = "ClothTop" };
            return true;
        }

        /// <summary>
        /// The corner pockets' jaws in the model open up toward the rail (the cushion's end slants away from the pocket),
        /// so the pocket's straight wall and the cushion's end didn't make one line. Each such end is re-cut on a copy of
        /// the cushion's mesh: every vertex of the end slides along the cushion onto the line through the nose that runs
        /// straight into the pocket — the end becomes one flat face in line with the pocket's wall (the nose's profile stays).
        /// Visual only: the ball still bounces off the colliders as before.
        /// </summary>
        private void RecutCornerJaws()
        {
            var centers = TableColliders.PocketCenters(_table.Table);
            foreach (var c in _cushions)
            {
                var mf = c.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var tr = c.transform;
                var verts = mf.sharedMesh.vertices;
                var pts = new Vector2[verts.Length];
                var ys = new float[verts.Length];
                for (int i = 0; i < verts.Length; i++)
                {
                    var w = tr.TransformPoint(verts[i]);
                    pts[i] = _table.ToTable(w);
                    ys[i] = w.y;
                }

                bool alongX = c.bounds.size.x > c.bounds.size.z;
                float Along(Vector2 q) => alongX ? q.x : q.y;
                float Across(Vector2 q) => Mathf.Abs(alongX ? q.y : q.x);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var q in pts) { lo = Mathf.Min(lo, Along(q)); hi = Mathf.Max(hi, Along(q)); }
                bool changed = false;
                foreach (int sgn in new[] { -1, 1 })
                {
                    float end = sgn > 0 ? hi : lo;
                    var ids = new List<int>();
                    for (int i = 0; i < pts.Length; i++)
                        if (Mathf.Abs(Along(pts[i]) - end) < 0.05f) ids.Add(i);
                    if (ids.Count == 0) continue;
                    var at = pts[ids[0]];
                    var center = centers[0];
                    foreach (var pc in centers)
                        if ((pc - at).sqrMagnitude < (center - at).sqrMagnitude) center = pc;
                    if (Mathf.Abs(center.x) < 0.01f) continue; // a side pocket: its jaws close in already
                    var kk = new Vector2(Mathf.Sign(center.x), Mathf.Sign(center.y)).normalized; // into the pocket
                    int nose = ids[0], back = ids[0];
                    foreach (int i in ids)
                    {
                        if (Across(pts[i]) < Across(pts[nose]) - 1e-5f) nose = i;
                        if (Across(pts[i]) > Across(pts[back]) + 1e-5f) back = i;
                    }

                    float AxisDist(Vector2 q) => Mathf.Abs((q - center).x * kk.y - (q - center).y * kk.x);
                    if (AxisDist(pts[back]) <= AxisDist(pts[nose]) + 0.001f) continue; // already closing in
                    var n = pts[nose];
                    foreach (int i in ids)
                    {
                        if (alongX) pts[i].x = n.x + kk.x * ((pts[i].y - n.y) / kk.y);
                        else pts[i].y = n.y + kk.y * ((pts[i].x - n.x) / kk.x);
                    }

                    changed = true;
                }

                if (!changed) continue;
                var mesh = Instantiate(mf.sharedMesh);
                mesh.name = mf.sharedMesh.name + " (recut)";
                for (int i = 0; i < verts.Length; i++)
                    verts[i] = tr.InverseTransformPoint(_table.ToWorld(pts[i], 0f) + Vector3.up * (ys[i] - _table.transform.position.y));
                mesh.vertices = verts;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                mf.sharedMesh = mesh;
                _recut.Add(mesh);
            }
        }

        // ------------------------------------------------------------------ the cushion ends

        private struct End
        {
            public Vector2 Back, Dir; // the cushion's top back corner and the facing direction (from the nose outward)
            public Vector2 Nose;      // the facing's front end (the jaw of the pocket)
            public Vector2 Foot;      // the front end of the cushion's base on the cloth (behind the nose, which overhangs)
        }

        /// <summary>Both ends of every cushion as it is now (PocketFx may have stretched it).</summary>
        private List<End> CushionEnds()
        {
            var ends = new List<End>();
            foreach (var c in _cushions)
            {
                var mf = c.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var m = c.transform.localToWorldMatrix;
                var verts = mf.sharedMesh.vertices;
                var pts = new Vector3[verts.Length];
                for (int i = 0; i < verts.Length; i++)
                {
                    var w = m.MultiplyPoint3x4(verts[i]);
                    var t = _table.ToTable(w);
                    pts[i] = new Vector3(t.x, w.y, t.y);
                }

                bool alongX = c.bounds.size.x > c.bounds.size.z;
                float Along(Vector3 p) => alongX ? p.x : p.z;
                float Across(Vector3 p) => Mathf.Abs(alongX ? p.z : p.x);
                float back = float.MinValue, nose = float.MaxValue, top = float.MinValue, bottom = float.MaxValue;
                foreach (var p in pts)
                {
                    back = Mathf.Max(back, Across(p));
                    nose = Mathf.Min(nose, Across(p));
                    top = Mathf.Max(top, p.y);
                    bottom = Mathf.Min(bottom, p.y);
                }

                float foot = float.MaxValue;
                foreach (var p in pts)
                    if (p.y < bottom + 2e-3f) foot = Mathf.Min(foot, Across(p));

                foreach (int s in new[] { -1, 1 })
                {
                    Vector3? b = null, n = null, f = null;
                    foreach (var p in pts)
                    {
                        if (p.y < bottom + 2e-3f && Mathf.Abs(Across(p) - foot) < 1e-3f && (f == null || s * Along(p) > s * Along(f.Value))) f = p;
                        if (Mathf.Abs(Across(p) - back) < 1e-3f && Mathf.Abs(p.y - top) < 2e-3f && (b == null || s * Along(p) > s * Along(b.Value))) b = p;
                        if (Mathf.Abs(Across(p) - nose) < 1e-3f && (n == null || s * Along(p) > s * Along(n.Value))) n = p;
                    }

                    if (b == null || n == null) continue;
                    var bb = new Vector2(b.Value.x, b.Value.z);
                    var nn = new Vector2(n.Value.x, n.Value.z);
                    var ff = f != null ? new Vector2(f.Value.x, f.Value.z) : nn;
                    ends.Add(new End { Back = bb, Dir = (bb - nn).normalized, Nose = nn, Foot = ff });
                }
            }

            return ends;
        }

        // ------------------------------------------------------------------ building

        /// <summary>Rebuild all six pockets from the cushions as they are now.</summary>
        public void Rebuild()
        {
            if (_table == null || !Setup())
            {
                _state = "no rails or cushions";
                return;
            }

            var ends = CushionEnds();
            _state = $"ends {ends.Count}, rail top {_top:0.###} bottom {_bottom:0.###}, outer {_ox:0.###}/{_oz:0.###}, inner {_ix:0.###}/{_iz:0.###}";
            var centers = TableColliders.PocketCenters(_table.Table);
            for (int p = 0; p < 6; p++)
            {
                var c = centers[p];
                ends.Sort((a, b) => (a.Back - c).sqrMagnitude.CompareTo((b.Back - c).sqrMagnitude));
                if (ends.Count < 2) return;
                _cuts[p] = null;
                BuildPocket(p, c, ends[0], ends[1]);
            }

            BuildCloth(centers);
        }

        private string _state = "not built";

        /// <summary>Debug: what the last rebuild found.</summary>
        public static string DebugState()
        {
            var t = FindAnyObjectByType<PocketTrim>();
            return t == null ? "no trim" : t._state;
        }

        private float _su, _sv; // the mirror from this pocket to the canonical one (corner at +,+; side at 0,+)

        private Vector2 Canon(Vector2 p) => new Vector2(p.x * _su, p.y * _sv);
        private Vector3 World(Vector2 canon, float y) => _table.ToWorld(new Vector2(canon.x * _su, canon.y * _sv), 0f) + Vector3.up * (y - _table.transform.position.y);

        private void BuildPocket(int index, Vector2 center, End a, End b)
        {
            bool side = Mathf.Abs(center.x) < 0.01f;
            _su = side || center.x > 0f ? 1f : -1f;
            _sv = center.y > 0f ? 1f : -1f;
            var e1 = new End { Back = Canon(a.Back), Dir = Canon(a.Dir), Nose = Canon(a.Nose), Foot = Canon(a.Foot) };
            var e2 = new End { Back = Canon(b.Back), Dir = Canon(b.Dir), Nose = Canon(b.Nose), Foot = Canon(b.Foot) };
            // e1: on the long rail (corner) / on the left (side)
            if (side ? e1.Back.x > e2.Back.x : e1.Back.y < e2.Back.y) (e1, e2) = (e2, e1);

            // The pocket runs straight back from its jaws, as wide as its narrowest point: parallel walls, then a half-round.
            // Where the jaws close in toward the back (the side pockets) the cushions' ends are the funnel and the walls start
            // at their back corners; where they open up (the corners) the walls start at the noses and a green wedge fills the
            // gap behind, so the cushion's edge runs on as one straight line into the pocket.
            var backDir = side ? Vector2.up : new Vector2(1f, 1f).normalized;
            var kk = backDir;
            var pc = Canon(center);
            var u = new Vector2(-kk.y, kk.x); // across the pocket, toward e1
            if (Vector2.Dot(u, e1.Back - pc) < 0f) u = -u;
            float Dist(Vector2 q, float sgn) => Vector2.Dot(q - pc, u) * sgn;
            float radius = Mathf.Min(Mathf.Min(Dist(e1.Nose, 1f), Dist(e1.Back, 1f)), Mathf.Min(Dist(e2.Nose, -1f), Dist(e2.Back, -1f)));
            if (radius <= 0.005f)
            {
                _state += $"; pocket {index}: no mouth ({radius:0.####})";
                return;
            }

            Vector2 OnWall(float sgn, Vector2 q)
            {
                var w0 = pc + u * (sgn * radius);
                return w0 + kk * Vector2.Dot(q - w0, kk);
            }

            Vector2 WallAtBack(float sgn, End e, bool alongY)
            {
                var w0 = pc + u * (sgn * radius);
                float s0 = alongY ? (e.Back.y - w0.y) / Mathf.Max(1e-4f, kk.y) : (e.Back.x - w0.x) / Mathf.Max(1e-4f, kk.x);
                return w0 + kk * s0;
            }

            var t1 = WallAtBack(1f, e1, true);
            var t2 = WallAtBack(-1f, e2, side);
            bool open1 = Dist(e1.Back, 1f) > radius + 0.001f, open2 = Dist(e2.Back, -1f) > radius + 0.001f;
            // each side of the hole on the cloth: from the mouth to the wall at the rail's inner edge
            List<Vector2> SidePath(bool open, End e, Vector2 t, float sgn)
            {
                var list = new List<Vector2> { open ? OnWall(sgn, e.Nose) : e.Foot };
                if (!open && (e.Back - t).sqrMagnitude > 1e-6f) list.Add(e.Back);
                list.Add(t);
                return list;
            }

            var path1 = SidePath(open1, e1, t1, 1f);
            var path2 = SidePath(open2, e2, t2, -1f);
            var nose1 = path1[0];
            var nose2 = path2[0];
            // the hole's edge across the mouth: behind the jaws, on the line where the physics takes the ball in
            // (TablePhysics.CheckPockets: a corner past the noses' line by 0.9 r, a side past the cushion line by the capture depth),
            // so the cushions' ends come first and then the hole — at every pocket size; rounded into the sides
            var spec = _table.Table;
            float behind = side ? spec.ballRadius * spec.pocketCaptureDepth : spec.ballRadius * 0.9f;
            var noseMid = (e1.Nose + e2.Nose) / 2f;
            float Past(Vector2 q) => Vector2.Dot(q - noseMid, kk) - behind;
            float mouthW = (path1[0] - path2[0]).magnitude;
            float bend = mouthW * 0.015f; // just a touch: the sides here are the cushions' ends, a wider round left a sliver of cloth by them
            float limit1 = (Along(nose1, open1 ? kk : (e1.Back - e1.Foot).normalized, false) - nose1).magnitude - bend - 0.002f;
            float limit2 = (Along(nose2, open2 ? kk : (e2.Back - e2.Foot).normalized, !side) - nose2).magnitude - bend - 0.002f;
            float back1 = Mathf.Min(Crossing(path1, Past), limit1), back2 = Mathf.Min(Crossing(path2, Past), limit2);
            var mouth = Mouth(path1, path2, back1, back2, bend);
            path1 = Trim(path1, back1 + bend, mouth[0]);
            path2 = Trim(path2, back2 + bend, mouth[mouth.Count - 1]);
            float limX = _ox - (IronMin + OuterWood), limY = _oz - (IronMin + OuterWood);
            const int straight = 8, round = 20, steps = straight * 2 + round;
            var arc = new Vector2[steps + 1];
            var c = Vector2.zero;
            // the corridor is as long as the rail allows (up to 2.2 half-widths): shortened step by step until the curve fits
            for (float corridor = radius * (side ? 2.2f : 0.6f); ; corridor *= 0.85f) // the corners shorter
            {
                c = (t1 + t2) / 2f + kk * corridor; // the half-round's center
                var q1 = c + u * radius;
                var q2 = c - u * radius;
                for (int i = 0; i <= straight; i++) arc[i] = Vector2.Lerp(t1, q1, i / (float)straight);
                for (int i = 1; i < round; i++)
                {
                    float ang = Mathf.PI * i / round; // from the q1 side over the back to the q2 side
                    arc[straight + i] = c + (u * Mathf.Cos(ang) + kk * Mathf.Sin(ang)) * radius;
                }

                for (int i = 0; i <= straight; i++) arc[steps - i] = Vector2.Lerp(t2, q2, i / (float)straight);
                bool fits = true;
                foreach (var p in arc)
                    if ((!side && p.x > limX) || p.y > limY) { fits = false; break; }
                if (fits || corridor < radius * 0.05f) break;
            }

            // a short corridor squeezes its points together: drop the ones on top of each other (they made broken faces)
            var kept = new List<Vector2> { arc[0] };
            for (int i = 1; i < arc.Length - 1; i++)
                if ((arc[i] - kept[kept.Count - 1]).sqrMagnitude > 0.0008f * 0.0008f && (arc[i] - arc[arc.Length - 1]).sqrMagnitude > 0.0008f * 0.0008f)
                    kept.Add(arc[i]);
            kept.Add(arc[arc.Length - 1]);
            arc = kept.ToArray();
            int last = arc.Length - 1;

            // a big pocket: flatten the back of the curve so the iron still fits on the rail
            float margin = IronMin + OuterWood, limU = _ox - margin, limV = _oz - margin;
            var chordMid = (t1 + t2) / 2f;
            var k = new Vector2(-(t2 - t1).y, (t2 - t1).x).normalized;
            if (Vector2.Dot(k, backDir) < 0f) k = -k;
            float squash = 1f;
            foreach (var p in arc)
            {
                float h = Vector2.Dot(p - chordMid, k);
                if (h <= 0f) continue;
                if (!side && p.x > limU && k.x > 1e-4f) squash = Mathf.Min(squash, 1f - (p.x - limU) / (k.x * h));
                if (p.y > limV && k.y > 1e-4f) squash = Mathf.Min(squash, 1f - (p.y - limV) / (k.y * h));
            }

            squash = Mathf.Clamp(squash, 0.35f, 1f); // no corridor left and still too deep: flatten the half-round
            if (squash < 1f)
                for (int i = 1; i < last; i++)
                {
                    float h = Vector2.Dot(arc[i] - chordMid, k);
                    if (h > 0f) arc[i] -= k * h * (1f - squash);
                }

            // outward normals along the curve (away from the pocket)
            var normals = new Vector2[arc.Length];
            for (int i = 0; i < arc.Length; i++)
            {
                var tan = arc[Mathf.Min(i + 1, last)] - arc[Mathf.Max(i - 1, 0)];
                var nrm = new Vector2(tan.y, -tan.x).normalized;
                if (Vector2.Dot(nrm, arc[i] - c) < 0f) nrm = -nrm;
                normals[i] = nrm;
            }

            // the iron is as wide as the rail allows
            float room = float.MaxValue;
            foreach (var p in arc)
            {
                room = Mathf.Min(room, _oz - p.y);
                if (!side) room = Mathf.Min(room, _ox - p.x);
            }

            float width = Mathf.Clamp(room - OuterWood, IronMin, IronMax);

            var mb = new MeshBuild();
            BuildWood(mb, side, e1, e2, arc, u);
            BuildIron(mb, arc, normals, width, -kk, u);
            BuildPit(mb, mouth, path1, path2, arc);
            Apply(index, mb);

            // the cloth's cut follows the hole exactly: in from the cloth's edge along the first side's wall to the rail, back along
            // that side to the mouth, across, out along the other side and its wall — no sliver of cloth is left inside the hole
            int n1 = path1.Count - 1, n2 = path2.Count - 1;
            var cut = new List<Vector2> { Along(path1[n1], kk, false) }; // the rail's edge is about where the cloth ends: out straight back
            for (int i = n1; i >= 1; i--) cut.Add(path1[i]);
            cut.AddRange(mouth);
            for (int i = 1; i <= n2; i++) cut.Add(path2[i]);
            cut.Add(Along(path2[n2], kk, !side));
            for (int i = cut.Count - 1; i > 0; i--)
                if ((cut[i] - cut[i - 1]).sqrMagnitude < 1e-8f) cut.RemoveAt(i); // the cloth's edge may be right at the rail
            for (int i = 0; i < cut.Count; i++) cut[i] = Canon(cut[i]); // the mirror is its own inverse
            if (_su * _sv > 0f) cut.Reverse(); // keep the cloth outline counter-clockwise
            _cuts[index] = cut;
        }

        // ------------------------------------------------------------------ the parts

        private void BuildWood(MeshBuild mb, bool side, End e1, End e2, Vector2[] arc, Vector2 u)
        {
            // the block outline, counter-clockwise; the pocket cut runs from one cushion's back corner to the other's
            var poly = new List<Vector2>();
            var seam = new List<bool>(); // no wall on the edge from this point: it joins the rest of the rail, or the iron covers it
            void Add(Vector2 p, bool joinsRail) { poly.Add(p); seam.Add(joinsRail); }
            // a cushion's back corner is a point of the outline only when it lies outside the pocket's wall
            // (inside it, the outline would double back on itself)
            bool out1 = Vector2.Dot(e1.Back - arc[0], u) > 0.0015f, out2 = Vector2.Dot(e2.Back - arc[arc.Length - 1], -u) > 0.0015f; // a sliver thinner than that only breaks the triangulation
            if (side)
            {
                Add(new Vector2(-SideHalf, _iz), false);
                if (out1) Add(e1.Back, false);
                for (int i = 0; i < arc.Length; i++) Add(arc[i], i < arc.Length - 1); // under the curve the iron and the pit are the wall
                if (out2) Add(e2.Back, false);
                Add(new Vector2(SideHalf, _iz), true);
                Add(new Vector2(SideHalf, _oz), false);
                Add(new Vector2(-SideHalf, _oz), true);
            }
            else
            {
                Add(new Vector2(_ix - CornerArm, _iz), false);
                if (out1) Add(e1.Back, false);
                for (int i = 0; i < arc.Length; i++) Add(arc[i], i < arc.Length - 1); // under the curve the iron and the pit are the wall
                if (out2) Add(e2.Back, false);
                Add(new Vector2(_ix, _iz - CornerArm), true);
                Add(new Vector2(_ox, _iz - CornerArm), false);
                Add(new Vector2(_ox, _oz), false);
                Add(new Vector2(_ix - CornerArm, _oz), true);
            }

            var woodTris = Triangulator.Triangulate(poly);
            if (woodTris.Count < poly.Count - 2) _state += $"; wood {poly.Count} pts → {woodTris.Count} tris";
            foreach (var (i0, i1, i2) in woodTris)
                mb.Tri(0, World(poly[i0], _top), World(poly[i1], _top), World(poly[i2], _top), Vector3.up);
            for (int i = 0; i < poly.Count; i++)
            {
                if (seam[i]) continue;
                var p0 = poly[i];
                var p1 = poly[(i + 1) % poly.Count];
                var e = p1 - p0;
                if (e.sqrMagnitude < 1e-10f) continue;
                var outward = new Vector2(e.y, -e.x); // counter-clockwise polygon: outside is on the right
                var wn = World(p0 + outward, 0f) - World(p0, 0f);
                // the short face from a cushion's back corner to the iron (when Big Pockets stretches a cushion its end
                // leaves the wall a little) is inside the hole: black like the rest of it
                bool inHole = (p0 == e1.Back && p1 == arc[0]) || (p0 == arc[arc.Length - 1] && p1 == e2.Back);
                mb.Quad(inHole ? 2 : 0, World(p0, _top), World(p1, _top), World(p1, _bottom), World(p0, _bottom), wn);
            }
        }

        /// <summary>A rounded brass band: (offset across, height) from the pocket edge outward — a half-round on the rail.</summary>
        private List<Vector2> IronProfile(float from, float to, float drop)
        {
            var prof = new List<Vector2>();
            float mid = (from + to) / 2f, half = (to - from) / 2f, h = IronHeight; // the ears as thick as the band
            // the inside face goes straight down (into the pocket on the band, not at all on the ears), then turns into the round top
            prof.Add(new Vector2(from, _top - drop));
            prof.Add(new Vector2(from, _top + h * 0.5f));
            float a0 = Mathf.PI * 0.82f;

            const int n = 8;
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Lerp(a0, 0f, i / (float)n);
                prof.Add(new Vector2(mid + Mathf.Cos(a) * half, _top + 0.0004f + Mathf.Sin(a) * h));
            }

            return prof;
        }

        private void BuildIron(MeshBuild mb, Vector2[] arc, Vector2[] normals, float width, Vector2 toTable, Vector2 u)
        {
            // one piece: an ear, the band round the pocket, the other ear — no seams where they meet.
            // The ears go on along the rail toward the table beside the cut, as wide and thick as the band, with a rounded tip.
            const int n = 8;
            var path = new List<Vector2>();
            var nrm = new List<Vector2>();
            var profiles = new List<List<Vector2>>();
            // each ear goes on the way the band ends (its last real direction) with the band's own sideways normal,
            // so the two always meet in one smooth piece, also when a big pocket squeezes the straight part of the band
            Vector2 EndDir(int from, int step)
            {
                for (int i = from + step; i >= 0 && i < arc.Length; i += step)
                {
                    var d = arc[from] - arc[i];
                    if (d.sqrMagnitude > 1e-8f) return d.normalized;
                }

                return toTable;
            }

            var dir1 = EndDir(0, 1);
            var dir2 = EndDir(arc.Length - 1, -1);
            void EarPoint(Vector2 start, Vector2 along, Vector2 outward, float t)
            {
                path.Add(start + along * (EarLength * t));
                nrm.Add(outward);
                float tip = t < 0.7f ? 1f : Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((t - 0.7f) / 0.3f, 2f)));
                float half = width / 2f * Mathf.Max(0.08f, tip);
                // the inner face goes down into the hole on the band and fades out along the ear (no step where they meet)
                float drop = IronDrop * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.6f)));
                profiles.Add(IronProfile(width / 2f - half, width / 2f + half, drop));
            }

            for (int j = n; j >= 1; j--) EarPoint(arc[0], dir1, normals[0], j / (float)n);
            for (int i = 0; i < arc.Length; i++)
            {
                path.Add(arc[i]);
                nrm.Add(normals[i]);
                profiles.Add(IronProfile(0f, width, IronDrop));
            }

            for (int j = 1; j <= n; j++) EarPoint(arc[arc.Length - 1], dir2, normals[arc.Length - 1], j / (float)n);
            Loft(mb, 1, path.ToArray(), nrm.ToArray(), profiles.ToArray(), width / 2f);
        }

        /// <summary>Where a facing line meets the cloth's edge: the long edge (z = cloth half-size), or the short one (x).</summary>
        private Vector2 Along(Vector2 foot, Vector2 d, bool shortEdge)
        {
            if (shortEdge) return foot + d * ((_cx - foot.x) / Mathf.Max(1e-4f, d.x));
            return foot + d * ((_cz - foot.y) / Mathf.Max(1e-4f, d.y));
        }


        /// <summary>The point <paramref name="dist"/> along a path (at most 90 % of its length).</summary>
        private static Vector2 PointAt(List<Vector2> path, float dist)
        {
            float total = 0f;
            for (int i = 1; i < path.Count; i++) total += (path[i] - path[i - 1]).magnitude;
            dist = Mathf.Clamp(dist, 0f, total * 0.9f);
            for (int i = 1; i < path.Count; i++)
            {
                float len = (path[i] - path[i - 1]).magnitude;
                if (dist <= len || i == path.Count - 1) return path[i - 1] + (path[i] - path[i - 1]) * (len > 1e-6f ? Mathf.Min(1f, dist / len) : 0f);
                dist -= len;
            }

            return path[path.Count - 1];
        }

        /// <summary>How far along the path it first gets past the line (<paramref name="past"/> ≥ 0); the whole length if never.</summary>
        private static float Crossing(List<Vector2> path, System.Func<Vector2, float> past)
        {
            if (past(path[0]) >= 0f) return 0f;
            float at = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                float g0 = past(path[i - 1]), g1 = past(path[i]), len = (path[i] - path[i - 1]).magnitude;
                if (g1 >= 0f) return at + len * (g1 - g0 > 1e-6f ? -g0 / (g1 - g0) : 1f);
                at += len;
            }

            return at;
        }

        /// <summary>The rest of a side path from the hole's corner on: <paramref name="start"/>, then the points further than <paramref name="from"/>.</summary>
        private static List<Vector2> Trim(List<Vector2> path, float from, Vector2 start)
        {
            var list = new List<Vector2> { start };
            float at = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                at += (path[i] - path[i - 1]).magnitude;
                if (at > from + 1e-4f || i == path.Count - 1) list.Add(path[i]);
            }

            return list;
        }

        /// <summary>
        /// The edge of the hole across the mouth: from each side, set back by <paramref name="back1"/> / <paramref name="back2"/>
        /// along the side, a curve that leaves the side walls round (over <paramref name="round"/>) and crosses
        /// the mouth with a slight bow — a cubic from one side to the other with its handles at the set-back corners.
        /// </summary>
        private static List<Vector2> Mouth(List<Vector2> path1, List<Vector2> path2, float back1, float back2, float round)
        {
            var p0 = PointAt(path1, back1 + round);
            var p1 = PointAt(path1, back1);
            var p2 = PointAt(path2, back2);
            var p3 = PointAt(path2, back2 + round);
            var pts = new List<Vector2>();
            const int n = 14;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, m = 1f - t;
                pts.Add(m * m * m * p0 + 3f * m * m * t * p1 + 3f * m * t * t * p2 + t * t * t * p3);
            }

            return pts;
        }

        /// <summary>
        /// The pocket's pit: walls round the whole hole (the mouth, both facings and, under the iron, the curve), going down and
        /// in like a bag, all black — a real hole you look into, as big as the pocket is now.
        /// </summary>
        private void BuildPit(MeshBuild mb, List<Vector2> mouth, List<Vector2> path1, List<Vector2> path2, Vector2[] arc)
        {
            float cloth = _bottom, under = _bottom + 0.002f;
            var loop = new List<(Vector2 p, float y)>();
            foreach (var p in mouth) loop.Add((p, cloth));
            for (int i = 1; i < path2.Count; i++) loop.Add((path2[i], cloth));
            for (int i = arc.Length - 1; i >= 0; i--) loop.Add((arc[i], under));
            for (int i = path1.Count - 1; i >= 1; i--) loop.Add((path1[i], cloth));

            var mid = Vector2.zero;
            foreach (var (p, _) in loop) mid += p;
            mid /= loop.Count;
            // the second ring is just above the apron's rim and already inside it, so no wall cuts through the rim
            float[] ys = { 0f, Mathf.Min(cloth - 0.004f, _apronTop + 0.003f), cloth - 0.06f, cloth - 0.11f };
            float[] shrink = { 0f, 0.02f, 0.12f, 0.3f };
            int nr = ys.Length;
            var rings = new Vector3[nr][];
            for (int k = 0; k < nr; k++)
            {
                rings[k] = new Vector3[loop.Count];
                for (int i = 0; i < loop.Count; i++)
                {
                    var p = loop[i].p;
                    float y = k == 0 ? loop[i].y : ys[k];
                    if (k > 0)
                    {
                        p = Vector2.Lerp(p, mid, shrink[k]);
                        p.x = Mathf.Min(p.x, _ax - 0.004f); // below the cloth: inside the apron
                        p.y = Mathf.Min(p.y, _az - 0.004f);
                    }

                    rings[k][i] = World(p, y);
                }
            }

            for (int k = 0; k < nr - 1; k++)
                for (int i = 0; i < loop.Count; i++)
                {
                    int j = (i + 1) % loop.Count;
                    var inward = World(mid, ys[k + 1]) - (rings[k][i] + rings[k][j]) / 2f;
                    inward.y = 0f;
                    mb.Quad(k == 0 ? 2 : 3, rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i], inward);
                }

            mb.Cap(3, rings[nr - 1], Vector3.up);
        }

        /// <summary>The cloth top with every pocket's hole cut out (the outline goes round the table counter-clockwise).</summary>
        private void BuildCloth(Vector2[] centers)
        {
            var order = new List<int> { 0, 1, 2, 3, 4, 5 };
            order.Sort((a, b) => Mathf.Atan2(centers[a].y, centers[a].x).CompareTo(Mathf.Atan2(centers[b].y, centers[b].x)));
            var outline = new List<Vector2>();
            foreach (int p in order)
            {
                if (_cuts[p] != null) { outline.AddRange(_cuts[p]); continue; }
                var c = centers[p]; // no cut built — keep the cloth's corner / edge point
                outline.Add(new Vector2(Mathf.Abs(c.x) < 0.01f ? 0f : Mathf.Sign(c.x) * _cx, Mathf.Sign(c.y) * _cz));
            }

            var mb = new MeshBuild(1);
            float y = _bottom + 0.0003f;
            Vector3 W(Vector2 t) => _table.ToWorld(t, 0f) + Vector3.up * (y - _table.transform.position.y);
            foreach (var (a, b, c) in Triangulator.Triangulate(outline))
                mb.Tri(0, W(outline[a]), W(outline[b]), W(outline[c]), Vector3.up);
            mb.ToMesh(_clothTop.sharedMesh, _table.transform);
        }

        /// <summary>The model's apron is a solid box just under the cloth: made a hollow frame so the pockets' pits can go deep.</summary>
        private void HollowApron(Renderer apron)
        {
            var mf = apron.GetComponent<MeshFilter>();
            if (mf == null) return;
            var b = apron.bounds;
            var lo = _table.ToTable(b.min);
            var hi = _table.ToTable(b.max);
            float ox = Mathf.Max(Mathf.Abs(lo.x), Mathf.Abs(hi.x)), oz = Mathf.Max(Mathf.Abs(lo.y), Mathf.Abs(hi.y));
            const float wall = 0.022f;
            _ax = ox - wall;
            _az = oz - wall;
            float top = b.max.y, bot = b.min.y;
            _apronTop = top;
            Vector3 P(float x, float z, float y) => _table.ToWorld(new Vector2(x, z), 0f) + Vector3.up * (y - _table.transform.position.y);
            var mb = new MeshBuild(1);
            void Ring(float hx, float hz, float y0, float y1, bool outward)
            {
                var c = new[] { new Vector2(-hx, -hz), new Vector2(hx, -hz), new Vector2(hx, hz), new Vector2(-hx, hz) };
                for (int i = 0; i < 4; i++)
                {
                    var a = c[i];
                    var d = c[(i + 1) % 4];
                    var n = new Vector2(d.y - a.y, a.x - d.x); // counter-clockwise: outside is on the right
                    var f = P(n.x, n.y, 0f) - P(0f, 0f, 0f);
                    mb.Quad(0, P(a.x, a.y, y0), P(d.x, d.y, y0), P(d.x, d.y, y1), P(a.x, a.y, y1), outward ? f : -f);
                }
            }

            Ring(ox, oz, top, bot, true);
            Ring(_ax, _az, top, bot + wall, false);
            // the rim on top, the floor inside and the bottom
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? 1f : -1f;
                if (i < 2) mb.Quad(0, P(-ox, sx * oz, top), P(ox, sx * oz, top), P(ox, sx * _az, top), P(-ox, sx * _az, top), Vector3.up);
                else mb.Quad(0, P(sx * ox, -_az, top), P(sx * ox, _az, top), P(sx * _ax, _az, top), P(sx * _ax, -_az, top), Vector3.up);
            }

            mb.Quad(0, P(-_ax, -_az, bot + wall), P(_ax, -_az, bot + wall), P(_ax, _az, bot + wall), P(-_ax, _az, bot + wall), Vector3.up);
            mb.Quad(0, P(-ox, -oz, bot), P(ox, -oz, bot), P(ox, oz, bot), P(-ox, oz, bot), Vector3.down);
            var mesh = new Mesh { name = "ApronFrame" };
            mb.ToMesh(mesh, apron.transform);
            mf.sharedMesh = mesh;
            _apronMesh = mesh;
        }

        private Mesh _apronMesh;

        /// <summary>
        /// A profile swept along a path (smooth shading); each face looks away from the profile's middle (the body of the part).
        /// capEnds closes the open ends with the profile's shape.
        /// </summary>
        private void Loft(MeshBuild mb, int sub, Vector2[] path, Vector2[] normals, List<Vector2>[] profiles, float bodyOffset, bool capStart = true, bool capEnd = true)
        {
            int count = profiles[0].Count;
            var rings = new Vector3[path.Length][];
            var bodies = new Vector3[path.Length];
            for (int i = 0; i < path.Length; i++)
            {
                rings[i] = new Vector3[count];
                for (int j = 0; j < count; j++) rings[i][j] = World(path[i] + normals[i] * profiles[i][j].x, profiles[i][j].y);
                bodies[i] = World(path[i] + normals[i] * bodyOffset, _top + IronHeight * 0.3f);
            }

            mb.Grid(sub, rings, bodies);
            if (capStart) mb.Cap(sub, rings[0], World(path[0], _top) - World(path[1], _top));
            if (capEnd) mb.Cap(sub, rings[path.Length - 1], World(path[path.Length - 1], _top) - World(path[path.Length - 2], _top));
        }

        private void Apply(int index, MeshBuild mb)
        {
            if (_filters[index] == null)
            {
                var go = new GameObject("PocketTrim_" + index);
                go.transform.SetParent(_table.transform, false);
                _filters[index] = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { _wood, _brass, _pit, _pit }; // the inside of the hole is black
                go.layer = _table.gameObject.layer;
                _filters[index].sharedMesh = new Mesh { name = "PocketTrim_" + index };
            }

            mb.ToMesh(_filters[index].sharedMesh, _table.transform);
        }

        private void OnDestroy()
        {
            foreach (var f in _filters)
                if (f != null && f.sharedMesh != null) Destroy(f.sharedMesh);
            if (_brass != null) Destroy(_brass);
            if (_pit != null) Destroy(_pit);
            if (_clothTop != null && _clothTop.sharedMesh != null) Destroy(_clothTop.sharedMesh);
            if (_apronMesh != null) Destroy(_apronMesh);
            foreach (var m in _recut) if (m != null) Destroy(m);
        }

        // ------------------------------------------------------------------ mesh helpers

        /// <summary>Triangles in world space, in submeshes (the trim: wood, brass, the pit's walls and bottom); flat faces get their own vertices.</summary>
        private sealed class MeshBuild
        {
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<Vector3> _norms = new List<Vector3>();
            private readonly List<int>[] _tris;

            public MeshBuild(int submeshes = 4)
            {
                _tris = new List<int>[submeshes];
                for (int i = 0; i < submeshes; i++) _tris[i] = new List<int>();
            }

            /// <summary>
            /// A unit vector — Vector3.normalized returns zero for vectors shorter than 1e-5, and the cross products of the
            /// iron's millimetre faces are that short: those vertices got a zero normal and rendered black.
            /// </summary>
            private static Vector3 Unit(Vector3 v)
            {
                double x = v.x, y = v.y, z = v.z, len = System.Math.Sqrt(x * x + y * y + z * z);
                return len > 1e-20 ? new Vector3((float)(x / len), (float)(y / len), (float)(z / len)) : Vector3.up;
            }

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 facing)
            {
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(n, facing) < 0f) (b, c) = (c, b);
                n = Unit(Vector3.Cross(b - a, c - a));
                int i = _verts.Count;
                _verts.Add(a); _verts.Add(b); _verts.Add(c);
                _norms.Add(n); _norms.Add(n); _norms.Add(n);
                _tris[sub].Add(i); _tris[sub].Add(i + 1); _tris[sub].Add(i + 2);
            }

            public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)
            {
                Tri(sub, a, b, c, facing);
                Tri(sub, a, c, d, facing);
            }

            /// <summary>A smooth surface through rings of points (shared vertices, averaged normals); each quad faces away from its ring's body point.</summary>
            public void Grid(int sub, Vector3[][] rings, Vector3[] bodies)
            {
                int start = _verts.Count, cols = rings[0].Length;
                var acc = new Vector3[rings.Length * cols];
                foreach (var ring in rings)
                    foreach (var p in ring) { _verts.Add(p); _norms.Add(Vector3.zero); }

                void T(int a, int b, int c, Vector3 facing)
                {
                    var n = Vector3.Cross(_verts[b] - _verts[a], _verts[c] - _verts[a]);
                    if (n.sqrMagnitude < 1e-16f) return;
                    if (Vector3.Dot(n, facing) < 0f) { (b, c) = (c, b); n = -n; }
                    _tris[sub].Add(a); _tris[sub].Add(b); _tris[sub].Add(c);
                    acc[a - start] += n; acc[b - start] += n; acc[c - start] += n;
                }

                for (int i = 0; i < rings.Length - 1; i++)
                    for (int j = 0; j < cols - 1; j++)
                    {
                        int a = start + i * cols + j, b = start + (i + 1) * cols + j, c = b + 1, d = a + 1;
                        var facing = (_verts[a] + _verts[b] + _verts[c] + _verts[d]) / 4f - bodies[i];
                        T(a, b, c, facing);
                        T(a, c, d, facing);
                    }

                for (int k = 0; k < acc.Length; k++) _norms[start + k] = acc[k].sqrMagnitude > 0f ? Unit(acc[k]) : Vector3.up;
            }

            /// <summary>Close an open end of a swept part with its profile (a fan from the middle).</summary>
            public void Cap(int sub, Vector3[] ring, Vector3 facing)
            {
                var mid = Vector3.zero;
                foreach (var p in ring) mid += p;
                mid /= ring.Length;
                for (int j = 0; j < ring.Length; j++) Tri(sub, mid, ring[j], ring[(j + 1) % ring.Length], facing);
            }

            public void ToMesh(Mesh mesh, Transform space)
            {
                mesh.Clear();
                var local = new Vector3[_verts.Count];
                var normals = new Vector3[_norms.Count];
                for (int i = 0; i < local.Length; i++)
                {
                    local[i] = space.InverseTransformPoint(_verts[i]);
                    normals[i] = space.InverseTransformDirection(_norms[i]);
                }

                mesh.indexFormat = local.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.vertices = local;
                mesh.normals = normals;
                mesh.subMeshCount = _tris.Length;
                for (int s = 0; s < _tris.Length; s++) mesh.SetTriangles(_tris[s], s);
                mesh.RecalculateBounds();
            }
        }
    }

    /// <summary>Ear clipping for a simple polygon (counter-clockwise or not).</summary>
    public static class Triangulator
    {
        public static List<(int, int, int)> Triangulate(IList<Vector2> poly)
        {
            var result = new List<(int, int, int)>();
            int n = poly.Count;
            if (n < 3) return result;
            float area = 0f;
            for (int i = 0; i < n; i++) area += poly[i].x * poly[(i + 1) % n].y - poly[(i + 1) % n].x * poly[i].y;
            var idx = new List<int>();
            for (int i = 0; i < n; i++) idx.Add(area > 0f ? i : n - 1 - i);

            int guard = 0;
            while (idx.Count > 3 && guard++ < 5000)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = poly[ia], b = poly[ib], c = poly[ic];
                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (cross <= 1e-12f) continue; // a reflex corner
                    bool inside = false;
                    foreach (int j in idx)
                    {
                        if (j == ia || j == ib || j == ic) continue;
                        if (InTriangle(poly[j], a, b, c)) { inside = true; break; }
                    }

                    if (inside) continue;
                    result.Add((ia, ib, ic));
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }

                if (clipped) continue;
                // no clean ear (points in a line, or a sliver): drop a point lying on the line of its neighbours, else clip the
                // most convex corner anyway — a missing triangle shows as a hole in the wood
                int drop = -1, best = -1;
                float bestCross = float.MinValue;
                for (int i = 0; i < idx.Count; i++)
                {
                    Vector2 a = poly[idx[(i + idx.Count - 1) % idx.Count]], b = poly[idx[i]], c = poly[idx[(i + 1) % idx.Count]];
                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (Mathf.Abs(cross) < 1e-9f) { drop = i; break; }
                    if (cross > bestCross) { bestCross = cross; best = i; }
                }

                if (drop >= 0) { idx.RemoveAt(drop); continue; }
                if (best < 0) break;
                result.Add((idx[(best + idx.Count - 1) % idx.Count], idx[best], idx[(best + 1) % idx.Count]));
                idx.RemoveAt(best);
            }

            if (idx.Count == 3) result.Add((idx[0], idx[1], idx[2]));
            return result;
        }

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }
    }
}
