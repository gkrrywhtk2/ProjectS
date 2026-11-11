using System;
using System.IO;
using System.Reflection;
using UnityEditor;

/// <summary>Local, explicit editor automation; no player polling or automatic migration.</summary>
[InitializeOnLoad]
public static class ProjectSAudioEditorCommands
{
    const string Request = "Library/ProjectSAudio.request";
    static double nextPoll;
    static ProjectSAudioEditorCommands() => EditorApplication.update += Poll;
    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Request)) return;
        string command = File.ReadAllText(Request).Trim(); File.Delete(Request); Directory.CreateDirectory("Logs/Audio");
        try
        {
            if (command == "install") ProjectSAudioInstaller.Install();
            else if (command == "validate") ProjectSAudioValidation.ValidateOrThrow();
            else if (command == "window") ProjectSAudioWindow.Open();
            else if (command == "edit-tests" || command == "play-tests")
            {
                if (!EditorApplication.ExecuteMenuItem("Tools/ProjectS/Audio/" + (command == "edit-tests" ? "Run Edit Mode Tests" : "Run Play Mode Tests")))
                    throw new InvalidOperationException("Audio test runner assembly is unavailable.");
            }
            else if (command == "diagnostics")
            {
                var type = typeof(Editor).Assembly.GetType("UnityEditor.Audio.AudioMixerController");
                File.WriteAllText("Logs/Audio/mixer-api.txt", string.Join("\n", Array.ConvertAll(type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance), x => x.ToString())));
            }
            else throw new ArgumentException("Unknown audio editor command: " + command);
            string oldError = "Logs/Audio/" + command + "-error.txt";
            if (File.Exists(oldError)) File.Delete(oldError);
            File.WriteAllText("Logs/Audio/" + command + ".txt", "Completed " + DateTime.UtcNow.ToString("O"));
        }
        catch (Exception error) { File.WriteAllText("Logs/Audio/" + command + "-error.txt", error.ToString()); UnityEngine.Debug.LogException(error); }
    }
}
