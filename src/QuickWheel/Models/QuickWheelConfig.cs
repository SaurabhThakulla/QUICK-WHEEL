using System.Text.Json.Serialization;

namespace QuickWheel.Models;

public sealed class QuickWheelConfig
{
    public int SchemaVersion { get; set; } = 7;
    public int ActivationVirtualKey { get; set; } = 0x56;
    public int ActivationHoldMilliseconds { get; set; } = 1500;
    public bool LaunchOnRelease { get; set; } = true;
    public bool LaunchOnClick { get; set; }
    public bool AutoStart { get; set; }
    public bool PlayLaunchSound { get; set; }
    public bool PlaySelectionSound { get; set; } = true;
    public bool EnableControllerVibration { get; set; } = true;
    public bool HasCompletedOnboarding { get; set; }
    public string CurrentProfileId { get; set; } = "gaming";
    public AppearanceSettings Appearance { get; set; } = new();
    public List<ProfileDefinition> Profiles { get; set; } = [];

    [JsonIgnore]
    public ProfileDefinition? CurrentProfile =>
        Profiles.FirstOrDefault(profile => profile.Id == CurrentProfileId) ?? Profiles.FirstOrDefault();

    public static QuickWheelConfig CreateDefault()
    {
        var gamingWheel = WheelDefinition.Create("main", "Main", 8);
        gamingWheel.Slots[0] = new WheelSlot
        {
            DisplayName = "File Explorer",
            Target = "explorer.exe",
            LaunchType = LaunchType.Application
        };
        gamingWheel.Slots[1] = new WheelSlot
        {
            DisplayName = "Downloads",
            Target = "%USERPROFILE%\\Downloads",
            LaunchType = LaunchType.Folder
        };
        gamingWheel.OuterSlots = CreateDefaultUtilitySlots();
        gamingWheel.Normalize();

        return new QuickWheelConfig
        {
            Profiles =
            [
                new ProfileDefinition { Id = "gaming", Name = "Gaming", Wheels = [gamingWheel] },
                new ProfileDefinition
                {
                    Id = "work",
                    Name = "Work",
                    Wheels = [WheelDefinition.Create("work-main", "Work", 8)]
                },
                new ProfileDefinition
                {
                    Id = "development",
                    Name = "Development",
                    Wheels = [WheelDefinition.Create("dev-main", "Development", 8)]
                },
                new ProfileDefinition
                {
                    Id = "creative",
                    Name = "Creative",
                    Wheels = [WheelDefinition.Create("creative-main", "Creative", 8)]
                }
            ]
        };
    }

    private static List<WheelSlot> CreateDefaultUtilitySlots() =>
    [
        new WheelSlot
        {
            DisplayName = "Clipboard",
            Target = "ms-settings:clipboard",
            LaunchType = LaunchType.File
        },
        new WheelSlot
        {
            DisplayName = "Night light",
            Target = "ms-settings:nightlight",
            LaunchType = LaunchType.File
        },
        new WheelSlot
        {
            DisplayName = "Display",
            Target = "ms-settings:display",
            LaunchType = LaunchType.File
        },
        new WheelSlot
        {
            DisplayName = "Screenshot",
            Target = "ms-screenclip:",
            LaunchType = LaunchType.File
        },
        new WheelSlot
        {
            DisplayName = "Task Manager",
            Target = "taskmgr.exe",
            LaunchType = LaunchType.Application
        },
        new WheelSlot
        {
            DisplayName = "Lock screen",
            Target = "rundll32.exe user32.dll,LockWorkStation",
            LaunchType = LaunchType.Command
        },
        WheelSlot.Empty(),
        WheelSlot.Empty()
    ];

