using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Texture = ExMoreStuff.CostumeRender.Texture;

namespace ExMoreStuff
{
    // A stage drawn without the game, from its two files (StagePack): for a stage mod with no picture, as costumes are
    // drawn without the game (CostumeRender, whose textures, rasteriser and filters this uses). What the game does, read
    // from SSFIV.exe and its shaders (archive\shader\*BgShader.emz, setting_technique.emz):
    // - <code>_SetupObj.lua places the stage's models (StageScript runs it): the base (GetStageBase) and the objects,
    //   each moved, turned and scaled or held on another object's node; the whole stage moved by SetBaseTrans /
    //   SetBaseRotate (Stage::Unit::rebuildBaseMatrix 0x59c280). Each mesh hangs from a node of its model's skeleton,
    //   posed as the first frame of the object's motion (.ema) has it. The other control scripts run their first frame;
    // - the stage shaders are mostly unlit, the light baked into the textures: T1 the texture, T2 two textures
    //   multiplied (the second tiled finer, or on the second UV set for MUV), T3 a third blended in by the vertex alpha,
    //   _C times the vertex colour; _DYN lit by the stage light and the hemisphere ambient; then fog (EmShaderGlobals::
    //   applyFog 0x6c2570) and the colour filter (<code>_SetupParam.lua);
    // - the battle camera at round start (Camera::Unit::computeGameCamera 0x571ed0, fighters 2.5 or less apart): 4 back
    //   from the middle, at 1.0 and looking 0.25 up to 1.25 over the floor, 40 degrees across the height at 16:9.
    // Not drawn: effects and particles, heat haze, reflections, specular highlights, shadows, glare.
    static class StageRender
    {
        public const int PictureWidth = 640, PictureHeight = 360;   // the size of the built-in stage pictures
        const int Supersample = 2;
        static readonly double[] Eye = { 0, 1.0, -4.0 }, Target = { 0, 1.25, 0 };
        const double FieldOfView = 40.0, Near = 0.1, Far = 2000;

        // ---------- what the scripts set ----------

        class Placed
        {
            public string Name, Model, Materials, Textures, Animation, Motion;
            public double[] Position = new double[3], Rotation = new double[3], Scale = { 1, 1, 1 };
            public bool Hidden, Reflection;
            public Placed HeldBy;   // Object.Hold: it stands on a node of another object
            public string HoldNode;
        }

        class Setup
        {
            public List<Placed> Objects = new List<Placed>();
            public double[] BaseTrans = new double[3], BaseRotate = new double[3];
            public Dictionary<string, object[]> Calls = new Dictionary<string, object[]>();   // Setup.X: its last arguments
            public Dictionary<string, Dictionary<string, object[]>> Lights = new Dictionary<string, Dictionary<string, object[]>>();
        }

        static double[] Three(object[] args, int from)
        {
            return new[] { StageScript.Arg(args, from), StageScript.Arg(args, from + 1), StageScript.Arg(args, from + 2) };
        }

        static Setup RunScripts(Dictionary<string, byte[]> files, string code)
        {
            var setup = new Setup();
            Placed stageBase = null;
            byte[] script;
            Func<string, object[], object> objects = (name, args) =>
            {
                var o = args.Length > 0 ? args[0] as Placed : null;
                switch (name)
                {
                    case "Setup.SetBaseTrans": setup.BaseTrans = Three(args, 0); return null;
                    case "Setup.SetBaseRotate": setup.BaseRotate = Three(args, 0); return null;
                    case "Object.GetStageBase":
                        if (stageBase == null) setup.Objects.Add(stageBase = new Placed { Name = "BASE" });
                        return stageBase;
                    case "Object.NewObject": { var p = new Placed { Name = StageScript.Name(args, 0) }; setup.Objects.Add(p); return p; }
                    case "Object.Search": return setup.Objects.LastOrDefault(p => p.Name == StageScript.Name(args, 0));
                }
                if (o == null) return null;
                switch (name)
                {
                    case "Object.SetResource": o.Model = StageScript.Name(args, 1); o.Materials = StageScript.Name(args, 2); o.Textures = StageScript.Name(args, 3); o.Animation = StageScript.Name(args, 4); break;
                    case "Object.SetMotion": o.Motion = args.Length > 1 && args[1] is double ? "#" + (int)(double)args[1] : StageScript.Name(args, 1); break;   // by name or number
                    case "Object.SetPosition": o.Position = Three(args, 1); break;
                    case "Object.SetRotate": o.Rotation = Three(args, 1); break;
                    case "Object.SetScale": o.Scale = args.Length > 3 ? Three(args, 1) : new[] { StageScript.Arg(args, 1), StageScript.Arg(args, 1), StageScript.Arg(args, 1) }; break;
                    case "Object.SetInvisible": o.Hidden = StageScript.Flag(args, 1); break;
                    case "Object.SetReflect": o.Reflection = StageScript.Flag(args, 1); break;   // drawn upside down into the floor's reflection
                    case "Object.Hold": o.HeldBy = args.Length > 1 ? args[1] as Placed : null; o.HoldNode = StageScript.Name(args, 2); break;
                }
                return null;
            };
            if (files.TryGetValue(code + "_SetupObj.lua", out script))
                try { new StageScript(script, objects).Run(); }
                catch (Exception) { }   // ponytail: what it placed before it failed is drawn
            // The stage's other control scripts (VIE_ShipCtrl.lua ...) move objects every frame from where SetupObj left
            // them (VIE's second ship to the horizon): their first frames, the loops cut short. Hits and effects aren't run.
            foreach (var other in files.Where(f => f.Key.StartsWith(code + "_") && f.Key.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
                                                   && !Regex.IsMatch(f.Key, @"_(SetupObj|SetupParam|Effect|Reaction\w*)\.lua$", RegexOptions.IgnoreCase)))
                try { new StageScript(other.Value, objects).Run(20000); }
                catch (Exception) { }
            if (!setup.Objects.Any(p => p.Model != null))   // no script (or it failed early): the base model by its usual names
                setup.Objects.Add(new Placed { Model = code + "_BAS.emo", Materials = code + "_BAS.emm", Textures = code + "_BAS.emb" });
            if (files.TryGetValue(code + "_SetupParam.lua", out script))
                try
                {
                    Dictionary<string, object[]> light = null;
                    new StageScript(script, (name, args) =>
                    {
                        if (name == "Light.GetMainLight" || name == "Light.Create")
                        {
                            light = new Dictionary<string, object[]>();
                            setup.Lights[name == "Light.Create" ? StageScript.Name(args, 0) ?? "" : "main"] = light;
                            return light;
                        }
                        var target = args.Length > 0 ? args[0] as Dictionary<string, object[]> : null;
                        if (target != null) target[name] = args.Skip(1).ToArray();
                        else if (name.StartsWith("Setup.")) setup.Calls[name + (name.StartsWith("Setup.SetHemi") ? StageScript.Arg(args, 0).ToString() : "")] = args;
                        return null;
                    }).Run();
                }
                catch (Exception) { }
            return setup;
        }

