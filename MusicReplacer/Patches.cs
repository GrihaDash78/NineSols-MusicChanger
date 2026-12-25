using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NineSolsMusicReplacer;

/// <summary>Harmony patches: intercept Wwise BGM events and observe the audio flow.</summary>
internal static class PatchLogic
{
    private const uint FakeIdPrefix = 0x4D470000u; // "MG"
    private const uint FakeIdMask = 0xFFFF0000u;
    private static int _seq;

    private static readonly FieldInfo AmbienceTrackPlayId =
        AccessTools.Field(typeof(AmbienceTrack), "_playID");

    private static readonly Dictionary<string, float> _lastParams = new Dictionary<string, float>(StringComparer.Ordinal);

    // ---- ObserverLog repeat suppression ----
    // Some modded bosses (e.g. EigongPrime in phase 3) re-post the same ambience/BGM state every
    // frame (PlayAmbience -> SetBGMState -> PlaySound 'BGM_Volume_AMB_Done' ...). Writing the same
    // observer lines to the BepInEx log dozens of times per second is pure overhead on the game
    // thread (log file I/O + stack traces), so identical consecutive entries on a channel are
    // logged once, then suppressed for a few seconds with a summary line.
    private const uint ObsRepeatWindowMs = 3000;

    private sealed class ObsState
    {
        public string Key;
        public uint LastLogged;
        public int Suppressed;
    }

    private static readonly object _obsGate = new object();
    private static readonly Dictionary<string, ObsState> _obsStates = new Dictionary<string, ObsState>(StringComparer.Ordinal);

    internal static SoundManager SoundManagerInstance;

    // Game volume sliders (Settings > Audio): 0..10 -> 0..1 (GamePreferenceManager divides by 10).
    internal static float GameMasterVolume = 1f;
    internal static float GameBgmVolume = 1f;
    internal static float GameMusicVolume => Mathf.Clamp01(GameMasterVolume * GameBgmVolume);

    internal static void OnSetMasterVolume(int value)
    {
        float v = Mathf.Clamp01(value / 10f);
        if (Mathf.Abs(v - GameMasterVolume) > 0.0005f)
        {
            GameMasterVolume = v;
            if (ModConfig.ObserverLog.Value) Log.LogInfo($"[MGR][Obs] Game Master volume = {GameMasterVolume:F2}");
        }
    }

    internal static void OnSetBgmVolume(int value)
    {
        float v = Mathf.Clamp01(value / 10f);
        if (Mathf.Abs(v - GameBgmVolume) > 0.0005f)
        {
            GameBgmVolume = v;
            if (ModConfig.ObserverLog.Value) Log.LogInfo($"[MGR][Obs] Game BGM volume = {GameBgmVolume:F2}");
        }
    }

    private static ManualLogSource Log => Plugin.Log;

    internal static bool IsFakeId(uint playId) => (playId & FakeIdMask) == FakeIdPrefix;

    internal static uint NextFakeId() => FakeIdPrefix | ((uint)Interlocked.Increment(ref _seq) & 0xFFFFu);

    internal static void ResetScene()
    {
        // nothing cached per-scene right now
    }

    // ------------------------------------------------------------ SoundManager.PlaySound

