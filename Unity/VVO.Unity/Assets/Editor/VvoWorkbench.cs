using System.IO;
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using VVO.Core;

namespace VVO.Editor
{
    // Development workbench. Real-time articulation will be added after core validation.
    public sealed class VvoWorkbench : EditorWindow
    {
        private AudioClip clip;
        private string previewAssetPath;
        private AhSettings settings = new AhSettings();
        private string message = "Synthetic /a/ candidate. Fixed tube; no room acoustics. Not a validated voice.";
        private static string OutputDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../artifacts/audio"));

        [MenuItem("VVO/Audio Workbench")]
        public static void Open()
        {
            var window = GetWindow<VvoWorkbench>("VVO Workbench");
            window.minSize = new Vector2(460, 550);
        }

        private void OnEnable()
        {
            // Unity's inline serializer may materialize a null nested object after a domain reload.
            // The version marker is authoritative so a v1 session stays v1.
            if (settings == null) settings = new AhSettings();
            if (settings.Model != "vvo-ah-tube-v2") settings.Motion = null;
            if (settings.Model != "vvo-ah-tube-v3" && settings.Model != "vvo-ah-tube-v4") settings.Pressure = null;
            if (settings.Model != "vvo-ah-tube-v4") settings.Acoustics = null;
        }

        private void OnGUI()
        {
            GUILayout.Label("VVO Engine / Ah Source Comparison", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(message, MessageType.Info);
            GUILayout.Label("Source presets", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("V1: Original")) SetSource(0);
            if (GUILayout.Button("V2: Envelope")) SetSource(1);
            if (GUILayout.Button("+ Variation")) SetSource(2);
            if (GUILayout.Button("+ Breath")) SetSource(3);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("V3: Pressure / no return")) SetPressure(false);
            if (GUILayout.Button("V3: Pressure / coupled")) SetPressure(true);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("V4: Damped")) SetAcoustics(0);
            if (GUILayout.Button("V4: Lips")) SetAcoustics(1);
            if (GUILayout.Button("V4: Wall")) SetAcoustics(2);
            if (GUILayout.Button("V4: Lip leak")) SetAcoustics(3);
            EditorGUILayout.EndHorizontal();
            GUILayout.Label(settings.Pressure != null ?
                $"Active: {(settings.Acoustics == null ? "V3" : "V4")} / {settings.Pressure.SubglottalPa:G} Pa / return {(settings.Pressure.CoupleReturningPressure ? "on" : "off")}" :
                settings.Motion == null ? "Active: V1 original" :
                $"Active: V2 / drift {settings.Motion.PitchDrift:P1} / breath {settings.Motion.Breath:G3}");
            EditorGUI.BeginChangeCheck();
            float pitch = EditorGUILayout.Slider("Pitch (Hz)", (float)settings.PitchHz, 80, 300);
            if (EditorGUI.EndChangeCheck()) settings.PitchHz = pitch;
            EditorGUI.BeginChangeCheck();
            float openQuotient = EditorGUILayout.Slider("Open quotient", (float)settings.OpenQuotient, 0.4f, 0.85f);
            if (EditorGUI.EndChangeCheck()) settings.OpenQuotient = Math.Max(0.4, Math.Min(0.85, openQuotient));
            if (settings.Motion != null)
            {
                var motion = settings.Motion;
                EditorGUI.BeginChangeCheck();
                float breath = EditorGUILayout.Slider("Breath", (float)motion.Breath, 0, 0.08f);
                if (EditorGUI.EndChangeCheck()) motion.Breath = Math.Min(0.08, breath);
                GUILayout.Label($"Attack {motion.AttackSeconds:G3}s / release {motion.ReleaseSeconds:G3}s / jitter {motion.Jitter:P1}");
            }
            if (settings.Pressure != null)
            {
                var p = settings.Pressure;
                EditorGUI.BeginChangeCheck();
                float pressure = EditorGUILayout.Slider("Pressure (Pa)", (float)p.SubglottalPa, 0, 2000);
                if (EditorGUI.EndChangeCheck()) p.SubglottalPa = pressure;
                GUILayout.Label($"Max opening {p.MaxAreaCm2:G3} cm2 / prescribed opening cycle");
            }
            if (settings.Acoustics != null)
                GUILayout.Label($"Gain {settings.PropagationGain:G4} / lip R {settings.LipReflection:G3} / memory {settings.Acoustics.LipMemory:G3} / wall {settings.Acoustics.WallMix:G3}");
            GUILayout.Label($"24 sections / 17.15 cm / 48 kHz / {settings.Seconds:G} seconds");
            GUILayout.Label($"Source and voice: separate peak normalization ({settings.Peak:G3}).");
            if (GUILayout.Button("Play Ah (dry)")) Run(() => Play(AhVoice.Render(settings).Dry));
            if (GUILayout.Button("Play source only (radiated)")) Run(() => Play(AhVoice.Render(settings).Source));
            if (GUILayout.Button("Stop preview")) Run(Stop);
            if (GUILayout.Button("Export Ah WAVs + settings")) Run(() =>
            {
                string stem = settings.Acoustics != null ? "unity-ah-v4" : settings.Pressure != null ? "unity-ah-v3" : settings.Motion == null ? "unity-ah" : "unity-ah-v2";
                AhVoice.Export(OutputDirectory, stem, settings);
                message = "Saved " + stem + "-dry.wav, source WAV and settings in: " + OutputDirectory;
            });
            if (GUILayout.Button("Load Ah settings JSON"))
            {
                string path = EditorUtility.OpenFilePanel("Load Ah settings", OutputDirectory, "json");
                if (!string.IsNullOrEmpty(path)) Run(() => { settings = AhSettings.FromJson(File.ReadAllText(path));
                    message = "Loaded: " + path; });
            }
            if (GUILayout.Button("Reset Ah preset (160 Hz)")) settings = new AhSettings();
            GUILayout.Space(12);
            GUILayout.Label("Output diagnostic", EditorStyles.boldLabel);
            GUILayout.Label("220 Hz / 48 kHz / mono / 2 seconds / peak -20 dBFS");
            if (GUILayout.Button("Play diagnostic tone")) Run(() => Play(DiagnosticTone.Generate()));
            if (GUILayout.Button("Export diagnostic WAV"))
            {
                string path = EditorUtility.SaveFilePanel("Export diagnostic", "", "diagnostic-220hz", "wav");
                if (!string.IsNullOrEmpty(path))
                {
                    WaveFile.WriteMono16(path, DiagnosticTone.Generate(), 48000);
                    message = "Saved: " + path;
                }
            }
        }

