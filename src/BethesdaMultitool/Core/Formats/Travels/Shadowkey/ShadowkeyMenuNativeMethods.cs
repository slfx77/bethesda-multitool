namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>The menu object receiving the callback, when independently established.</summary>
internal enum ShadowkeyMenuReceiver { Unknown, Ordinary, RegisteredScreen }

/// <summary>Registration IDs are local to each native dispatcher. Stack lookup can delegate to its parent and ordinary menu.</summary>
internal sealed record ShadowkeyMenuRegistration(string Name, int? Ordinary = null, int? FrontEnd = null, int? Stack = null);

internal static class ShadowkeyMenuNativeMethods
{
    private static readonly Dictionary<string, ShadowkeyMenuRegistration> Registrations = Build();

    internal static ShadowkeyMenuRegistration? Find(string name) =>
        System.Text.Ascii.IsValid(name) ? Registrations.GetValueOrDefault(name) : null;

    internal static string? FindOrdinary(string name) =>
        Find(name) is { Ordinary: not null } found ? found.Name : null;

    internal static string? FindRegisteredOnly(string name) =>
        Find(name) is { Ordinary: null } found ? found.Name : null;

    private static Dictionary<string, ShadowkeyMenuRegistration> Build()
    {
        var names = new Dictionary<string, ShadowkeyMenuRegistration>(StringComparer.OrdinalIgnoreCase);
        // The index in each retail registration table is the case ID for that dispatcher.
        Register([
            "CanSaveGame", "CheatsActivated", "GetPrevItem", "GetLocalizedString", "GetConfigPage",
            "SetConfigPage", "GetLanguageStr", "SetBluetooth", "GetBluetoothStatus", "GetBluetoothName",
            "GetNextLevelName", "FadeMusic", "UnFadeMusic", "MPBluetoothInUse", "MPIsHost",
            "GetSavedName", "GetSavedTimeStr", "ConfigKeysDefault", "ConfigKeysMenu", "ConfigKeySelected",
            "Redefine", "ShowCredits", "GameAvailableForLoad", "SetDifficulty", "GetDifficulty",
            "GetOpener", "OverlapPopupMenu", "CreatePopupMenu", "AddTable", "AddTextArea",
            "AddComboBox", "OpenEditText", "SetSelectedItem", "SetSelectable", "AddButton",
            "GetVersionNumber", "LoadLevel", "ReturnToGame", "GetViewportWidth", "GetViewportHeight",
            "ClearNewGameHook", "NewGameHook", "NewGame", "LoadGame", "SetStartCoord",
            "DeleteGame", "DeleteAllGames", "GetSaveSlot", "SaveGame", "ActuallySaveGame",
            "Quit", "QuitToMenu", "QuitGame", "QuitAndDestroyOpener", "QueryDestroy",
            "QuitAfterSave", "SetQuitAfterSave", "GetMultiplayerSlot", "IsMultiplayer", "IsMultiplayerClient",
            "MPUseKillcam", "MPToggleKillcam", "MPRescan", "MPHostPlay", "MPHostConnect",
            "CloseMPHostMenu", "CloseMPJoinMenu", "MultiplayerSlave", "MultiplayerHost", "MPBeginHost",
            "MPBeginJoin", "GetSelectedItemNumber", "RejectClient", "MPPreHost", "MPPreJoin",
            "MPEndGame", "CycleLanguage", "HostOptions", "RestartJoinTimeout", "JoinGame",
            "HostGunChoiceReady", "JoinGunChoiceReady", "NextNationality", "GetCurrentGunChoice", "GetCurrentGunSprite",
            "SetCurrentNationalityString", "SetCurrentGunString", "NextGunChoice", "MPNextMap", "MPNextGameType",
            "SetHostOptions", "MPNextKillsToWin", "MPNextRepeatMap", "MPNextFriendlyFire", "GameActive",
            "MenuBackground", "SetTextColor", "SetSelectedTextColor", "SetStaticTextColor", "AddMenuSlider",
            "AddFloatingText", "AddFloatingTextJustify", "AddFloatingSprite", "SetAmbientSound", "GetSelectedItem",
            "ClearMenu", "Random", "GetPlayer", "AddStaticItem", "AddMenuItem",
            "OpenMenu", "SetMuteOnCall", "MuteOnCall", "SaveConfig", "SetLanguage"
        ], static (entry, id) => entry with { Ordinary = id });
        Register([
            "DelayOnEnter", "TrimText", "ParseActionText", "MirrorMethod", "OpenMenu",
            "SetUseHoriz", "GetZoneList", "AddTitle", "ClearMenu", "AddMenuItems",
            "DisplayPopup", "GetMessagePopup", "GetMalePortrait", "GetFemalePortrait", "DisplayLevelUp",
            "DisplayInventory", "DisplayCharacterManager", "DisplayStatsScreen", "DisplayQuestLog", "ShowActionQueue",
            "AddQuitButton", "AddItemButton", "Quit"
        ], static (entry, id) => entry with { FrontEnd = id });
        Register([
            "ClearMenu", "CreateMenu", "OpenMenu", "SetPrevMenu", "Quit"
        ], static (entry, id) => entry with { Stack = id });
        return names;

        void Register(string[] table, Func<ShadowkeyMenuRegistration, int, ShadowkeyMenuRegistration> add)
        {
            for (var id = 0; id < table.Length; id++)
            {
                var name = table[id];
                var entry = names.GetValueOrDefault(name) ?? new ShadowkeyMenuRegistration(name);
                names[name] = add(entry, id);
            }
        }
    }
}
