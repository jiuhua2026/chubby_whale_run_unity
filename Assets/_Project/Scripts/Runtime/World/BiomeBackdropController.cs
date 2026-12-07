using System.Collections.Generic;
using ChubbyWhale.Config;
using UnityEngine;

namespace ChubbyWhale.World
{
    /// <summary>
    /// Parallax multi-biome deep-sea backdrop (rock wall + far silhouettes + depth haze)
    /// with 3.5s double-layer crossfade matching Godot Backdrop.gd.
    /// </summary>
    public sealed class BiomeBackdropController : MonoBehaviour
    {
        private const float RockParallax = 0.12f;
        private const float SilParallax = 0.24f;
        private const float RockScale = 1.45f;
        private const float HazeTopOffset = 200f / GameConfigSO.PixelsPerUnit;
        private const float HazeBotOffset = 120f / GameConfigSO.PixelsPerUnit;
        private const float ViewPadUnits = 1600f / GameConfigSO.PixelsPerUnit;
        private const float GroundTopY = 520f / GameConfigSO.PixelsPerUnit;
        private const float GroundBottomY = -520f / GameConfigSO.PixelsPerUnit;
        private const float SilDropOffset = 100f / GameConfigSO.PixelsPerUnit;

        private sealed class BiomePassRenderers
        {
            public MeshRenderer rockMr;
            public Mesh rockMesh;
            public MeshRenderer silMr;
            public Mesh silMesh;
            public MeshRenderer hazeMr;
            public Mesh hazeMesh;
        }

        private static readonly Dictionary<int, Material> SharedMats = new Dictionary<int, Material>();
        private static Material SharedVertexMat;

        [SerializeField] private BiomeCatalogSO biomeCatalog;

        private readonly List<Vector3> _verts = new List<Vector3>(128);
        private readonly List<Vector2> _uvs = new List<Vector2>(128);
        private readonly List<Color> _cols = new List<Color>(128);
        private readonly List<int> _tris = new List<int>(192);

        private BiomePassRenderers _prevPass;
        private BiomePassRenderers _currPass;

        private string _currId = BiomeIds.Classic;
        private string _prevId = string.Empty;
        private float _blend = 1f;
        private float _blendDur = 3.5f;
        private float _cameraX;
        private float _cameraY;
        private bool _dirty = true;

        public string CurrentBiomeId => _currId;

        public void Initialize(BiomeCatalogSO catalog)
        {
            biomeCatalog = catalog;
            EnsurePasses();
            SnapBiome(_currId);
        }

        public void SnapBiome(string biomeId)
        {
            EnsurePasses();
            _currId = BiomeIds.ResolveId(biomeId);
            _prevId = string.Empty;
            _blend = 1f;
            _dirty = true;
            RedrawIfNeeded();
        }

        public void TransitionToBiome(string biomeId, float duration = 3.5f)
        {
            EnsurePasses();
            string bid = BiomeIds.ResolveId(biomeId);
            if (bid == _currId && string.IsNullOrEmpty(_prevId)) return;
            if (duration <= 0.05f)
            {
                SnapBiome(bid);
                return;
            }

            _prevId = _currId;
            _currId = bid;
            _blend = 0f;
            _blendDur = duration;
            _dirty = true;
        }

        public void Follow(float camX, float camY)
        {
            if (Mathf.Approximately(camX, _cameraX) && Mathf.Approximately(camY, _cameraY)) return;
            _cameraX = camX;
            _cameraY = camY;
            _dirty = true;
        }

        private void Awake()
        {
            EnsurePasses();
        }

        private void OnDestroy()
        {
            DestroyPass(_prevPass);
            DestroyPass(_currPass);
            _prevPass = null;
            _currPass = null;
        }

        private void LateUpdate()
        {
            if (_blend < 1f)
            {
                _blend = Mathf.Min(1f, _blend + Time.deltaTime / Mathf.Max(0.1f, _blendDur));
                if (_blend >= 1f)
                {
                    _prevId = string.Empty;
                }
                _dirty = true;
            }

            RedrawIfNeeded();
        }

