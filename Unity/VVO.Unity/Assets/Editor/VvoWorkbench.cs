using System.IO;
using UnityEditor;
using UnityEngine;
using VVO.Core;

namespace VVO.Editor
{
    // Development workbench. Real-time articulation will be added after core validation.
    public sealed class VvoWorkbench : EditorWindow
    {
        private AudioSource source;
        private AudioClip clip;
        private string message = "Output diagnostic only - not a synthesized voice.";

        [MenuItem("VVO/Audio Workbench")]
        public static void Open() => GetWindow<VvoWorkbench>("VVO Workbench");

        private void OnGUI()
        {
            GUILayout.Label("VVO Engine / Environment Check", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(message, MessageType.Info);
            GUILayout.Label("220 Hz / 48 kHz / mono / 2 seconds / peak -20 dBFS");
            if (GUILayout.Button("Play diagnostic tone")) Play();
            if (GUILayout.Button("Stop")) Stop();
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

        private void Play()
        {
            Stop();
            float[] samples = DiagnosticTone.Generate();
            clip = AudioClip.Create("VVO diagnostic", samples.Length, 1, 48000, false);
            clip.SetData(samples, 0);
            var host = new GameObject("VVO Preview") { hideFlags = HideFlags.HideAndDontSave };
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.clip = clip;
            source.Play();
        }

        private void Stop()
        {
            if (source != null) { source.Stop(); DestroyImmediate(source.gameObject); }
            if (clip != null) DestroyImmediate(clip);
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
