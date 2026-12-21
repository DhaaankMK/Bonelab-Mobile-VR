using System;
using BoneLib.BoneMenu;
using UnityEngine;
using BonelabMobileVR.HandTracking;

namespace BonelabMobileVR
{
    /// <summary>
    /// Menu do BoneMenu. Primeira pagina: formato da lente, IPD, giroscopio e recentralizar.
    /// Subpaginas: Lentes (ajuste fino), Imagem (SBS), Rastreamento e Status.
    /// Tudo que voce muda aqui e salvo na hora no MelonPreferences.cfg e volta igual na proxima vez.
    /// </summary>
    public static class ModMenu
    {
        private static Element _stSignal;
        private static Element _stRate;
        private static Element _stFormat;
        private static Element _stLoss;
        private static Element _stPose;
        private static Element _stHand;
        private static BoolElement _handOn;
        private static bool _syncing;

        // Guardados para atualizar os numeros na tela quando o formato da lente muda
        private static FloatElement _ipd;
        private static FloatElement _fov;
        private static FloatElement _dist;
        private static FloatElement _vis;
        private static FloatElement _shx;
        private static FloatElement _shy;
        private static FloatElement _outer;
        private static FloatElement _gap;
        private static FloatElement _scale, _vmargin;
        private static FloatElement _dk;

        // aceita o que o BoneLib devolver e entrega como FloatElement
        private static FloatElement F(object element)
        {
            return element as FloatElement;
        }

        private static BoolElement B(object element)
        {
            return element as BoolElement;
        }

        /// <summary>Atualiza o botao "Ativo" quando o F7 muda o estado (sem disparar a acao de novo).</summary>
        public static void SetHandState(bool active)
        {
            try
            {
                if (_handOn == null || _handOn.Value == active) return;
                _syncing = true;
                _handOn.Value = active;
            }
            catch (Exception)
            {
            }
            finally
            {
                _syncing = false;
            }
        }

        private static float R(float v, float step)
        {
            return Mathf.Round(v / step) * step;
        }

        private static void RefreshValues()
        {
            try
            {
                if (_ipd != null) _ipd.Value = ModSettings.IpdMm.Value;
                if (_fov != null) _fov.Value = ModSettings.FovDegrees.Value;
                if (_dist != null) _dist.Value = ModSettings.LensDistanceMm.Value;
                if (_vis != null) _vis.Value = ModSettings.LensVisiblePct.Value;
                if (_shx != null) _shx.Value = ModSettings.LensShiftX.Value;
                if (_shy != null) _shy.Value = ModSettings.LensShiftY.Value;
                if (_outer != null) _outer.Value = ModSettings.OuterMargin.Value;
                if (_gap != null) _gap.Value = ModSettings.CenterGap.Value;
                if (_scale != null) _scale.Value = ModSettings.EyeScale.Value * 100f;
                if (_vmargin != null) _vmargin.Value = ModSettings.VerticalMargin.Value * 100f;
                if (_dk != null) _dk.Value = ModSettings.DistortionK.Value;
            }
            catch (Exception)
            {
            }
        }

