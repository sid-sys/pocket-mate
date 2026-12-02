using System;
using UnityEngine;
#if UNITY_ANDROID || UNITY_IOS
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using GoogleMobileAds.Ump.Api;
#endif

namespace PocketChess
{
    // Google AdMob: bottom banner, interstitial between levels, rewarded ad for a free hint.
    // In the Unity editor and in Development builds Google TEST ads are used (safe for your account).
    // Release builds use your real ad units.
    // Before any ad, Google's consent popup (UMP) is shown where the law asks for it (Europe, UK, ...).
    // The popup text is made in AdMob > Privacy & messaging.
    public static class Ads
    {
        // ---- your real ad units (Android) ----
        public const string AndroidAppId = "ca-app-pub-2778983812131153~3198259304";
#if UNITY_IOS
        // ---- your real ad units (iOS) ----
        public const string IosAppId = "ca-app-pub-2778983812131153~6237960382";
        const string LiveBanner = "ca-app-pub-2778983812131153/9794062017";
        const string LiveInterstitial = "ca-app-pub-2778983812131153/4541735338";
        const string LiveRewarded = "ca-app-pub-2778983812131153/1724000306";

        // ---- Google public test units (iOS) ----
        const string TestBanner = "ca-app-pub-3940256099942544/2934735716";
        const string TestInterstitial = "ca-app-pub-3940256099942544/4411468910";
        const string TestRewarded = "ca-app-pub-3940256099942544/1712485313";
#else
        const string LiveBanner = "ca-app-pub-2778983812131153/4193530795";
        const string LiveInterstitial = "ca-app-pub-2778983812131153/6267275776";
        const string LiveRewarded = "ca-app-pub-2778983812131153/4184037914";

        // ---- Google public test units ----
        const string TestBanner = "ca-app-pub-3940256099942544/6300978111";
        const string TestInterstitial = "ca-app-pub-3940256099942544/1033173712";
        const string TestRewarded = "ca-app-pub-3940256099942544/5224354917";
#endif

        // Show an interstitial after this many finished levels (and not more often than MinSeconds).
        const int LevelsPerInterstitial = 3;
        const float MinSeconds = 60f;

        static bool UseTest { get { return Application.isEditor || Debug.isDebugBuild; } }
        static string BannerId { get { return UseTest ? TestBanner : LiveBanner; } }
        static string InterId { get { return UseTest ? TestInterstitial : LiveInterstitial; } }
        static string RewardId { get { return UseTest ? TestRewarded : LiveRewarded; } }

        static int levelsSinceAd;
        static float lastInterstitialTime = -999f;

#if UNITY_ANDROID || UNITY_IOS
        static bool started, adsStarted, askingConsent;
        static bool bannerWanted = true;
        static BannerView banner;
        static InterstitialAd interstitial;
        static RewardedAd rewarded;

        public static bool RewardedReady
        {
            get
            {
#if UNITY_EDITOR
                return true;
#else
                return rewarded != null && rewarded.CanShowAd();
#endif
            }
        }

        // To see the popup outside Europe in a Development build: put your phone's test id here
        // (Android log line "addTestDeviceHashedId"). Release builds ignore it.
        const string ConsentTestDevice = "";

        public static void Init()
        {
            if (started) return;
            started = true;
#if !UNITY_EDITOR
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            MobileAdsEventExecutor.Initialize();
#if UNITY_IOS
            AskTrackingThenConsent(); // iPhone: first the "Allow tracking?" question, then the consent popup and ads
#else
            AskConsent();
#endif
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int PM_TrackingStatus();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void PM_RequestTracking();

        static void AskTrackingThenConsent()
        {
            var go = new GameObject("TrackingWaiter");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<TrackingWaiter>();
        }

        // Waits until the app is on screen, asks once, then goes on when the player has answered.
        sealed class TrackingWaiter : MonoBehaviour
        {
            float wait = 1.5f;
            bool asked;

            void Update()
            {
                wait -= Time.unscaledDeltaTime;
                if (wait > 0f) return;
                if (!asked)
                {
                    asked = true;
                    if (PM_TrackingStatus() == 0) PM_RequestTracking();
                }
                if (PM_TrackingStatus() != 0 || wait < -120f)
                {
                    AskConsent();
                    Destroy(gameObject);
                }
            }
        }
#endif

        // Checks consent, shows the popup if one is needed, then starts the ads.
        static void AskConsent()
        {
            if (askingConsent) return;
            askingConsent = true;
            var request = new ConsentRequestParameters();
            if (Debug.isDebugBuild && ConsentTestDevice.Length > 0)
                request.ConsentDebugSettings = new ConsentDebugSettings
                {
                    DebugGeography = DebugGeography.EEA,
                    TestDeviceHashedIds = new System.Collections.Generic.List<string> { ConsentTestDevice }
                };
            ConsentInformation.Update(request, updateError => MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                if (updateError != null)
                {
                    Debug.LogWarning("Consent check failed: " + updateError.Message);
                    askingConsent = false;
                    StartAds();
                    return;
                }
                ConsentForm.LoadAndShowConsentFormIfRequired(formError => MobileAdsEventExecutor.ExecuteInUpdate(() =>
                {
                    if (formError != null) Debug.LogWarning("Consent popup failed: " + formError.Message);
                    askingConsent = false;
                    StartAds();
                }));
            }));
            StartAds(); // the answer from an earlier run is enough to start at once
        }