    internal static bool OnPlaySound(SoundManager sm, string soundName, GameObject emitter, ref uint __result)
    {
        SoundManagerInstance = sm;

        if (string.IsNullOrEmpty(soundName)) return true;

        // Pause menu: PauseUIPanel.showSFX/hideSFX post MenuPauseSFX/MenuResumeSFX, which in Wwise
        // pause all sounds except BGM/EnvirAMB/UI and lower the GamePlay bus by 10 dB for 1 s.
        // Our music lives outside Wwise, so mirror the GamePlay duck; the Wwise event still runs.
        if (soundName == "MenuPauseSFX" || soundName == "MenuResumeSFX")
        {
            bool paused = soundName == "MenuPauseSFX";
            if (ModConfig.ObserverLog.Value)
                Log.LogInfo($"[MGR][Obs] PlaySound '{soundName}' -> music {(paused ? "duck -10 dB" : "restore")} (Wwise event still plays)");
            MusicPlayer.Instance?.OnPauseMenu(paused);
            return true;
        }

        // Pause/resume events posted through PlaySound (in addition to PauseAllSound/ResumeAllSound methods).
        if (soundName == "General_SFX_PauseAll")
        {
            MusicPlayer.Instance?.Pause();
            return true;
        }
        if (soundName == "General_SFX_ResumeAll")
        {
            MusicPlayer.Instance?.Resume();
            return true;
        }

        bool obs = ModConfig.ObserverLog.Value;
        bool mapped = PackLoader.Tracks.TryGetValue(soundName, out var track) && track != null;

        if (mapped)
        {
            if (ModConfig.Enabled.Value && MusicPlayer.Instance != null && MusicPlayer.Instance.PlayEvent(soundName, track))
            {
                __result = NextFakeId();
                if (obs)
                {
                    ObsLog("play", "replaced:" + soundName,
                        $"[MGR][Obs] PlaySound '{soundName}' -> REPLACED (fake playId=0x{__result:X8}, pack={track.PackId}) emitter='{EmitterName(emitter)}'",
                        withStack: true);
                }
                return false; // do not start the original Wwise event
            }

            if (obs)
            {
                string why = !ModConfig.Enabled.Value ? "Enabled = Disabled" : "replacement did not start";
                ObsLog("play", "mapped-original:" + soundName,
                    $"[MGR][Obs] PlaySound '{soundName}' -> original (mapped to '{track.Title}' in pack {track.PackId}, but not replaced: {why}) emitter='{EmitterName(emitter)}'",
                    withStack: true);
            }
            return true;
        }

        if (obs && (BossRegistry.IsKnown(soundName) || soundName.StartsWith("BGM_", StringComparison.Ordinal)))
        {
            ObsLog("play", "unmapped:" + soundName,
                $"[MGR][Obs] PlaySound '{soundName}' (not mapped, original) emitter='{EmitterName(emitter)}'",
                withStack: true);
        }
        return true;
    }

    internal static void OnPlaySoundPostfix(string soundName, uint __result, bool __runOriginal)
    {
        if (!__runOriginal || string.IsNullOrEmpty(soundName)) return;
        if (!ModConfig.ObserverLog.Value) return;
        if (soundName.StartsWith("BGM_", StringComparison.Ordinal))
        {
            ObsLog("playret", soundName, $"[MGR][Obs] PlaySound return '{soundName}' -> playId={__result}");
        }
    }

    // ------------------------------------------------------------ SoundManager.StopSound(uint, float)

    internal static bool OnStopSound(uint playID, float fadeTime)
    {
        if (!IsFakeId(playID)) return true;
        Log.LogInfo($"[MGR][Obs] StopSound(fake playId=0x{playID:X8}, fade={fadeTime:F2})");
        MusicPlayer.Instance?.Stop(fadeTime, "game StopSound");
        return false; // nothing to stop in Wwise
    }

    // ------------------------------------------------------------ SoundManager.PauseAllSound / ResumeAllSound

    internal static bool OnPauseAllSound()
    {
        Log.LogInfo("[MGR][Obs] PauseAllSound");
        MusicPlayer.Instance?.Pause();
        return true;
    }

    internal static bool OnResumeAllSound()
    {
        Log.LogInfo("[MGR][Obs] ResumeAllSound");
        MusicPlayer.Instance?.Resume();
        return true;
    }

    // ------------------------------------------------------------ SoundManager.SetGameParameter / SetState

    internal static bool OnSetGameParameter(string parameterName, float parameterValue)
    {
        if (!ModConfig.ObserverLog.Value) return true;
        if (parameterName == "PlayTimes") return true; // per-frame distance sorting spam
        if (!_lastParams.TryGetValue(parameterName, out var last) || Mathf.Abs(last - parameterValue) > 0.0005f)
        {
            _lastParams[parameterName] = parameterValue;
            Log.LogInfo($"[MGR][Obs] SetGameParameter '{parameterName}' = {parameterValue:F3}");
        }
        return true;
    }

    internal static bool OnSetState(string stateGroup, string state)
    {
        if (ModConfig.ObserverLog.Value)
            ObsLog("state", stateGroup + "=" + state, $"[MGR][Obs] SetState '{stateGroup}' -> '{state}'");
        return true;
    }

    // ------------------------------------------------------------ AmbienceManager

    internal static bool OnPlayAmbience(AmbienceManager.AmbienceType type, string ambience,
        AmbienceManager.BGMLayerState layerState, float delay, float fadeOutTime)
    {
        if (ModConfig.ObserverLog.Value)
        {
            string line = $"[MGR][Obs] PlayAmbience type={type} ambience='{ambience}' state={layerState} delay={delay:F2} fadeOutTime={fadeOutTime:F2}";
            ObsLog("amb", line, line);
        }
        return true;
    }

