using System;
using System.Collections.Generic;
using FlatPlayer;
using UnityEngine;

namespace BonelabMobileVR
{
    /// <summary>
    /// Side-by-Side: duas cameras-filhas da camera principal (olho esquerdo e direito), cada uma desenhando
    /// em uma parte da tela, afastadas pelo IPD. A camera principal deixa de desenhar (culling mask 0) mas
    /// continua existindo, para o jogo e os outros mods continuarem funcionando.
    /// O formato da lente (menu) define o layout dos olhos, o FOV e a mascara/vinheta de cada olho.
    /// Tudo e lido ao vivo de ModSettings / LensProfiles.
    /// </summary>
    public class SbsRenderer
    {
        private Camera _main;
        private GameObject _leftGo;
        private GameObject _rightGo;
        private Camera _left;
        private Camera _right;

        private int _origMask;
        private CameraClearFlags _origClear;
        private Color _origBg;
        private bool _hasOriginals;

        private Dictionary<string, object> _urpSnapshot;
        private bool _mainOptimized;
        private float _eyeAspect = 1.1f;

        private readonly LensDistortion _distortion = new LensDistortion();
        private bool _maskLogged;
        private Rect _leftLayout;
        private Rect _rightLayout;
        private bool _distortionActive;
        private float _shiftX;
        private float _shiftY;

        public void Update()
        {
            if (ModSettings.RebuildEyes)
            {
                ModSettings.RebuildEyes = false;
                Restore();
            }

            Camera main = FlatBooter.MainCamera;
            if (main == null) main = Camera.main;

            if (!ModSettings.SbsEnabled.Value || main == null)
            {
                Restore();
                return;
            }

            // Camera principal mudou (troca de fase): recomeca
            if (_main != main)
            {
                Restore();
                _main = main;
            }

            // Foto dos dados URP da camera do jogo ANTES de mexer nela
            if (_urpSnapshot == null && (ModSettings.CopyUrpData.Value || ModSettings.OptimizeMainCamera.Value))
                _urpSnapshot = UrpCameraData.Snapshot(main);

            if (_left == null || _right == null)
            {
                if (!CreateEyes()) return;
            }

            // Guarda o que o jogo configurou na camera principal (nos mesmos ajustamos mask=0 e fundo preto)
            if (main.cullingMask != 0) _origMask = main.cullingMask;
            if (!_hasOriginals || main.clearFlags != CameraClearFlags.SolidColor || main.backgroundColor != Color.black)
            {
                _origClear = main.clearFlags;
                _origBg = main.backgroundColor;
            }
            _hasOriginals = true;

            main.cullingMask = 0;
            main.clearFlags = CameraClearFlags.SolidColor;
            main.backgroundColor = Color.black;

            if (ModSettings.OptimizeMainCamera.Value && !_mainOptimized && _urpSnapshot != null && _urpSnapshot.Count > 0)
            {
                UrpCameraData.LightenMain(main);
                _mainOptimized = true;
            }

            // ---- layout dos olhos (formato da lente) ----
            LensProfile p = LensProfiles.CurrentProfile;

            float outer = Mathf.Clamp(ModSettings.OuterMargin.Value, 0f, 0.25f);
            float gap = Mathf.Clamp(ModSettings.CenterGap.Value, 0f, 0.1f);
            float slotW = (1f - 2f * outer - gap) * 0.5f;
            float eyeW = slotW * Mathf.Clamp(ModSettings.EyeScale.Value, 0.5f, 1f);
            float h = 1f - 2f * Mathf.Clamp(ModSettings.VerticalMargin.Value, 0f, 0.25f);
            float y = Mathf.Clamp(p.VerticalCenter - h * 0.5f, 0f, 1f - h);
            float leftX = outer + (slotW - eyeW) * 0.5f;
            float rightX = outer + slotW + gap + (slotW - eyeW) * 0.5f;

            float half = Mathf.Clamp(ModSettings.IpdMm.Value, 0f, 80f) / 1000f * 0.5f;
            float fov = ModSettings.FovDegrees.Value;
            if (fov < 30f)
            {
                fov = main.fieldOfView; // 0 = usar o FOV do jogo
            }
            else
            {
                // Distancia tela-lente: mais longe = campo de visao menor (aproximacao)
                float dist = ModSettings.LensDistanceMm.Value;
                float refDist = ModSettings.LensDistanceRefMm.Value;
                if (dist > 5f && refDist > 5f)
                {
                    float halfTan = Mathf.Tan(fov * 0.5f * 0.0174532925f) * (refDist / dist);
                    fov = 2f * Mathf.Atan(halfTan) * 57.29578f;
                }
            }
            fov = Mathf.Clamp(fov, 30f, 130f);

            _leftLayout = new Rect(leftX, y, eyeW, h);
            _rightLayout = new Rect(rightX, y, eyeW, h);

            // A distorcao por RenderTexture deixa a tela preta neste IL2CPP
            // (Object was garbage collected ao desenhar a malha). As janelas
            // continuam na tela; a curva de barril fica desligada.
            bool useDist = false;
            _distortionActive = false;

            // Centro da lente: + aproxima o centro de cada imagem do nariz (olho esquerdo +, direito -)
            _shiftX = Mathf.Clamp(ModSettings.LensShiftX.Value, -0.5f, 0.5f);
            _shiftY = Mathf.Clamp(ModSettings.LensShiftY.Value, -0.5f, 0.5f);

            SyncEye(_left, main, _leftLayout, -half, 1f, fov, useDist, 0, _shiftX, _shiftY);
            SyncEye(_right, main, _rightLayout, half, 2f, fov, useDist, 1, -_shiftX, _shiftY);
        }