        // ---------- the models ----------

        // the vertices of one vertex buffer, in the stage's frame, and later the picture's
        class Mesh
        {
            public List<double> Pos = new List<double>(), Nrm = new List<double>();
            public List<float> Uv = new List<float>(), Uv2 = new List<float>(), Color = new List<float>();
            public double[] P, N, Clip;
            public float[] U, U2, C;
        }

        class Submesh
        {
            public Mesh Mesh;
            public List<int> Triangles = new List<int>();
            public int[] Tris;
            public Texture[] Layers;
            public double[] Tiles;   // u and v scale per layer
            public bool[] SecondUv;  // per layer
            public bool Blend, Additive, Cull, Lit, Colored, Mix, Fog;
            public double Cut, Depth;
            public double[] Lods;    // per triangle and layer
        }

        static double[] EulerXyz(double[] degrees)   // rows as Stage::Unit::rebuildBaseMatrix builds them, row vectors
        {
            double a = degrees[0] * Math.PI / 180, b = degrees[1] * Math.PI / 180, c = degrees[2] * Math.PI / 180;
            double sx = Math.Sin(a), cx = Math.Cos(a), sy = Math.Sin(b), cy = Math.Cos(b), sz = Math.Sin(c), cz = Math.Cos(c);
            return new[]
            {
                cz * cy, sz * cy, -sy, 0,
                sy * sx * cz - sz * cx, sy * sx * sz + cz * cx, cy * sx, 0,
                sy * cx * cz + sz * sx, sz * sy * cx - cz * sx, cy * cx, 0,
                0, 0, 0, 1,
            };
        }

        static readonly double[] Identity = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

        static double[] Translation(double[] t) { return new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, t[0], t[1], t[2], 1 }; }

        // Where an object stands: its skeleton, posed as its motion's first frame has it (the nodes the animation doesn't
        // know ride on their parent), and its matrix, on the stage or on the node of the object holding it.
        class Stand
        {
            public CostumePose.EmoSkeleton Skeleton;
            public Dictionary<string, double[]> Pose;
            public double[] Matrix;

            public double[] Node(string name)
            {
                double[] m;
                if (name != null && Pose.TryGetValue(name, out m)) return m;
                return name != null && Skeleton != null && Skeleton.Bind.TryGetValue(name, out m) ? m : null;
            }
        }

        static Stand Place(Placed placed, Dictionary<string, byte[]> files, double[] baseMatrix, Dictionary<Placed, Stand> stands, int depth = 0)
        {
            Stand stand;
            if (stands.TryGetValue(placed, out stand)) return stand;
            stand = new Stand();
            byte[] d, ema;
            if (placed.Model != null && files.TryGetValue(placed.Model, out d) && d.Length >= 0x20 && Encoding.ASCII.GetString(d, 0, 4) == "#EMO") stand.Skeleton = new CostumePose.EmoSkeleton(d);
            stand.Pose = placed.Animation != null && files.TryGetValue(placed.Animation, out ema) ? CostumePose.NodePose(ema, placed.Motion) : new Dictionary<string, double[]>();
            // the model's nodes the animation doesn't know ride on their parent (a car's body on the TRS node that drives it)
            var skeleton = stand.Skeleton;
            if (skeleton != null && stand.Pose.Count > 0)
            {
                Func<int, double[]> posed = null;
                posed = i =>
                {
                    double[] m;
                    if (stand.Pose.TryGetValue(skeleton.Names[i], out m)) return m;
                    return stand.Pose[skeleton.Names[i]] = skeleton.Parents[i] < 0 ? skeleton.Local[i] : CostumePose.Mul(skeleton.Local[i], posed(skeleton.Parents[i]));
                };
                for (int i = 0; i < skeleton.Names.Count; i++) posed(i);
            }
            double[] on = baseMatrix;
            if (placed.HeldBy != null && depth < 8)   // (a script holding objects in a ring would never end)
            {
                Stand holder = Place(placed.HeldBy, files, baseMatrix, stands, depth + 1);
                on = CostumePose.Mul(holder.Node(placed.HoldNode) ?? Identity, holder.Matrix);
            }
            var scale = new double[] { placed.Scale[0], 0, 0, 0, 0, placed.Scale[1], 0, 0, 0, 0, placed.Scale[2], 0, 0, 0, 0, 1 };
            stand.Matrix = CostumePose.Mul(CostumePose.Mul(CostumePose.Mul(scale, EulerXyz(placed.Rotation)), Translation(placed.Position)), on);
            return stands[placed] = stand;
        }