    internal static bool OnStopAmbience(AmbienceManager.AmbienceType type, float fadeOutTime)
    {
        if (ModConfig.ObserverLog.Value)
            ObsLog("stopamb", type + ":" + fadeOutTime, $"[MGR][Obs] StopAmbience type={type} fadeOutTime={fadeOutTime:F2}");
        return true;
    }

    internal static bool OnStopAllAMB()
    {
        if (ModConfig.ObserverLog.Value) ObsLog("stopallamb", "stopall", "[MGR][Obs] StopAllAMB");
        return true;
    }

    internal static bool OnSetBGMState(AmbienceManager.BGMLayerState bgmState)
    {
        if (ModConfig.ObserverLog.Value)
            ObsLog("bgmstate", bgmState.ToString(), $"[MGR][Obs] SetBGMState {bgmState}");
        return true;
    }

    // ------------------------------------------------------------ AmbienceTrack.OnDestroy

    internal static void OnAmbienceTrackDestroy(AmbienceTrack __instance)
    {
        if (AmbienceTrackPlayId == null) return;
        try
        {
            uint id = (uint)AmbienceTrackPlayId.GetValue(__instance);
            if (IsFakeId(id))
            {
                Log.LogInfo($"[MGR][Obs] AmbienceTrack.OnDestroy with fake playId=0x{id:X8}");
                MusicPlayer.Instance?.Stop(1.5f, "AmbienceTrack.OnDestroy");
            }
        }
        catch (Exception e)
        {
            Log.LogWarning($"[MGR] OnAmbienceTrackDestroy: {e.Message}");
        }
    }

    // ------------------------------------------------------------ helpers

    /// <summary>
    /// Writes one ObserverLog entry per channel, suppressing identical consecutive entries for
    /// <see cref="ObsRepeatWindowMs"/> ms. Returns true when the message was written. When a
    /// suppressed run ends (another entry arrives on the same channel), a short summary line is
    /// logged; if the same entry reappears after the window, it is logged again with a repeat count.
    /// </summary>
    private static bool ObsLog(string channel, string key, string message, bool withStack = false)
    {
        string suffix = null;
        string summary = null;
        lock (_obsGate)
        {
            if (!_obsStates.TryGetValue(channel, out var st))
            {
                st = new ObsState();
                _obsStates[channel] = st;
            }
            uint now = unchecked((uint)Environment.TickCount);
            if (st.Key != null && st.Key == key)
            {
                uint dt = unchecked(now - st.LastLogged);
                if (dt < ObsRepeatWindowMs)
                {
                    st.Suppressed++;
                    return false;
                }
                if (st.Suppressed > 0)
                {
                    suffix = string.Format(CultureInfo.InvariantCulture,
                        " (repeated {0} more time(s) in {1:F1}s; further repeats suppressed)", st.Suppressed, dt / 1000.0);
                }
                st.Suppressed = 0;
                st.LastLogged = now;
            }
            else
            {
                if (st.Key != null && st.Suppressed > 0)
                {
                    summary = string.Format(CultureInfo.InvariantCulture,
                        "[MGR][Obs] ({0}: previous entry repeated {1} more time(s), suppressed)", channel, st.Suppressed);
                }
                st.Key = key;
                st.LastLogged = now;
                st.Suppressed = 0;
            }
        }
        if (summary != null) Log.LogInfo(summary);
        Log.LogInfo(message + (suffix ?? ""));
        if (withStack) Log.LogInfo("[MGR][Obs]   stack: " + ShortStack());
        return true;
    }

    private static string EmitterName(GameObject emitter) => emitter == null ? "<null>" : emitter.name;

    private static string ShortStack(int frames = 6)
    {
        try
        {
            var st = new StackTrace(2, false);
            var fs = st.GetFrames();
            if (fs == null) return "";
            var parts = new List<string>();
            foreach (var f in fs)
            {
                var m = f.GetMethod();
                if (m == null) continue;
                var t = m.DeclaringType;
                if (t == null) continue;
                // keep game/plugin frames, skip BepInEx/Harmony/System frames
                var ns = t.Namespace ?? "";
                if (ns.StartsWith("System", StringComparison.Ordinal) || ns.StartsWith("HarmonyLib", StringComparison.Ordinal) ||
                    ns.StartsWith("BepInEx", StringComparison.Ordinal) || t.Name.Contains("Patch") && t.Assembly == typeof(PatchLogic).Assembly)
                    continue;
                parts.Add($"{t.Name}.{m.Name}");
                if (parts.Count >= frames) break;
            }
            return string.Join(" <- ", parts);
        }
        catch
        {
            return "";
        }
    }
}