        private void RedrawIfNeeded()
        {
            if (!_dirty || biomeCatalog == null) return;
            EnsurePasses();
            if (!IsPassValid(_currPass) || !IsPassValid(_prevPass)) return;
            _dirty = false;

            float left = _cameraX - ViewPadUnits;
            float right = _cameraX + ViewPadUnits;

            if (!string.IsNullOrEmpty(_prevId) && _blend < 1f)
            {
                SetPassActive(_prevPass, true);
                RenderBiomePass(_prevPass, _prevId, 1f, left, right);
                float smoothA = _blend * _blend * (3f - 2f * _blend);
                SetPassActive(_currPass, smoothA > 0.002f);
                if (smoothA > 0.002f)
                {
                    RenderBiomePass(_currPass, _currId, smoothA, left, right);
                }
            }
            else
            {
                SetPassActive(_prevPass, false);
                SetPassActive(_currPass, true);
                RenderBiomePass(_currPass, _currId, 1f, left, right);
            }
        }

        private void RenderBiomePass(BiomePassRenderers pass, string biomeId, float alpha, float left, float right)
        {
            if (!IsPassValid(pass) || biomeCatalog == null) return;
            BiomeConfigSO biome = biomeCatalog.GetBiome(biomeId);
            if (biome == null) return;

            // 1) Deep rock bidirectional tile
            if (biome.deepRock != null && biome.deepRock.texture != null)
            {
                Texture2D rockTex = biome.deepRock.texture;
                pass.rockMr.sharedMaterial = GetSharedMaterial(rockTex);
                float tw = (rockTex.width / GameConfigSO.PixelsPerUnit) * RockScale;
                float th = (rockTex.height / GameConfigSO.PixelsPerUnit) * RockScale;
                float off = _cameraX * (1f - RockParallax);
                float x0 = Mathf.Floor((left - off) / tw) * tw + off;
                float yBot = GroundBottomY;
                float yTop = GroundTopY + th * 1.5f;

                Color rockTint = biome.EffectiveRockTint;
                Color rockMod = new Color(rockTint.r, rockTint.g, rockTint.b, rockTint.a * alpha);

                ClearBuffers();
                for (float x = x0; x < right; x += tw)
                {
                    for (float wy = yBot; wy < yTop; wy += th)
                    {
                        AddQuad(x, wy, x + tw, wy + th, 0f, 0f, 1f, 1f, rockMod, rockMod);
                    }
                }
                CommitBuffers(pass.rockMesh);
            }

            // 2) Far silhouettes
            if (biome.farSilhouettes != null && biome.farSilhouettes.texture != null)
            {
                Texture2D silTex = biome.farSilhouettes.texture;
                pass.silMr.sharedMaterial = GetSharedMaterial(silTex);
                float sw = silTex.width / GameConfigSO.PixelsPerUnit;
                float sh = silTex.height / GameConfigSO.PixelsPerUnit;
                float silOff = _cameraX * (1f - SilParallax);
                float sx = Mathf.Floor((left - silOff) / sw) * sw + silOff;
                float silBot = -SilDropOffset;
                float silTop = silBot + sh;

                Color silTint = biome.EffectiveSilTint;
                Color silMod = new Color(silTint.r, silTint.g, silTint.b, silTint.a * alpha);

                ClearBuffers();
                for (float x = sx; x < right; x += sw)
                {
                    AddQuad(x, silBot, x + sw, silTop, 0f, 0f, 1f, 1f, silMod, silMod);
                }
                CommitBuffers(pass.silMesh);
            }

            // 3) Smooth depth haze gradient
            pass.hazeMr.sharedMaterial = GetSharedVertexMaterial();
            Color hc = biome.hazeColor;
            float hazeTop = HazeTopOffset;
            float hazeBot = -HazeBotOffset;
            float totalH = hazeTop - hazeBot;

            float[] stops = { 0f, 0.3125f, 0.625f, 1f };
            float[] alphas = { 0f, 0.085f, 0.34f, 0.64f };

            ClearBuffers();
            for (int i = 0; i < stops.Length - 1; i++)
            {
                float yA = hazeTop - stops[i] * totalH;
                float yB = hazeTop - stops[i + 1] * totalH;
                Color cTop = new Color(hc.r, hc.g, hc.b, alphas[i] * alpha);
                Color cBot = new Color(hc.r, hc.g, hc.b, alphas[i + 1] * alpha);
                AddQuad(left, yB, right, yA, 0f, 0f, 1f, 1f, cBot, cTop);
            }
            CommitBuffers(pass.hazeMesh);
        }

        private void EnsurePasses()
        {
            if (IsPassValid(_prevPass) && IsPassValid(_currPass)) return;

            DestroyPass(_prevPass);
            DestroyPass(_currPass);
            _prevPass = null;
            _currPass = null;

            // Remove orphaned pass children left behind if non-serialized pass handles were cleared on domain reload.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name == "PrevBiomePass" || child.name == "CurrBiomePass")
                {
                    if (Application.isPlaying) Destroy(child.gameObject);
                    else DestroyImmediate(child.gameObject);
                }
            }