        // The draws of one placed model: every vertex buffer of every mesh, moved by its node and where the object stands.
        static void AddModel(Placed placed, Stand stand, Dictionary<string, byte[]> files, Dictionary<string, byte[]> texFiles, Dictionary<string, TextureSet> sets, List<Submesh> draws)
        {
            byte[] d;
            if (placed.Model == null || !files.TryGetValue(placed.Model, out d) || d.Length < 0x20 || Encoding.ASCII.GetString(d, 0, 4) != "#EMO") return;
            byte[] emm;
            var materials = placed.Materials != null && files.TryGetValue(placed.Materials, out emm) ? CostumeRender.ReadEmm(emm) : new Dictionary<string, CostumeRender.Material>();
            TextureSet textures;
            if (placed.Textures == null || !sets.TryGetValue(placed.Textures, out textures))
            {
                byte[] emb;
                textures = new TextureSet(placed.Textures != null && texFiles.TryGetValue(placed.Textures, out emb) ? GameArt.ReadContainer(emb).Select(t => t.Value).ToList() : new List<byte[]>());
                if (placed.Textures != null) sets[placed.Textures] = textures;
            }
            double[] objectMatrix = stand.Matrix;
            var skeleton = stand.Skeleton;
            var pose = stand.Pose;
            // a skinned one (people, animals) bends with it: each bone moves its vertices from where the model has them
            var skin = new Dictionary<string, double[]>();
            foreach (var bone in pose)
                if (skeleton.Bind.ContainsKey(bone.Key)) skin[bone.Key] = CostumePose.Mul(CostumePose.Inverse(skeleton.Bind[bone.Key]), bone.Value);
            int table = BitConverter.ToInt32(d, 0x0C);
            for (int part = 0; part < BitConverter.ToInt16(d, table); part++)
            {
                int po = table + BitConverter.ToInt32(d, table + 8 + part * 4);
                for (int e = 0; e < BitConverter.ToInt32(d, po); e++)
                {
                    int g = po + BitConverter.ToInt32(d, po + 4 + e * 4);
                    if (Encoding.ASCII.GetString(d, g, 4) != "#EMG") continue;
                    int node = BitConverter.ToUInt16(d, g + 4);
                    double[] nodeMatrix = null;
                    if (node < skeleton.Names.Count && !pose.TryGetValue(skeleton.Names[node], out nodeMatrix)) nodeMatrix = skeleton.Bind[skeleton.Names[node]];
                    double[] world = nodeMatrix != null ? CostumePose.Mul(nodeMatrix, objectMatrix) : objectMatrix;
                    for (int r = 0; r < BitConverter.ToUInt16(d, g + 6); r++)
                        AddRecord(d, g + BitConverter.ToInt32(d, g + 8 + r * 4), world, skin.Count > 0 ? skeleton.Names : null, skin, objectMatrix, materials, textures, draws);
                }
            }
        }

        // a texture set (<name>.emb in the textures file), each texture decoded the first time a mesh wants it
        class TextureSet
        {
            readonly List<byte[]> raw;
            readonly Texture[] decoded;
            public TextureSet(List<byte[]> raw) { this.raw = raw; decoded = new Texture[raw.Count]; }
            public Texture this[int i] { get { if (i >= raw.Count) return null; return decoded[i] ?? (decoded[i] = CostumeRender.Decode(raw[i])); } }
        }