[HarmonyPatch(typeof(SoundManager), nameof(SoundManager.PlaySound))]
internal static class Patch_SoundManager_PlaySound
{
    private static bool Prefix(SoundManager __instance, string soundName, GameObject soundEmitter, ref uint __result)
        => PatchLogic.OnPlaySound(__instance, soundName, soundEmitter, ref __result);

    private static void Postfix(string soundName, uint __result, bool __runOriginal)
        => PatchLogic.OnPlaySoundPostfix(soundName, __result, __runOriginal);
}

[HarmonyPatch(typeof(SoundManager), nameof(SoundManager.StopSound), new[] { typeof(uint), typeof(float) })]
internal static class Patch_SoundManager_StopSound
{
    private static bool Prefix(uint playID, float fadeTime) => PatchLogic.OnStopSound(playID, fadeTime);
}

[HarmonyPatch(typeof(SoundManager), nameof(SoundManager.PauseAllSound))]
internal static class Patch_SoundManager_PauseAllSound
{
    private static bool Prefix() => PatchLogic.OnPauseAllSound();
}

[HarmonyPatch(typeof(SoundManager), nameof(SoundManager.ResumeAllSound))]
internal static class Patch_SoundManager_ResumeAllSound
{
    private static bool Prefix() => PatchLogic.OnResumeAllSound();
}

[HarmonyPatch(typeof(SoundManager), nameof(SoundManager.SetGameParameter), new[] { typeof(string), typeof(float), typeof(GameObject) })]
internal static class Patch_SoundManager_SetGameParameter
{
    private static bool Prefix(string parameterName, float parameterValue) => PatchLogic.OnSetGameParameter(parameterName, parameterValue);
}

[HarmonyPatch(typeof(SoundManager), nameof(SoundManager.SetState))]
internal static class Patch_SoundManager_SetState
{
    private static bool Prefix(string stateGroup, string state) => PatchLogic.OnSetState(stateGroup, state);
}

[HarmonyPatch(typeof(AmbienceManager), nameof(AmbienceManager.PlayAmbience),
    new[] { typeof(AmbienceManager.AmbienceType), typeof(string), typeof(AmbienceManager.BGMLayerState), typeof(float), typeof(float) })]
internal static class Patch_AmbienceManager_PlayAmbience
{
    private static bool Prefix(AmbienceManager.AmbienceType type, string ambience, AmbienceManager.BGMLayerState layerState, float delay, float fadeOutTime)
        => PatchLogic.OnPlayAmbience(type, ambience, layerState, delay, fadeOutTime);
}

[HarmonyPatch(typeof(AmbienceManager), nameof(AmbienceManager.StopAmbience), new[] { typeof(AmbienceManager.AmbienceType), typeof(float) })]
internal static class Patch_AmbienceManager_StopAmbience
{
    private static bool Prefix(AmbienceManager.AmbienceType type, float fadeOutTime) => PatchLogic.OnStopAmbience(type, fadeOutTime);
}

[HarmonyPatch(typeof(AmbienceManager), nameof(AmbienceManager.StopAllAMB))]
internal static class Patch_AmbienceManager_StopAllAMB
{
    private static bool Prefix() => PatchLogic.OnStopAllAMB();
}

[HarmonyPatch(typeof(AmbienceManager), nameof(AmbienceManager.SetBGMState))]
internal static class Patch_AmbienceManager_SetBGMState
{
    private static bool Prefix(AmbienceManager.BGMLayerState bgmState) => PatchLogic.OnSetBGMState(bgmState);
}

[HarmonyPatch(typeof(AmbienceTrack), "OnDestroy")]
internal static class Patch_AmbienceTrack_OnDestroy
{
    private static void Prefix(AmbienceTrack __instance) => PatchLogic.OnAmbienceTrackDestroy(__instance);
}

// Volume sliders from the game's Settings > Audio menu. GamePreferenceManager calls these on load
// (InitApplySetting) and every time the slider moves. The game itself posts them as Wwise RTPCs
// ("Global_Game_Volume", "BGM_Volume"), which we cannot hear via Wwise, so we mirror them here.
[HarmonyPatch(typeof(GamePreferenceManager), "SetMasterVolume")]
internal static class Patch_GamePreferenceManager_SetMasterVolume
{
    private static void Prefix(int value) => PatchLogic.OnSetMasterVolume(value);
}

[HarmonyPatch(typeof(GamePreferenceManager), "SetBGMVolume")]
internal static class Patch_GamePreferenceManager_SetBGMVolume
{
    private static void Prefix(int value) => PatchLogic.OnSetBgmVolume(value);
}