        /// <summary>Distorcao quebrou. Proximo frame as cameras voltam a desenhar direto na tela.</summary>
        public void DisableDistortion()
        {
            _distortion.Failed = true;
            _distortionActive = false;
            ModSettings.DistortionEnabled.Value = false;
            ModSettings.RebuildEyes = true;
        }

        /// <summary>Desenha (no OnGUI do mod) a imagem deformada de cada olho, se ligada, e a vinheta por cima.</summary>
        public void DrawGui()
        {
            if (!ModSettings.SbsEnabled.Value || _left == null || _right == null) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;

            GUI.depth = -100;
            GUI.color = Color.white;

            Rect lpx = ToPixels(_leftLayout);
            Rect rpx = ToPixels(_rightLayout);
            ClearOutside(lpx, rpx);

            if (_distortionActive && !_distortion.Failed)
            {
                try
                {
                    float k = Mathf.Clamp(ModSettings.DistortionK.Value, 0f, 0.8f);
                    _distortion.Draw(0, lpx, _eyeAspect, k, _shiftX, _shiftY);
                    _distortion.Draw(1, rpx, _eyeAspect, k, -_shiftX, _shiftY);
                }
                catch (Exception e)
                {
                    _distortion.Failed = true;
                    MelonLoader.MelonLogger.Warning("Distorcao de barril desligada (erro ao desenhar):\n" + e);
                }
            }

            try
            {
                Texture2D tex = LensMask.Get(LensProfiles.CurrentProfile, _eyeAspect, ModSettings.VignetteScale.Value,
                    ModSettings.LensVisiblePct.Value, _shiftX, _shiftY);
                if (tex == null) return;

                GUI.color = Color.white;
                GUI.DrawTexture(lpx, tex, ScaleMode.StretchToFill, true);
                // DrawTextureWithTexCoords morre no IL2CPP (ObjectCollected). Espelha com a matriz.
                Matrix4x4 old = GUI.matrix;
                GUIUtility.ScaleAroundPivot(new Vector2(-1f, 1f), new Vector2(rpx.x + rpx.width * 0.5f, rpx.y + rpx.height * 0.5f));
                GUI.DrawTexture(rpx, tex, ScaleMode.StretchToFill, true);
                GUI.matrix = old;
            }
            catch (Exception e)
            {
                if (!_maskLogged)
                {
                    _maskLogged = true;
                    MelonLoader.MelonLogger.Warning("Mascara da lente falhou uma vez (imagem continua, sem vinheta):\n" + e);
                }
            }
        }

        // Preto puro fora das duas janelas (margens, fresta, cima e baixo).
        private static void ClearOutside(Rect l, Rect r)
        {
            float sw = Screen.width;
            float sh = Screen.height;
            float top = Mathf.Min(l.y, r.y);
            float bottom = Mathf.Max(l.yMax, r.yMax);
            float leftEdge = Mathf.Min(l.x, r.x);
            float rightEdge = Mathf.Max(l.xMax, r.xMax);
            float gapLeft = Mathf.Min(l.xMax, r.x);
            float gapRight = Mathf.Max(l.xMax, r.x);

            GUI.color = Color.black;
            Fill(0f, 0f, sw, top + 1f);
            Fill(0f, bottom - 1f, sw, sh - bottom + 1f);
            Fill(0f, 0f, leftEdge + 1f, sh);
            if (gapRight > gapLeft)
                Fill(gapLeft - 1f, 0f, gapRight - gapLeft + 2f, sh);
            Fill(rightEdge - 1f, 0f, sw - rightEdge + 1f, sh);
            GUI.color = Color.white;
        }

        private static Texture2D _pixel;