        // One vertex buffer (the EMG record: as CostumePose.ReadEmo reads a costume's, with the stage's vertex layouts)
        // names: the model's bones when it's skinned (null: it isn't), skin: their matrices, objectMatrix: where the object is.
        static void AddRecord(byte[] d, int h, double[] world, List<string> names, Dictionary<string, double[]> skin, double[] objectMatrix,
                              Dictionary<string, CostumeRender.Material> materials, TextureSet textures, List<Submesh> draws)
        {
            int flags = BitConverter.ToUInt16(d, h), texCount = BitConverter.ToUInt16(d, h + 4), texList = BitConverter.ToInt32(d, h + 12);
            int vCount = BitConverter.ToUInt16(d, h + 16), vSize = BitConverter.ToUInt16(d, h + 18), vOff = BitConverter.ToInt32(d, h + 20);
            int strip = BitConverter.ToUInt16(d, h + 24), subCount = BitConverter.ToUInt16(d, h + 26), subList = BitConverter.ToInt32(d, h + 28);
            // position, normal, UV, second UV, tangent, colour, blend weights, in that order when the flag is set
            int normalAt = 12, uvAt = normalAt + ((flags & 2) != 0 ? 12 : 0), uv2At = uvAt + ((flags & 4) != 0 ? 8 : 0);
            int colorAt = uv2At + ((flags & 8) != 0 ? 8 : 0) + ((flags & 0x80) != 0 ? 12 : 0), blendAt = colorAt + ((flags & 0x40) != 0 ? 4 : 0);
            // a skinned vertex: four bone numbers into its submesh's bone list, three weights (the fourth what's left)
            int[][] bones = names != null && (flags & 0x200) != 0 ? new int[vCount][] : null;
            for (int s = 0; bones != null && s < subCount; s++)
            {
                int p = h + BitConverter.ToInt32(d, h + subList + s * 4);
                int idxCount = BitConverter.ToUInt16(d, p + 18), nodeCount = BitConverter.ToUInt16(d, p + 20);
                int[] list = Enumerable.Range(0, nodeCount).Select(k => (int)BitConverter.ToUInt16(d, p + 54 + idxCount * 2 + k * 2)).ToArray();
                for (int k = 0; k < idxCount; k++) { int v = BitConverter.ToUInt16(d, p + 54 + k * 2); if (v < vCount && bones[v] == null) bones[v] = list; }
            }
            var mesh = new Mesh();
            for (int v = 0; v < vCount; v++)
            {
                int o = h + vOff + v * vSize;
                double[] at = world;
                if (bones != null && bones[v] != null && bones[v].Length > 0)
                {
                    var blend = new double[16];
                    double rest = 1;
                    for (int k = 0; k < 4; k++)
                    {
                        double wk = k < 3 ? BitConverter.ToSingle(d, o + blendAt + 4 + k * 4) : rest;
                        rest -= wk;
                        int b = bones[v][Math.Min(d[o + blendAt + k], bones[v].Length - 1)];
                        double[] m;
                        if (b >= names.Count || !skin.TryGetValue(names[b], out m)) m = Identity;
                        for (int c = 0; c < 16; c++) blend[c] += Math.Max(0, Math.Min(1, wk)) * m[c];
                    }
                    at = CostumePose.Mul(blend, objectMatrix);
                }
                double x = BitConverter.ToSingle(d, o), y = BitConverter.ToSingle(d, o + 4), z = BitConverter.ToSingle(d, o + 8);
                mesh.Pos.Add(x * at[0] + y * at[4] + z * at[8] + at[12]);
                mesh.Pos.Add(x * at[1] + y * at[5] + z * at[9] + at[13]);
                mesh.Pos.Add(x * at[2] + y * at[6] + z * at[10] + at[14]);
                if ((flags & 2) != 0)
                {
                    double nx = BitConverter.ToSingle(d, o + normalAt), ny = BitConverter.ToSingle(d, o + normalAt + 4), nz = BitConverter.ToSingle(d, o + normalAt + 8);
                    double[] n = CostumeRender.Norm(new[] { nx * at[0] + ny * at[4] + nz * at[8], nx * at[1] + ny * at[5] + nz * at[9], nx * at[2] + ny * at[6] + nz * at[10] });
                    mesh.Nrm.AddRange(n);
                }
                else mesh.Nrm.AddRange(new[] { 0.0, 1, 0 });
                if ((flags & 4) != 0) { mesh.Uv.Add(BitConverter.ToSingle(d, o + uvAt)); mesh.Uv.Add(BitConverter.ToSingle(d, o + uvAt + 4)); } else { mesh.Uv.Add(0); mesh.Uv.Add(0); }
                if ((flags & 8) != 0) { mesh.Uv2.Add(BitConverter.ToSingle(d, o + uv2At)); mesh.Uv2.Add(BitConverter.ToSingle(d, o + uv2At + 4)); }
                else { mesh.Uv2.Add(mesh.Uv[v * 2]); mesh.Uv2.Add(mesh.Uv[v * 2 + 1]); }
                if ((flags & 0x40) != 0)   // a D3DCOLOR: B, G, R, A
                {
                    mesh.Color.Add(d[o + colorAt + 2] / 255f); mesh.Color.Add(d[o + colorAt + 1] / 255f); mesh.Color.Add(d[o + colorAt] / 255f); mesh.Color.Add(d[o + colorAt + 3] / 255f);
                }
                else mesh.Color.AddRange(new[] { 1f, 1, 1, 1 });
            }
            for (int s = 0; s < subCount; s++)
            {
                int p = h + BitConverter.ToInt32(d, h + subList + s * 4);
                int entry = BitConverter.ToUInt16(d, p + 16), idxCount = BitConverter.ToUInt16(d, p + 18);
                string materialName = CString(d, p + 22, 32);
                CostumeRender.Material m;
                if (!materials.TryGetValue(materialName, out m)) m = new CostumeRender.Material();
                string shader = m.Shader;
                if (shader.Contains("VFX") || shader.Contains("LIGHT_RAY") || shader.Contains("Shimmer") || shader.StartsWith("Plane")) continue;   // effects, light shafts, heat haze, water mirrors
                // the texture entry: per layer a byte, the texture's index, two bytes, the u and v scale
                int at = entry < texCount ? h + BitConverter.ToInt32(d, h + texList + entry * 4) : -1;
                int layerCount = at >= 0 ? Math.Min(BitConverter.ToInt32(d, at), 4) : 0;
                var layers = new Texture[layerCount];
                var tiles = new double[layerCount * 2];
                var tokens = shader.Split('_');
                bool muv = tokens.Contains("MUV"), bm = tokens.Contains("BM") || tokens.Contains("MB");
                for (int l = 0; l < layerCount; l++)
                {
                    int t = d[at + 4 + 12 * l + 1];
                    layers[l] = textures[t];
                    tiles[l * 2] = BitConverter.ToSingle(d, at + 8 + 12 * l); tiles[l * 2 + 1] = BitConverter.ToSingle(d, at + 12 + 12 * l);
                }
                if (layerCount == 0 || layers[0] == null) continue;
                var draw = new Submesh
                {
                    Mesh = mesh, Layers = layers, Tiles = tiles,
                    SecondUv = Enumerable.Range(0, layerCount).Select(l => (flags & 8) != 0 && (muv && l == 1 || bm && l == 2)).ToArray(),
                    Blend = m.Blend, Additive = m.Blend && m.Get("AlphaBlendType", 0) == 1, Cut = m.Cut,
                    Cull = m.Get("BackFace", 0) == 0 && m.Get("TwoSidedRender", 0) == 0,
                    Colored = (flags & 0x40) != 0 && (tokens.Contains("C") || bm || tokens[0] == "T3" || shader.StartsWith("Decal")),
                    Lit = tokens.Contains("DYN") || shader.StartsWith("BgChara"),
                    Mix = tokens[0] == "T3" && layerCount >= 3,
                    Fog = !tokens.Contains("NoFog"),
                };
                // the submesh's centre, for drawing the blended ones far to near
                double cx = BitConverter.ToSingle(d, p), cy = BitConverter.ToSingle(d, p + 4), cz = BitConverter.ToSingle(d, p + 8);
                double wz = cx * world[2] + cy * world[6] + cz * world[10] + world[14] - Eye[2];
                double wx = cx * world[0] + cy * world[4] + cz * world[8] + world[12] - Eye[0], wy = cx * world[1] + cy * world[5] + cz * world[9] + world[13] - Eye[1];
                draw.Depth = wx * wx + wy * wy + wz * wz;
                var idx = new int[idxCount];
                for (int k = 0; k < idxCount; k++) idx[k] = BitConverter.ToUInt16(d, p + 54 + k * 2);
                if (strip != 0)
                    for (int k = 0; k + 2 < idx.Length; k++)
                    {
                        int a = idx[k], b = idx[k + 1], c = idx[k + 2];
                        if (a == b || b == c || a == c) continue;   // the degenerate joint between strips
                        if (k % 2 == 0) draw.Triangles.AddRange(new[] { a, b, c }); else draw.Triangles.AddRange(new[] { b, a, c });
                    }
                else draw.Triangles.AddRange(idx.Take(idx.Length / 3 * 3));
                for (int k = 0; k + 2 < draw.Triangles.Count; k += 3)   // the picture is mirrored (Draw): so are the fronts
                {
                    int b = draw.Triangles[k + 1];
                    draw.Triangles[k + 1] = draw.Triangles[k + 2]; draw.Triangles[k + 2] = b;
                }
                draws.Add(draw);
            }
        }

