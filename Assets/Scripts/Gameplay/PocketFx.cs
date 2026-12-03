using System.Collections.Generic;
using PocketHex.Audio;
using PocketHex.Simulation;
using PocketHex.Table;
using UnityEngine;
using UnityEngine.Rendering;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Visible effects at the pockets (added to GameManager):
    ///  • a brick wall in front of a pocket (Brick Wall) and a semi-transparent "try-on" while choosing the pocket;
    ///  • purple light from the pockets (Magnet Pockets): a flash as a column of light when played, then a soft flicker until the turn ends;
    ///  • Big / Tiny Pockets — the table model's cushion ends smoothly pull back from the mouths or grow into them;
    ///  • Fog — the fog over the room smoothly thickens (distance fog: from above it's thicker);
    ///  • Bad Angle — rope barriers (brass posts, red rope) at the corners of the shooter's side.
    /// Collisions with the wall are computed by TablePhysics — this is only the picture.
    /// </summary>
    public sealed class PocketFx : MonoBehaviour
    {
        private static readonly Color Purple = new Color(0.68f, 0.32f, 1f);
        private const float WallHeight = 0.075f;

        private TablePhysics _table;
        private readonly GameObject[] _walls = new GameObject[6];
        private GameObject _preview;
        private int _previewPocket = -1;
        private bool _previewBlocked;
        private Material _brickMat, _previewMat, _beamMat;

        private Light[] _lights;
        private Transform[] _beams;
        private Material[] _beamMats;
        private Transform[] _discs;
        private Material _discMat;
        private bool _magnetOn;
        private float _magnetTime;
        private float _magnetFade; // 0..1 overall brightness

        private PocketTrim _trim;

        public void Init(TablePhysics table)
        {
            _table = table;
            _trim = PocketTrim.For(table);
            _brickMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "FX_Brick" };
            _brickMat.SetTexture("_BaseMap", BrickTexture());
            _brickMat.SetFloat("_Smoothness", 0.1f);
            // wall projection: semi-transparent bricks and a glowing orange column around them — pulsing, visible from afar
            _previewMat = Transparent(new Color(1f, 0.72f, 0.45f, 0.8f), additive: false);
            _previewMat.SetTexture("_BaseMap", _brickMat.GetTexture("_BaseMap"));
            _previewGlowMat = Transparent(new Color(1f, 0.55f, 0.15f, 0.35f), additive: true);
        }

        private Material _previewGlowMat;
        private GameObject _previewGlow;

        // ------------------------------------------------------------------ walls

        public void SetWalls(int mask)
        {
            for (int i = 0; i < 6; i++)
            {
                bool on = (mask & (1 << i)) != 0;
                bool was = _walls[i] != null && _walls[i].activeSelf;
                if (on && _walls[i] == null) _walls[i] = CreateWall(i, _brickMat, "BrickWall_" + i);
                if (on && !was) _build[i] = 0f; // a new wall goes up row by row
                if (!on && was) Crumble(_walls[i]); // the card is over: the wall falls apart
                if (_walls[i] != null) _walls[i].SetActive(on);
                if (_walls[i] != null && on) PlaceWall(_walls[i], i); // Big Pockets: between the pulled-back jaws
            }
        }

        // ------------------------------------------------------------------ the wall going up and falling apart

        private const float BuildSeconds = 0.6f, DebrisSeconds = 1.3f;
        private readonly float[] _build = { 1f, 1f, 1f, 1f, 1f, 1f };

        private struct Debris
        {
            public Transform T;
            public Vector3 Velocity, Spin;
            public float Born, Floor;
            public Vector3 Scale;
        }

        private readonly List<Debris> _debris = new List<Debris>();

        /// <summary>The wall grows up from the cloth (the bricks show row by row, they don't stretch).</summary>
        private void AnimateWalls()
        {
            for (int i = 0; i < 6; i++)
            {
                var w = _walls[i];
                if (w == null || !w.activeSelf || _build[i] >= 1f) continue;
                _build[i] = Mathf.Min(1f, _build[i] + Time.deltaTime / BuildSeconds);
                float k = Mathf.SmoothStep(0f, 1f, _build[i]);
                float h = Mathf.Max(0.002f, WallHeight * k);
                var sc = w.transform.localScale;
                var bottom = w.transform.position.y - sc.y / 2f;
                w.transform.localScale = new Vector3(sc.x, h, sc.z);
                w.transform.position = new Vector3(w.transform.position.x, bottom + h / 2f, w.transform.position.z);
                var block = new MaterialPropertyBlock();
                block.SetVector("_BaseMap_ST", new Vector4(sc.x / 0.15f, k, 0f, 0f));
                w.GetComponent<MeshRenderer>().SetPropertyBlock(block);
            }

            for (int i = _debris.Count - 1; i >= 0; i--)
            {
                var d = _debris[i];
                float age = Time.time - d.Born;
                if (d.T == null || age >= DebrisSeconds)
                {
                    if (d.T != null) Destroy(d.T.gameObject);
                    _debris.RemoveAt(i);
                    continue;
                }

                d.Velocity += Physics.gravity * Time.deltaTime;
                var p = d.T.position + d.Velocity * Time.deltaTime;
                if (p.y < d.Floor) // lands on the cloth (or the rail) and settles
                {
                    p.y = d.Floor;
                    d.Velocity = new Vector3(d.Velocity.x * 0.5f, -d.Velocity.y * 0.25f, d.Velocity.z * 0.5f);
                    d.Spin *= 0.5f;
                }

                d.T.position = p;
                d.T.Rotate(d.Spin * Time.deltaTime, Space.World);
                float fade = Mathf.Clamp01((DebrisSeconds - age) / 0.35f); // shrink away at the end
                d.T.localScale = d.Scale * fade;
                _debris[i] = d;
            }
        }

        /// <summary>The wall breaks into bricks that jump up, scatter and vanish.</summary>
        private void Crumble(GameObject wall)
        {
            var t = wall.transform;
            var sc = t.localScale;
            const int cols = 4, rows = 2;
            var block = new MaterialPropertyBlock();
            block.SetVector("_BaseMap_ST", new Vector4(sc.x / cols / 0.15f, 1f / rows, 0f, 0f));
            float floor = t.position.y - sc.y / 2f;
            for (int c = 0; c < cols; c++)
            for (int r = 0; r < rows; r++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "BrickDebris";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, true);
                var size = new Vector3(sc.x / cols * 0.92f, sc.y / rows * 0.92f, sc.z);
                go.transform.position = t.TransformPoint(new Vector3((c + 0.5f) / cols - 0.5f, (r + 0.5f) / rows - 0.5f, 0f));
                go.transform.rotation = t.rotation;
                go.transform.localScale = size;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _brickMat;
                mr.SetPropertyBlock(block);
                mr.shadowCastingMode = ShadowCastingMode.Off;
                var outward = (go.transform.position - transform.position);
                outward.y = 0f;
                outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.up;
                var side = t.right * ((c + 0.5f) / cols - 0.5f) * 1.2f;
                _debris.Add(new Debris
                {
                    T = go.transform, Born = Time.time, Floor = floor + size.y / 2f, Scale = size,
                    Velocity = (outward * 0.35f + side + Vector3.up * (0.9f + 0.4f * r)) * Random.Range(0.8f, 1.2f),
                    Spin = Random.insideUnitSphere * 540f,
                });
            }

            Sfx.Play(SoundId.WallBreak, t.position);
        }

        /// <summary>Show a semi-transparent wall at the pocket (−1 — hide): while the player chooses a pocket.</summary>
        public void Preview(int pocket, bool blocked = false)
        {
            _previewBlocked = blocked;
            if (pocket == _previewPocket) return;
            _previewPocket = pocket;
            if (_preview != null) Destroy(_preview);
            if (_previewGlow != null) Destroy(_previewGlow);
            if (pocket < 0) return;
            _preview = CreateWall(pocket, _previewMat, "BrickWall_Preview");
            // a glowing "shell" slightly bigger and taller than the wall
            _previewGlow = CreateWall(pocket, _previewGlowMat, "BrickWall_PreviewGlow");
            var sc = _previewGlow.transform.localScale;
            _previewGlow.transform.localScale = new Vector3(sc.x + 0.03f, sc.y * 2.2f, sc.z * 3f);
            _previewGlow.transform.position += Vector3.up * (sc.y * 0.6f);
        }

        /// <summary>Pulse of the wall projection (while the player chooses a pocket).</summary>
        private void PulsePreview()
        {
            if (_preview == null) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
            // a ball is in the way: red — the wall can't go here
            var body = _previewBlocked ? new Color(1f, 0.25f, 0.2f) : new Color(1f, 0.72f, 0.45f);
            var glow = _previewBlocked ? new Color(1f, 0.1f, 0.08f) : new Color(1f, 0.55f, 0.15f);
            body.a = Mathf.Lerp(0.6f, 0.95f, pulse);
            glow.a = Mathf.Lerp(0.18f, 0.5f, pulse);
            _previewMat.SetColor("_BaseColor", body);
            _previewGlowMat.SetColor("_BaseColor", glow);
        }

        private GameObject CreateWall(int pocket, Material material, string name)
        {
            var spec = _table.Table;
            var (center, along, width) = TablePhysics.WallGeometry(spec, pocket);
            float length = width - 0.006f; // exactly between the jaws, without going into the cushions
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>()); // collisions are in TablePhysics
            go.transform.SetParent(transform, false);
            go.transform.position = _table.ToWorld(center, WallHeight / 2f);
            go.transform.rotation = Quaternion.Euler(0f, -Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg, 0f);
            go.transform.localScale = new Vector3(length, WallHeight, TablePhysics.WallThickness);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = material == _brickMat ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (material == _brickMat)
            {
                var block = new MaterialPropertyBlock();
                block.SetVector("_BaseMap_ST", new Vector4(length / 0.15f, 1f, 0f, 0f)); // the bricks don't stretch
                r.SetPropertyBlock(block);
            }

            return go;
        }

        /// <summary>A placed brick wall follows the mouth (Big Pockets moves the jaws apart).</summary>
        private void PlaceWall(GameObject go, int pocket)
        {
            var (center, along, width) = TablePhysics.WallGeometry(_table.Table, pocket, _pocketTarget);
            float length = width - 0.006f;
            go.transform.position = _table.ToWorld(center, WallHeight / 2f);
            go.transform.rotation = Quaternion.Euler(0f, -Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg, 0f);
            var sc = go.transform.localScale;
            go.transform.localScale = new Vector3(length, sc.y, sc.z);
            var block = new MaterialPropertyBlock();
            block.SetVector("_BaseMap_ST", new Vector4(length / 0.15f, 1f, 0f, 0f));
            go.GetComponent<MeshRenderer>().SetPropertyBlock(block);
        }

        // ------------------------------------------------------------------ magnet light

        public void SetMagnet(bool on)
        {
            if (on && !_magnetOn) _magnetTime = 0f; // a new flash
            _magnetOn = on;
            if (on && _lights == null) CreateMagnetFx();
        }

        private void CreateMagnetFx()
        {
            var pockets = TableColliders.PocketCenters(_table.Table);
            var mouths = TableColliders.PocketMouths(_table.Table);
            _lights = new Light[pockets.Length];
            _beams = new Transform[pockets.Length];
            _beamMats = new Material[pockets.Length];
            _discs = new Transform[pockets.Length];
            _discMat = Transparent(new Color(Purple.r, Purple.g, Purple.b, 0f), additive: true);
            _discMat.SetTexture("_BaseMap", RadiusTexture());
            for (int i = 0; i < pockets.Length; i++)
            {
                // pull zone: a circle of radius MagnetRadius around the pocket mouth, lying on the cloth (not visible under the cushions)
                var disc = GameObject.CreatePrimitive(PrimitiveType.Quad);
                disc.name = "MagnetRadius_" + i;
                Destroy(disc.GetComponent<Collider>());
                disc.transform.SetParent(transform, false);
                disc.transform.position = _table.ToWorld(mouths[i].Target, 0.002f);
                disc.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                var dr = disc.GetComponent<MeshRenderer>();
                dr.sharedMaterial = _discMat;
                dr.shadowCastingMode = ShadowCastingMode.Off;
                _discs[i] = disc.transform;

                var light = new GameObject("MagnetLight_" + i).AddComponent<Light>();
                light.transform.SetParent(transform, false);
                light.transform.position = _table.ToWorld(pockets[i], 0.05f);
                light.type = LightType.Point;
                light.color = Purple;
                light.range = 0.45f;
                light.intensity = 0f;
                light.shadows = LightShadows.None;
                _lights[i] = light;

                var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beam.name = "MagnetBeam_" + i;
                Destroy(beam.GetComponent<Collider>());
                beam.transform.SetParent(transform, false);
                _beamMats[i] = Transparent(new Color(Purple.r, Purple.g, Purple.b, 0f), additive: true);
                var r = beam.GetComponent<MeshRenderer>();
                r.sharedMaterial = _beamMats[i];
                r.shadowCastingMode = ShadowCastingMode.Off;
                _beams[i] = beam.transform;
                _beams[i].position = _table.ToWorld(pockets[i], 0f);
            }
        }

        private void Update()
        {
            PulsePreview();
            AnimateWalls();
            UpdatePocketSize();
            UpdateFog();
            UpdateSideWalls();
            if (_lights == null) return;
            _magnetTime += Time.deltaTime;
            _magnetFade = Mathf.MoveTowards(_magnetFade, _magnetOn ? 1f : 0f, Time.deltaTime * (_magnetOn ? 4f : 1.5f));

            // flash: the light and the column grow and fall quickly, then the pockets flicker softly
            float burst = _magnetOn ? Mathf.Exp(-_magnetTime * 2.2f) : 0f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_magnetTime / 0.35f));
            float radius = _table.Table.pocketRadius * 1.15f;
            for (int i = 0; i < _lights.Length; i++)
            {
                _lights[i].intensity = _magnetFade * (1.2f + 0.6f * pulse + 7f * burst);
                float height = Mathf.Lerp(0.03f, 0.4f, rise) * (0.3f + 0.7f * Mathf.Max(burst, 0.12f));
                _beams[i].localScale = new Vector3(radius * 2f, height / 2f, radius * 2f);
                var p = _beams[i].position;
                _beams[i].position = new Vector3(p.x, _table.transform.position.y + height / 2f, p.z);
                _beamMats[i].SetColor("_BaseColor", new Color(Purple.r, Purple.g, Purple.b, _magnetFade * (0.08f + 0.05f * pulse + 0.5f * burst)));
                _beams[i].gameObject.SetActive(_magnetFade > 0.01f);

                float size = _table.MagnetRadius * 2f * Mathf.Lerp(0.6f, 1f, rise);
                _discs[i].localScale = new Vector3(size, size, 1f);
                _discs[i].gameObject.SetActive(_magnetFade > 0.01f);
            }

            _discMat.SetColor("_BaseColor", new Color(Purple.r, Purple.g, Purple.b, _magnetFade * (0.55f + 0.25f * pulse + 0.4f * burst)));
        }

        // ------------------------------------------------------------------ pocket size (Big / Tiny Pockets)

        private float _pocketTarget = 1f, _pocketShown = 1f, _pocketApplied = -1f; // −1: the first frame always fits the model

        /// <summary>The side pocket mouth the table model was built with (Art/Blender/PocketHex.blend): the model's
        /// cushions are moved from there to wherever the settings and the cards put the jaws (the settings' side mouth is
        /// now as narrow as a corner's).</summary>
        public const float ModelSideMouth = 0.125f;

        private TableSettings _modelSpec;

        // the table model's own parts: cushions (stretched along their length) and pocket cups (scaled)
        private struct ModelPart
        {
            public Transform T;
            public Vector3 Pos, Scale;  // as imported
            public Vector3 Axis;        // world direction along the cushion (zero — a pocket part)
            public int LocalAxis;       // which local scale axis lies along it
            public float Lo, Hi;        // the cushion ends along Axis (world, as imported)
            public int Cushion;         // index in TableColliders.Cushions
            public Vector3 Center;      // a pocket part's center (world)
        }

        private ModelPart[] _parts;

        public void SetPocketScale(float scale) => _pocketTarget = scale > 0f ? scale : 1f;

        /// <summary>The pocket size at once, without the card's growing animation (the room and the menu show the game mode).</summary>
        public void SetPocketScaleNow(float scale)
        {
            _pocketTarget = _pocketShown = scale > 0f ? scale : 1f;
            _pocketApplied = -1f;
        }

        /// <summary>
        /// Big / Tiny Pockets on the table model itself: the cushion ends smoothly grow into the mouths or pull back
        /// (exactly like the cushion colliders, TableColliders.Cushions); with Big Pockets the cups grow too.
        /// The wood, irons and leather around the pockets are rebuilt to match (PocketTrim).
        /// </summary>
        private void UpdatePocketSize()
        {
            float k = 1.4f * Time.deltaTime; // ~0.35 s for a whole card
            _pocketShown = Mathf.MoveTowards(_pocketShown, _pocketTarget, k * Mathf.Max(0.15f, Mathf.Abs(_pocketTarget - 1f)));
            if (Mathf.Abs(_pocketShown - _pocketApplied) < 1e-4f)
            {
                return;
            }
            _pocketApplied = _pocketShown;
            if (_parts == null) FindModelParts();
            if (_parts.Length == 0) return;

            var spec = _table.Table;
            if (_modelSpec == null)
            {
                _modelSpec = Instantiate(spec);
                _modelSpec.sidePocketMouth = ModelSideMouth;
            }

            var normal = TableColliders.Cushions(_modelSpec, 1f);
            var now = TableColliders.Cushions(spec, _pocketShown);
            float grow = Mathf.Max(1f, _pocketShown);
            foreach (var part in _parts)
            {
                if (part.T == null) continue;
                if (part.Axis == Vector3.zero)
                {
                    // a pocket part: grows around its own center (only with Big Pockets — smaller would open the rail's hole)
                    var d = part.Pos - part.Center;
                    part.T.position = part.Center + new Vector3(d.x * grow, d.y, d.z * grow);
                    part.T.localScale = Vector3.Scale(part.Scale, LocalXZ(part.T, grow));
                    continue;
                }

                // a cushion: its two ends move as much as the collider's ends do
                var (lo0, hi0) = Ends(normal[part.Cushion], part.Axis);
                var (lo1, hi1) = Ends(now[part.Cushion], part.Axis);
                float lo = part.Lo + (lo1 - lo0), hi = part.Hi + (hi1 - hi0);
                float stretch = (hi - lo) / Mathf.Max(1e-4f, part.Hi - part.Lo);
                float c0 = (part.Lo + part.Hi) / 2f, c1 = (lo + hi) / 2f;
                float along = Vector3.Dot(part.Pos, part.Axis);
                part.T.position = part.Pos + part.Axis * ((c1 - c0) + (stretch - 1f) * (along - c0));
                var sc = part.Scale;
                sc[part.LocalAxis] *= stretch;
                part.T.localScale = sc;
            }

            if (_trim != null) _trim.Rebuild(); // the wood cut and the irons follow the cushion ends
        }

        /// <summary>A collider cushion's ends along a world direction.</summary>
        private (float lo, float hi) Ends((string name, Vector3 center, Vector3 size) c, Vector3 axis)
        {
            var t = _table.transform;
            float a = Vector3.Dot(t.TransformPoint(c.center - c.size / 2f), axis);
            float b = Vector3.Dot(t.TransformPoint(c.center + c.size / 2f), axis);
            return a < b ? (a, b) : (b, a);
        }

        /// <summary>A scale that grows a part horizontally (world X and Z) whatever its import rotation is.</summary>
        private static Vector3 LocalXZ(Transform t, float grow)
        {
            var v = Vector3.one;
            var axes = new[] { t.right, t.up, t.forward };
            for (int i = 0; i < 3; i++)
                if (Mathf.Abs(axes[i].y) < 0.7f) v[i] = grow;
            return v;
        }

        private void FindModelParts()
        {
            var list = new System.Collections.Generic.List<ModelPart>();
            var spec = _table.Table;
            var cushions = TableColliders.Cushions(spec, 1f);
            var root = _table.transform.root;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.name;
                var t = r.transform;
                var b = r.bounds;
                if (n.StartsWith("PocketCup"))
                {
                    list.Add(new ModelPart { T = t, Pos = t.position, Scale = t.localScale, Center = b.center, Axis = Vector3.zero });
                    continue;
                }

                if (!n.StartsWith("Cushion_")) continue;
                var axis = b.size.x > b.size.z ? Vector3.right : Vector3.forward;
                // the collider cushion nearest to this one
                int best = -1;
                float bestD = float.MaxValue;
                for (int i = 0; i < cushions.Length; i++)
                {
                    float d = (_table.transform.TransformPoint(cushions[i].center) - b.center).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = i; }
                }

                var axes = new[] { t.right, t.up, t.forward };
                int localAxis = 0;
                for (int i = 1; i < 3; i++)
                    if (Mathf.Abs(Vector3.Dot(axes[i], axis)) > Mathf.Abs(Vector3.Dot(axes[localAxis], axis))) localAxis = i;
                float c = Vector3.Dot(b.center, axis), half = Mathf.Abs(Vector3.Dot(b.extents, axis));
                list.Add(new ModelPart
                {
                    T = t, Pos = t.position, Scale = t.localScale, Axis = axis, LocalAxis = localAxis,
                    Lo = c - half, Hi = c + half, Cushion = best,
                });
            }

            _parts = list.ToArray();
        }

        // ------------------------------------------------------------------ fog (Fog)

        private bool _fogOn;
        private float _fogK;
        private bool _fogSaved;
        private float _roomFogStart, _roomFogEnd;
        private Color _roomFogColor;
        private FogMode _roomFogMode;
        private bool _roomFog;

        private const float CardFogStart = 0f, CardFogEnd = 2.34f; // thick: the far end of the table is lost in it, from above — the whole table
        private static readonly Color CardFogColor = new Color(0.78f, 0.79f, 0.82f);

        public void SetFog(bool on) => _fogOn = on;

        private void UpdateFog()
        {
            float target = _fogOn ? 1f : 0f;
            if (Mathf.Approximately(_fogK, target) && !_fogOn) return;
            if (!_fogSaved)
            {
                _fogSaved = true;
                _roomFog = RenderSettings.fog;
                _roomFogMode = RenderSettings.fogMode;
                _roomFogStart = RenderSettings.fogStartDistance;
                _roomFogEnd = RenderSettings.fogEndDistance;
                _roomFogColor = RenderSettings.fogColor;
            }

            _fogK = Mathf.MoveTowards(_fogK, target, Time.deltaTime / 1.2f); // rolls in and out over ~1 s
            float k = Mathf.SmoothStep(0f, 1f, _fogK);
            RenderSettings.fog = _roomFog || k > 0f;
            RenderSettings.fogMode = FogMode.Linear;
            float roomStart = _roomFog ? _roomFogStart : 60f, roomEnd = _roomFog ? _roomFogEnd : 80f;
            RenderSettings.fogStartDistance = Mathf.Lerp(roomStart, CardFogStart, k);
            RenderSettings.fogEndDistance = Mathf.Lerp(roomEnd, CardFogEnd, k);
            RenderSettings.fogColor = Color.Lerp(_roomFogColor, CardFogColor, k);
            if (k <= 0f)
            {
                RenderSettings.fog = _roomFog;
                RenderSettings.fogMode = _roomFogMode;
                RenderSettings.fogStartDistance = _roomFogStart;
                RenderSettings.fogEndDistance = _roomFogEnd;
                RenderSettings.fogColor = _roomFogColor;
            }
        }

        private void OnDestroy()
        {
            if (_modelSpec != null) Destroy(_modelSpec);
            if (!_fogSaved) return;
            RenderSettings.fog = _roomFog;
            RenderSettings.fogMode = _roomFogMode;
            RenderSettings.fogStartDistance = _roomFogStart;
            RenderSettings.fogEndDistance = _roomFogEnd;
            RenderSettings.fogColor = _roomFogColor;
        }

        // ------------------------------------------------------------------ Bad Angle barriers

        private int _side = -1;
        private float _sideK;
        private Transform[] _barriers;
        private Material _brassMat, _ropeMat;

        /// <summary>
        /// Bad Angle: at the two corners of the side (−1 — none) a rope barrier rises — two brass posts and a red velvet rope
        /// across the walkway, from the table's corner outward: you can't walk around the corner. Everyone sees it.
        /// </summary>
        public void SetSideWalls(int side, float margin, bool strong)
        {
            if (side == _side) return;
            if (side >= 0)
            {
                if (_barriers != null)
                    foreach (var t in _barriers) Destroy(t.gameObject);
                var (a, b) = SeatLayout.SideCorners(_table.Table, margin, side);
                _barriers = new[] { Barrier(a), Barrier(b) };
                _sideK = 0f;
            }

            _side = side;
        }

        private const float PostHeight = 0.92f, FloorBelowTable = 0.75f;

        private Transform Barrier(Vector2 seatCorner)
        {
            if (_brassMat == null)
            {
                _brassMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "FX_Brass" };
                _brassMat.SetColor("_BaseColor", new Color(0.86f, 0.66f, 0.3f));
                _brassMat.SetFloat("_Metallic", 0.9f);
                _brassMat.SetFloat("_Smoothness", 0.7f);
                _ropeMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "FX_Rope" };
                _ropeMat.SetColor("_BaseColor", new Color(0.62f, 0.06f, 0.1f));
                _ropeMat.SetFloat("_Smoothness", 0.35f);
            }

            var spec = _table.Table;
            var sign = new Vector2(Mathf.Sign(seatCorner.x), Mathf.Sign(seatCorner.y));
            var tableCorner = new Vector2(sign.x * (spec.HalfLength + spec.railWidth), sign.y * (spec.HalfWidth + spec.railWidth));
            var outward = (seatCorner - tableCorner).normalized;
            var inner = tableCorner + outward * 0.06f;                 // right by the table's corner
            var outer = seatCorner + outward * 0.3f;                   // past the walkway
            float floor = -FloorBelowTable;

            var root = new GameObject("BadAngleBarrier").transform;
            root.SetParent(transform, false);
            var mid = (inner + outer) / 2f;
            root.position = _table.ToWorld(mid, floor);

            Vector3 Local(Vector2 p, float h) => _table.ToWorld(p, floor + h) - root.position;
            foreach (var p in new[] { inner, outer })
            {
                Part(root, PrimitiveType.Cylinder, _brassMat, Local(p, 0.015f), new Vector3(0.16f, 0.015f, 0.16f));           // heavy base
                Part(root, PrimitiveType.Cylinder, _brassMat, Local(p, PostHeight / 2f), new Vector3(0.04f, PostHeight / 2f, 0.04f));
                Part(root, PrimitiveType.Sphere, _brassMat, Local(p, PostHeight + 0.02f), Vector3.one * 0.07f);              // the knob
            }

            // the rope sags between the posts (a few short segments)
            const int segments = 10;
            float sag = 0.16f;
            var prev = Local(inner, PostHeight - 0.03f);
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                var p = Vector2.Lerp(inner, outer, t);
                var cur = Local(p, PostHeight - 0.03f - sag * 4f * t * (1f - t));
                var seg = Part(root, PrimitiveType.Cylinder, _ropeMat, (prev + cur) / 2f, Vector3.one);
                seg.localRotation = Quaternion.FromToRotation(Vector3.up, (cur - prev).normalized);
                seg.localScale = new Vector3(0.028f, (cur - prev).magnitude / 2f + 0.004f, 0.028f);
                prev = cur;
            }

            root.localScale = Vector3.zero;
            return root;
        }

        private Transform Part(Transform root, PrimitiveType shape, Material mat, Vector3 localPos, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(shape);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(root, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        private void UpdateSideWalls()
        {
            if (_barriers == null) return;
            _sideK = Mathf.MoveTowards(_sideK, _side >= 0 ? 1f : 0f, Time.deltaTime * 3f);
            float k = Mathf.SmoothStep(0f, 1f, _sideK);
            foreach (var t in _barriers)
            {
                t.gameObject.SetActive(k > 0.01f);
                t.localScale = Vector3.one * k;
            }
        }

        /// <summary>A dark disc with a soft edge (the widened pocket hole).</summary>
        private static Texture2D SoftDisc()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float r = new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f).magnitude;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - r) / 0.18f)));
            }

            tex.Apply();
            return tex;
        }

        /// <summary>The magnet zone circle: a bright rim at the edge and a light fill inside.</summary>
        private static Texture2D RadiusTexture()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float r = new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f).magnitude;
                float rim = Mathf.Exp(-Mathf.Pow((r - 0.93f) / 0.035f, 2f));
                float fill = r < 1f ? 0.22f * (1f - r * 0.6f) : 0f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(rim + fill)));
            }

            tex.Apply();
            return tex;
        }

        // ------------------------------------------------------------------ materials

        /// <summary>Transparent URP Unlit material (additive — glowing).</summary>
        private static Material Transparent(Color color, bool additive) => CardVisuals.Transparent(color, additive);

        /// <summary>Masonry texture: two rows of offset bricks, light mortar.</summary>
        private static Texture2D BrickTexture()
        {
            const int w = 64, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var mortar = new Color(0.86f, 0.8f, 0.7f);
            var rng = new System.Random(5);
            var shades = new Color[8];
            for (int i = 0; i < shades.Length; i++)
                shades[i] = Color.Lerp(new Color(0.72f, 0.3f, 0.2f), new Color(0.85f, 0.45f, 0.3f), (float)rng.NextDouble());
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int row = y / 16;
                int xs = (x + (row % 2) * 16) % w;
                bool gap = y % 16 < 2 || xs % 32 < 2;
                tex.SetPixel(x, y, gap ? mortar : shades[(row * 2 + xs / 32) % shades.Length]);
            }

            tex.Apply();
            return tex;
        }
    }
}
