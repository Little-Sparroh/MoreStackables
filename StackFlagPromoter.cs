using System;
using System.Collections.Generic;
using System.Reflection;

internal static class StackFlagPromoter
{
    private static PropertyInfo flagsProperty;
    private static FieldInfo flagsBackingField;
    private static bool writePathResolved;

    public static int Apply(bool logPromoted)
    {
        ResolveWritePath();

        var seen = new HashSet<Upgrade>();
        var promoted = 0;

        if (Global.Instance.AllGear != null)
            foreach (var gear in Global.Instance.AllGear)
                promoted += PromoteGearUpgrades(gear, seen, logPromoted);

        if (Global.Instance.Characters != null)
            foreach (var character in Global.Instance.Characters)
                promoted += PromoteGearUpgrades(character, seen, logPromoted);

        promoted += PromoteGearUpgrades(Global.Instance, seen, logPromoted);
        return promoted;
    }

    private static int PromoteGearUpgrades(IUpgradable gear, HashSet<Upgrade> seen, bool logPromoted)
    {
        if (gear?.Info?.Upgrades == null)
            return 0;

        var promoted = 0;
        var upgrades = gear.Info.Upgrades;
        for (var i = 0; i < upgrades.Count; i++)
        {
            var upgrade = upgrades[i];
            if (upgrade == null || !seen.Add(upgrade))
                continue;

            if (TryPromote(upgrade, logPromoted))
                promoted++;
        }

        return promoted;
    }

    private static bool TryPromote(Upgrade upgrade, bool logPromoted)
    {
        var flags = upgrade.Flags;

        if ((flags & Upgrade.UpgradeFlags.CanStackInMission) == 0)
            return false;

        if ((flags & Upgrade.UpgradeFlags.CanStack) != 0)
            return false;

        var newFlags = flags | Upgrade.UpgradeFlags.CanStack;
        if (!TrySetFlags(upgrade, newFlags))
        {
            MoreStackablesPlugin.Logger.LogWarning(
                $"[MoreStackables] Could not write Flags on '{SafeName(upgrade)}'.");
            return false;
        }

        if (logPromoted)
        {
            var gearName = "unknown";
            try
            {
                var info = PlayerData.FindGearInfo(upgrade);
                if (info != null)
                    gearName = info.Name ?? info.APIName ?? "unknown";
            }
            catch
            {
            }

            MoreStackablesPlugin.Logger.LogInfo(
                $"[MoreStackables] +CanStack: {SafeName(upgrade)} (gear={gearName}, id={upgrade.NumberID})");
        }

        return true;
    }

    private static void ResolveWritePath()
    {
        if (writePathResolved)
            return;

        writePathResolved = true;
        var upgradeType = typeof(Upgrade);

        flagsBackingField =
            upgradeType.GetField("<Flags>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? upgradeType.GetField("Flags", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        flagsProperty = upgradeType.GetProperty(nameof(Upgrade.Flags), BindingFlags.Instance | BindingFlags.Public);
    }

    private static bool TrySetFlags(Upgrade upgrade, Upgrade.UpgradeFlags value)
    {
        if (flagsProperty != null && flagsProperty.CanWrite)
            try
            {
                flagsProperty.SetValue(upgrade, value);
                return upgrade.Flags == value;
            }
            catch
            {
            }

        if (flagsBackingField != null)
            try
            {
                flagsBackingField.SetValue(upgrade, value);
                return upgrade.Flags == value;
            }
            catch (Exception ex)
            {
                MoreStackablesPlugin.Logger.LogError(
                    $"[MoreStackables] Backing-field write failed: {ex.Message}");
            }

        return false;
    }

    private static string SafeName(Upgrade upgrade)
    {
        try
        {
            return upgrade.Name ?? upgrade.APIName ?? upgrade.ToString();
        }
        catch
        {
            return upgrade?.APIName ?? "???";
        }
    }
}