        static string CString(byte[] d, int at, int max)
        {
            int end = at;
            while (end < d.Length && end - at < max && d[end] != 0) end++;
            return Encoding.GetEncoding(28591).GetString(d, at, end - at);
        }

        // ---------- drawing ----------

        // Triangles that reach behind the camera cut at the near plane (the floor runs under it): new vertices on the
        // cut, the rest as they are.
        static void ClipNear(Submesh draw, double[] mvp)
        {
            Mesh m = draw.Mesh;
            Func<int, double> w = i => mvp[12] * m.Pos[i * 3] + mvp[13] * m.Pos[i * 3 + 1] + mvp[14] * m.Pos[i * 3 + 2] + mvp[15];
            var kept = new List<int>(draw.Triangles.Count);
            for (int t = 0; t + 2 < draw.Triangles.Count; t += 3)
            {
                int[] tri = { draw.Triangles[t], draw.Triangles[t + 1], draw.Triangles[t + 2] };
                double[] ws = tri.Select(w).ToArray();
                if (ws.All(x => x > Near)) { kept.AddRange(tri); continue; }
                if (ws.All(x => x <= Near)) continue;
                var poly = new List<int>();
                for (int k = 0; k < 3; k++)
                {
                    int a = tri[k], b = tri[(k + 1) % 3];
                    double wa = ws[k], wb = ws[(k + 1) % 3];
                    if (wa > Near) poly.Add(a);
                    if ((wa > Near) != (wb > Near)) poly.Add(Between(m, a, b, (wa - Near) / (wa - wb)));
                }
                for (int k = 1; k + 1 < poly.Count; k++) kept.AddRange(new[] { poly[0], poly[k], poly[k + 1] });
            }
            draw.Triangles = kept;
        }

        static int Between(Mesh m, int a, int b, double f)
        {
            Action<List<double>, int> d = (list, n) => { for (int c = 0; c < n; c++) list.Add(list[a * n + c] + (list[b * n + c] - list[a * n + c]) * f); };
            Action<List<float>, int> s = (list, n) => { for (int c = 0; c < n; c++) list.Add((float)(list[a * n + c] + (list[b * n + c] - list[a * n + c]) * f)); };
            d(m.Pos, 3); d(m.Nrm, 3); s(m.Uv, 2); s(m.Uv2, 2); s(m.Color, 4);
            return m.Pos.Count / 3 - 1;
        }