    public void Normalize()
    {
        var upgradingFromEarlierSchema = SchemaVersion < 4;
        if (SchemaVersion < 7)
        {
            PlaySelectionSound = true;
        }

        // Repair stale settings left by earlier development builds so the launcher
        // cannot become invisible or lose its activation key.
        if (ActivationVirtualKey <= 0 || ActivationVirtualKey > 0xFE)
        {
            ActivationVirtualKey = 0x56;
        }

        ActivationHoldMilliseconds = Math.Clamp(ActivationHoldMilliseconds, 250, 5000);
        Appearance ??= new AppearanceSettings();
        Appearance.Normalize();
        Profiles ??= [];

        if (Profiles.Count == 0)
        {
            var defaults = CreateDefault();
            Profiles = defaults.Profiles;
            CurrentProfileId = defaults.CurrentProfileId;
        }

        foreach (var profile in Profiles)
        {
            profile.Wheels ??= [];
            profile.AutomaticRules ??= [];

            if (profile.Wheels.Count == 0)
            {
                profile.Wheels.Add(WheelDefinition.Create(Guid.NewGuid().ToString("N"), "Main", 8));
            }

            foreach (var wheel in profile.Wheels)
            {
                wheel.Normalize();
            }
        }

        if (upgradingFromEarlierSchema && Profiles.Count > 0 && Profiles[0].Wheels.Count > 0)
        {
            var firstWheel = Profiles[0].Wheels[0];
            if (firstWheel.OuterSlots.All(slot => slot.IsEmpty))
            {
                firstWheel.OuterSlotCount = 8;
                firstWheel.OuterSlots = CreateDefaultUtilitySlots();
                firstWheel.ShowOuterRing = true;
                firstWheel.Normalize();
            }
        }

        SchemaVersion = 7;

        if (Profiles.All(profile => profile.Id != CurrentProfileId))
        {
            CurrentProfileId = Profiles[0].Id;
        }
    }
}

public sealed class AppearanceSettings
{
    public double WheelDiameter { get; set; } = 720;
    public double Opacity { get; set; } = 0.94;
    public double BlurIntensity { get; set; } = 22;
    public string AccentColor { get; set; } = "#4CC9FF";
    public string Theme { get; set; } = "Dark";
    public double CenterDeadZone { get; set; } = 0.16;
    public bool ShowCursorGuide { get; set; }
    public bool ReduceMotion { get; set; }
    public bool HighContrast { get; set; }
    public bool ColorBlindFriendly { get; set; }
    public double TextScale { get; set; } = 1.0;
    public double IconScale { get; set; } = 1.0;

    public void Normalize()
    {
        WheelDiameter = double.IsFinite(WheelDiameter)
            ? Math.Clamp(WheelDiameter, 420, 820)
            : 720;
        Opacity = double.IsFinite(Opacity)
            ? Math.Clamp(Opacity, 0.55, 1.0)
            : 0.94;
        BlurIntensity = double.IsFinite(BlurIntensity)
            ? Math.Clamp(BlurIntensity, 0, 40)
            : 22;
        CenterDeadZone = double.IsFinite(CenterDeadZone)
            ? Math.Clamp(CenterDeadZone, 0.08, 0.30)
            : 0.16;
        TextScale = double.IsFinite(TextScale) ? Math.Clamp(TextScale, 0.8, 1.5) : 1.0;
        IconScale = double.IsFinite(IconScale) ? Math.Clamp(IconScale, 0.8, 1.5) : 1.0;

        if (string.IsNullOrWhiteSpace(AccentColor) || !AccentColor.StartsWith('#'))
        {
            AccentColor = "#4CC9FF";
        }

        Theme = "Dark";
    }
}

public sealed class ProfileDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Custom";
    public List<WheelDefinition> Wheels { get; set; } = [];
    public List<AutomaticProfileRule> AutomaticRules { get; set; } = [];
}

public sealed class AutomaticProfileRule
{
    public string ProcessName { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}

public sealed class WheelDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Wheel";
    public int SlotCount { get; set; } = 8;
    public List<WheelSlot> Slots { get; set; } = [];
    public bool ShowOuterRing { get; set; }
    public int OuterSlotCount { get; set; } = 8;
    public List<WheelSlot> OuterSlots { get; set; } = [];

