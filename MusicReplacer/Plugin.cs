using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NineSolsMusicReplacer;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log;
    private Harmony _harmony;
    private float _lastGameVolume = -1f;

    private void Awake()
    {
        Log = Logger;
        Loc.Detect(out string languageSource);
        Log.LogInfo($"[MGR] {MyPluginInfo.PLUGIN_NAME} v{MyPluginInfo.PLUGIN_VERSION} starting (Configuration Manager language: {Loc.Code}, {languageSource})");

        ModConfig.Init(Config);
        PackLoader.LoadAll(Config, Logger);
        // Pack Enabled/Priority toggles take effect on the next BGM event without a restart.
        Config.SettingChanged += PackLoader.OnSettingChanged;
        Config.ConfigReloaded += PackLoader.OnConfigReloaded;
        MusicPlayer.Create(Logger);

        _harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
        _harmony.PatchAll(typeof(Plugin).Assembly);
        SceneManager.sceneUnloaded += OnSceneUnloaded;

        Log.LogInfo($"[MGR] Ready. Enabled={ModConfig.Enabled.Value} Streaming={ModConfig.Streaming.Value} " +
                    $"Volume={ModConfig.Volume.Value:F2} VocalLayer={ModConfig.VocalLayer.Value} ObserverLog={ModConfig.ObserverLog.Value}");
    }

    private void OnSceneUnloaded(Scene scene)
    {
        // Fade out instead of cutting the music abruptly. The game unloads the boss scene BEFORE
        // its own StopSound(fade 1.5s) / AmbienceTrack.OnDestroy arrive, so this is where the
        // exit / death / restart fade has to start. The player object is DontDestroyOnLoad and the
        // fade is sample-driven in the audio thread, so it keeps running through scene loading.
        float fade = Mathf.Clamp(ModConfig.FadeOutSeconds.Value, 0.05f, 5f);
        MusicPlayer.Instance?.Stop(fade, $"scene unloaded '{scene.name}'");
        PatchLogic.ResetScene();
    }

    private void Update()
    {
        if (MusicPlayer.Instance == null) return;
        // Game music volume = Master slider * BGM slider (both 0..10 in the game, 0..1 here).
        float gv = PatchLogic.GameMusicVolume;
        MusicPlayer.Instance.SetGameVolume(gv);
        if (ModConfig.ObserverLog.Value && Mathf.Abs(gv - _lastGameVolume) > 0.001f)
        {
            _lastGameVolume = gv;
            Log.LogInfo($"[MGR][Obs] Game music volume = {gv:F3} (master {PatchLogic.GameMasterVolume:F2} x bgm {PatchLogic.GameBgmVolume:F2})");
        }
    }

    private void OnDestroy()
    {
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        Config.SettingChanged -= PackLoader.OnSettingChanged;
        Config.ConfigReloaded -= PackLoader.OnConfigReloaded;
        MusicPlayer.Instance?.StopImmediate("plugin destroyed");
        _harmony?.UnpatchSelf();
    }
}
