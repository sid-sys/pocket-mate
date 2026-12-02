# Pocket Mate: Chess Puzzles

Small chess puzzles for phones. Find the checkmate. Made with Unity 6000.6.0f1 (URP 2D). By Tetra Developers.

- Package / bundle ID: `com.tetradevelopers.pocketmate`
- Privacy policy: https://sid-sys.github.io/pocket-mate/privacy.html (all Tetra Developers privacy pages live in the sid-sys.github.io repo, not here)
- iOS build: Actions > **iOS build** > Run workflow (`.github/workflows/ios.yml`)

## What is NOT in this repo (and how to get it back)

This repo keeps only what the iOS build needs. Big files and paid packages are left out.

1. **Feel** (paid, More Mountains) - `Assets/Feel/`, 429 MB.
   Get it: Unity Asset Store, search "Feel" by More Mountains > Add to My Assets > in Unity: Window > Package Manager > My Assets > Feel > Download > Import. Put it in `Assets/Feel`.
   Without it the game still works: the cloud build uses plain Unity audio (file `Assets/csc.rsp` with `-define:PM_NO_FEEL`, made by the workflow). Only the fine vibration of Nice Vibrations is missing.
2. **Sound Lab audio** - `Assets/Resources/AudioLab/`, 294 clips, 15 MB. It is only for the hidden test page.
   Get it: from the "Ultimate Casual Game SFX and Music Pack" unitypackage (Assets > Import Package > Custom Package), copy the clips into `Assets/Resources/AudioLab/`.
3. **Art sources and store pictures** - `art/`, `Store/` (67 MB each). Not needed to build.
4. **Signing keys and passwords** - never in Git (`Keystore/`, `Keystores/`, `AppleCert/`).

DOTween (free) is in `Assets/Plugins/Demigiant`. If Unity asks, run Tools > Demigiant > DOTween Utility Panel > Setup.

## iOS build: one-time setup

1. App Store Connect: My Apps > + > New App, bundle ID `com.tetradevelopers.pocketmate`.
2. Repo secrets (Settings > Secrets and variables > Actions):
   `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`, `APPLE_API_KEY_ID`, `APPLE_API_ISSUER_ID`, `APPLE_API_KEY_P8`, `APPLE_TEAM_ID`.
3. Unity Personal license for the cloud: see https://game.ci/docs/github/activation
4. Run the workflow. Build numbers go up by 5 (6, 11, 16, ...).

The Apple builds use Xcode 26 or newer (`macos-26` runner). The log shows the real Xcode version.