        /// <summary>A stage as the round-start camera sees it, from its two files (STG_<code>.emz and STG_<code>.tex.emz,
        /// as the game has them, compressed or not).</summary>
        public static Bitmap Draw(byte[] modelFile, byte[] textureFile, int width = PictureWidth, int height = PictureHeight)
        {
            var files = Entries(modelFile);
            var texFiles = Entries(textureFile);
            string code = files.Keys.Where(k => k.EndsWith("_SetupObj.lua", StringComparison.OrdinalIgnoreCase)).Select(k => k.Substring(0, k.Length - "_SetupObj.lua".Length)).FirstOrDefault()
                ?? files.Keys.Where(k => k.EndsWith("_BAS.emo", StringComparison.OrdinalIgnoreCase)).Select(k => k.Substring(0, k.Length - "_BAS.emo".Length)).FirstOrDefault();
            if (code == null) throw new InvalidOperationException("not a stage file (no <code>_SetupObj.lua or <code>_BAS.emo in it)");
            Setup setup = RunScripts(files, code);
            // ponytail: the game hands objects the inverse of translate * rotate (Object::calcTransform 0x5a2b90 with the
            // matrix rebuildBaseMatrix inverts), but translate * rotate as it is matches the shots of CHN, CNX, RVR, SCO
            // and ELV; BLD and MAD look as the inverse would have them. Not understood yet.
            double[] baseMatrix = CostumePose.Mul(Translation(setup.BaseTrans), EulerXyz(setup.BaseRotate));

            var sets = new Dictionary<string, TextureSet>(StringComparer.OrdinalIgnoreCase);
            var draws = new List<Submesh>();
            var stands = new Dictionary<Placed, Stand>();
            foreach (Placed p in setup.Objects)
                if (!p.Hidden && !p.Reflection)
                    AddModel(p, Place(p, files, baseMatrix, stands), files, texFiles, sets, draws);

            double aspect = (double)width / height;
            // the game's camera is left-handed, x to the right: the picture is the right-handed one mirrored
            double[] view = CostumeRender.MatMul(new double[] { -1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }, CostumeRender.LookAt(Eye, Target));
            double[] mvp = CostumeRender.MatMul(CostumeRender.Perspective(FieldOfView, aspect, Near, Far), view);
            foreach (Submesh dr in draws) ClipNear(dr, mvp);
            foreach (Mesh m in draws.Select(dr => dr.Mesh).Distinct())
            {
                m.P = m.Pos.ToArray(); m.N = m.Nrm.ToArray(); m.U = m.Uv.ToArray(); m.U2 = m.Uv2.ToArray(); m.C = m.Color.ToArray();
                m.Clip = new double[m.P.Length / 3 * 4];
                for (int v = 0; v < m.P.Length / 3; v++)
                {
                    double[] c = CostumeRender.MulPoint(mvp, m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]);
                    Array.Copy(c, 0, m.Clip, v * 4, 4);
                }
            }
            foreach (Submesh dr in draws) dr.Tris = dr.Triangles.ToArray();
            var ordered = draws.Where(dr => !dr.Blend && dr.Tris.Length > 0).Concat(draws.Where(dr => dr.Blend && dr.Tris.Length > 0).OrderByDescending(dr => dr.Depth)).ToList();

            var shading = new Shading(setup);
            int sw = width * Supersample, sh = height * Supersample;
            var color = new float[sw * sh * 4];
            var depth = new float[sw * sh];
            for (int i = 0; i < depth.Length; i++) { depth[i] = 1; color[i * 4 + 3] = 1; }
            CostumeRender.Rasterize(sw, sh, ordered.Count, k => ordered[k].Mesh.Clip, k => ordered[k].Tris,
                (k, x, y, z, b, tri) =>
                {
                    int at = y * sw + x;
                    Submesh dr = ordered[k];
                    if (z > depth[at] + (dr.Blend ? 2e-5 : 0)) return;
                    var o = new double[4];
                    if (!shading.Shade(dr, tri, b, o)) return;
                    if (!dr.Blend)
                    {
                        depth[at] = (float)z;
                        for (int c = 0; c < 3; c++) color[at * 4 + c] = (float)o[c];
                    }
                    else
                        for (int c = 0; c < 3; c++)
                            color[at * 4 + c] = (float)(dr.Additive ? Math.Min(1, color[at * 4 + c] + o[c] * o[3]) : o[c] * o[3] + color[at * 4 + c] * (1 - o[3]));
                }, ordered.Select(dr => dr.Cull).ToArray(), (k, tri) => MipLevels(ordered[k], tri, sw, sh));