        public static void Build()
        {
            Page root = Page.Root.CreatePage("Bonelab Mobile VR", Color.cyan, 0, true);

            // ---------- principais (primeira pagina) ----------
            var lens = root.CreateEnum("Formato da lente", Color.white, LensProfiles.Current, (value) =>
            {
                LensShape shape = (LensShape)(object)value;

                LensProfiles.Current = shape;
                ModSettings.LensPref.Value = shape.ToString();

                // O formato traz IPD, FOV, distancia, layout... proprios; da para ajustar depois
                ModSettings.ApplyProfile(LensProfiles.Get(shape));
                RefreshValues();
            });
            lens.ElementTooltip = "Escolha o formato da lente do seu oculos. Troca IPD, FOV, distancia, layout e mascara.";

            _ipd = F(root.CreateFloat("IPD (mm)", Color.white, ModSettings.IpdMm.Value, 1f, 40f, 80f, (v) =>
            {
                ModSettings.IpdMm.Value = R(v, 0.5f);
                ModSettings.Save();
            }));
            _ipd.ElementTooltip = "Distancia entre os seus olhos / entre as lentes.";

            root.CreateBool("Giroscopio", Color.white, HeadController.GyroEnabled, (v) =>
            {
                HeadController.GyroEnabled = v;
                HeadController.Rebase();
                ModSettings.GyroEnabled.Value = v;
                ModSettings.Save();
            });

            root.CreateFunction("Recentralizar", Color.yellow, () => Core.RecenterNow());

            // ---------- Lentes (ajuste fino) ----------
            Page lensPage = root.CreatePage("Lentes (ajuste fino)", Color.magenta, 0, true);

            _fov = F(lensPage.CreateFloat("FOV vertical (0 = do jogo)", Color.white, ModSettings.FovDegrees.Value, 5f, 0f, 130f, (v) =>
            {
                ModSettings.FovDegrees.Value = R(v, 1f);
                ModSettings.Save();
            }));
            _fov.ElementTooltip = "0 usa o FOV do jogo. Valores entre 30 e 130.";

            _dist = F(lensPage.CreateFloat("Distancia tela-lente (mm)", Color.white, ModSettings.LensDistanceMm.Value, 1f, 0f, 70f, (v) =>
            {
                ModSettings.LensDistanceMm.Value = R(v, 0.5f);
                ModSettings.Save();
            }));
            _dist.ElementTooltip = "A roda de foco do oculos. Mais longe = FOV menor. 0 desliga o ajuste.";

            _vis = F(lensPage.CreateFloat("Area visivel da lente (%)", Color.white, ModSettings.LensVisiblePct.Value, 5f, 50f, 150f, (v) =>
            {
                ModSettings.LensVisiblePct.Value = R(v, 1f);
                ModSettings.Save();
            }));
            _vis.ElementTooltip = "Tamanho do circulo/oval visivel dentro de cada lente (a mascara).";

            _shx = F(lensPage.CreateFloat("Centro da lente: horizontal", Color.white, ModSettings.LensShiftX.Value, 0.01f, -0.3f, 0.3f, (v) =>
            {
                ModSettings.LensShiftX.Value = R(v, 0.005f);
                ModSettings.Save();
            }));
            _shx.ElementTooltip = "Positivo aproxima o centro de cada imagem do nariz. Se for para o lado errado, use negativo.";

            _shy = F(lensPage.CreateFloat("Centro da lente: vertical", Color.white, ModSettings.LensShiftY.Value, 0.01f, -0.3f, 0.3f, (v) =>
            {
                ModSettings.LensShiftY.Value = R(v, 0.005f);
                ModSettings.Save();
            }));
            _shy.ElementTooltip = "Positivo sobe o centro de cada imagem.";

            _outer = F(lensPage.CreateFloat("Margem lateral externa", Color.white, ModSettings.OuterMargin.Value, 0.01f, 0f, 0.2f, (v) =>
            {
                ModSettings.OuterMargin.Value = R(v, 0.005f);
                ModSettings.Save();
            }));

            _gap = F(lensPage.CreateFloat("Separacao no centro", Color.white, ModSettings.CenterGap.Value, 0.005f, 0f, 0.06f, (v) =>
            {
                ModSettings.CenterGap.Value = R(v, 0.0025f);
                ModSettings.Save();
            }));

            _scale = F(lensPage.CreateFloat("Escala da janela (%)", Color.white, ModSettings.EyeScale.Value * 100f, 2f, 50f, 100f, (v) =>
            {
                ModSettings.EyeScale.Value = R(v, 1f) / 100f;
                ModSettings.Save();
            }));

            _vmargin = F(lensPage.CreateFloat("Margem vertical (%)", Color.white, ModSettings.VerticalMargin.Value * 100f, 0.5f, 0f, 25f, (v) =>
            {
                ModSettings.VerticalMargin.Value = R(v, 0.5f) / 100f;
                ModSettings.Save();
            }));

            lensPage.CreateFloat("Intensidade da mascara", Color.white, ModSettings.VignetteScale.Value, 0.1f, 0f, 1.5f, (v) =>
            {
                ModSettings.VignetteScale.Value = R(v, 0.05f);
                ModSettings.Save();
            });

            _dk = F(lensPage.CreateFloat("Forca da distorcao", Color.white, ModSettings.DistortionK.Value, 0.05f, 0f, 0.8f, (v) =>
            {
                ModSettings.DistortionK.Value = R(v, 0.01f);
                ModSettings.Save();
            }));

            lensPage.CreateFunction("Redefinir para o padrao do formato", Color.yellow, () =>
            {
                ModSettings.ApplyProfile(LensProfiles.CurrentProfile);
                RefreshValues();
            });

            // ---------- Imagem (SBS) ----------
            Page img = root.CreatePage("Imagem (SBS)", Color.green, 0, true);

            img.CreateBool("Side-by-Side ligado", Color.white, ModSettings.SbsEnabled.Value, (v) =>
            {
                ModSettings.SbsEnabled.Value = v;
                ModSettings.Save();
            });

            var dist = img.CreateBool("Distorcao de barril (experimental)", Color.white, ModSettings.DistortionEnabled.Value, (v) =>
            {
                ModSettings.DistortionEnabled.Value = v;
                ModSettings.Save();
            });
            dist.ElementTooltip = "Curva a imagem como a lente espera. Gasta um pouco mais de GPU. A forca fica em Lentes.";

            img.CreateFloat("Aspecto do celular (0 = off)", Color.white, ModSettings.PhoneAspect.Value, 0.05f, 0f, 3f, (v) =>
            {
                ModSettings.PhoneAspect.Value = R(v, 0.01f);
                ModSettings.Save();
            });

            img.CreateBool("Copiar efeitos do jogo (URP)", Color.white, ModSettings.CopyUrpData.Value, (v) =>
            {
                ModSettings.CopyUrpData.Value = v;
                ModSettings.Save();
                ModSettings.RebuildEyes = true;
            });

            img.CreateBool("Otimizar camera principal", Color.white, ModSettings.OptimizeMainCamera.Value, (v) =>
            {
                ModSettings.OptimizeMainCamera.Value = v;
                ModSettings.Save();
                ModSettings.RebuildEyes = true;
            });

            // ---------- Rastreamento ----------
            Page trk = root.CreatePage("Rastreamento", Color.yellow, 0, true);

            trk.CreateEnum("Suavizacao", Color.white, ModSettings.GetSmoothing(), (value) =>
            {
                ModSettings.SetSmoothing((SmoothingLevel)(object)value);
            });

            trk.CreateFloat("Previsao de movimento (ms)", Color.white, ModSettings.PredictionMs.Value, 5f, 0f, 60f, (v) =>
            {
                ModSettings.PredictionMs.Value = R(v, 1f);
                ModSettings.Save();
            });

            trk.CreateBool("Olhar manual soma ao giroscopio", Color.white, ModSettings.AllowManualLook.Value, (v) =>
            {
                ModSettings.AllowManualLook.Value = v;
                ModSettings.Save();
            });

            trk.CreateFloat("Sensibilidade do mouse (hibrido)", Color.white, ModSettings.MouseSensitivity.Value, 0.01f, 0.01f, 1f, (v) =>
            {
                ModSettings.MouseSensitivity.Value = v;
                ModSettings.Save();
            });
            trk.CreateBool("Giroscopio com maos livres (X/C)", Color.white, ModSettings.HandsFreeGyro.Value, (v) =>
            {
                ModSettings.HandsFreeGyro.Value = v;
                ModSettings.Save();
            });

            trk.CreateBool("Inclinar cabeca (roll)", Color.white, ModSettings.EnableRoll.Value, (v) =>
            {
                ModSettings.EnableRoll.Value = v;
                ModSettings.Save();
            });

            trk.CreateBool("Inverter yaw", Color.white, ModSettings.InvertYaw.Value, (v) =>
            {
                ModSettings.InvertYaw.Value = v;
                ModSettings.Save();
            });

            trk.CreateBool("Inverter pitch", Color.white, ModSettings.InvertPitch.Value, (v) =>
            {
                ModSettings.InvertPitch.Value = v;
                ModSettings.Save();
            });

            trk.CreateBool("Inverter roll", Color.white, ModSettings.InvertRoll.Value, (v) =>
            {
                ModSettings.InvertRoll.Value = v;
                ModSettings.Save();
            });

            // ---------- Hand Tracking (experimental) ----------
            Page hand = root.CreatePage("Hand Tracking (experimental)", Color.red, 0, true);

            _handOn = B(hand.CreateBool("Ativo (tecla F7)", Color.white, false, (v) =>
            {
                if (_syncing) return;
                Core.SetHands(v);
            }));

            hand.CreateBool("Dedos imitam minha mao", Color.white, ModSettings.FingerMirror.Value, (v) =>
            {
                ModSettings.FingerMirror.Value = v;
                ModSettings.Save();
            });
            hand.CreateBool("Espelhar imagem da camera", Color.white, ModSettings.HandMirror.Value, (v) =>
            {
                ModSettings.HandMirror.Value = v;
                ModSettings.Save();
            });

            hand.CreateBool("Trocar mao esquerda/direita", Color.white, ModSettings.HandSwap.Value, (v) =>
            {
                ModSettings.HandSwap.Value = v;
                ModSettings.Save();
            });

            hand.CreateEnum("Ponteiro com o indicador", Color.white, ModSettings.GetPointerMode(), (value) =>
            {
                ModSettings.SetPointerMode((HandPointerMode)(object)value);
            });

            hand.CreateFloat("Sensibilidade do ponteiro", Color.white, ModSettings.HandPointerSens.Value, 0.1f, 0.1f, 5f, (v) =>
            {
                ModSettings.HandPointerSens.Value = R(v, 0.05f);
                ModSettings.Save();
            });

            hand.CreateFloat("Tempo para ativar um gesto (ms)", Color.white, ModSettings.HandStableMs.Value, 10f, 40f, 400f, (v) =>
            {
                ModSettings.HandStableMs.Value = R(v, 10f);
                ModSettings.Save();
            });

            hand.CreateFloat("Tempo para 'manter' (ms)", Color.white, ModSettings.HandHoldMs.Value, 50f, 200f, 2000f, (v) =>
            {
                ModSettings.HandHoldMs.Value = R(v, 50f);
                ModSettings.Save();
            });

            hand.CreateFloat("Janela do gesto duplo (ms)", Color.white, ModSettings.HandDoubleMs.Value, 50f, 200f, 1500f, (v) =>
            {
                ModSettings.HandDoubleMs.Value = R(v, 50f);
                ModSettings.Save();
            });

            hand.CreateBool("Log detalhado [Hand]", Color.white, ModSettings.HandLogVerbose.Value, (v) =>
            {
                ModSettings.HandLogVerbose.Value = v;
                HandLog.Verbose = v;
                ModSettings.Save();
            });

            hand.CreateFunction("Recarregar gestos (hand_gestures.cfg)", Color.yellow, () => Core.ReloadHandGestures());
            hand.CreateFunction("Recriar arquivo de gestos padrao", Color.yellow, () => Core.RecreateHandGestures());
            _stHand = hand.CreateFunction("Estado: desligado", Color.gray, () => { });

            // ---------- Status ----------
            Page status = root.CreatePage("Status", Color.gray, 0, true);
            _stSignal = status.CreateFunction("Sinal: -", Color.white, () => { });
            _stRate = status.CreateFunction("Pacotes/s: -", Color.white, () => { });
            _stFormat = status.CreateFunction("Formato: -", Color.white, () => { });
            _stLoss = status.CreateFunction("Perdidos: -", Color.white, () => { });
            _stPose = status.CreateFunction("Pose: -", Color.white, () => { });
        }

        public static void UpdateStatus(bool signal, double pps, ReceiverStats st, float yaw, float pitch, float roll)
        {
            if (_stSignal == null) return;

            _stSignal.ElementName = "Sinal: " + (signal ? "ativo" : "sem sinal");
            _stRate.ElementName = "Pacotes/s: " + pps.ToString("F0") + " (intervalo medio " + st.AvgGapMs.ToString("F1") + " ms)";
            _stFormat.ElementName = "Formato: " + st.Format;
            _stLoss.ElementName = "Perdidos: " + st.Lost + " | atrasados: " + st.OutOfOrder + " | invalidos: " + st.Invalid;
            if (_stHand != null) _stHand.ElementName = "Estado: " + Core.HandsStatus;
            _stPose.ElementName = "Pose: yaw " + yaw.ToString("F0") + " pitch " + pitch.ToString("F0") + " roll " + roll.ToString("F0");
        }
    }
}
