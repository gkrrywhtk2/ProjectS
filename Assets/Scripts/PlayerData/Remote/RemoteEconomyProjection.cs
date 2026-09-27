using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Converts the two existing local rune JSON projections into the compact,
/// instance-oriented migration model accepted by the server.  It is a one-time
/// import helper, not a general local-save serializer.
/// </summary>
public sealed class RemoteLegacyRuneMigration
{
    public RemoteRuneInstance[] RuneInstances { get; }
    public RemoteRuneHeroEligibility[] HeroEligibility { get; }
    public string SourceFingerprint { get; }

    public RemoteLegacyRuneMigration(
        RemoteRuneInstance[] runeInstances,
        RemoteRuneHeroEligibility[] heroEligibility,
        string sourceFingerprint)
    {
        RuneInstances = runeInstances ?? Array.Empty<RemoteRuneInstance>();
        HeroEligibility = heroEligibility ?? Array.Empty<RemoteRuneHeroEligibility>();
        SourceFingerprint = sourceFingerprint ?? string.Empty;
    }
}

public static class RemoteEconomyProjection
{
    public const string LegacyWalletMigrationVersion = "legacy-wallet-v1";
    public const string LegacyRunesMigrationVersion = "legacy-runes-v1";

    public static RemoteLegacyRuneMigration CreateLegacyRuneMigration(
        RuneManager runeManager,
        UserHeroCollectionData heroProgress)
    {
        if (runeManager == null)
        {
            throw new ArgumentNullException(nameof(runeManager));
        }

        Dictionary<string, RemoteRuneHeroEligibility> heroById = BuildHeroEligibility(heroProgress);
        List<RemoteRuneInstance> instances = new();
        HashSet<string> ownedRuneIds = new(StringComparer.Ordinal);

        foreach (OwnedRuneData ownedRune in runeManager.GetInventoryOwnedRunesSnapshot())
        {
            instances.Add(CreateRuneInstance(
                ownedRune,
                RemoteRuneLocation.Inventory,
                string.Empty,
                -1,
                ownedRuneIds));
        }

        foreach (HeroRuneEquipData equipment in runeManager.HeroRuneEquipData)
        {
            if (equipment == null || string.IsNullOrWhiteSpace(equipment.heroId))
            {
                continue;
            }

            if (!heroById.TryGetValue(equipment.heroId, out RemoteRuneHeroEligibility eligibility))
            {
                throw new InvalidOperationException(
                    $"Rune equipment references hero '{equipment.heroId}', but no local hero progress exists.");
            }

            if (!eligibility.isOwned)
            {
                throw new InvalidOperationException(
                    $"Rune equipment references unowned hero '{equipment.heroId}'. Resolve the local data before migration.");
            }

            OwnedRuneData[] equippedRunes = equipment.equippedRunes;
            if (equippedRunes == null)
            {
                continue;
            }

            int slotCount = Math.Min(equippedRunes.Length, RuneManager.MaxRuneSlotCount);
            for (int slotIndex = 0; slotIndex < slotCount; slotIndex++)
            {
                if (equippedRunes[slotIndex] == null)
                {
                    continue;
                }

                instances.Add(CreateRuneInstance(
                    equippedRunes[slotIndex],
                    RemoteRuneLocation.Equipped,
                    equipment.heroId,
                    slotIndex,
                    ownedRuneIds));
            }
        }

        instances.Sort((left, right) => string.CompareOrdinal(left.ownedRuneId, right.ownedRuneId));
        List<RemoteRuneHeroEligibility> eligibilityList = new(heroById.Values);
        eligibilityList.Sort((left, right) => string.CompareOrdinal(left.heroId, right.heroId));
        string fingerprint = ComputeFingerprint(instances, eligibilityList);

        return new RemoteLegacyRuneMigration(
            instances.ToArray(),
            eligibilityList.ToArray(),
            fingerprint);
    }

    public static bool IsWalletMigrationComplete(RemoteWalletState wallet)
    {
        return wallet != null
            && string.Equals(
                wallet.migrationVersion,
                LegacyWalletMigrationVersion,
                StringComparison.Ordinal);
    }

    public static bool IsRuneMigrationComplete(RemoteRuneState runes)
    {
        return runes != null
            && string.Equals(
                runes.migrationVersion,
                LegacyRunesMigrationVersion,
                StringComparison.Ordinal)
            && string.Equals(runes.migrationStatus, "COMPLETE", StringComparison.Ordinal);
    }

    static Dictionary<string, RemoteRuneHeroEligibility> BuildHeroEligibility(
        UserHeroCollectionData heroProgress)
    {
        Dictionary<string, RemoteRuneHeroEligibility> result = new(StringComparer.Ordinal);
        if (heroProgress?.heroes == null)
        {
            return result;
        }

        foreach (HeroProgressData hero in heroProgress.heroes)
        {
            if (hero == null || string.IsNullOrWhiteSpace(hero.heroId))
            {
                continue;
            }

            if (result.ContainsKey(hero.heroId))
            {
                throw new InvalidOperationException(
                    $"Local hero progress has duplicate hero ID '{hero.heroId}'.");
            }

            result.Add(hero.heroId, new RemoteRuneHeroEligibility
            {
                heroId = hero.heroId,
                isOwned = hero.isOwned,
                level = Math.Max(1, hero.level)
            });
        }

        return result;
    }

    static RemoteRuneInstance CreateRuneInstance(
        OwnedRuneData ownedRune,
        string location,
        string heroId,
        int slotIndex,
        ISet<string> ownedRuneIds)
    {
        if (ownedRune == null
            || ownedRune.runeData == null
            || string.IsNullOrWhiteSpace(ownedRune.ownedRuneId)
            || string.IsNullOrWhiteSpace(ownedRune.runeData.RuneId))
        {
            throw new InvalidOperationException("Local rune migration contains an incomplete rune instance.");
        }

        if (!ownedRuneIds.Add(ownedRune.ownedRuneId))
        {
            throw new InvalidOperationException(
                $"Local rune migration contains duplicate ownedRuneId '{ownedRune.ownedRuneId}'.");
        }

        return new RemoteRuneInstance
        {
            ownedRuneId = ownedRune.ownedRuneId,
            runeDefinitionId = ownedRune.runeData.RuneId,
            location = location,
            equippedHeroId = heroId,
            equippedSlotIndex = slotIndex
        };
    }

    static string ComputeFingerprint(
        IReadOnlyList<RemoteRuneInstance> instances,
        IReadOnlyList<RemoteRuneHeroEligibility> heroEligibility)
    {
        StringBuilder canonical = new();
        foreach (RemoteRuneHeroEligibility hero in heroEligibility)
        {
            canonical.Append("hero|")
                .Append(hero.heroId).Append('|')
                .Append(hero.isOwned ? '1' : '0').Append('|')
                .Append(hero.level).Append('\n');
        }

        foreach (RemoteRuneInstance rune in instances)
        {
            canonical.Append("rune|")
                .Append(rune.ownedRuneId).Append('|')
                .Append(rune.runeDefinitionId).Append('|')
                .Append(rune.location).Append('|')
                .Append(rune.equippedHeroId).Append('|')
                .Append(rune.equippedSlotIndex).Append('\n');
        }

        using SHA256 sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(canonical.ToString()));
        StringBuilder hex = new(hash.Length * 2);
        foreach (byte value in hash)
        {
            hex.Append(value.ToString("x2"));
        }

        return hex.ToString();
    }
}