            float[] image = CostumeRender.Downscale(color, sw, sh, width, height);
            object[] filter;   // the colour filter: per channel low, high and how much
            if (setup.Calls.TryGetValue("Setup.SetColorFilter", out filter) && StageScript.Flag(filter, 0))
                for (int i = 0; i < width * height; i++)
                    for (int c = 0; c < 3; c++)
                    {
                        double v = image[i * 4 + c], lo = StageScript.Arg(filter, 2 + c * 3), hi = StageScript.Arg(filter, 3 + c * 3), how = StageScript.Arg(filter, 4 + c * 3);
                        image[i * 4 + c] = (float)CostumeRender.Sat(v + how * (CostumeRender.Sat((v - lo) / (hi - lo)) - v));
                    }
            return CostumeRender.ToBitmap(image, width, height);
        }

        // each layer's mip level for a triangle, from its UV steps across the picture
        static void MipLevels(Submesh dr, int tri, int w, int h)
        {
            int layers = dr.Layers.Length;
            if (dr.Lods == null) dr.Lods = new double[dr.Tris.Length / 3 * layers];
            int i0 = dr.Tris[tri * 3], i1 = dr.Tris[tri * 3 + 1], i2 = dr.Tris[tri * 3 + 2];
            double[] first = CostumeRender.UvSteps(dr.Mesh.Clip, dr.Mesh.U, i0, i1, i2, w, h), second = null;
            for (int l = 0; l < layers; l++)
            {
                if (dr.Layers[l] == null) continue;
                double[] steps = first;
                if (dr.SecondUv[l]) steps = second = second ?? CostumeRender.UvSteps(dr.Mesh.Clip, dr.Mesh.U2, i0, i1, i2, w, h);
                double su = dr.Tiles[l * 2], sv = dr.Tiles[l * 2 + 1];
                dr.Lods[tri * layers + l] = CostumeRender.Lod(dr.Layers[l], steps == null ? null : new[] { steps[0] * su, steps[1] * sv, steps[2] * su, steps[3] * sv });
            }
        }

        // the stage pixel shaders, at rest
        class Shading
        {
            readonly bool fog;
            readonly double fogStart, fogEnd;
            readonly double[] fogMulti = new double[3], fogAdd = new double[3], light = { 0, 1, 0 }, diffuse = { 1, 1, 1 }, hemiA = new double[3], hemiB = new double[3], hemiC = { 0.5, 0.5, 0.5 };

            public Shading(Setup setup)
            {
                object[] f;
                if (setup.Calls.TryGetValue("Setup.SetFog", out f) && StageScript.Flag(f, 0))
                {
                    // SetFog(on, start, end, multiplied colour, added colour): beyond `start` the colour goes to colour * multiplied + added
                    fog = true;
                    fogStart = StageScript.Arg(f, 1); fogEnd = StageScript.Arg(f, 2);
                    fogMulti = Three(f, 3); fogAdd = Three(f, 6);
                }
                // the stage's own light ("stg"; SetDiffuse r, g, b, strength) and the stage's hemisphere (set 1)
                Dictionary<string, object[]> stg;
                object[] a;
                if (setup.Lights.TryGetValue("stg", out stg))
                {
                    if (stg.TryGetValue("Light.SetRotate", out a)) light = CostumeRender.LightDir(StageScript.Arg(a, 0), StageScript.Arg(a, 1), StageScript.Arg(a, 2)).Select(x => -x).ToArray();
                    if (stg.TryGetValue("Light.SetDiffuse", out a)) diffuse = Three(a, 0).Select(x => x * StageScript.Arg(a, 3)).ToArray();
                }
                object[] u, m, l;
                if (setup.Calls.TryGetValue("Setup.SetHemiUpper1", out u) && setup.Calls.TryGetValue("Setup.SetHemiMiddle1", out m) && setup.Calls.TryGetValue("Setup.SetHemiLower1", out l))
                    for (int c = 0; c < 3; c++)
                    {
                        double up = StageScript.Arg(u, 1 + c) * StageScript.Arg(u, 4), mid = StageScript.Arg(m, 1 + c) * StageScript.Arg(m, 4), low = StageScript.Arg(l, 1 + c) * StageScript.Arg(l, 4);
                        hemiA[c] = (up + low - 2 * mid) / 4; hemiB[c] = (up - low) / 2; hemiC[c] = (up + low + 2 * mid) / 4;
                    }
            }

            // o: colour RGBA; false: discarded
            public bool Shade(Submesh dr, int tri, double[] b, double[] o)
            {
                Mesh m = dr.Mesh;
                int i0 = dr.Tris[tri * 3], i1 = dr.Tris[tri * 3 + 1], i2 = dr.Tris[tri * 3 + 2];
                int layers = dr.Layers.Length;
                var t = new double[layers][];
                var scratch = new double[4];
                for (int l = 0; l < layers; l++)
                {
                    t[l] = new double[] { 1, 1, 1, 1 };
                    if (dr.Layers[l] == null) continue;
                    float[] uv = dr.SecondUv[l] ? m.U2 : m.U;
                    double u = (b[0] * uv[i0 * 2] + b[1] * uv[i1 * 2] + b[2] * uv[i2 * 2]) * dr.Tiles[l * 2];
                    double v = (b[0] * uv[i0 * 2 + 1] + b[1] * uv[i1 * 2 + 1] + b[2] * uv[i2 * 2 + 1]) * dr.Tiles[l * 2 + 1];
                    dr.Layers[l].Sample(u, v, dr.Lods[tri * layers + l], t[l], scratch);
                }
                var vc = new double[4];
                for (int c = 0; c < 4; c++) vc[c] = b[0] * m.C[i0 * 4 + c] + b[1] * m.C[i1 * 4 + c] + b[2] * m.C[i2 * 4 + c];
                if (dr.Mix)   // T3_BM_PS: the first texture times the third blended to the second by the vertex alpha
                    for (int c = 0; c < 4; c++) o[c] = t[0][c] * (t[2][c] + (t[1][c] - t[2][c]) * vc[3]);
                else
                    for (int c = 0; c < 4; c++) { o[c] = 1; for (int l = 0; l < layers; l++) o[c] *= t[l][c]; }
                if (dr.Mix) o[3] = t[0][3];
                if (dr.Colored) for (int c = 0; c < (dr.Mix ? 3 : 4); c++) o[c] *= vc[c];
                if (o[3] < dr.Cut) return false;
                if (dr.Lit)   // _DYN: the stage light and the hemisphere, per vertex in the game
                {
                    double[] n = CostumeRender.Norm(new[] { b[0] * m.N[i0 * 3] + b[1] * m.N[i1 * 3] + b[2] * m.N[i2 * 3], b[0] * m.N[i0 * 3 + 1] + b[1] * m.N[i1 * 3 + 1] + b[2] * m.N[i2 * 3 + 1], b[0] * m.N[i0 * 3 + 2] + b[1] * m.N[i1 * 3 + 2] + b[2] * m.N[i2 * 3 + 2] });
                    double ndl = CostumeRender.Sat(CostumeRender.Dot(n, light)), y = n[1];
                    for (int c = 0; c < 3; c++) o[c] *= diffuse[c] * ndl + y * y * hemiA[c] + y * hemiB[c] + hemiC[c];
                }
                if (fog && dr.Fog)
                {
                    double w = b[0] * m.Clip[i0 * 4 + 3] + b[1] * m.Clip[i1 * 4 + 3] + b[2] * m.Clip[i2 * 4 + 3];
                    double f = CostumeRender.Sat((fogEnd - w) / (fogEnd - fogStart));
                    for (int c = 0; c < 3; c++) { double far = o[c] * fogMulti[c] + fogAdd[c]; o[c] = far + (o[c] - far) * f; }
                }
                for (int c = 0; c < 4; c++) o[c] = CostumeRender.Sat(o[c]);
                return true;
            }
        }

        static readonly Regex StageFile = new Regex(@"^STG_([A-Z0-9]{3})(\.tex)?\.emz$", RegexOptions.IgnoreCase);

        /// <summary>The stages in a folder or zip (STG_<code>.emz anywhere in it, with its STG_<code>.tex.emz; the game's
        /// textures for one that brings none): code, model file, texture file.</summary>
        public static List<Tuple<string, byte[], byte[]>> Find(string game, string path)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(path))
                foreach (string f in Directory.EnumerateFiles(path, "STG_*.emz", SearchOption.AllDirectories))
                    if (StageFile.IsMatch(Path.GetFileName(f))) files[Path.GetFileName(f)] = File.ReadAllBytes(f);
            if (File.Exists(path))
                using (ZipArchive zip = ZipFile.OpenRead(path))
                    foreach (ZipArchiveEntry e in zip.Entries.Where(e => StageFile.IsMatch(e.Name)))
                        using (var data = new MemoryStream()) { using (Stream s = e.Open()) s.CopyTo(data); files[e.Name] = data.ToArray(); }
            var stages = new List<Tuple<string, byte[], byte[]>>();
            foreach (var model in files.Where(f => !f.Key.EndsWith(".tex.emz", StringComparison.OrdinalIgnoreCase)))
            {
                string code = StageFile.Match(model.Key).Groups[1].Value.ToUpperInvariant();
                byte[] tex;
                if (!files.TryGetValue("STG_" + code + ".tex.emz", out tex) && game != null)
                {
                    string own = StagePack.GameFile(game, code, ".tex.emz", false);
                    tex = own != null ? File.ReadAllBytes(own) : null;
                }
                stages.Add(Tuple.Create(code, model.Value, tex));
            }
            return stages;
        }

        /// <summary>A stage mod's picture when it brings none: drawn from its zip (or folder) once the player says yes
        /// (MainForm.AskToDraw; user 2026-12-04: "only for the rare case and prompt the user before it happens"), kept with
        /// its preview pictures (PerfTest.PreviewFolder) and drawn again when the zip changes. Null when there's no stage in it.</summary>
        public static byte[] KeptPicture(string game, string package, string code)
        {
            byte[] drawn = Drawn(package);
            if (drawn != null) return drawn;
            string kept = KeptPath(package);
            var stages = Find(game, package);
            var stage = stages.FirstOrDefault(st => st.Item1 == code) ?? stages.FirstOrDefault();
            if (stage == null) return null;
            using (Bitmap picture = Draw(stage.Item2, stage.Item3))
            using (var data = new MemoryStream())
            {
                picture.Save(data, System.Drawing.Imaging.ImageFormat.Png);
                Directory.CreateDirectory(Path.GetDirectoryName(kept));
                File.WriteAllBytes(kept, data.ToArray());
                return data.ToArray();
            }
        }

        static string KeptPath(string package) { return Path.Combine(PerfTest.PreviewFolder(package), "drawn.png"); }

        static string NoPath(string package) { return Path.Combine(PerfTest.PreviewFolder(package), "not drawn.txt"); }

        // a file of its preview folder made since its zip last changed
        static bool Current(string file, string package) { return File.Exists(file) && File.GetLastWriteTimeUtc(file) >= File.GetLastWriteTimeUtc(package); }

        /// <summary>The picture drawn for a stage mod before, while its zip hasn't changed since; else null (nothing is drawn here).</summary>
        public static byte[] Drawn(string package) { string kept = KeptPath(package); return Current(kept, package) ? File.ReadAllBytes(kept) : null; }

        /// <summary>Whether the player said no to drawing its picture (asked again once its zip changes).</summary>
        public static bool Declined(string package) { return Current(NoPath(package), package); }

        /// <summary>The player said no to drawing its picture.</summary>
        public static void Decline(string package)
        {
            string no = NoPath(package);
            Directory.CreateDirectory(Path.GetDirectoryName(no));
            File.WriteAllText(no, "No picture drawn for this stage: the player said no (asked again when its zip changes).\r\n");
        }

        // the entries of a stage file (an #EMB container, compressed in an #EMZ or not), by name whatever the case
        static Dictionary<string, byte[]> Entries(byte[] file)
        {
            var entries = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (file == null) return entries;
            foreach (var e in GameArt.ReadContainer(GameArt.Unpack(file))) entries[e.Key] = e.Value;
            return entries;
        }
    }
}