        private static Texture2D Pixel()
        {
            if (_pixel != null) return _pixel;
            _pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _pixel.hideFlags = HideFlags.DontUnloadUnusedAsset;
            _pixel.SetPixel(0, 0, Color.white);
            _pixel.Apply(false, true);
            System.Runtime.InteropServices.GCHandle.Alloc(_pixel);
            return _pixel;
        }

        private static void Fill(float x, float y, float w, float h)
        {
            if (w > 0f && h > 0f) GUI.DrawTexture(new Rect(x, y, w, h), Pixel());
        }

        private static Rect ToPixels(Rect r)
        {
            float sw = Screen.width;
            float sh = Screen.height;
            return new Rect(r.x * sw, (1f - r.y - r.height) * sh, r.width * sw, r.height * sh);
        }

        /// <summary>Desfaz tudo: remove as cameras dos olhos e devolve a camera principal ao normal.</summary>
        public void Restore()
        {
            if (_leftGo != null) UnityEngine.Object.Destroy(_leftGo);
            if (_rightGo != null) UnityEngine.Object.Destroy(_rightGo);
            _leftGo = null;
            _rightGo = null;
            _left = null;
            _right = null;

            if (_main != null && _hasOriginals)
            {
                _main.cullingMask = _origMask;
                _main.clearFlags = _origClear;
                _main.backgroundColor = _origBg;
            }

            if (_main != null && _mainOptimized)
                UrpCameraData.RestoreMain(_main, _urpSnapshot);

            _distortion.Release();
            _distortionActive = false;

            _mainOptimized = false;
            _urpSnapshot = null;
            _hasOriginals = false;
            _main = null;
        }

        private bool CreateEyes()
        {
            if (_main == null) return false;

            if (_leftGo != null) UnityEngine.Object.Destroy(_leftGo);
            if (_rightGo != null) UnityEngine.Object.Destroy(_rightGo);

            _leftGo = new GameObject("BonelabMobileVR_LeftEye");
            _rightGo = new GameObject("BonelabMobileVR_RightEye");

            _left = SetupEye(_leftGo);
            _right = SetupEye(_rightGo);

            return _left != null && _right != null;
        }

        private Camera SetupEye(GameObject go)
        {
            go.transform.SetParent(_main.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            Camera cam = go.AddComponent<Camera>();
            cam.CopyFrom(_main);

            if (ModSettings.CopyUrpData.Value && _urpSnapshot != null)
                UrpCameraData.Apply(_urpSnapshot, cam);

            return cam;
        }

        private void SyncEye(Camera eye, Camera main, Rect rect, float offsetX, float depthOffset, float fov, bool useDist, int eyeIndex, float shiftX, float shiftY)
        {
            eye.transform.localPosition = new Vector3(offsetX, 0f, 0f);
            eye.transform.localRotation = Quaternion.identity;

            RenderTexture target = null;
            if (useDist)
            {
                try
                {
                    target = _distortion.GetTarget(eyeIndex, Mathf.RoundToInt(rect.width * Screen.width), Mathf.RoundToInt(rect.height * Screen.height));
                }
                catch (Exception e)
                {
                    _distortion.Failed = true;
                    _distortionActive = false;
                    MelonLoader.MelonLogger.Warning("Distorcao de barril desligada (nao consegui criar a textura):\n" + e);
                }
            }

            // Com distorcao o olho renderiza numa textura (viewport inteiro); sem ela, direto na tela
            eye.targetTexture = target;
            eye.rect = target != null ? new Rect(0f, 0f, 1f, 1f) : rect;
            eye.depth = main.depth + depthOffset;
            eye.fieldOfView = fov;
            eye.nearClipPlane = main.nearClipPlane;
            eye.farClipPlane = main.farClipPlane;
            eye.cullingMask = _origMask;
            eye.clearFlags = _origClear;
            eye.backgroundColor = _origBg;

            // Compensa o esticamento do Moonlight (monitor 16:9 -> tela do celular mais larga)
            float phoneAspect = ModSettings.PhoneAspect.Value;
            float monitorAspect = Screen.width / (float)Screen.height;
            float stretch = (phoneAspect > 0.1f && monitorAspect > 0.1f) ? phoneAspect / monitorAspect : 1f;
            float pixelAspect = (rect.width * Screen.width) / (rect.height * Screen.height);
            float aspect = pixelAspect * stretch;
            eye.aspect = aspect;
            _eyeAspect = aspect;

            // Desloca o centro da imagem (centro optico da lente) mexendo na matriz de projecao
            eye.ResetProjectionMatrix();
            if (Mathf.Abs(shiftX) > 0.0005f || Mathf.Abs(shiftY) > 0.0005f)
            {
                Matrix4x4 m = eye.projectionMatrix;
                m[0, 2] -= shiftX;
                m[1, 2] -= shiftY;
                eye.projectionMatrix = m;
            }

            eye.enabled = true;
        }
    }
}