        // Ads are loaded only when Google says they may be requested.
        static void StartAds()
        {
            if (adsStarted || !ConsentInformation.CanRequestAds()) return;
            adsStarted = true;
            MobileAds.Initialize(status => LoadAll());
        }

        static void LoadAll()
        {
            if (!Iap.Owned) { ShowBanner(); LoadInterstitial(); }
            LoadRewarded();
        }

        // Settings shows a "Privacy Choices" button only where Google requires one.
        public static bool PrivacyButtonNeeded
        {
            get
            {
#if UNITY_EDITOR
                return false;
#else
                return ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;
#endif
            }
        }

        // Lets the player change the consent answer.
        public static void ShowPrivacyChoices(Action onFail)
        {
            ConsentForm.ShowPrivacyOptionsForm(error => MobileAdsEventExecutor.ExecuteInUpdate(() =>
            {
                if (error != null) { onFail(); return; }
                if (adsStarted) LoadAll(); // drop ads loaded under the old answer
                else StartAds();
            }));
        }

        static void ShowBanner()
        {
            if (banner != null) banner.Destroy();
            banner = new BannerView(BannerId, AdSize.Banner, AdPosition.Bottom);
            banner.LoadAd(new AdRequest());
            if (!bannerWanted) banner.Hide();
        }

        // "Remove Ads" bought: no banner and no between-level ads. Rewarded ads stay (the player asks for them).
        public static void RemoveAds()
        {
            if (banner != null) { banner.Destroy(); banner = null; }
            if (interstitial != null) { interstitial.Destroy(); interstitial = null; }
        }

        // Banner shows only during gameplay (hidden while the level menu is open).
        public static void SetBannerVisible(bool on)
        {
            bannerWanted = on;
            if (banner == null) return;
            if (on) banner.Show(); else banner.Hide();
        }

        static void LoadInterstitial()
        {
            if (interstitial != null) { interstitial.Destroy(); interstitial = null; }
            InterstitialAd.Load(InterId, new AdRequest(), (ad, error) =>
            {
                if (error != null || ad == null || Iap.Owned) return;
                interstitial = ad;
            });
        }

        static void LoadRewarded()
        {
            if (rewarded != null) { rewarded.Destroy(); rewarded = null; }
            RewardedAd.Load(RewardId, new AdRequest(), (ad, error) =>
            {
                if (error != null || ad == null) return;
                rewarded = ad;
            });
        }

        // Call when a level is finished. Runs "next" after the ad closes (or at once when no ad is shown).
        public static void LevelFinished(Action next)
        {
#if !UNITY_EDITOR
            if (!adsStarted) AskConsent(); // the first check failed (no internet): try again
#endif
            if (Iap.Owned) { next(); return; }
            levelsSinceAd++;
            bool due = levelsSinceAd >= LevelsPerInterstitial && Time.realtimeSinceStartup - lastInterstitialTime > MinSeconds;
#if !UNITY_EDITOR
            if (due && interstitial != null && interstitial.CanShowAd())
            {
                var ad = interstitial;
                interstitial = null;
                levelsSinceAd = 0;
                lastInterstitialTime = Time.realtimeSinceStartup;
                ad.OnAdFullScreenContentClosed += () => { LoadInterstitial(); next(); };
                ad.OnAdFullScreenContentFailed += e => { LoadInterstitial(); next(); };
                ad.Show();
                return;
            }
#endif
            next();
        }

        // Shows a rewarded ad. onReward runs only if the player watched it.
        public static void ShowRewarded(Action onReward, Action onFail)
        {
#if UNITY_EDITOR
            onReward();
#else
            if (!adsStarted) { AskConsent(); onFail(); return; }
            if (rewarded == null || !rewarded.CanShowAd()) { LoadRewarded(); onFail(); return; }
            var ad = rewarded;
            rewarded = null;
            bool earned = false;
            ad.OnAdFullScreenContentClosed += () =>
            {
                LoadRewarded();
                if (earned) onReward(); else onFail();
            };
            ad.OnAdFullScreenContentFailed += e => { LoadRewarded(); onFail(); };
            ad.Show(r => { earned = true; });
#endif
        }
#else
        public static bool RewardedReady { get { return true; } }
        public static void Init() { }
        public static void RemoveAds() { }
        public static void SetBannerVisible(bool on) { }
        public static bool PrivacyButtonNeeded { get { return false; } }
        public static void ShowPrivacyChoices(Action onFail) { }
        public static void LevelFinished(Action next) { next(); }
        public static void ShowRewarded(Action onReward, Action onFail) { onReward(); }
#endif
    }
}
