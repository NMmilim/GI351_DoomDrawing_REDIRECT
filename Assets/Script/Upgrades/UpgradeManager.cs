using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public enum UpgradeType
{
    Ricochet,
    FireRate,
    WalkSpeed,
    HomingRicochet,
    MagazineCapacity,
    Damage
}

public enum UpgradeRarity
{
    Common,
    Rare,
    Epic,
    Legendary
}

[Serializable]
public class UpgradeDefinition
{
    public UpgradeType   type;
    public string        title;
    [TextArea(2, 4)]
    public string        description;
    public UpgradeRarity rarity;
    [Tooltip("Higher = shows up more often. Homing should be very low.")]
    [Min(0f)] public float weight = 10f;
    [Tooltip("How many times this can be picked in one run. 0 = unlimited.")]
    [Min(0)] public int maxStacks = 0;

    [Tooltip("Polymorphic upgrade class asset. If assigned, its polymorphic ApplyToPlayer() is used.")]
    public PlayerUpgrade upgradeClass;

    private PlayerUpgrade _resolved;

    public UpgradeDefinition(UpgradeType type, string title, string description,
                             UpgradeRarity rarity, float weight, int maxStacks)
    {
        this.type        = type;
        this.title       = title;
        this.description = description;
        this.rarity      = rarity;
        this.weight      = weight;
        this.maxStacks   = maxStacks;
    }

    public PlayerUpgrade GetLogic()
    {
        if (upgradeClass != null) return upgradeClass;
        if (_resolved == null)
            _resolved = CreateInstanceForType(type, title, description, rarity, weight, maxStacks);
        return _resolved;
    }

    private static PlayerUpgrade CreateInstanceForType(UpgradeType type, string title, string description,
                                                       UpgradeRarity rarity, float weight, int maxStacks)
    {
        PlayerUpgrade u;
        switch (type)
        {
            case UpgradeType.Ricochet:         u = ScriptableObject.CreateInstance<Upg_ricochet>(); break;
            case UpgradeType.FireRate:         u = ScriptableObject.CreateInstance<FireRateUpgrade>(); break;
            case UpgradeType.WalkSpeed:        u = ScriptableObject.CreateInstance<WalkSpeedUpgrade>(); break;
            case UpgradeType.MagazineCapacity: u = ScriptableObject.CreateInstance<MagazineCapacityUpgrade>(); break;
            case UpgradeType.HomingRicochet:   u = ScriptableObject.CreateInstance<HomingRicochetUpgrade>(); break;
            case UpgradeType.Damage:           u = ScriptableObject.CreateInstance<Upg_dmg>(); break;
            default:                           u = ScriptableObject.CreateInstance<Upg_dmg>(); break;
        }
        u.title       = title;
        u.description = description;    
        u.rarity      = rarity;
        u.weight      = weight;
        u.maxStacks   = maxStacks;
        return u;
    }

    /// <summary>Polymorphic execution via PlayerUpgrade class inheritance.</summary>
    public void Apply(PlayerManagement pm)
    {
        GetLogic()?.ApplyToPlayer(pm);
    }

    /// <summary>Polymorphic preview text via PlayerUpgrade class inheritance.</summary>
    public string GetPreviewText(PlayerManagement pm)
    {
        return GetLogic()?.GetPreviewText(pm) ?? "";
    }
}

/// <summary>
/// IN-RUN upgrades: after every cleared wave the game pauses and shows 3 cards.
/// The player picks ONE. Upgrades reset when the run ends (scene reload).
///
/// ─── SETUP ──────────────────────────────────────────────────────────────────
///   1. Put this on any GameObject in the gameplay scene (e.g. the GameManager object).
///      ⚠ NOT on the panel itself — the panel gets hidden and would disable this script.
///   2. panel   = root object of your team's "Select Upgrade" screen
///                (can stay enabled in the editor — it's hidden on Awake).
///   3. cards   = your 3 card objects, each with UpgradeCardUI (see that script).
///   4. stageText (optional) = TMP text for "Stage 2".
///   EnemySpawner calls ShowChoices() automatically when a wave is cleared.
///
/// ─── BALANCING ──────────────────────────────────────────────────────────────
///   Edit the "pool" list in the Inspector: title, description, rarity,
///   weight (chance) and maxStacks. The actual stat strength per level lives in
///   PlayerManagement ("In-run upgrade strength").
///   Right-click the component → "Reset Pool To Defaults" to restore defaults.
///
/// ─── CONTROLS ───────────────────────────────────────────────────────────────
///   Click a card, or press 1 / 2 / 3.
/// </summary>
public class UpgradeManager : MonoBehaviour
{
    public static UpgradeManager Instance { get; private set; }