    public static WheelDefinition Create(string id, string name, int slotCount)
    {
        var wheel = new WheelDefinition
        {
            Id = id,
            Name = name,
            SlotCount = NormalizeSlotCount(slotCount)
        };
        wheel.Normalize();
        return wheel;
    }

    public void Normalize()
    {
        SlotCount = NormalizeSlotCount(SlotCount);
        Slots ??= [];
        NormalizeSlots(Slots, SlotCount, SlotRing.Main);

        OuterSlotCount = NormalizeOuterSlotCount(OuterSlotCount);
        OuterSlots ??= [];
        NormalizeSlots(OuterSlots, OuterSlotCount, SlotRing.Outer);
    }

    public void Resize(int slotCount)
    {
        SlotCount = NormalizeSlotCount(slotCount);
        Normalize();
    }

    public void ResizeOuter(int slotCount)
    {
        OuterSlotCount = NormalizeOuterSlotCount(slotCount);
        Normalize();
    }

    private static void NormalizeSlots(List<WheelSlot> slots, int slotCount, SlotRing ring)
    {
        while (slots.Count < slotCount)
        {
            slots.Add(WheelSlot.Empty());
        }

        if (slots.Count > slotCount)
        {
            slots.RemoveRange(slotCount, slots.Count - slotCount);
        }

        for (var index = 0; index < slots.Count; index++)
        {
            slots[index].DisplayIndex = index + 1;
            slots[index].Ring = ring;
            slots[index].Children ??= [];
            foreach (var child in slots[index].Children)
            {
                child.Children ??= [];
                child.DisplayIndex = index + 1;
                child.Ring = ring;
            }
        }
    }

    private static int NormalizeSlotCount(int count) =>
        count is 4 or 6 or 8 or 10 or 12 ? count : 8;

    private static int NormalizeOuterSlotCount(int count) =>
        count is 4 or 6 or 8 ? count : 8;
}

public sealed class WheelSlot
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string DisplayName { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public LaunchType LaunchType { get; set; } = LaunchType.File;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public string IconPath { get; set; } = string.Empty;
    public List<WheelSlot> Children { get; set; } = [];

    [JsonIgnore]
    public int DisplayIndex { get; set; }

    [JsonIgnore]
    public SlotRing Ring { get; set; }

    [JsonIgnore]
    public bool IsEmpty => string.IsNullOrWhiteSpace(Target);

    [JsonIgnore]
    public string ValidationWarning
    {
        get
        {
            if (IsEmpty) return string.Empty;
            if (!string.IsNullOrWhiteSpace(IconPath) && !File.Exists(Environment.ExpandEnvironmentVariables(IconPath)))
                return "The custom icon file cannot be found.";
            if (LaunchType == LaunchType.Url && !Uri.TryCreate(Target, UriKind.Absolute, out _))
                return "The website address is invalid.";

            var expanded = Environment.ExpandEnvironmentVariables(Target);
            if (Path.IsPathRooted(expanded) && LaunchType is LaunchType.Application or LaunchType.Shortcut or LaunchType.Folder or LaunchType.File &&
                !File.Exists(expanded) && !Directory.Exists(expanded))
                return "The target file or folder cannot be found.";
            return string.Empty;
        }
    }

    [JsonIgnore]
    public bool HasValidationWarning => !string.IsNullOrWhiteSpace(ValidationWarning);

    public static WheelSlot Empty() => new();

    public void Clear()
    {
        DisplayName = string.Empty;
        Target = string.Empty;
        Arguments = string.Empty;
        WorkingDirectory = string.Empty;
        IconPath = string.Empty;
        LaunchType = LaunchType.File;
        Children.Clear();
    }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LaunchType
{
    Application,
    Shortcut,
    Folder,
    File,
    Url,
    Steam,
    Command
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SlotRing
{
    Main,
    Outer
}