            _prevPass = CreatePass("PrevBiomePass", orderOffset: 0);
            _currPass = CreatePass("CurrBiomePass", orderOffset: 3);
            _dirty = true;
        }

        private static bool IsPassValid(BiomePassRenderers pass)
        {
            return pass != null &&
                   pass.rockMr != null && pass.rockMesh != null &&
                   pass.silMr != null && pass.silMesh != null &&
                   pass.hazeMr != null && pass.hazeMesh != null;
        }

        private BiomePassRenderers CreatePass(string passName, int orderOffset)
        {
            var root = new GameObject(passName);
            root.transform.SetParent(transform, false);

            var (rockMr, rockMesh) = CreateMeshChild(root.transform, "Rock", orderOffset);
            var (silMr, silMesh) = CreateMeshChild(root.transform, "Silhouettes", orderOffset + 1);
            var (hazeMr, hazeMesh) = CreateMeshChild(root.transform, "Haze", orderOffset + 2);

            return new BiomePassRenderers
            {
                rockMr = rockMr,
                rockMesh = rockMesh,
                silMr = silMr,
                silMesh = silMesh,
                hazeMr = hazeMr,
                hazeMesh = hazeMesh
            };
        }

        private static (MeshRenderer, Mesh) CreateMeshChild(Transform parent, string childName, int order)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sortingLayerName = "Backdrop";
            mr.sortingOrder = order;
            var mesh = new Mesh();
            mesh.MarkDynamic();
            mf.sharedMesh = mesh;
            return (mr, mesh);
        }

        private static void SetPassActive(BiomePassRenderers pass, bool active)
        {
            if (!IsPassValid(pass)) return;
            pass.rockMr.gameObject.SetActive(active);
            pass.silMr.gameObject.SetActive(active);
            pass.hazeMr.gameObject.SetActive(active);
        }

        private static void DestroyPass(BiomePassRenderers pass)
        {
            if (pass == null) return;
            if (pass.rockMesh != null) Destroy(pass.rockMesh);
            if (pass.silMesh != null) Destroy(pass.silMesh);
            if (pass.hazeMesh != null) Destroy(pass.hazeMesh);
        }

        private void ClearBuffers()
        {
            _verts.Clear();
            _uvs.Clear();
            _cols.Clear();
            _tris.Clear();
        }

        private void AddQuad(float x0, float y0, float x1, float y1, float u0, float v0, float u1, float v1, Color cBot, Color cTop)
        {
            int idx = _verts.Count;
            _verts.Add(new Vector3(x0, y0, 0f));
            _verts.Add(new Vector3(x1, y0, 0f));
            _verts.Add(new Vector3(x1, y1, 0f));
            _verts.Add(new Vector3(x0, y1, 0f));
            _uvs.Add(new Vector2(u0, v0));
            _uvs.Add(new Vector2(u1, v0));
            _uvs.Add(new Vector2(u1, v1));
            _uvs.Add(new Vector2(u0, v1));
            _cols.Add(cBot);
            _cols.Add(cBot);
            _cols.Add(cTop);
            _cols.Add(cTop);
            _tris.Add(idx);
            _tris.Add(idx + 2);
            _tris.Add(idx + 1);
            _tris.Add(idx);
            _tris.Add(idx + 3);
            _tris.Add(idx + 2);
        }

        private void CommitBuffers(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(_verts);
            mesh.SetUVs(0, _uvs);
            mesh.SetColors(_cols);
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateBounds();
        }

        private static Shader ResolveSpriteShader()
        {
            return Shader.Find("Sprites/Default")
                ?? Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default")
                ?? Shader.Find("UI/Default");
        }

        private static Material GetSharedMaterial(Texture2D tex)
        {
            int id = tex.GetInstanceID();
            if (SharedMats.TryGetValue(id, out Material mat) && mat != null) return mat;
            Shader shader = ResolveSpriteShader();
            if (shader == null) return null;
            mat = new Material(shader) { mainTexture = tex };
            SharedMats[id] = mat;
            return mat;
        }

        private static Material GetSharedVertexMaterial()
        {
            if (SharedVertexMat != null) return SharedVertexMat;
            Shader shader = ResolveSpriteShader();
            if (shader == null) return null;
            SharedVertexMat = new Material(shader);
            return SharedVertexMat;
        }
    }
}
