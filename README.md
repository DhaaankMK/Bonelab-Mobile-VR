<div align="center">

# 🥽 BonelabMobileVR (BMVR)

**Jogue BONELAB em VR mobile usando seu PC, FlatPlayer e seu celular.**

![Version](https://img.shields.io/badge/version-v1.0.0-00e5ff?style=for-the-badge)
![Platform](https://img.shields.io/badge/platform-PC%20%7C%20Android-111827?style=for-the-badge)
![Author](https://img.shields.io/badge/by-DhaaankMK-00e5ff?style=for-the-badge)

</div>

---

## ⚡ Instalação Rápida (Comece por aqui!)

Para usar o **BonelabMobileVR**, você precisa de 3 peças: o **Sunshine** (PC), o **Moonlight** (Celular) e o pacote do **Release** deste repositório.

### 1. Instale o Sunshine (no PC)
* Baixe a versão mais recente aqui: **[Sunshine Releases (GitHub)](https://github.com/LizardByte/Sunshine/releases)**
* Instale, abra o painel do Sunshine no navegador e configure seu usuário/senha.
* Deixe o serviço aberto em **1080p**.

### 2. Instale o Moonlight (no Celular)
* Baixe diretamente na **Google Play Store** (pesquise por **Moonlight Game Streaming**).
* Conecte o celular no **mesmo Wi-Fi** do PC e faça o pareamento com o código PIN que aparecer na tela.
* **Dica de ouro (sem barras pretas em telas 20:9):** nas configurações do Moonlight, defina a **Resolução para `1080p`** (evite resolução nativa esticada como `2392x1080`) e ative **Esticar vídeo para tela cheia** (*Stretch video to full screen*).

### 3. Baixe o Release (V1.0.0)
No arquivo `.zip` do nosso Release você encontrará:
* **`Mods/`** → contém o arquivo `BonelabMobileVR.dll` (copie para a pasta `Mods` do seu **BONELAB**).
* **`Mobile/`** → contém o nosso `.apk` do aplicativo **BonelabMobileVR** *(opcional — instale no Android se quiser usar o giroscópio do celular para virar a cabeça)*.

---

## 📖 Sobre o Projeto

O **BonelabMobileVR (BMVR)** é um mod desenvolvido por **DhaaankMK** baseado no **FlatPlayer** que transforma qualquer headset mobile (como **Shinecon G10**, **Google Cardboard** e similares) em uma experiência VR estereoscópica para **BONELAB**.

Em vez de exigir um headset VR dedicado, o PC renderiza o jogo e transmite a imagem com baixa latência para o celular via **Sunshine + Moonlight**, enquanto o aplicativo companheiro (opcional) envia dados do giroscópio para controlar a câmera com a cabeça.

### ✨ O que o mod oferece
* Renderização **Side-by-Side (SBS)** com distorção e máscara de lente ajustáveis em tempo real.
* Suporte a **controle pelo mouse**, **Head Tracking** (via giroscópio do app Android) e **Modo Híbrido** (`F10`).
* Reconexão simplificada do aplicativo mobile com o PC.
* 🧪 **Hand Tracking (EXPERIMENTAL)**: os dedos do personagem imitam os seus (`F7`).

---

## 📋 Requisitos

### PC
* **BONELAB**
* **MelonLoader**
* **BoneLib**
* **FlatPlayer**
* **Sunshine**

### Celular (Android)
* **Moonlight** (Google Play Store)
* **APK BonelabMobileVR** *(incluído na pasta `Mobile/` do Release — opcional)*

---

## 🎮 Controles

| Tecla | Função |
| :---: | :--- |
| **`F7`** | 🧪 *(Experimental)* Liga/desliga o **Hand Tracking** |
| **`F8`** | Centraliza a câmera |
| **`F9`** | Alterna entre controle pelo **Mouse** e **Head Tracking (VR)** (o Head Tracking já começa ligado) |
| **`F10`** | *(Experimental)* Ativa o **Modo Híbrido** (mouse + movimento da cabeça juntos) |

---

## 🧪 Hand Tracking (EXPERIMENTAL)

> [!WARNING]
> O Hand Tracking é **experimental**: pode falhar, reconhecer gestos errados ou não funcionar em todos os aparelhos.

1. No app, ligue o envio das mãos na aba **Mãos** e permita o uso da câmera.
2. No jogo, aperte **`F7`** (aperte de novo para desligar).
3. Deixe a mão inteira visível para a câmera, com boa iluminação.

Ele imita os **dedos**, não a posição da mão. Alguns gestos também acionam teclas e cliques do mouse.

---

## 🔍 Preset Recomendado de Lentes (Shinecon G10 / Referência)

No menu **Lentes (ajuste fino)** dentro do jogo:

| Configuração | Valor |
| :--- | :---: |
| **FOV vertical** (0 = do jogo) | `90` |
| **Distância tela-lente (mm)** | `60` |
| **Área visível da lente (%)** | `100` |
| **Centro da lente: horizontal** | `0.1` |
| **Centro da lente: vertical** | `-0.02` |
| **Margem lateral externa** | `0.02` |
| **Separação no centro** | `0` |
| **Escala da janela (%)** | `100` |
| **Margem vertical (%)** | `2.5` |
| **Intensidade da máscara** | `1.5` |

---

## ⚠️ Notas e Dicas

* **Downloads automáticos no Fusion:** Se o seu jogo começar a baixar muitos mods sozinho e encher o SSD, vá em `Fusion -> Settings -> Downloading`, desmarque **Download Spawnables**, deixe **Keep Downloaded Mods** desmarcado e reduza os limites de `Max File Size` e `Max Level Size`.
* **Mapas escuros:** Alguns cenários ficam mais escuros na tela do celular do que no monitor — aumente o brilho do celular e desative filtros de modo noturno.
* **App não encontra o PC:** confira se os dois estão na mesma rede e permita o **BONELAB** no Firewall do Windows (rede privada).

---

## 🔒 Licença (DUMP-L)

Este projeto é **protegido pela DhaaankMK Proprietary License (DUMP-L)**. Ele **não é open source**: o código fica visível **apenas para análise**.

| ✅ Você pode | ❌ Você não pode |
| :--- | :--- |
| Ler e analisar o código | Modificar ou criar versões derivadas |
| Baixar e usar o mod e o app para uso pessoal | Reivindicar como seu ou republicar em outro nome |
| | Remover os créditos |
| | Vender ou monetizar |

Leia os termos completos no arquivo [LICENSE](LICENSE). © 2026 DhaaankMK. Todos os direitos reservados.

---

<div align="center">

Desenvolvido por **DhaaankMK** • Baseado no mod **FlatPlayer**

</div>
