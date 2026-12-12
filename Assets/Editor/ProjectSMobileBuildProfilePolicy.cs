using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>Checks the saved profile again inside Unity before a scripted mobile build.</summary>
public static class ProjectSMobileBuildProfilePolicy
{
    const string ProfilePath = "ProjectSettings/ProjectSMobileBuildProfiles.json";

    [Serializable] public sealed class Profile
    {
        public string id, platform, environment, applicationIdentity, applicationId, version;
        public string distribution, flavor, adMode, appleTeamId;
        public bool developmentBuild, backendEnabled;
    }

    [Serializable] sealed class ProfileFile
    {
        public int schemaVersion;
        public Profile[] profiles;
    }

    public static void ValidateSelected(string id, BuildTarget target, string environment,
        string identity, string version, string applicationId, BuildOptions options)
    {
        if (string.IsNullOrEmpty(id)) return; // Legacy/test builds do not opt into these profiles.
        if (!File.Exists(ProfilePath)) throw new BuildFailedException("Mobile build profiles are missing.");
        ProfileFile file;
        try { file = JsonUtility.FromJson<ProfileFile>(File.ReadAllText(ProfilePath)); }
        catch (Exception) { throw new BuildFailedException("Mobile build profiles cannot be read."); }
        if (file?.schemaVersion != 1 || file.profiles == null)
            throw new BuildFailedException("Mobile build profile schema is invalid.");
        var matches = file.profiles.Where(profile => profile != null && profile.id == id).ToArray();
        if (matches.Length != 1) throw new BuildFailedException("The mobile build profile is missing or duplicated.");
        Validate(matches[0], target, environment, identity, version, applicationId, options);
    }

    public static void Validate(Profile profile, BuildTarget target, string environment,
        string identity, string version, string applicationId, BuildOptions options)
    {
        if (profile == null || !profile.backendEnabled
            || profile.developmentBuild != ((options & BuildOptions.Development) != 0)
            || profile.environment != environment || profile.applicationIdentity != identity
            || profile.version != version || string.IsNullOrWhiteSpace(profile.applicationId)
            || profile.applicationId != applicationId)
            throw new BuildFailedException("The selected mobile build does not match its saved profile.");

        bool valid = profile.id switch
        {
            "android-dev" => target == BuildTarget.Android && profile.platform == "android"
                && environment == "dev" && identity == "dev" && profile.flavor == "dev"
                && applicationId == "com.ninedragonsgames.shootshoothero.dev"
                && profile.distribution == "google-play" && profile.adMode == "test" && !profile.developmentBuild,
            "android-live" => target == BuildTarget.Android && profile.platform == "android"
                && environment == "live" && identity == "production" && profile.flavor == "production-live"
                && applicationId == "com.komopirates.shootshoothero"
                && profile.distribution == "google-play" && profile.adMode == "production" && !profile.developmentBuild,
            "ios-live" => target == BuildTarget.iOS && profile.platform == "ios"
                && environment == "live" && identity == "production" && profile.flavor == "app-store"
                && applicationId == "com.komopirates.shootshoothero"
                && profile.distribution == "app-store" && profile.adMode == "production"
                && !profile.developmentBuild,
            "ios-live-testflight" => target == BuildTarget.iOS && profile.platform == "ios"
                && environment == "live" && identity == "production" && profile.flavor == "live-internal"
                && applicationId == "com.komopirates.shootshoothero"
                && profile.distribution == "testflight-internal-only" && profile.adMode == "test"
                && !profile.developmentBuild,
            "ios-live-refund-qa" => target == BuildTarget.iOS && profile.platform == "ios"
                && environment == "live" && identity == "production" && profile.flavor == "live-refund-qa"
                && applicationId == "com.komopirates.shootshoothero"
                && profile.distribution == "testflight-internal-only" && profile.adMode == "test"
                && !profile.developmentBuild,
            "ios-dev" => target == BuildTarget.iOS && profile.platform == "ios"
                && environment == "dev" && identity == "dev" && profile.flavor == "dev-internal"
                && applicationId == "com.ninedragonsgames.shootshoothero.dev"
                && profile.distribution == "testflight-internal-only" && profile.adMode == "test"
                && profile.developmentBuild,
            _ => false
        };
        if (!valid) throw new BuildFailedException("The selected mobile profile has an unsafe target or configuration.");
    }
}
