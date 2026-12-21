using System;
using System.Runtime.InteropServices;
using MelonLoader;
using UnityEngine;

namespace BonelabMobileVR
{
    /// <summary>
    /// Distorcao de barril (pre-correcao da lente): cada olho renderiza numa textura e essa textura e
    /// desenhada deformada (malha em grade) por cima da tela, no OnGUI.
    /// Nao precisa de shader proprio: usa um shader simples que ja vem no jogo (Sprites/Default ou parecido).
    /// Se algo falhar, marca Failed e o mod volta sozinho ao modo sem distorcao.
    /// </summary>
    public class LensDistortion
    {
        private const int Grid = 32;

        private readonly RenderTexture[] _rt = new RenderTexture[2];
        private readonly Material[] _mat = new Material[2];
        private readonly Mesh[] _mesh = new Mesh[2];
        private readonly string[] _meshKey = new string[2];
        private bool _matReady;

        public bool Failed;

        /// <summary>Textura onde o olho (0 = esquerdo, 1 = direito) vai renderizar.</summary>
        public RenderTexture GetTarget(int eye, int w, int h)
        {
            w = Mathf.Clamp(w, 64, 2560);
            h = Mathf.Clamp(h, 64, 2560);

            RenderTexture rt = _rt[eye];
            if (rt == null || rt.width != w || rt.height != h)
            {
                if (rt != null)
                {
                    rt.Release();
                    UnityEngine.Object.Destroy(rt);
                }

                rt = new RenderTexture(w, h, 24, RenderTextureFormat.Default);
                rt.hideFlags = HideFlags.DontUnloadUnusedAsset;
                rt.filterMode = FilterMode.Bilinear;
                rt.wrapMode = TextureWrapMode.Clamp;
                rt.Create();
                GCHandle.Alloc(rt);
                _rt[eye] = rt;

                if (_mat[eye] != null) _mat[eye].mainTexture = rt;
            }
            return rt;
        }

        private bool EnsureMaterials()
        {
            if (_matReady) return true;

            string[] names = new string[] { "Sprites/Default", "UI/Default", "Unlit/Texture", "Hidden/Internal-GUITexture" };
            Shader shader = null;
            string used = null;
            for (int i = 0; i < names.Length; i++)
            {
                Shader s = Shader.Find(names[i]);
                if (s != null)
                {
                    shader = s;
                    used = names[i];
                    break;
                }
            }

            if (shader == null)
            {
                Failed = true;
                MelonLogger.Warning("Distorcao de barril desligada: nenhum shader simples encontrado no jogo.");
                return false;
            }

            for (int eye = 0; eye < 2; eye++)
            {
                Material m = new Material(shader);
                m.hideFlags = HideFlags.DontUnloadUnusedAsset;
                GCHandle.Alloc(m);
                if (_rt[eye] != null) m.mainTexture = _rt[eye];
                _mat[eye] = m;
            }

            _matReady = true;
            if (ModSettings.DebugLog.Value) MelonLogger.Msg("Distorcao de barril usando o shader '" + used + "'.");
            return true;
        }

        /// <summary>Desenha o olho deformado em 'px' (pixels da tela, origem no canto superior esquerdo).</summary>
        public void Draw(int eye, Rect px, float aspect, float k, float shiftX, float shiftY)
        {
            if (Failed || _rt[eye] == null) return;
            if (!EnsureMaterials()) return;

            EnsureMesh(eye, px.width, px.height, aspect, k, shiftX, shiftY);

            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
            _mat[eye].SetPass(0);
            Graphics.DrawMeshNow(_mesh[eye], Matrix4x4.TRS(new Vector3(px.x, px.y, 0f), Quaternion.identity, Vector3.one));
            GL.PopMatrix();
        }

        private void EnsureMesh(int eye, float w, float h, float aspect, float k, float sx, float sy)
        {
            string key = Mathf.RoundToInt(w) + "x" + Mathf.RoundToInt(h) + "|" + aspect.ToString("F3") + "|" + k.ToString("F3")
                + "|" + sx.ToString("F3") + "|" + sy.ToString("F3");
            if (_mesh[eye] != null && key == _meshKey[eye]) return;

            if (_mesh[eye] != null) UnityEngine.Object.Destroy(_mesh[eye]);

            float a = Mathf.Max(aspect, 1f);
            float b = Mathf.Max(1f / Mathf.Max(aspect, 0.1f), 1f);
            float sum = a * a + b * b;
            float norm = 1f + k * (a * a / sum);

            int n = Grid;
            Vector3[] verts = new Vector3[(n + 1) * (n + 1)];
            Vector2[] uvs = new Vector2[(n + 1) * (n + 1)];

            for (int j = 0; j <= n; j++)
            {
                float cy = (j / (float)n) * 2f - 1f;   // -1 (embaixo) .. 1 (em cima)
                for (int i = 0; i <= n; i++)
                {
                    float cx = (i / (float)n) * 2f - 1f;
                    int idx = j * (n + 1) + i;

                    verts[idx] = new Vector3((cx * 0.5f + 0.5f) * w, (1f - (cy * 0.5f + 0.5f)) * h, 0f);

                    // o centro da distorcao acompanha o centro da lente (shift)
                    float dx = cx - sx;
                    float dy = cy - sy;
                    float r2 = ((dx * a) * (dx * a) + (dy * b) * (dy * b)) / sum;
                    float f = (1f + k * r2) / norm;
                    // UV distorcido. Clamp apertado: fora do retângulo da textura vira borda
                    // (a LensMask desenha o preto solido dos cantos arredondados por cima).
                    float u = 0.5f + 0.5f * (sx + dx * f);
                    float v = 0.5f + 0.5f * (sy + dy * f);
                    uvs[idx] = new Vector2(Mathf.Clamp01(u), Mathf.Clamp01(v));
                }
            }

            int[] tris = new int[n * n * 6];
            int t = 0;
            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    int i0 = j * (n + 1) + i;
                    int i1 = i0 + 1;
                    int i2 = i0 + (n + 1);
                    int i3 = i2 + 1;
                    tris[t++] = i0; tris[t++] = i2; tris[t++] = i1;
                    tris[t++] = i1; tris[t++] = i2; tris[t++] = i3;
                }
            }

            Mesh mesh = new Mesh();
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
            GCHandle.Alloc(mesh);
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            _mesh[eye] = mesh;
            _meshKey[eye] = key;
        }

        public void Release()
        {
            for (int i = 0; i < 2; i++)
            {
                if (_rt[i] != null)
                {
                    _rt[i].Release();
                    UnityEngine.Object.Destroy(_rt[i]);
                    _rt[i] = null;
                }
                if (_mat[i] != null)
                {
                    UnityEngine.Object.Destroy(_mat[i]);
                    _mat[i] = null;
                }
            }
            for (int i = 0; i < 2; i++)
            {
                if (_mesh[i] != null) UnityEngine.Object.Destroy(_mesh[i]);
                _mesh[i] = null;
                _meshKey[i] = null;
            }
            _matReady = false;
        }
    }
}
