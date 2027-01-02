var prim = GameObject.CreatePrimitive(PrimitiveType.Cube); var cube = prim.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.DestroyImmediate(prim); prim = GameObject.CreatePrimitive(PrimitiveType.Cylinder); var cyl = prim.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.DestroyImmediate(prim);
Material L(string n) => UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Planks/" + n + ".mat");
var sets = new[] { new[] { L("M_HayWallFrame"), L("M_HayWall1"), L("M_HayWall2"), L("M_HayWall3") }, new[] { L("M_PlankFrame"), L("M_Plank1"), L("M_Plank2"), L("M_Plank3") }, new[] { L("M_StoneWallFrame"), L("M_StoneWall1"), L("M_StoneWall2"), L("M_StoneWall3") } };
string res = "";
for (int variant = 1; variant < 2; variant++)
{
    var pru = new UnityEditor.PreviewRenderUtility(); var made = new System.Collections.Generic.List<UnityEngine.Object>(); var rng = new System.Random(5); float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
    var bag = new System.Collections.Generic.Dictionary<Material, System.Collections.Generic.List<CombineInstance>>(); Matrix4x4 M = Matrix4x4.identity; Material[] P = sets[0];
    void Put(Mesh m, Vector3 c, Vector3 s, Vector3 r, int col) { var mat = P[col]; if (!bag.ContainsKey(mat)) bag[mat] = new System.Collections.Generic.List<CombineInstance>(); bag[mat].Add(new CombineInstance { mesh = m, transform = M * Matrix4x4.TRS(c, Quaternion.Euler(r), s) }); }
    void B(float x, float y, float z, float sx, float sy, float sz, int col, float rx = 0, float ry = 0, float rz = 0) => Put(cube, new Vector3(x, y, z), new Vector3(sx, sy, sz), new Vector3(rx, ry, rz), col);
    int C() => 1 + rng.Next(3);
    // a framed panel w x h in the x-y plane (the look of the wall)
    void Panel(int k, float w, float h, bool frame = true) {
        float p = k == 0 ? 0.1f : k == 1 ? 0.16f : 0.24f; if (w < 1.3f) p *= 0.6f;
        if (frame) { B(-w / 2 + p / 2, h / 2, 0, p, h, 0.2f, 0); B(w / 2 - p / 2, h / 2, 0, p, h, 0.2f, 0); B(0, p / 2, 0, w - 2 * p, p, 0.17f, 0); B(0, h - p / 2, 0, w - 2 * p, p, 0.17f, 0); }
        float iw = w - 2 * p, ih = h - 2 * p;
        if (k == 2) { B(0, h / 2, 0, iw, ih, 0.1f, 0); int rows = Mathf.Max(1, Mathf.RoundToInt(ih / 0.34f)); for (int r = 0; r < rows; r++) { float x = -iw / 2, first = r % 2 == 0 ? 0.55f : 0.28f; while (x < iw / 2 - 0.02f) { float l = Mathf.Min(first + R(-0.06f, 0.06f), iw / 2 - x); if (iw / 2 - x - l < 0.18f) l = iw / 2 - x; first = 0.55f; B(x + l / 2, p + (r + 0.5f) * ih / rows, 0, l - 0.03f, ih / rows - 0.03f, R(0.17f, 0.2f), C()); x += l; } } }
        else { float st = k == 0 ? 0.2f : 0.3f; int n = Mathf.Max(1, Mathf.RoundToInt(iw / st)); for (int i = 0; i < n; i++) B(-iw / 2 + (i + 0.5f) * iw / n, h / 2, (i % 2 == 0 ? 1 : -1) * 0.012f, iw / n + 0.02f, h - 0.1f, k == 0 ? 0.13f : 0.08f, C(), 0, 0, R(-0.4f, 0.4f));
            if (k == 0) for (int i = 0; i < Mathf.Max(1, Mathf.RoundToInt(h / 0.8f)); i++) foreach (var s in new[] { -1, 1 }) B(0, 0.45f + 0.8f * i > h ? h / 2 : 0.45f + 0.8f * i, s * 0.09f, iw, 0.05f, 0.035f, 0); else if (h > 1.2f) { B(0, 0.7f, 0.065f, iw, 0.13f, 0.06f, 0); B(0, 1.8f, -0.065f, iw, 0.13f, 0.06f, 0); } } }
    void Floor(int k, bool roof) {   // 3 x 3, 0.2 thick
        var keep = M;
        if (variant == 0) { M = M * Matrix4x4.TRS(new Vector3(0, 0.1f, -1.5f), Quaternion.Euler(90, 0, 0), Vector3.one); Panel(k, 3, 3); M = keep; return; }
        if (variant == 1 && roof) {   // overlapping rows, like tiles or thatch, from both sides up to a low ridge
            B(0, 0.05f, 0, 2.96f, 0.1f, 2.96f, 0); int rows = k == 0 ? 3 : 4;
            foreach (var side in new[] { -1, 1 }) for (int r = 0; r < rows; r++) { float z = side * (1.5f - (r + 0.45f) * 1.5f / rows), len = 1.5f / rows * 1.45f, y = 0.1f + 0.05f * r; float x = -1.56f; while (x < 1.5f) { float w = k == 0 ? R(0.13f, 0.2f) : k == 1 ? R(0.26f, 0.4f) : R(0.34f, 0.44f); w = Mathf.Min(w, 1.56f - x); float lz = len + (k == 0 ? R(-0.05f, 0.12f) : R(-0.02f, 0.04f)); B(x + w / 2, y + 0.04f + R(0, 0.012f), z + side * (lz - len) / 2, w - 0.012f, k == 0 ? 0.1f : 0.055f, lz, C(), side * 11f, R(-1.5f, 1.5f), 0); x += w; } }
            B(0, 0.1f + 0.05f * rows + 0.05f, 0, 3.16f, 0.09f, k == 0 ? 0.3f : 0.24f, 0); return; }
        if (variant == 1) {
            if (k == 1) { foreach (var x in new[] { -1.3f, 0f, 1.3f }) Put(cyl, new Vector3(x, 0.07f, 0), new Vector3(0.18f, 1.5f, 0.18f), new Vector3(90, 0, 0), 0); float z = -1.5f; while (z < 1.49f) { float w = Mathf.Min(R(0.24f, 0.36f), 1.5f - z); B(R(-0.03f, 0.03f), 0.16f, z + w / 2, 3 - R(0, 0.1f), 0.08f, w - 0.02f, C(), 0, R(-0.5f, 0.5f), 0); foreach (var n in new[] { -1.3f, 0f, 1.3f }) B(n, 0.203f, z + w / 2, 0.04f, 0.01f, 0.04f, 0); z += w; } return; }
            if (k == 0) { for (int i = 0; i < 3; i++) for (int j = 0; j < 4; j++) { float x = -1 + i, z = -1.125f + j * 0.75f; B(x, 0.1f, z, 0.96f, 0.19f, 0.71f, C(), 0, R(-1.5f, 1.5f), 0); foreach (var q in new[] { -0.25f, 0.25f }) B(x + q, 0.1f, z, 0.05f, 0.205f, 0.73f, 0); for (int t = 0; t < 7; t++) B(x + R(-0.4f, 0.4f), 0.197f, z + R(-0.3f, 0.3f), 0.03f, 0.02f, 0.24f, C(), 0, R(0, 180), 0); } return; }
            B(0, 0.07f, 0, 2.98f, 0.14f, 2.98f, 0); float zz = -1.5f; foreach (var d in new[] { 0.62f, 0.86f, 0.66f, 0.86f }) { float x = -1.5f; while (x < 1.49f) { float w = R(0.5f, 1.05f); if (1.5f - x - w < 0.35f) w = 1.5f - x; B(x + w / 2, 0.11f + R(0, 0.012f), zz + d / 2, w - 0.05f, 0.18f, d - 0.05f, C(), 0, R(-1.2f, 1.2f), 0); x += w; } zz += d; } return; }
        // simple and chunky
        int nn = k == 2 ? 3 : 4; if (k == 2) { for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) B(i - 1, 0.1f, j - 1, 0.95f, 0.2f, 0.95f, C()); }
        else if (k == 1) { for (int i = 0; i < 4; i++) B(-1.125f + 0.75f * i, 0.09f, 0, 0.71f, 0.14f, 3, C()); foreach (var z in new[] { -1f, 1f }) B(0, roof ? 0.19f : 0.05f, z, 3, 0.08f, 0.24f, 0); }
        else { for (int i = 0; i < (roof ? 5 : 3); i++) { float w = 3f / (roof ? 5 : 3); if (roof) Put(cyl, new Vector3(-1.5f + w * (i + 0.5f), 0.14f, 0), new Vector3(w * 1.02f, 1.52f, 0.34f), new Vector3(90, 0, 0), C()); else B(-1.5f + w * (i + 0.5f), 0.1f, 0, w - 0.04f, 0.2f, 3, C()); } foreach (var z in new[] { -0.9f, 0.9f }) B(0, roof ? 0.3f : 0.1f, z, 3.02f, roof ? 0.04f : 0.21f, 0.09f, 0); }
    }
    void Door(int k) {
        var keep = M; foreach (var s in new[] { -1, 1 }) { M = keep * Matrix4x4.Translate(new Vector3(1.05f * s, 0, 0)); Panel(k, 0.9f, 2.5f, variant != 2); } M = keep * Matrix4x4.Translate(new Vector3(0, 2.1f, 0)); Panel(k, 1.2f, 0.4f, variant != 2);
        if (variant == 1) { foreach (var s in new[] { -1, 1 }) B(0.5f * s, -0.08f, 0.02f, 0.3f, 0.1f, 0.24f, 0, 0, 0, 45 * s); }
        M = keep * Matrix4x4.TRS(new Vector3(-0.58f, 0.02f, 0.05f), Quaternion.Euler(0, -42, 0), Vector3.one) * Matrix4x4.Translate(new Vector3(0.58f, 0, 0)); var old = P; if (k == 2) P = sets[1];
        int n = variant == 2 ? 3 : 5; for (int i = 0; i < n; i++) B(-0.58f + (i + 0.5f) * 1.16f / n, 1.03f, 0, 1.16f / n - 0.012f, variant == 1 ? 2.06f - Mathf.Abs(i - 2) * 0.06f : 2.06f, 0.07f, k == 0 && variant != 2 ? 1 + i % 3 : C());
        foreach (var z in new[] { -0.05f, 0.05f }) { B(0, 0.4f, z, 1.1f, 0.13f, 0.04f, 0); B(0, 1.65f, z, 1.1f, 0.13f, 0.04f, 0); if (variant == 1) B(0, 1.02f, z, 1.5f, 0.12f, 0.035f, 0, 0, 0, 50); if (variant == 0) { B(-0.52f, 1.03f, z, 0.1f, 2.06f, 0.04f, 0); B(0.52f, 1.03f, z, 0.1f, 2.06f, 0.04f, 0); } } B(0.42f, 1.0f, 0.1f, 0.07f, 0.07f, 0.1f, 0); P = old; M = keep; }
    void Ladder() { var old = P; P = sets[1]; foreach (var s in new[] { -1, 1 }) if (variant == 1) Put(cyl, new Vector3(0.35f * s, 1.375f, 0), new Vector3(0.1f, 1.4f, 0.1f), new Vector3(0, 0, 1.2f * s), 0); else B(0.35f * s, 1.375f, 0, variant == 2 ? 0.13f : 0.1f, 2.75f, variant == 2 ? 0.13f : 0.1f, 0); int n = variant == 2 ? 5 : 7; for (int i = 0; i < n; i++) { float y = 0.3f + 2.28f * i / (n - 1); if (variant == 1) Put(cyl, new Vector3(0, y, 0.03f), new Vector3(0.075f, 0.44f, 0.075f), new Vector3(0, 0, 90 + R(-4, 4)), C()); else B(0, y, 0.04f, 0.82f, variant == 2 ? 0.12f : 0.085f, 0.06f, C(), 0, 0, R(-1.5f, 1.5f)); if (variant != 2) { P = sets[0]; foreach (var s in new[] { -1, 1 }) B(0.35f * s, y, 0.02f, 0.125f, 0.05f, 0.14f, 0); P = sets[1]; } } P = old; }
    void Fire() { var old = P; P = sets[2]; int n = variant == 0 ? 9 : variant == 1 ? 11 : 6; for (int i = 0; i < n; i++) { float a = 360f / n * i; var q = Quaternion.Euler(0, a, 0) * new Vector3(0, 0, 0.56f); float s = variant == 1 ? R(0.75f, 1.25f) : 1; B(q.x, 0.13f * s, q.z, (variant == 2 ? 0.5f : 0.34f) * (variant == 1 ? R(0.8f, 1.05f) : 1), 0.26f * s, 0.25f, C(), variant == 1 ? R(-10, 10) : 0, a + (variant == 1 ? R(-12, 12) : 0), 0); } P = sets[1]; for (int i = 0; i < 4; i++) Put(variant == 0 || variant == 2 ? cube : cyl, new Vector3(0, 0.2f, 0), new Vector3(0.11f, variant == 1 ? 0.4f : 0.8f, 0.11f), new Vector3(72, i * 45, 0), i % 2 == 0 ? 0 : C()); P = old; }
    void Straw(Vector3 c, float spread, int n) { for (int i = 0; i < n; i++) B(c.x + R(-0.03f, 0.03f), c.y + R(-0.03f, 0.03f), c.z + 0.07f, 0.014f, R(0.12f, 0.22f), 0.014f, C(), R(-50, 50), 0, R(-spread, spread)); }
    for (int v = 0; v < 3; v++)
    {
        M = Matrix4x4.Translate(new Vector3((v - 1) * 1.9f, 0, 0)) * Matrix4x4.Rotate(Quaternion.Euler(-7, 0, 0)); int n = v == 1 ? 6 : 7;
        P = sets[1];
        foreach (var s in new[] { -1, 1 }) { if (v == 1) { B(0.36f * s, 1.375f, 0, 0.11f, 2.75f, 0.09f, 0, 0, 0, 0.8f * s); } else Put(cyl, new Vector3(0.35f * s, 1.375f, 0), new Vector3(0.11f, 1.4f, 0.11f), new Vector3(0, 0, 1.2f * s), 0); }
        for (int i = 0; i < n; i++)
        {
            float y = 0.3f + 2.25f * i / (n - 1); P = sets[1];
            if (v == 1) B(0, y, 0.07f, 1.0f, 0.13f, 0.05f, C(), 0, 0, R(-2, 2)); else Put(cyl, new Vector3(0, y, 0.06f), new Vector3(0.085f, 0.5f, 0.085f), new Vector3(0, 0, 90 + R(-3, 3)), C());
            P = sets[0];
            foreach (var s in new[] { -1, 1 })
            {
                float x = 0.35f * s;
                if (v == 0) { for (int q = -1; q <= 1; q++) B(x, y + q * 0.045f, 0.03f, 0.17f, 0.04f, 0.2f, C(), 0, 0, R(-9, 9)); Straw(new Vector3(x, y, 0.05f), 75, 5); }
                if (v == 1) { B(x, y, 0.045f, 0.055f, 0.25f, 0.19f, C(), 0, 0, 45); B(x, y, 0.05f, 0.055f, 0.25f, 0.19f, C(), 0, 0, -45); B(x, y, 0.15f, 0.07f, 0.07f, 0.03f, C(), 0, 0, 20); }
                if (v == 2) { for (int q = 0; q < 2; q++) Put(cyl, new Vector3(x + (q - 0.5f) * 0.1f, y, 0.06f), new Vector3(0.14f, 0.022f, 0.14f), new Vector3(0, 0, 90 + R(-6, 6)), C()); }
            }
        }
        if (v == 2) foreach (var s in new[] { -1, 1 }) for (float y = 0.12f; y < 2.7f; y += 0.075f) Put(cyl, new Vector3(0.35f * s - 1.2f * s * 0.0175f * (y - 1.375f), y, 0), new Vector3(0.15f, 0.028f, 0.15f), new Vector3(0, 0, 12 * s), C());
        if (v == 0) foreach (var s in new[] { -1, 1 }) Straw(new Vector3(0.35f * s, 0.3f, 0.05f), 40, 4);
    }
    foreach (var kv in bag) { var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.CombineMeshes(kv.Value.ToArray(), true, true); made.Add(m); var go = new GameObject("v"); go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshRenderer>().sharedMaterial = kv.Key; pru.AddSingleGO(go); }
    var gp = GameObject.CreatePrimitive(PrimitiveType.Cube); var gm = new Material(sets[1][0]); gm.SetColor("_BaseColor", new Color(0.25f, 0.42f, 0.16f)); made.Add(gm); gp.GetComponent<MeshRenderer>().sharedMaterial = gm; gp.transform.localScale = new Vector3(60, 0.1f, 60); gp.transform.position = new Vector3(0, -0.06f, 0); pru.AddSingleGO(gp);
    var cam = pru.camera; cam.backgroundColor = new Color(0.55f, 0.68f, 0.75f); cam.clearFlags = CameraClearFlags.SolidColor; cam.nearClipPlane = 0.3f; cam.farClipPlane = 100; cam.fieldOfView = 17.5f; cam.transform.position = new Vector3(1.6f, 2.6f, 11f); cam.transform.LookAt(new Vector3(0, 1.38f, 0));
    pru.ambientColor = new Color(0.5f, 0.5f, 0.55f); pru.lights[0].intensity = 1.5f; pru.lights[0].transform.rotation = Quaternion.LookRotation(new Vector3(-0.5f, -0.8f, -1f)); pru.lights[0].shadows = LightShadows.Soft; pru.lights[1].intensity = 0.35f; pru.lights[1].transform.rotation = Quaternion.LookRotation(new Vector3(0.6f, -0.3f, -0.6f));
    pru.BeginStaticPreview(new Rect(0, 0, 1500, 860)); pru.Render(true); var tex = pru.EndStaticPreview(); System.IO.File.WriteAllBytes(@"ladders.png", tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex); pru.Cleanup(); foreach (var o in made) UnityEngine.Object.DestroyImmediate(o); res += variant + " ok ";
}
return res;