    [Header("UI References")]
    public GameObject     panel;
    public UpgradeCardUI[] cards;
    public TMP_Text       stageText;

    [Header("Upgrade Pool")]
    public List<UpgradeDefinition> pool = DefaultPool();

    [Header("Rarity Colours")]
    public Color commonColor    = new Color(0.80f, 0.80f, 0.80f);
    public Color rareColor      = new Color(0.30f, 0.65f, 1.00f);
    public Color epicColor      = new Color(0.70f, 0.35f, 1.00f);
    public Color legendaryColor = new Color(1.00f, 0.75f, 0.15f);

    [Header("Input")]
    [Tooltip("Disable the 1/2/3 keyboard shortcuts. Upgrade cards remain clickable.")]
    public bool disableUpgradeKeybind;

    public bool IsOpen { get; private set; }

    /// <summary>Frame the screen closed. Gameplay scripts ignore input on that frame
    /// (otherwise pressing "2" to pick a card would also start a railgun charge).</summary>
    public static int LastClosedFrame { get; private set; } = -10;
    public static bool JustClosed => Time.frameCount - LastClosedFrame <= 1;

    /// <summary>Fired after the player picks an upgrade.</summary>
    public event Action<UpgradeDefinition> OnUpgradePicked;

    private readonly Dictionary<UpgradeType, int> _stacks = new Dictionary<UpgradeType, int>();
    private readonly List<UpgradeDefinition>      _offered = new List<UpgradeDefinition>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            return;
        }

        if (panel == null || cards == null || cards.Length == 0)
        {
            Debug.LogWarning(
                $"[UpgradeManager] Ignoring unconfigured instance on {name}. " +
                "Assign panel and cards only on the gameplay UpgradeManager.");

            enabled = false;
            return;
        }

        Instance = this;
        panel.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!IsOpen || disableUpgradeKeybind)
            return;

        if (Input.GetKeyDown(KeyCode.Alpha1)
            || Input.GetKeyDown(KeyCode.Keypad1))
        {
            Pick(0);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha2)
                 || Input.GetKeyDown(KeyCode.Keypad2))
        {
            Pick(1);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha3)
                 || Input.GetKeyDown(KeyCode.Keypad3))
        {
            Pick(2);
        }
    }

    // -----------------------------------------------------------------
    //  Public API
    // -----------------------------------------------------------------

    /// <summary>
    /// Rolls upgrades and opens the screen (pauses the game).
    /// Returns false if nothing could be shown (no UI / everything maxed).
    /// </summary>
    public bool ShowChoices(int clearedWaveNumber)
    {
        if (IsOpen) return true;
        if (panel == null || cards == null || cards.Length == 0)
        {
            Debug.LogWarning("[UpgradeManager] Panel/Cards not assigned — skipping upgrade screen.");
            return false;
        }
        if (GameManager.Instance != null && GameManager.Instance.IsGameOver) return false;

        RollChoices(cards.Length);
        if (_offered.Count == 0) return false;

        if (stageText != null) stageText.text = $"Stage {clearedWaveNumber + 1}";

        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i] == null) continue;
            if (i < _offered.Count)
            {
                UpgradeDefinition def = _offered[i];
                cards[i].gameObject.SetActive(true);
                cards[i].Bind(def, def.GetPreviewText(PlayerManagement.Instance), GetRarityColor(def.rarity), i, Pick);
            }
            else
            {
                cards[i].gameObject.SetActive(false);
            }
        }

        panel.SetActive(true);
        IsOpen = true;
        Time.timeScale = 0f;
        return true;
    }

    public void Pick(int index)
    {
        if (!IsOpen || index < 0 || index >= _offered.Count)
            return;

        UpgradeDefinition def = _offered[index];

        Apply(def);

        _stacks.TryGetValue(def.type, out int stackCount);
        _stacks[def.type] = stackCount + 1;

        SoundManager.Instance?.PlaySound2D("Upgrade_Pick");

        IsOpen = false;
        LastClosedFrame = Time.frameCount;

        bool gameIsPaused = GameManager.Instance != null
            && GameManager.Instance.pause;

        Time.timeScale = gameIsPaused ? 0f : 1f;

        if (panel != null)
            panel.SetActive(false);

        OnUpgradePicked?.Invoke(def);
    }

    public int GetStacks(UpgradeType type) => _stacks.TryGetValue(type, out int n) ? n : 0;

    public Color GetRarityColor(UpgradeRarity r)
    {
        switch (r)
        {
            case UpgradeRarity.Rare:      return rareColor;
            case UpgradeRarity.Epic:      return epicColor;
            case UpgradeRarity.Legendary: return legendaryColor;
            default:                      return commonColor;
        }
    }

    // -----------------------------------------------------------------
    //  Rolling (weighted, no duplicates per roll)
    // -----------------------------------------------------------------

    private void RollChoices(int count)
    {
        _offered.Clear();

        List<UpgradeDefinition> candidates = new List<UpgradeDefinition>();
        foreach (UpgradeDefinition def in pool)
        {
            if (def == null || def.weight <= 0f) continue;
            if (def.maxStacks > 0 && GetStacks(def.type) >= def.maxStacks) continue;
            candidates.Add(def);
        }

        while (_offered.Count < count && candidates.Count > 0)
        {
            float total = 0f;
            foreach (UpgradeDefinition c in candidates) total += c.weight;

            float roll = UnityEngine.Random.value * total;
            int chosen = candidates.Count - 1;
            for (int i = 0; i < candidates.Count; i++)
            {
                roll -= candidates[i].weight;
                if (roll <= 0f) { chosen = i; break; }
            }

            _offered.Add(candidates[chosen]);
            candidates.RemoveAt(chosen);
        }
    }

    // -----------------------------------------------------------------
    //  Applying (Polymorphic Class Inheritance)
    // -----------------------------------------------------------------

    private void Apply(UpgradeDefinition def)
    {
        PlayerManagement pm = PlayerManagement.Instance;
        if (pm == null || def == null) return;

        // Polymorphic upgrade execution using PlayerUpgrade class inheritance
        def.Apply(pm);
        pm.RecalculateStats();
    }

    /// <summary>Polymorphic "current → next" line shown on the card.</summary>
    public string GetPreviewText(UpgradeDefinition def)
    {
        PlayerManagement pm = PlayerManagement.Instance;
        if (pm == null || def == null) return "";
        return def.GetPreviewText(pm);
    }

    // -----------------------------------------------------------------
    //  Defaults
    // -----------------------------------------------------------------

    private static List<UpgradeDefinition> DefaultPool()
    {
        return new List<UpgradeDefinition>
        {
            new UpgradeDefinition(UpgradeType.Ricochet, "Ricochet+",
                "Your bullets bounce off walls one more time before breaking.",
                UpgradeRarity.Rare, 20f, 0),

            new UpgradeDefinition(UpgradeType.FireRate, "Quick Trigger",
                "Shoot faster. Lowers the delay between pistol shots.",
                UpgradeRarity.Common, 30f, 8),

            new UpgradeDefinition(UpgradeType.WalkSpeed, "Light Feet",
                "Move faster around the arena.",
                UpgradeRarity.Common, 30f, 8),

            new UpgradeDefinition(UpgradeType.MagazineCapacity, "Extended Mag",
                "Fire more bullets before you have to reload.",
                UpgradeRarity.Common, 30f, 0),

            new UpgradeDefinition(UpgradeType.HomingRicochet, "Seeker Rounds",
                "After hitting an enemy, your bullet ricochets straight into the next enemy " +
                "instead of bouncing off at an angle. Uses your ricochet count.",
                UpgradeRarity.Legendary, 3f, 1),
        };
    }

    [ContextMenu("Reset Pool To Defaults")]
    private void ResetPoolToDefaults()
    {
        pool = DefaultPool();
    }
}