        private void SetSource(int stage)
        {
            Stop();
            if (settings.Acoustics != null) { settings.PropagationGain = 0.998; settings.LipReflection = -0.85; }
            settings.Model = stage == 0 ? "vvo-ah-tube-v1" : "vvo-ah-tube-v2";
            settings.Motion = stage == 0 ? null : VoiceMotion.Preset(stage);
            settings.Pressure = null;
            settings.Acoustics = null;
            message = "Source preset changed. Pitch and tract retained; play Ah to compare.";
        }

        private void SetPressure(bool coupled)
        {
            Stop();
            settings.PropagationGain = 0.998;
            settings.LipReflection = -0.85;
            settings.Model = "vvo-ah-tube-v3";
            settings.Motion = null;
            settings.Pressure = new PressureSettings { CoupleReturningPressure = coupled };
            settings.Acoustics = null;
            message = "Pressure preset changed. Pitch and tract retained.";
        }

        private void SetAcoustics(int stage)
        {
            Stop();
            var preset = TractAcoustics.Preset(stage);
            settings.Model = preset.Model;
            settings.Motion = null;
            settings.Pressure = preset.Pressure;
            settings.Acoustics = preset.Acoustics;
            settings.PropagationGain = preset.PropagationGain;
            settings.LipReflection = preset.LipReflection;
            message = "V4 acoustics preset. Return pressure on; pitch and geometry retained.";
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception error) { message = error.GetBaseException().Message; Debug.LogException(error); }
        }

        private void Play(float[] samples)
        {
            Stop();
            // Use an imported PCM asset, just like the Inspector's working audio preview.
            // AudioUtil is internal; transient AudioClip.Create clips were silent on this Editor.
            Type audioUtil = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
            MethodInfo play = audioUtil?.GetMethod("PlayPreviewClip", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null);
            if (play == null) throw new NotSupportedException("Editor preview API unavailable; export WAV to audition.");
            previewAssetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/Editor/VVO_TemporaryPreview.wav");
            try
            {
                WaveFile.WriteMono16(Path.GetFullPath(previewAssetPath), samples, 48000);
                AssetDatabase.ImportAsset(previewAssetPath, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(previewAssetPath) as AudioImporter;
                if (importer == null) throw new InvalidOperationException("Preview WAV import failed.");
                var importSettings = importer.defaultSampleSettings;
                importSettings.loadType = AudioClipLoadType.DecompressOnLoad;
                importSettings.compressionFormat = AudioCompressionFormat.PCM;
                importSettings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                importSettings.preloadAudioData = true;
                importer.defaultSampleSettings = importSettings;
                importer.loadInBackground = false;
                importer.SaveAndReimport();
                clip = AssetDatabase.LoadAssetAtPath<AudioClip>(previewAssetPath);
                if (clip == null || clip.samples != samples.Length || clip.frequency != 48000 || clip.channels != 1)
                    throw new InvalidOperationException("Imported preview AudioClip has unexpected format.");
                if (clip.loadState != AudioDataLoadState.Loaded && !clip.LoadAudioData())
                    throw new InvalidOperationException("Preview audio data could not be loaded.");
                play.Invoke(null, new object[] { clip, 0, false });
                message = $"PCM preview requested: {clip.length:F2}s / {clip.frequency} Hz / mono.";
            }
            catch
            {
                Stop();
                throw;
            }
        }

        private void Stop()
        {
            try
            {
                if (clip != null)
                {
                    Type audioUtil = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
                    var stop = audioUtil?.GetMethod("StopAllPreviewClips", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    stop?.Invoke(null, null);
                }
            }
            finally
            {
                clip = null;
                if (!string.IsNullOrEmpty(previewAssetPath))
                {
                    string path = previewAssetPath;
                    previewAssetPath = null;
                    if (!AssetDatabase.DeleteAsset(path) && File.Exists(Path.GetFullPath(path)))
                        Debug.LogWarning("Could not remove temporary VVO preview: " + path);
                }
            }
        }

        private void OnDisable() => Stop();

        // Used by the headless setup check. No automatic audio playback.
        public static void VerifyImport()
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../artifacts/audio"));
            Directory.CreateDirectory(directory);
            WaveFile.WriteMono16(Path.Combine(directory, "unity-diagnostic-220hz.wav"), DiagnosticTone.Generate(), 48000);
            Debug.Log("VVO_SETUP_OK: core loaded and PCM WAV exported from Unity.");
        }
    }
}
