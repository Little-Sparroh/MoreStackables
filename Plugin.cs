using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;

/// <summary>
/// Promotes upgrades marked <see cref="Upgrade.UpgradeFlags.CanStackInMission"/>
/// (stackable during Ouroboros temp drops) so they are also permanently stackable
/// via <see cref="Upgrade.UpgradeFlags.CanStack"/> in the base game.
/// </summary>
[BepInPlugin(PluginGUID, PluginName, PluginVersion)]
[MycoMod(null, ModFlags.IsSandbox)]
public class SparrohPlugin : BaseUnityPlugin
{
    public const string PluginGUID = "sparroh.morestackables";
    public const string PluginName = "MoreStackables";
    public const string PluginVersion = "1.0.1";

    internal static new ManualLogSource Logger;
    internal static SparrohPlugin Instance;

    private static ConfigEntry<bool> enableMod;
    private static ConfigEntry<bool> logPromotedUpgrades;

    private static PropertyInfo flagsProperty;
    private static FieldInfo flagsBackingField;
    private static bool writePathResolved;
    private static bool applied;

    private void Awake()
    {
        Instance = this;
        Logger = base.Logger;

        enableMod = Config.Bind(
            "General",
            "Enable",
            true,
            "When enabled, upgrades that are stackable in Ouroboros (CanStackInMission) become stackable in the base game as well (CanStack).");

        logPromotedUpgrades = Config.Bind(
            "Debug",
            "Log Promoted Upgrades",
            false,
            "Log each upgrade that receives the CanStack flag.");

        // Preferred path: run once upgrade tables are ready (or immediately if already registered).
        PlayerData.AddRegisterUpgradesCallback(OnUpgradesRegistered);

        // Fallback if registration already happened before this plugin loaded, or callback timing differs.
        try
        {
            if (!applied && Global.Instance != null)
                OnUpgradesRegistered();
        }
        catch (Exception ex)
        {
            Logger.LogDebug($"[MoreStackables] Early apply skipped: {ex.Message}");
        }

        Logger.LogInfo($"{PluginName} v{PluginVersion} loaded.");
    }

    private void OnDestroy()
    {
        Instance = null;
    }

    private static void OnUpgradesRegistered()
    {
        if (applied)
            return;

        if (enableMod == null || !enableMod.Value)
        {
            Logger.LogInfo("[MoreStackables] Disabled in config; no flags changed.");
            applied = true;
            return;
        }

        try
        {
            if (Global.Instance == null)
            {
                Logger.LogWarning("[MoreStackables] Global.Instance is null; will retry on next registration callback.");
                return;
            }

            int promoted = ApplyStackFlags();
            applied = true;
            Logger.LogInfo($"[MoreStackables] Promoted {promoted} upgrade(s) from CanStackInMission to CanStack.");
        }
        catch (Exception ex)
        {
            Logger.LogError($"[MoreStackables] Failed to apply stack flags: {ex}");
        }
    }

    private static int ApplyStackFlags()
    {
        ResolveWritePath();


        var seen = new HashSet<Upgrade>();
        int promoted = 0;

        if (Global.Instance.AllGear != null)
        {
            foreach (IUpgradable gear in Global.Instance.AllGear)
                promoted += PromoteGearUpgrades(gear, seen);
        }

        if (Global.Instance.Characters != null)
        {
            foreach (Character character in Global.Instance.Characters)
                promoted += PromoteGearUpgrades(character, seen);
        }

        promoted += PromoteGearUpgrades(Global.Instance, seen);
        return promoted;
    }

    private static int PromoteGearUpgrades(IUpgradable gear, HashSet<Upgrade> seen)
    {
        if (gear?.Info?.Upgrades == null)
            return 0;

        int promoted = 0;
        List<Upgrade> upgrades = gear.Info.Upgrades;
        for (int i = 0; i < upgrades.Count; i++)
        {
            Upgrade upgrade = upgrades[i];
            if (upgrade == null || !seen.Add(upgrade))
                continue;

            if (TryPromote(upgrade))
                promoted++;
        }

        return promoted;
    }

    private static bool TryPromote(Upgrade upgrade)
    {
        Upgrade.UpgradeFlags flags = upgrade.Flags;

        // Only upgrades the game already treats as Ouro-stackable.
        if ((flags & Upgrade.UpgradeFlags.CanStackInMission) == 0)
            return false;

        // Already permanently stackable.
        if ((flags & Upgrade.UpgradeFlags.CanStack) != 0)
            return false;

        Upgrade.UpgradeFlags newFlags = flags | Upgrade.UpgradeFlags.CanStack;
        if (!TrySetFlags(upgrade, newFlags))
        {
            Logger.LogWarning($"[MoreStackables] Could not write Flags on '{SafeName(upgrade)}'.");
            return false;
        }

        if (logPromotedUpgrades != null && logPromotedUpgrades.Value)
        {
            string gearName = "unknown";
            try
            {
                GearInfo info = PlayerData.FindGearInfo(upgrade);
                if (info != null)
                    gearName = info.Name ?? info.APIName ?? "unknown";
            }
            catch
            {
                // ignore lookup failures in debug logging
            }

            Logger.LogInfo($"[MoreStackables] +CanStack: {SafeName(upgrade)} (gear={gearName}, id={upgrade.NumberID})");
        }

        return true;
    }

    private static void ResolveWritePath()
    {
        if (writePathResolved)
            return;

        writePathResolved = true;
        Type upgradeType = typeof(Upgrade);

        // Auto-property backing field from [field: SerializeField] public UpgradeFlags Flags { get; private set; }
        flagsBackingField =
            upgradeType.GetField("<Flags>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? upgradeType.GetField("Flags", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        flagsProperty = upgradeType.GetProperty(nameof(Upgrade.Flags), BindingFlags.Instance | BindingFlags.Public);
    }

    private static bool TrySetFlags(Upgrade upgrade, Upgrade.UpgradeFlags value)
    {
        // Prefer publicized setter when Assembly-CSharp is publicized at compile time.
        if (flagsProperty != null && flagsProperty.CanWrite)
        {
            try
            {
                flagsProperty.SetValue(upgrade, value);
                return upgrade.Flags == value;
            }
            catch
            {
                // fall through to backing field
            }
        }

        if (flagsBackingField != null)
        {
            try
            {
                flagsBackingField.SetValue(upgrade, value);
                return upgrade.Flags == value;
            }
            catch (Exception ex)
            {
                Logger.LogError($"[MoreStackables] Backing-field write failed: {ex.Message}");
            }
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
